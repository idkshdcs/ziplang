using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;

static class WorkspaceServer
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "ziplang-workspace"));
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly SemaphoreSlim MutationGate = new(1, 1);
    private static readonly SemaphoreSlim RequestGate = new(32, 32);
    private const int MaxRequestBodyBytes = 8 * 1024 * 1024;
    private static readonly TimeSpan RequestBodyReadTimeout = TimeSpan.FromSeconds(15);
    private static readonly Lazy<string> WorkspacePage = new(() => ZipLangIcons.ApplyToWorkspace(WorkspaceAssets.Html), LazyThreadSafetyMode.ExecutionAndPublication);

    public static async Task RunAsync(string[] args)
    {
        var port = 4783;
        var portArg = Array.IndexOf(args, "--port");
        if (portArg >= 0 && portArg + 1 < args.Length && int.TryParse(args[portArg + 1], out var parsed))
            port = parsed;
        Directory.CreateDirectory(Root);
        var listener = new HttpListener();
        var prefix = $"http://127.0.0.1:{port}/";
        listener.Prefixes.Add(prefix);
        listener.Start();
        Console.WriteLine("ZipLang Workspace is running:");
        Console.WriteLine($"  {prefix}");
        Console.WriteLine("  Project folder: " + Root);
        Console.WriteLine("  Press Ctrl+C to stop.");
        try
        {
            while (listener.IsListening)
            {
                await RequestGate.WaitAsync();
                HttpListenerContext context;
                try
                {
                    context = await listener.GetContextAsync();
                }
                catch
                {
                    RequestGate.Release();
                    throw;
                }

                _ = Task.Run(async () =>
                {
                    try { await HandleAsync(context, port); }
                    finally { RequestGate.Release(); }
                });
            }
        }
        catch (HttpListenerException) { }
        finally { listener.Close(); }
    }

    private static async Task HandleAsync(HttpListenerContext context, int port)
    {
        try
        {
            var request = context.Request;
            var response = context.Response;
            response.Headers["X-Content-Type-Options"] = "nosniff";
            response.Headers["Cache-Control"] = "no-store";

            var host = request.Url?.Host;
            if (host is not ("127.0.0.1" or "localhost") || request.Url?.Port != port)
            {
                await JsonAsync(response, 403, new { error = "Workspace accepts localhost requests only." });
                return;
            }

            var origin = request.Headers["Origin"];
            if (!string.IsNullOrWhiteSpace(origin))
            {
                var expectedOrigin = request.Url?.GetLeftPart(UriPartial.Authority);
                if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri)
                    || !string.Equals(originUri.GetLeftPart(UriPartial.Authority), expectedOrigin, StringComparison.OrdinalIgnoreCase))
                {
                    await JsonAsync(response, 403, new { error = "Cross-origin Workspace requests are not allowed." });
                    return;
                }
            }

            if ((request.HttpMethod is "POST" or "PUT")
                && string.Equals(request.Headers["Sec-Fetch-Site"], "cross-site", StringComparison.OrdinalIgnoreCase))
            {
                await JsonAsync(response, 403, new { error = "Cross-site Workspace mutations are not allowed." });
                return;
            }

            if (request.ContentLength64 > MaxRequestBodyBytes)
            {
                await JsonAsync(response, 413, new { error = "Request body is too large." });
                return;
            }

            if (request.HttpMethod == "OPTIONS")
            {
                response.StatusCode = 204;
                response.Close();
                return;
            }

            if (request.Url?.AbsolutePath == "/" && request.HttpMethod == "GET")
            {
                await WriteAsync(response, 200, "text/html; charset=utf-8", WorkspacePage.Value);
                return;
            }

            if (request.Url?.AbsolutePath == "/api/community" && request.HttpMethod == "GET")
            {
                var projects = await CommunityService.GetProjectsAsync();
                await JsonAsync(response, 200, new { projects, submitUrl = CommunityService.SubmitUrl, languages = CommunityService.Languages, pythonLanguageSharePercent = CommunityService.PythonLanguageSharePercent });
                return;
            }

            if (request.Url?.AbsolutePath == "/api/files" && request.HttpMethod == "GET")
            {
                var files = ZipLangPathGuard.EnumerateFilesWithoutLinks(Root)
                    .Select(p => new { path = Path.GetRelativePath(Root, p).Replace('\\', '/'), size = new FileInfo(p).Length })
                    .OrderBy(x => x.path, StringComparer.OrdinalIgnoreCase).ToArray();
                await JsonAsync(response, 200, new { root = Root, files });
                return;
            }

            if (request.Url?.AbsolutePath == "/api/dashboard" && request.HttpMethod == "GET")
            {
                var allFiles = ZipLangPathGuard.EnumerateFilesWithoutLinks(Root)
                    .Where(p => !Path.GetRelativePath(Root, p).Replace('\\', '/').Equals(".ziplang/secret.key", StringComparison.OrdinalIgnoreCase))
                    .Select(p => new FileInfo(p))
                    .ToArray();
                var files = allFiles.Select(info => new
                {
                    path = Path.GetRelativePath(Root, info.FullName).Replace('\\', '/'),
                    size = info.Length,
                    modifiedUtc = info.LastWriteTimeUtc
                }).OrderByDescending(x => x.modifiedUtc).Take(12).ToArray();
                var extensions = allFiles
                    .GroupBy(info => string.IsNullOrEmpty(info.Extension) ? "(no extension)" : info.Extension.ToLowerInvariant())
                    .Select(group => new { extension = group.Key, count = group.Count() })
                    .OrderByDescending(x => x.count).Take(8).ToArray();
                var packageCount = 0;
                var packageManifest = Path.Combine(Root, ".ziplang", "packages.json");
                if (File.Exists(packageManifest))
                {
                    try
                    {
                        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(packageManifest));
                        var rootElement = document.RootElement;
                        if (rootElement.ValueKind == JsonValueKind.Array) packageCount = rootElement.GetArrayLength();
                        else if (rootElement.ValueKind == JsonValueKind.Object
                            && rootElement.TryGetProperty("packages", out var packages)
                            && packages.ValueKind == JsonValueKind.Array) packageCount = packages.GetArrayLength();
                        else if (rootElement.ValueKind == JsonValueKind.Object) packageCount = rootElement.EnumerateObject().Count();
                    }
                    catch (JsonException) { }
                }
                await JsonAsync(response, 200, new
                {
                    projectName = Directory.Exists(Root) ? new DirectoryInfo(Root).Name : "ZipLang Project",
                    root = Root,
                    fileCount = allFiles.Length,
                    totalBytes = allFiles.Sum(info => info.Length),
                    packageCount,
                    recentFiles = files,
                    extensions
                });
                return;
            }

            if (request.Url?.AbsolutePath == "/api/file" && request.HttpMethod == "GET")
            {
                var path = SafePath(request.QueryString["path"]);
                if (!File.Exists(path)) { await JsonAsync(response, 404, new { error = "File not found." }); return; }
                var info = new FileInfo(path);
                if (info.Length > 2 * 1024 * 1024) { await JsonAsync(response, 413, new { error = "Editor limit is 2 MB per file." }); return; }
                var content = await File.ReadAllTextAsync(path, Encoding.UTF8);
                await JsonAsync(response, 200, new { path = Path.GetRelativePath(Root, path).Replace('\\', '/'), content });
                return;
            }

            if (request.Url?.AbsolutePath == "/api/file" && request.HttpMethod == "PUT")
            {
                using var bodyTimeout = new CancellationTokenSource(RequestBodyReadTimeout);
                var requestBytes = await ReadBoundedBodyAsync(request.InputStream, MaxRequestBodyBytes, bodyTimeout.Token);
                var body = JsonSerializer.Deserialize<SaveRequest>(requestBytes, JsonOptions);
                if (body is null || string.IsNullOrWhiteSpace(body.Path)) { await JsonAsync(response, 400, new { error = "Path is required." }); return; }
                if (body.Path.Length > 4096) { await JsonAsync(response, 400, new { error = "Path is too long." }); return; }
                if (body.Content.Length > 2 * 1024 * 1024) { await JsonAsync(response, 413, new { error = "File exceeds 2 MB." }); return; }
                await MutationGate.WaitAsync();
                try
                {
                    var path = SafePath(body.Path);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    await File.WriteAllTextAsync(path, body.Content, new UTF8Encoding(false));
                    await JsonAsync(response, 200, new { saved = true, path = body.Path });
                }
                finally { MutationGate.Release(); }
                return;
            }

            if (request.Url?.AbsolutePath == "/api/import" && request.HttpMethod == "POST")
            {
                using var bodyTimeout = new CancellationTokenSource(RequestBodyReadTimeout);
                var requestBytes = await ReadBoundedBodyAsync(request.InputStream, MaxRequestBodyBytes, bodyTimeout.Token);
                var body = JsonSerializer.Deserialize<ImportRequest>(requestBytes, JsonOptions);
                if (body is null || string.IsNullOrWhiteSpace(body.Url)) { await JsonAsync(response, 400, new { error = "GitHub URL is required." }); return; }
                if (body.Url.Length > 2048) { await JsonAsync(response, 400, new { error = "GitHub URL is too long." }); return; }
                await MutationGate.WaitAsync();
                try
                {
                    if (Directory.EnumerateFileSystemEntries(Root).Any())
                    {
                        await JsonAsync(response, 409, new { error = "Workspace is not empty. Export or move the current project before importing another." });
                        return;
                    }
                    await GitHubImporter.ImportAsync(body.Url, Root);
                    await JsonAsync(response, 200, new { imported = true, root = Root });
                }
                finally { MutationGate.Release(); }
                return;
            }

            if (request.Url?.AbsolutePath == "/api/export" && request.HttpMethod == "POST")
            {
                await MutationGate.WaitAsync();
                var temp = Path.Combine(Path.GetTempPath(), $"ziplang-workspace-{Guid.NewGuid():N}.zip");
                try
                {
                    await ZipLangPacker.PackDirectoryAsync(Root, temp, overwrite: true);
                    response.StatusCode = 200;
                    response.ContentType = "application/zip";
                    response.AddHeader("Content-Disposition", "attachment; filename=\"ZipLang-Project.zip\"");
                    await using (var stream = File.OpenRead(temp)) await stream.CopyToAsync(response.OutputStream);
                    response.Close();
                }
                finally
                {
                    if (File.Exists(temp)) File.Delete(temp);
                    MutationGate.Release();
                }
                return;
            }

            await JsonAsync(response, 404, new { error = "Not found." });
        }
        catch (RequestBodyTooLargeException ex)
        {
            try { await JsonAsync(context.Response, 413, new { error = ex.Message }); }
            catch { context.Response.Abort(); }
        }
        catch (RequestBodyTimeoutException ex)
        {
            try { await JsonAsync(context.Response, 408, new { error = ex.Message }); }
            catch { context.Response.Abort(); }
        }
        catch (Exception ex)
        {
            try { await JsonAsync(context.Response, 400, new { error = ex.Message }); }
            catch { context.Response.Abort(); }
        }
    }

    internal sealed class RequestBodyTooLargeException : Exception
    {
        public RequestBodyTooLargeException(string message) : base(message) { }
    }

    internal sealed class RequestBodyTimeoutException : Exception
    {
        public RequestBodyTimeoutException(string message, Exception inner) : base(message, inner) { }
    }

    internal static async Task<byte[]> ReadBoundedBodyAsync(Stream input, int maximumBytes, CancellationToken cancellationToken = default)
    {
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        try
        {
            while ((read = await input.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
            {
                if (output.Length + read > maximumBytes)
                    throw new RequestBodyTooLargeException($"Request body exceeds the {maximumBytes}-byte limit.");
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            throw new RequestBodyTimeoutException("Request body was not received within 15 seconds.", ex);
        }
        return output.ToArray();
    }

    private static string SafePath(string? relative)
    {
        if (string.IsNullOrWhiteSpace(relative)) throw new ArgumentException("File path is required.");
        var normalized = relative.Replace('/', Path.DirectorySeparatorChar);
        var full = Path.GetFullPath(Path.Combine(Root, normalized));
        return ZipLangPathGuard.EnsureWithinRoot(Root, full);
    }

    private static async Task JsonAsync(HttpListenerResponse response, int status, object value)
        => await WriteAsync(response, status, "application/json; charset=utf-8", JsonSerializer.Serialize(value, JsonOptions));

    private static async Task WriteAsync(HttpListenerResponse response, int status, string contentType, string content)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        response.StatusCode = status;
        response.ContentType = contentType;
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes);
        response.Close();
    }

    private sealed record SaveRequest(string Path, string Content);
    private sealed record ImportRequest(string Url);

}
