using System.Net;
using System.Text;

static class PreviewServer
{
    public static async Task RunAsync(string[] args)
    {
        var root = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "dist", "web"));
        if (!Directory.Exists(root) || !File.Exists(Path.Combine(root, "index.html")))
            throw new DirectoryNotFoundException("Chưa có dist/web/index.html. Hãy chạy 'ziplang build main.zl --target web' trước.");

        var port = 4784;
        var portArg = Array.IndexOf(args, "--port");
        if (portArg >= 0 && portArg + 1 < args.Length)
        {
            if (!int.TryParse(args[portArg + 1], out port) || port is < 1024 or > 65535)
                throw new ArgumentException("--port phải là số từ 1024 đến 65535.");
        }

        var prefix = $"http://127.0.0.1:{port}/";
        using var listener = new HttpListener();
        listener.Prefixes.Add(prefix);
        listener.Start();
        Console.WriteLine("ZipLang Preview đang chạy tại:");
        Console.WriteLine($"  {prefix}");
        Console.WriteLine($"  Serving: {root}");
        Console.WriteLine("  Chỉ truy cập được từ máy này. Nhấn Ctrl+C để dừng.");

        try
        {
            while (listener.IsListening)
            {
                var context = await listener.GetContextAsync();
                _ = Task.Run(() => HandleAsync(context, root));
            }
        }
        catch (HttpListenerException) { }
    }

    private static async Task HandleAsync(HttpListenerContext context, string root)
    {
        try
        {
            var response = context.Response;
            response.Headers["X-Content-Type-Options"] = "nosniff";
            response.Headers["Referrer-Policy"] = "no-referrer";
            response.Headers["Cache-Control"] = "no-store";
            if (context.Request.HttpMethod != "GET" && context.Request.HttpMethod != "HEAD")
            {
                response.StatusCode = 405;
                response.Close();
                return;
            }

            var path = Uri.UnescapeDataString(context.Request.Url?.AbsolutePath ?? "/").TrimStart('/');
            if (string.IsNullOrEmpty(path)) path = "index.html";
            path = path.Replace('/', Path.DirectorySeparatorChar);
            var full = Path.GetFullPath(Path.Combine(root, path));
            var rootPrefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
            if (!full.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) && !string.Equals(full, Path.Combine(root, "index.html"), StringComparison.OrdinalIgnoreCase))
            {
                response.StatusCode = 403;
                response.Close();
                return;
            }
            if (!File.Exists(full))
            {
                response.StatusCode = 404;
                response.Close();
                return;
            }

            response.ContentType = ContentType(Path.GetExtension(full));
            var info = new FileInfo(full);
            response.ContentLength64 = info.Length;
            if (context.Request.HttpMethod == "HEAD") { response.Close(); return; }
            await using var stream = File.OpenRead(full);
            await stream.CopyToAsync(response.OutputStream);
            response.Close();
        }
        catch
        {
            try { context.Response.Abort(); } catch { }
        }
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
