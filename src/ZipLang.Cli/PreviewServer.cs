using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

static class PreviewServer
{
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
                _ = Task.Run(() => HandleAsync(client, root, token, localAddresses, port));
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
                client.ReceiveTimeout = 5000;
                client.SendTimeout = 15000;
                await using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);
                var requestLine = await reader.ReadLineAsync();
                if (string.IsNullOrWhiteSpace(requestLine)) return;
                var parts = requestLine.Split(' ', 3);
                if (parts.Length != 3 || !parts[2].StartsWith("HTTP/1.", StringComparison.Ordinal))
                {
                    await RespondAsync(stream, 400, "Bad Request", "text/plain; charset=utf-8", "Bad request");
                    return;
                }

                var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string? line;
                while (!string.IsNullOrEmpty(line = await reader.ReadLineAsync()))
                {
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
        }
    }

    private static bool IsSafeFilePath(string root, string full)
    {
        var current = full;
        while (current.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            if (File.Exists(current) || Directory.Exists(current))
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return false;
            }
            if (string.Equals(current, root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) break;
            var parent = Path.GetDirectoryName(current);\n            if (parent is null) break;\n            current = parent;
        }
        return true;
    }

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
