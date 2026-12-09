using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text.Json;

static class GitHubImporter
{
    private static readonly HttpClient Http = CreateClient();
    private const long MaxArchiveBytes = 250L * 1024 * 1024;
    private const long MaxExpandedBytes = 1024L * 1024 * 1024;
    private const int MaxEntries = 20_000;

    // ZIP paths collide case-insensitively on Windows, but Linux permits distinct casing.
    internal static StringComparer PathComparer => OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    public static async Task ImportAsync(string repositoryUrl, string? destination, bool extractTemplate = false)
    {
        var (owner, repo, requestedBranch) = ParseUrl(repositoryUrl);
        var token = Environment.GetEnvironmentVariable("GITHUB_TOKEN");

        using var metadataRequest = new HttpRequestMessage(HttpMethod.Get,
            $"https://api.github.com/repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repo)}");
        AddAuthentication(metadataRequest, token);
        using var metadataResponse = await Http.SendAsync(metadataRequest);
        if (metadataResponse.StatusCode == System.Net.HttpStatusCode.NotFound)
            throw new InvalidOperationException("Không tìm thấy repository. Repo có thể không tồn tại hoặc là private (cần GITHUB_TOKEN có quyền đọc).");
        metadataResponse.EnsureSuccessStatusCode();

        using var metadata = JsonDocument.Parse(await metadataResponse.Content.ReadAsStringAsync());
        var defaultBranch = metadata.RootElement.GetProperty("default_branch").GetString();
        var branch = requestedBranch ?? defaultBranch;
        if (string.IsNullOrWhiteSpace(branch))
            throw new InvalidOperationException("Không xác định được branch của repository.");

        var target = Path.GetFullPath(string.IsNullOrWhiteSpace(destination) ? repo : destination);
        var targetAlreadyExisted = Directory.Exists(target);
        if (targetAlreadyExisted && (File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Refusing to import into a symbolic-link/reparse-point destination.");
        if (targetAlreadyExisted && Directory.EnumerateFileSystemEntries(target).Any())
            throw new IOException($"Thư mục đích đã tồn tại và không trống: {target}");
        Directory.CreateDirectory(target);
        if ((File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Refusing to import into a symbolic-link/reparse-point destination.");

        var tempZip = Path.Combine(Path.GetTempPath(), $"ziplang-import-{Guid.NewGuid():N}.zip");
        string? templateStage = null;
        try
        {
            using var archiveRequest = new HttpRequestMessage(HttpMethod.Get,
                $"https://api.github.com/repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repo)}/zipball/{Uri.EscapeDataString(branch)}");
            AddAuthentication(archiveRequest, token);
            using var archiveResponse = await Http.SendAsync(archiveRequest, HttpCompletionOption.ResponseHeadersRead);
            if (archiveResponse.StatusCode == System.Net.HttpStatusCode.NotFound)
                throw new InvalidOperationException($"Không tìm thấy branch/tag '{branch}'.");
            archiveResponse.EnsureSuccessStatusCode();
            if (archiveResponse.Content.Headers.ContentLength is long length && length > MaxArchiveBytes)
                throw new InvalidOperationException("ZIP repository vượt quá giới hạn 250 MB.");

            await using (var output = new FileStream(tempZip, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await using (var input = await archiveResponse.Content.ReadAsStreamAsync())
            {
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await input.ReadAsync(buffer)) > 0)
                {
                    total += read;
                    if (total > MaxArchiveBytes) throw new InvalidOperationException("ZIP repository vượt quá giới hạn 250 MB.");
                    await output.WriteAsync(buffer.AsMemory(0, read));
                }
            }

            using var archive = ZipFile.OpenRead(tempZip);
            if (archive.Entries.Count > MaxEntries)
                throw new InvalidOperationException($"Repository có quá nhiều file (tối đa {MaxEntries}).");

            long expanded = 0;
            var extractionBuffer = new byte[81920];
            var seenPaths = new HashSet<string>(PathComparer);
            var prefix = archive.Entries.Select(e => e.FullName.Split('/')[0]).FirstOrDefault() + "/";
            foreach (var entry in archive.Entries)
            {
                var rawName = entry.FullName.Replace('\\', '/');
                var relative = rawName.StartsWith(prefix, StringComparison.Ordinal)
                    ? rawName[prefix.Length..] : rawName;
                if (string.IsNullOrEmpty(relative)) continue;
                if (relative.StartsWith('/') || relative.Contains(':') || relative.Split('/').Any(part => part is "." or ".." || part.Length == 0 && !relative.EndsWith('/')))
                    throw new InvalidDataException("Archive chứa tên entry không an toàn.");
                // Unix file type bits: 0120000 denotes a symbolic link.
                var unixMode = (entry.ExternalAttributes >> 16) & 0xF000;
                if (unixMode == 0xA000)
                    throw new InvalidDataException("Không chấp nhận symbolic link trong ZIP import.");
                var normalized = relative.TrimEnd('/');
                if (!seenPaths.Add(normalized))
                    throw new InvalidDataException("Archive chứa entry trùng đường dẫn: " + normalized);
                var fullPath = Path.GetFullPath(Path.Combine(target, normalized.Replace('/', Path.DirectorySeparatorChar)));
                if (!fullPath.StartsWith(target + Path.DirectorySeparatorChar, PathComparison)
                    && !string.Equals(fullPath, target, PathComparison))
                    throw new InvalidDataException("Archive chứa đường dẫn không an toàn.");

                if (entry.Name.Length == 0) { Directory.CreateDirectory(fullPath); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
                await using var source = entry.Open();
                await using var dest = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                int read;
                while ((read = await source.ReadAsync(extractionBuffer)) > 0)
                {
                    expanded += read;
                    if (expanded > MaxExpandedBytes)
                        throw new InvalidOperationException("Dung lượng giải nén thực tế vượt quá giới hạn 1 GB.");
                    await dest.WriteAsync(extractionBuffer.AsMemory(0, read));
                }
            }
            if (extractTemplate)
            {
                var templatesRoot = Path.Combine(target, "templates");
                if (!Directory.Exists(templatesRoot)) throw new InvalidOperationException("Branch này không có thư mục templates/.");
                var packs = Directory.GetDirectories(templatesRoot);
                if (packs.Length != 1) throw new InvalidOperationException("Branch cần có đúng một bộ template trong templates/<language>/.");

                // Stage the selected pack outside the imported tree, then replace the
                // repository contents so --template produces a clean starter project.
                templateStage = Path.Combine(Path.GetTempPath(), $"ziplang-template-{Guid.NewGuid():N}");
                Directory.CreateDirectory(templateStage);
                CopyDirectoryContents(packs[0], templateStage);

                foreach (var entry in Directory.EnumerateFileSystemEntries(target))
                {
                    if (Directory.Exists(entry)) Directory.Delete(entry, true);
                    else File.Delete(entry);
                }

                CopyDirectoryContents(templateStage, target);
            }
        }
        catch
        {
            if (Directory.Exists(target))
            {
                if (targetAlreadyExisted)
                    ClearImportEntries(target);
                else
                    Directory.Delete(target, true);
            }
            throw;
        }
        finally
        {
            if (File.Exists(tempZip)) File.Delete(tempZip);
            if (templateStage is not null && Directory.Exists(templateStage))
                Directory.Delete(templateStage, recursive: true);
        }

        Console.WriteLine($"✓ Imported https://github.com/{owner}/{repo}");
        Console.WriteLine($"  Branch: {branch}");
        Console.WriteLine($"  Folder: {target}");
        if (extractTemplate) Console.WriteLine("  Template: extracted to project root.");
        Console.WriteLine("  Public repository: không cần GitHub account hoặc token.");
    }

    private static StringComparison PathComparison => OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    private static void ClearImportEntries(string target)
    {
        // Preserve a caller-owned empty destination directory when an import fails.
        // Remove only entries created during this import; never traverse linked directories.
        foreach (var entry in Directory.EnumerateFileSystemEntries(target))
        {
            var attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.Directory) != 0)
            {
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    Directory.Delete(entry);
                else
                    Directory.Delete(entry, recursive: true);
            }
            else
            {
                File.Delete(entry);
            }
        }
    }

    private static void CopyDirectoryContents(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, directory);
            Directory.CreateDirectory(Path.Combine(destination, relative));
        }

        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            var destinationFile = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destinationFile)!);
            File.Copy(file, destinationFile, true);
        }
    }

    private static (string Owner, string Repo, string? Branch) ParseUrl(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Chỉ hỗ trợ URL HTTPS dạng https://github.com/owner/repo hoặc /tree/branch.");

        var parts = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.UnescapeDataString).ToArray();
        if (parts.Length < 2) throw new ArgumentException("URL cần có dạng https://github.com/owner/repo.");
        var owner = parts[0];
        var repo = parts[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? parts[1][..^4] : parts[1];
        if (!System.Text.RegularExpressions.Regex.IsMatch(owner, "^[A-Za-z0-9-]+$")
            || !System.Text.RegularExpressions.Regex.IsMatch(repo, "^[A-Za-z0-9_.-]+$"))
            throw new ArgumentException("Owner/repository trong URL không hợp lệ.");

        string? branch = null;
        if (parts.Length > 2)
        {
            if (!parts[2].Equals("tree", StringComparison.OrdinalIgnoreCase)
                && !parts[2].Equals("branches", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Dùng URL repository gốc hoặc URL /tree/branch.");
            if (parts.Length < 4) throw new ArgumentException("Thiếu tên branch sau /tree/.");
            branch = string.Join('/', parts.Skip(3));
        }
        return (owner, repo, branch);
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ZipLang-GitHub-Importer/0.2");
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    private static void AddAuthentication(HttpRequestMessage request, string? token)
    {
        if (!string.IsNullOrWhiteSpace(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
    }
}
