using System.Net.Http.Json;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

internal static class ProductKeyClient
{
    private const string TargetPrefix = "ProductKey.";
    private static string IssuerUrl => (Environment.GetEnvironmentVariable("PRODUCT_KEY_ISSUER_URL") ?? "").TrimEnd('/');
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private static readonly HashSet<string> ActiveWatchdogs = new(StringComparer.Ordinal);
    private static readonly object WatchdogLock = new();

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NativeCredential
    {
        public uint Flags;
        public uint Type;
        public string TargetName;
        public string? Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string? UserName;
    }

    [DllImport("Advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWrite(ref NativeCredential credential, uint flags);
    [DllImport("Advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, uint type, uint flags, out IntPtr credential);
    [DllImport("Advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDelete(string target, uint type, uint flags);
    [DllImport("Advapi32.dll")]
    private static extern void CredFree(IntPtr buffer);

    private static string FileTarget(string product) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZipLang", "Credentials", product + ".token");

    private static void RequireCredentialStore()
    {
        if (OperatingSystem.IsWindows()) return;
        // Unix fallback: per-user private directory and file. Windows uses Credential Manager.
    }

    private static string Target(string product) => TargetPrefix + product;

    private static void Save(string product, string token)
    {
        RequireCredentialStore();
        if (!OperatingSystem.IsWindows())
        {
            var path = FileTarget(product);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(Path.GetDirectoryName(path)!, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.WriteAllText(path, token, new UTF8Encoding(false));
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            return;
        }
        var bytes = Encoding.UTF8.GetBytes(token);
        var blob = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var credential = new NativeCredential
            {
                Type = 1, TargetName = Target(product), UserName = Environment.UserName,
                CredentialBlob = blob, CredentialBlobSize = (uint)bytes.Length, Persist = 2
            };
            if (!CredWrite(ref credential, 0))
                throw new InvalidOperationException("Windows Credential Manager rejected the key (error " + Marshal.GetLastWin32Error() + ").");
        }
        finally { Marshal.FreeHGlobal(blob); }
    }

    private static string? Load(string product)
    {
        var injected = Environment.GetEnvironmentVariable(product == "doeakland" ? "DOEAKLAND_LICENSE_TOKEN" : "ZIPLANG_LICENSE_TOKEN");
        if (!string.IsNullOrWhiteSpace(injected)) return injected.Trim();
        RequireCredentialStore();
        if (!OperatingSystem.IsWindows())
        {
            var path = FileTarget(product);
            return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
        }
        if (!CredRead(Target(product), 1, 0, out var pointer)) return null;
        try
        {
            var credential = Marshal.PtrToStructure<NativeCredential>(pointer);
            var bytes = new byte[credential.CredentialBlobSize];
            Marshal.Copy(credential.CredentialBlob, bytes, 0, bytes.Length);
            return Encoding.UTF8.GetString(bytes);
        }
        finally { CredFree(pointer); }
    }

    private static void Delete(string product)
    {
        RequireCredentialStore();
        if (!OperatingSystem.IsWindows())
        {
            var path = FileTarget(product);
            if (File.Exists(path)) File.Delete(path);
            return;
        }
        if (!CredDelete(Target(product), 1, 0))
        {
            var error = Marshal.GetLastWin32Error();
            if (error != 1168) throw new InvalidOperationException("Could not remove credential (error " + error + ").");
        }
    }

    internal static string InstallationId()
    {
        if (OperatingSystem.IsWindows())
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            var value = key?.GetValue("MachineGuid") as string;
            if (!string.IsNullOrWhiteSpace(value)) return value.Trim().ToLowerInvariant();
        }
        foreach (var path in new[] { "/etc/machine-id", "/var/lib/dbus/machine-id" })
            if (File.Exists(path))
            {
                var value = File.ReadAllText(path).Trim();
                if (value.Length > 0) return value.ToLowerInvariant();
            }
        if (OperatingSystem.IsMacOS())
        {
            try
            {
                using var process = Process.Start(new ProcessStartInfo("/usr/sbin/ioreg", "-rd1 -c IOPlatformExpertDevice")
                { RedirectStandardOutput = true, UseShellExecute = false });
                if (process is not null)
                {
                    var output = process.StandardOutput.ReadToEnd();
                    if (process.WaitForExit(3000))
                    {
                        var match = Regex.Match(output, "\"IOPlatformUUID\"\\s*=\\s*\"([^\"]+)\"");
                        if (match.Success) return match.Groups[1].Value.ToLowerInvariant();
                    }
                }
            }
            catch (Exception) { }
        }
        throw new InvalidOperationException("Cannot read a stable OS installation identifier.");
    }

    private static void RequireIssuer()
    {
        if (string.IsNullOrWhiteSpace(IssuerUrl))
            throw new InvalidOperationException("Set PRODUCT_KEY_ISSUER_URL to the deployed HTTPS key issuer URL.");
        if (!Uri.TryCreate(IssuerUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
            throw new InvalidOperationException("PRODUCT_KEY_ISSUER_URL must use HTTPS (HTTP is allowed only for loopback tests).");
    }

    internal static async Task InstallAsync(string product)
    {
        var token = ReadSecret("Paste " + product + " monthly key (input hidden): ");
        await VerifyAsync(product, token);
        Save(product, token);
        Console.WriteLine("Installed " + product + " key in Windows Credential Manager; Unix uses a user-only credential file.");
    }

    internal static async Task StatusAsync(string product)
    {
        var token = Load(product);
        if (string.IsNullOrWhiteSpace(token)) { Console.WriteLine("No " + product + " key installed."); return; }
        var result = await VerifyAsync(product, token);
        Console.WriteLine("VALID " + product + " key; expires " + DateTimeOffset.FromUnixTimeSeconds(result.ExpiresAt).ToString("u"));
    }

    internal static void Remove(string product)
    {
        Delete(product);
        Console.WriteLine("Removed " + product + " key.");
    }

    internal static async Task EnsureValidAsync(string product)
    {
        var token = Load(product);
        if (string.IsNullOrWhiteSpace(token))
            throw new InvalidOperationException("No " + product + " key installed. Run 'ziplang key install' first.");
        await VerifyAsync(product, token);
        lock (WatchdogLock)
        {
            if (ActiveWatchdogs.Add(product))
            {
                _ = Task.Run(async () =>
                {
                    while (true)
                    {
                        await Task.Delay(TimeSpan.FromMinutes(5));
                        try { await VerifyAsync(product, token); }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine("[ZipLang License] Entitlement heartbeat failed; stopping protected process: " + ex.Message);
                            Environment.Exit(78);
                        }
                    }
                });
            }
        }
    }

    private sealed class VerifyResponse
    {
        [JsonPropertyName("valid")] public bool Valid { get; set; }
        [JsonPropertyName("product")] public string Product { get; set; } = "";
        [JsonPropertyName("expires_at")] public long ExpiresAt { get; set; }
    }

    internal static string DescribeIssuerFailure(HttpResponseMessage response, string operation)
    {
        if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
        {
            var retryAfter = response.Headers.RetryAfter;
            var retrySeconds = retryAfter?.Delta is TimeSpan delta
                ? Math.Max(1, (int)Math.Ceiling(delta.TotalSeconds))
                : retryAfter?.Date is DateTimeOffset date
                    ? Math.Max(1, (int)Math.Ceiling((date - DateTimeOffset.UtcNow).TotalSeconds))
                    : 60;
            return $"Issuer rate limit reached while {operation} (HTTP 429). Wait at least {retrySeconds} seconds and retry. This response does not mean the key is invalid or revoked.";
        }

        if (response.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable)
            return $"Issuer is unavailable or its required rate-limit configuration is missing (HTTP 503) while {operation}. Validation fails closed; retry when the issuer is healthy.";

        return $"Issuer rejected {operation} (HTTP {(int)response.StatusCode}).";
    }

    private static async Task<VerifyResponse> VerifyAsync(string product, string token)
    {
        RequireIssuer();
        using var response = await Http.PostAsJsonAsync(IssuerUrl + "/api/keys/verify",
            new Dictionary<string, object?> { ["token"] = token, ["product"] = product, ["installation_id"] = InstallationId() });
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(DescribeIssuerFailure(response, "verifying the " + product + " key") +
                (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests || response.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable
                    ? ""
                    : " Check expiry, IP binding, product scope, or revocation."));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        var valid = root.GetProperty("valid").GetBoolean();
        var returnedProduct = root.GetProperty("product").GetString() ?? "";
        var expiresAt = root.GetProperty("expires_at").GetInt64();
        if (!valid || returnedProduct != product)
            throw new InvalidOperationException("Issuer returned invalid claims: valid=" + valid + ", product=" + returnedProduct + ", expected=" + product + ".");
        return new VerifyResponse { Valid = valid, Product = returnedProduct, ExpiresAt = expiresAt };
    }

    internal static async Task CreateKeyAsync(string product, string repositoryUrl, bool reset)
    {
        RequireIssuer();
        var admin = Environment.GetEnvironmentVariable("PRODUCT_KEY_ISSUER_ADMIN_TOKEN");
        if (string.IsNullOrWhiteSpace(admin))
            throw new InvalidOperationException("Set PRODUCT_KEY_ISSUER_ADMIN_TOKEN only on the trusted maintainer machine; never distribute it.");
        using var request = new HttpRequestMessage(HttpMethod.Post, IssuerUrl + (reset ? "/api/keys/reset" : "/api/keys/issue"));
        request.Headers.Add("X-Issuer-Admin", admin);
        request.Content = JsonContent.Create(new Dictionary<string, object?> { ["product"] = product, ["repository_url"] = repositoryUrl, ["installation_id"] = InstallationId() });
        using var response = await Http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(DescribeIssuerFailure(response, reset ? "resetting a key" : "issuing a key") +
                ": " + await response.Content.ReadAsStringAsync());
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = document.RootElement.GetProperty("token").GetString()!;
        var expires = document.RootElement.GetProperty("expires_at").GetInt64();
        if (product == "ziplang") Save(product, token);
        Console.WriteLine("Issued " + product + " key. Display it once and deliver it securely:");
        Console.WriteLine(token);
        Console.WriteLine("Expires: " + DateTimeOffset.FromUnixTimeSeconds(expires).ToString("u"));
        Console.WriteLine(product == "ziplang" ? "Token also installed in this machine's credential store." : "Install this token with the Doeakland CLI: doeakland key install.");
    }

    internal static async Task ResetFromRepositoryAsync(string repositoryUrl)
    {
        var normalized = repositoryUrl.Trim().TrimEnd('/');
        var product = normalized.Equals("https://github.com/idkshdcs/ziplang", StringComparison.OrdinalIgnoreCase) ? "ziplang"
            : normalized.Equals("https://github.com/idkshdcs/doeakland", StringComparison.OrdinalIgnoreCase) ? "doeakland" : null;
        if (product is null) throw new ArgumentException("Repository URL must be the canonical ZipLang or Doeakland GitHub repository URL.");
        await CreateKeyAsync(product, normalized, true);
    }

    private static string ReadSecret(string prompt)
    {
        Console.Write(prompt);
        var value = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace) { if (value.Length > 0) value.Length--; continue; }
            if (!char.IsControl(key.KeyChar)) value.Append(key.KeyChar);
        }
        Console.WriteLine();
        return value.ToString().Trim();
    }
}
