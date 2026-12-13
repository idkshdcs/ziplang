using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

static class PreviewServer
{
    internal const int MaxConcurrentClients = 32;
    internal const int MaxHeaderBytes = 16 * 1024;
    internal const int MaxRequestLineBytes = 8 * 1024;
    private static readonly SemaphoreSlim ClientGate = new(MaxConcurrentClients, MaxConcurrentClients);

    internal static bool TryAcquireClientSlot() => ClientGate.Wait(0);

    internal static void ReleaseClientSlot() => ClientGate.Release();

    public static async Task RunAsync(string[] args)
    {
        var root = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "dist", "web"));
        if (!Directory.Exists(root) || !File.Exists(Path.Combine(root, "index.html")))
            throw new DirectoryNotFoundException("Chưa có dist/web/index.html. Hãy build web target trước.");

        var port = 4784;
        var lan = args.Contains("--lan", StringComparer.OrdinalIgnoreCase);
        var portArg = Array.IndexOf(args, "--port");
        if (portArg >= 0 && portArg + 1 < args.Length &&
            (!int.TryParse(args[portArg + 1], out port) || port is < 1024 or > 65535))
            throw new ArgumentException("--port phải là số từ 1024 đến 65535.");

        var token = lan ? Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant() : "";
        var listener = new TcpListener(lan ? IPAddress.Any : IPAddress.Loopback, port);
        listener.Start(64);
        var localAddresses = lan ? GetLanAddresses() : new List<IPAddress>();
        if (lan && localAddresses.Count == 0)
        {
            listener.Stop();
            throw new InvalidOperationException("Không tìm thấy địa chỉ IPv4 LAN. Hãy kiểm tra Wi-Fi và thử lại.");
        }

        Console.WriteLine("ZipLang Preview đang chạy:");
        if (lan)
        {
            Console.WriteLine("  LAN access: bật (có token, chỉ GET/HEAD)");
            foreach (var address in localAddresses)
                Console.WriteLine($"  http://{address}:{port}/?access={token}");
            Console.WriteLine("  Chia sẻ URL có token chỉ với thiết bị tin cậy trong Wi-Fi.");
            Console.WriteLine("  Dừng server (Ctrl+C) sẽ vô hiệu hóa token.");
        }
        else
        {
            Console.WriteLine($"  http://127.0.0.1:{port}/");
            Console.WriteLine("  Chỉ thiết bị này truy cập được. Thêm --lan để cho phép thiết bị cùng Wi-Fi.");
        }
        Console.WriteLine($"  Serving: {root}");

        try
        {
            while (true)
            {
                var client = await listener.AcceptTcpClientAsync();
                if (!TryAcquireClientSlot())
                {
                    client.Dispose();
                    continue;
                }
                _ = Task.Run(async () =>
                {
                    try { await HandleAsync(client, root, token, localAddresses, port); }
                    finally { ReleaseClientSlot(); }
                });
            }
        }
        catch (SocketException) { }
        finally { listener.Stop(); }
    }

    private static List<IPAddress> GetLanAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                        n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                        n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !IPAddress.IsLoopback(a.Address) &&
                        !a.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
            .Select(a => a.Address)
            .Distinct()
            .ToList();

    private static async Task HandleAsync(TcpClient client, string root, string token, List<IPAddress> lanAddresses, int port)
    {
        using (client)
        {
            try
            {
                client.SendTimeout = 15000;
                await using var stream = client.GetStream();
                using var headerTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var requestLine = await ReadBoundedLineAsync(stream, MaxRequestLineBytes, headerTimeout.Token);
                if (string.IsNullOrWhiteSpace(requestLine)) return;
                var parts = requestLine.Split(' ', 3);
                if (parts.Length != 3 || !parts[2].StartsWith("HTTP/1.", StringComparison.Ordinal))
                {
                    await RespondAsync(stream, 400, "Bad Request", "text/plain; charset=utf-8", "Bad request");
                    return;
                }

                var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var totalHeaderBytes = 0;
                string? line;
                while (!string.IsNullOrEmpty(line = await ReadBoundedLineAsync(stream, MaxRequestLineBytes, headerTimeout.Token)))
                {
                    totalHeaderBytes += Encoding.ASCII.GetByteCount(line) + 2;
                    if (totalHeaderBytes > MaxHeaderBytes)
                    {
                        await RespondAsync(stream, 431, "Request Header Fields Too Large", "text/plain; charset=utf-8", "Headers too large");
                        return;
                    }
                    var colon = line.IndexOf(':');
                    if (colon > 0) headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
                }

                var method = parts[0].ToUpperInvariant();
                if (method is not ("GET" or "HEAD"))
                {
                    await RespondAsync(stream, 405, "Method Not Allowed", "text/plain; charset=utf-8", "Only GET and HEAD are allowed");
                    return;
                }

                var uri = new Uri("http://localhost" + parts[1]);
                var host = headers.GetValueOrDefault("Host", "").Split(':')[0].Trim('[', ']');
                var allowedHosts = lanAddresses.Select(x => x.ToString()).Append("127.0.0.1").Append("localhost");
                if (!allowedHosts.Contains(host, StringComparer.OrdinalIgnoreCase))
                {
                    await RespondAsync(stream, 400, "Bad Request", "text/plain; charset=utf-8", "Invalid Host header");
                    return;
                }

                if (token.Length > 0)
                {
                    var supplied = uri.Query.Length > 0
                        ? QueryValue(uri.Query, "access")
                        : null;
                    var cookie = headers.GetValueOrDefault("Cookie", "");
                    var hasCookie = cookie.Split(';', StringSplitOptions.TrimEntries)
                        .Any(x => x.Equals("ZipLangAccess=" + token, StringComparison.Ordinal));
                    if (supplied is not null && FixedEquals(supplied, token))
                    {
                        var path = string.IsNullOrEmpty(uri.AbsolutePath) ? "/" : uri.AbsolutePath;
                        var location = path + (uri.Fragment.Length > 0 ? uri.Fragment : "");
                        var response = Encoding.ASCII.GetBytes(
                            "HTTP/1.1 302 Found\r\nLocation: " + location + "\r\n" +
                            "Set-Cookie: ZipLangAccess=" + token + "; Path=/; HttpOnly; SameSite=Strict\r\n" +
                            "Cache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\nContent-Length: 0\r\n\r\n");
                        await stream.WriteAsync(response);
                        return;
                    }
                    if (!hasCookie)
                    {
                        await RespondAsync(stream, 401, "Unauthorized", "text/plain; charset=utf-8",
                            "LAN access requires the private access link printed by ZipLang.");
                        return;
                    }
                }

                var relative = Uri.UnescapeDataString(uri.AbsolutePath).TrimStart('/');
                if (string.IsNullOrEmpty(relative)) relative = "index.html";
                if (relative.Contains('\0'))
                {
                    await RespondAsync(stream, 400, "Bad Request", "text/plain; charset=utf-8", "Invalid path");
                    return;
                }
                var full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
                var rootPrefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
                if (!full.StartsWith(rootPrefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) &&
                    !string.Equals(full, Path.Combine(root, "index.html"), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                {
                    await RespondAsync(stream, 403, "Forbidden", "text/plain; charset=utf-8", "Forbidden");
                    return;
                }
                if (!IsSafeFilePath(root, full))
                {
                    await RespondAsync(stream, 403, "Forbidden", "text/plain; charset=utf-8", "Symbolic links are not served");
                    return;
                }
                if (!File.Exists(full))
                {
                    await RespondAsync(stream, 404, "Not Found", "text/plain; charset=utf-8", "Not found");
                    return;
                }

                var info = new FileInfo(full);
                var contentType = ContentType(Path.GetExtension(full));
                var header = Encoding.ASCII.GetBytes(
                    "HTTP/1.1 200 OK\r\nContent-Type: " + contentType + "\r\nContent-Length: " + info.Length +
                    "\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(header);
                if (method == "GET")
                {
                    await using var file = File.OpenRead(full);
                    await file.CopyToAsync(stream);
                }
            }
            catch (IOException) { }
            catch (SocketException) { }
            catch (UriFormatException) { }
            catch (InvalidDataException) { }
            catch (OperationCanceledException) { }
        }
    }

    internal static async Task<string?> ReadBoundedLineAsync(Stream stream, int maximumBytes, CancellationToken cancellationToken)
    {
        if (maximumBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumBytes));
        using var buffer = new MemoryStream();
        var oneByte = new byte[1];
        var pendingCarriageReturn = false;
        while (true)
        {
            var read = await stream.ReadAsync(oneByte.AsMemory(0, 1), cancellationToken);
            if (read == 0)
            {
                if (buffer.Length == 0 && !pendingCarriageReturn) return null;
                throw new InvalidDataException("HTTP line ended before a complete CRLF terminator.");
            }

            if (pendingCarriageReturn)
            {
                if (oneByte[0] != (byte)'\\n')
                    throw new InvalidDataException("HTTP line contains a carriage return not followed by line feed.");
                return Encoding.ASCII.GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length));
            }

            if (oneByte[0] == (byte)'\\r')
            {
                pendingCarriageReturn = true;
                continue;
            }
            if (oneByte[0] == (byte)'\\n')
                throw new InvalidDataException("HTTP line uses LF without the required CRLF terminator.");
            if (buffer.Length >= maximumBytes)
                throw new InvalidDataException("HTTP request line/header exceeds the configured limit.");
            buffer.WriteByte(oneByte[0]);
        }
    }

    private static bool IsSafeFilePath(string root, string full)
        => ZipLangPathGuard.IsSafePath(root, full);

    private static string? QueryValue(string query, string name)
    {
        foreach (var item in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = item.Split('=', 2);
            if (Uri.UnescapeDataString(pair[0].Replace("+", " ", StringComparison.Ordinal)).Equals(name, StringComparison.Ordinal))
                return pair.Length == 2 ? Uri.UnescapeDataString(pair[1].Replace("+", " ", StringComparison.Ordinal)) : "";
        }
        return null;
    }

    private static bool FixedEquals(string left, string right)
    {
        var a = Encoding.UTF8.GetBytes(left);
        var b = Encoding.UTF8.GetBytes(right);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    private static async Task RespondAsync(NetworkStream stream, int status, string reason, string type, string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        var header = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {reason}\r\nContent-Type: {type}\r\nContent-Length: {bytes.Length}\r\nX-Content-Type-Options: nosniff\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(header);
        await stream.WriteAsync(bytes);
    }

    private static string ContentType(string extension) => extension.ToLowerInvariant() switch
    {
        ".html" or ".htm" => "text/html; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".js" or ".mjs" => "text/javascript; charset=utf-8",
        ".json" => "application/json; charset=utf-8",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".ico" => "image/x-icon",
        ".woff" => "font/woff",
        ".woff2" => "font/woff2",
        ".txt" => "text/plain; charset=utf-8",
        _ => "application/octet-stream"
    };
}
