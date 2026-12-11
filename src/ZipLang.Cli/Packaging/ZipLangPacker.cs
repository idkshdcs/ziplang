using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal static class ZipLangPacker
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private sealed record ManifestEntry(string Path, long Length, string Sha256);
    private sealed record ArchiveManifest(
        int SchemaVersion, string Algorithm, string Product, string ProductVersion,
        IReadOnlyList<ManifestEntry> Entries);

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

        var tempZip = Path.Combine(targetDirectory, $".{Path.GetFileName(zipPath)}.{Guid.NewGuid():N}.tmp.zip");
        var webOut = syncWebOutput ? Path.Combine(root, "dist", "web") : null;
        var webZipPath = webOut is null ? null : Path.GetFullPath(Path.Combine(webOut, Path.GetFileName(zipPath)));
        if (webOut is not null)
            _ = ValidateWebOutputPaths(root, webOut, webZipPath);

        try
        {
            await LimitClient.CheckAsync();
            var ignoreRules = ZipLangIgnoreRules.Load(root);
            using (var archive = ZipFile.Open(tempZip, ZipArchiveMode.Create))
            {
                var manifestEntries = new List<ManifestEntry>();
                var archiveNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var sources = ZipLangPathGuard.EnumerateFilesWithoutLinks(root, ignoreRules.ShouldExclude)
                    .OrderBy(source => Path.GetRelativePath(root, source).Replace('\\', '/'), StringComparer.Ordinal);

                foreach (var source in sources)
                {
                    var relative = Path.GetRelativePath(root, source);
                    var normalized = ZipLangArchiveVerifier.ValidateEntryName(relative.Replace('\\', '/'));
                    if (ignoreRules.ShouldExclude(normalized))
                        continue;
                    if (source.Equals(zipPath, PathComparison) ||
                        source.Equals(tempZip, PathComparison) ||
                        (webZipPath is not null && source.Equals(webZipPath, PathComparison)))
                        continue;
                    var manifestPath = ZipLangArchiveVerifier.ManifestPath;
                    if (normalized.Equals("META-INF", StringComparison.OrdinalIgnoreCase) ||
                        normalized.Equals(manifestPath, StringComparison.OrdinalIgnoreCase) ||
                        normalized.StartsWith(manifestPath + "/", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException($"The path '{normalized}' conflicts with the reserved ZipLang integrity manifest location.");
                    if (!archiveNames.Add(normalized))
                        throw new InvalidDataException($"Two source files map to the same portable ZIP path: {normalized}");

                    manifestEntries.Add(await AddFileWithHashAsync(archive, source, normalized));
                }

                var manifest = new ArchiveManifest(2, "SHA-256", "ZipLang", ZipLangVersion.Current, manifestEntries);
                var manifestEntry = archive.CreateEntry(ZipLangArchiveVerifier.ManifestPath, CompressionLevel.Optimal);
                await using var manifestStream = manifestEntry.Open();
                await JsonSerializer.SerializeAsync(manifestStream, manifest, new JsonSerializerOptions { WriteIndented = true });
            }

            File.Move(tempZip, zipPath, overwrite);

            if (webOut is not null && Directory.Exists(webOut))
            {
                var safePaths = ValidateWebOutputPaths(root, webOut, webZipPath);
                if (safePaths.WebZipPath is not null && !safePaths.WebZipPath.Equals(zipPath, PathComparison))
                    File.Copy(zipPath, safePaths.WebZipPath, true);

                if (File.Exists(safePaths.IndexPath))
                {
                    var html = await File.ReadAllTextAsync(safePaths.IndexPath);
                    html = html.Replace(projectName + ".zip", Path.GetFileName(zipPath), StringComparison.Ordinal);
                    await File.WriteAllTextAsync(safePaths.IndexPath, html, new UTF8Encoding(false));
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

    internal static (string WebOut, string? WebZipPath, string IndexPath) ValidateWebOutputPaths(
        string root, string webOut, string? webZipPath)
    {
        var safeWebOut = ZipLangPathGuard.EnsureWithinRoot(root, webOut);
        var safeWebZipPath = webZipPath is null
            ? null
            : ZipLangPathGuard.EnsureWithinRoot(root, webZipPath);
        var safeIndexPath = ZipLangPathGuard.EnsureWithinRoot(
            root, Path.Combine(safeWebOut, "index.html"));
        return (safeWebOut, safeWebZipPath, safeIndexPath);
    }

    private static async Task<ManifestEntry> AddFileWithHashAsync(
        ZipArchive archive, string sourcePath, string archivePath)
    {
        var entry = archive.CreateEntry(archivePath, CompressionLevel.Optimal);
        await using var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        await using var output = entry.Open();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long length = 0;
        int read;
        while ((read = await input.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read)).ConfigureAwait(false);
            length = checked(length + read);
        }

        var digest = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
        return new ManifestEntry(archivePath, length, digest);
    }
}
