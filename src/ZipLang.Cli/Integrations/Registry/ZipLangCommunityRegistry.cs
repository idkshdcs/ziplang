using System.Net.Http;
using System.Text.Json;

static class ZipLangCommunityRegistry
{
    private const string DefaultIndex = "https://raw.githubusercontent.com/idkshdcs/ziplang/main/registry/index.json";
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public sealed class RegistryIndex
    {
        public int SchemaVersion { get; set; }
        public List<RegistryPackage> Packages { get; set; } = new();
    }

    public sealed class RegistryPackage
    {
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public string Repository { get; set; } = "";
        public string Language { get; set; } = "";
        public string LatestVersion { get; set; } = "";
        public string VerificationStatus { get; set; } = "NOT VERIFIED";
        public string? VerifiedAtUtc { get; set; }
        public string? Fingerprint { get; set; }
    }

    public static async Task SearchAsync(string query)
    {
        var index = await LoadAsync();
        var terms = (query ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var matches = index.Packages.Where(package =>
        {
            var haystack = $"{package.Name} {package.Description} {package.Language}";
            return terms.Length == 0 || terms.All(term => haystack.Contains(term, StringComparison.OrdinalIgnoreCase));
        }).OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToArray();

        Console.WriteLine($"ZipLang Community Registry — {matches.Length} result(s)");
        if (matches.Length == 0)
        {
            Console.WriteLine("Không tìm thấy thư viện phù hợp.");
            Console.WriteLine("Đóng góp thư viện bằng Pull Request vào registry/index.json.");
            return;
        }

        foreach (var package in matches)
        {
            Console.WriteLine($"\n{package.Name}  [{NormalizeStatus(package.VerificationStatus)}]");
            Console.WriteLine($"  {package.Description}");
            Console.WriteLine($"  Language: {package.Language} | Version: {package.LatestVersion}");
            Console.WriteLine($"  Source: {package.Repository}");
            Console.WriteLine($"  Cài: ziplang pkg install {package.Name}");
        }
    }

    public static async Task InfoAsync(string name)
    {
        var package = await FindAsync(name);
        if (package is null)
            throw new InvalidOperationException($"Không tìm thấy '{name}' trong Community Registry. Dùng 'ziplang pkg search <từ-khóa>'.");
        Console.WriteLine($"{package.Name} — {package.Description}");
        Console.WriteLine($"Language: {package.Language}");
        Console.WriteLine($"Version: {package.LatestVersion}");
        Console.WriteLine($"Verification: {NormalizeStatus(package.VerificationStatus)}");
        if (!string.IsNullOrWhiteSpace(package.VerifiedAtUtc)) Console.WriteLine($"Verified at: {package.VerifiedAtUtc}");
        if (!string.IsNullOrWhiteSpace(package.Fingerprint)) Console.WriteLine($"Fingerprint: {package.Fingerprint}");
        Console.WriteLine($"Repository: {package.Repository}");
        Console.WriteLine($"Install: ziplang pkg install {package.Name}");
        Console.WriteLine("Lưu ý: trạng thái Registry do maintainer quản lý; hãy chạy 'ziplang pkg verify' để kiểm tra snapshot tải về.");
    }

    public static async Task<RegistryPackage?> FindAsync(string name)
    {
        var index = await LoadAsync();
        return index.Packages.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<RegistryIndex> LoadAsync()
    {
        var source = Environment.GetEnvironmentVariable("ZIPLANG_REGISTRY_URL");
        if (string.IsNullOrWhiteSpace(source)) source = DefaultIndex;
        if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("ZIPLANG_REGISTRY_URL phải là URL HTTPS hợp lệ.");

        using var response = await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long length && length > 2 * 1024 * 1024)
            throw new InvalidDataException("Registry index vượt quá giới hạn 2 MB.");
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var memory = new MemoryStream();
        var buffer = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(buffer)) > 0)
        {
            if (memory.Length + read > 2 * 1024 * 1024)
                throw new InvalidDataException("Registry index vượt quá giới hạn 2 MB.");
            memory.Write(buffer, 0, read);
        }
        var index = JsonSerializer.Deserialize<RegistryIndex>(memory.ToArray(), JsonOptions)
            ?? throw new InvalidDataException("Registry index rỗng hoặc không hợp lệ.");
        if (index.SchemaVersion != 1 || index.Packages is null)
            throw new InvalidDataException("Phiên bản Community Registry không được hỗ trợ.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var package in index.Packages)
        {
            if (string.IsNullOrWhiteSpace(package.Name) || package.Name.Length > 64
                || !package.Name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-')
                || !names.Add(package.Name))
                throw new InvalidDataException("Registry chứa tên package không hợp lệ hoặc bị trùng.");
            if (!Uri.TryCreate(package.Repository, UriKind.Absolute, out var repo)
                || repo.Scheme != Uri.UriSchemeHttps || !repo.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
                || repo.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries).Length < 2)
                throw new InvalidDataException($"Repository URL không hợp lệ cho package '{package.Name}'.");
            package.VerificationStatus = NormalizeStatus(package.VerificationStatus);
        }
        return index;
    }

    private static string NormalizeStatus(string? status) => status?.ToUpperInvariant() switch
    {
        "VERIFIED" => "VERIFIED",
        "VERIFYING" => "VERIFYING",
        "VERIFICATION FAILED" => "VERIFICATION FAILED",
        _ => "NOT VERIFIED"
    };
}
