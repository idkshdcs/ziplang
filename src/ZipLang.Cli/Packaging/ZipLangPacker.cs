using System.IO.Compression;
using System.Text;

internal static class ZipLangPacker
{
    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static Task<string> PackAsync(string zipName, string projectName) =>
        PackDirectoryCoreAsync(Directory.GetCurrentDirectory(), zipName, projectName, syncWebOutput: true, overwrite: true);

    public static Task<string> PackDirectoryAsync(string sourceDirectory, string zipName, bool overwrite = false) =>
        PackDirectoryCoreAsync(sourceDirectory, zipName, projectName: null, syncWebOutput: false, overwrite: overwrite);

    private static async Task<string> PackDirectoryCoreAsync(
        string sourceDirectory,
        string zipName,
        string? projectName,
        bool syncWebOutput,
        bool overwrite)
    {
        if (string.IsNullOrWhiteSpace(sourceDirectory))
            throw new ArgumentException("A source folder is required.", nameof(sourceDirectory));
        if (string.IsNullOrWhiteSpace(zipName))
            throw new ArgumentException("An output ZIP path is required.", nameof(zipName));

        var root = Path.GetFullPath(sourceDirectory);
        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException($"Source folder does not exist: {root}");
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Refusing to package a linked source folder.");

        var outputName = zipName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? zipName : zipName + ".zip";
        var zipPath = Path.GetFullPath(outputName);
        var targetDirectory = Path.GetDirectoryName(zipPath) ?? Directory.GetCurrentDirectory();
        Directory.CreateDirectory(targetDirectory);

        if (!overwrite && File.Exists(zipPath))
            throw new IOException($"Output already exists: {zipPath}. Use --force to replace it.");

        // Keep the temporary archive beside the destination so the final move stays
        // on the same volume. A failed build never truncates an existing archive.
        var tempZip = Path.Combine(targetDirectory, $".{Path.GetFileName(zipPath)}.{Guid.NewGuid():N}.tmp.zip");
        var webOut = syncWebOutput ? Path.Combine(root, "dist", "web") : null;
        var webZipPath = webOut is null
            ? null
            : Path.GetFullPath(Path.Combine(webOut, Path.GetFileName(zipPath)));

        try
        {
            await LimitClient.CheckAsync();
            var ignoreRules = ZipLangIgnoreRules.Load(root);
            using (var archive = ZipFile.Open(tempZip, ZipArchiveMode.Create))
            {
                foreach (var source in ZipLangPathGuard.EnumerateFilesWithoutLinks(root, ignoreRules.ShouldExclude))
                {
                    var fullSourcePath = Path.GetFullPath(source);
                    var relative = Path.GetRelativePath(root, fullSourcePath);
                    var normalized = relative.Replace('\\', '/');

                    // Keep user-owned ZIP assets, but apply portable defaults and
                    // project-specific exclusions before writing any archive entry.
                    if (ignoreRules.ShouldExclude(normalized))
                        continue;
                    if (fullSourcePath.Equals(zipPath, PathComparison) ||
                        fullSourcePath.Equals(tempZip, PathComparison) ||
                        (webZipPath is not null && fullSourcePath.Equals(webZipPath, PathComparison)))
                        continue;

                    archive.CreateEntryFromFile(fullSourcePath, normalized, CompressionLevel.Optimal);
                }
            }

            File.Move(tempZip, zipPath, overwrite);

            if (webOut is not null && Directory.Exists(webOut))
            {
                if (webZipPath is not null && !webZipPath.Equals(zipPath, PathComparison))
                    File.Copy(zipPath, webZipPath, true);

                var indexPath = Path.Combine(webOut, "index.html");
                if (File.Exists(indexPath))
                {
                    var html = await File.ReadAllTextAsync(indexPath);
                    html = html.Replace(projectName + ".zip", Path.GetFileName(zipPath), StringComparison.Ordinal);
                    await File.WriteAllTextAsync(indexPath, html, new UTF8Encoding(false));
                }
            }

            Console.WriteLine($"✓ ZIP created: {zipPath}");
            return zipPath;
        }
        finally
        {
            if (File.Exists(tempZip))
                File.Delete(tempZip);
        }
    }
}
