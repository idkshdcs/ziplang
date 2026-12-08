using System.IO.Compression;
using System.Text;

internal static class ZipLangPacker
{
    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static async Task<string> PackAsync(string zipName, string projectName)
    {
        var outputName = zipName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? zipName : zipName + ".zip";
        var zipPath = Path.GetFullPath(outputName);
        var targetDirectory = Path.GetDirectoryName(zipPath) ?? Directory.GetCurrentDirectory();
        Directory.CreateDirectory(targetDirectory);

        // Keep the temporary archive beside the destination so the final move stays
        // on the same volume and an existing ZIP is preserved if packaging fails.
        var tempZip = Path.Combine(targetDirectory, $".{Path.GetFileName(zipPath)}.{Guid.NewGuid():N}.tmp.zip");
        var root = Directory.GetCurrentDirectory();
        var webOut = Path.Combine(root, "dist", "web");
        var webZipPath = Path.GetFullPath(Path.Combine(webOut, Path.GetFileName(zipPath)));
        try
        {
            await LimitClient.CheckAsync();
            using (var archive = ZipFile.Open(tempZip, ZipArchiveMode.Create))
            {
                foreach (var source in ZipLangPathGuard.EnumerateFilesWithoutLinks(root))
                {
                    var fullSourcePath = Path.GetFullPath(source);
                    var relative = Path.GetRelativePath(root, fullSourcePath);
                    var normalized = relative.Replace('\\', '/');
                    var parts = normalized.Split('/');

                    // Exclude build metadata and the exact archives produced by this
                    // command, but keep user-owned ZIP assets inside the project.
                    if (parts.Any(x =>
                        x.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                        x.Equals("bin", StringComparison.OrdinalIgnoreCase) ||
                        x.Equals("obj", StringComparison.OrdinalIgnoreCase) ||
                        x.Equals(".vs", StringComparison.OrdinalIgnoreCase)))
                        continue;
                    if (normalized.Equals(".ziplang/secret.key", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (fullSourcePath.Equals(zipPath, PathComparison) ||
                        fullSourcePath.Equals(tempZip, PathComparison) ||
                        fullSourcePath.Equals(webZipPath, PathComparison))
                        continue;

                    archive.CreateEntryFromFile(fullSourcePath, normalized, CompressionLevel.Optimal);
                }
            }

            File.Move(tempZip, zipPath, true);

            if (Directory.Exists(webOut))
            {
                if (!webZipPath.Equals(zipPath, PathComparison))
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
