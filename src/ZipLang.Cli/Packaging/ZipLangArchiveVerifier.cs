using System.IO.Compression;

public sealed record ZipLangArchiveVerification(int EntryCount, long UncompressedBytes);

public static class ZipLangArchiveVerifier
{
    public static ZipLangArchiveVerification Verify(string archivePath)
    {
        if (string.IsNullOrWhiteSpace(archivePath))
            throw new ArgumentException("A ZIP file path is required.", nameof(archivePath));

        var fullPath = Path.GetFullPath(archivePath);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException($"ZIP file not found: {fullPath}", fullPath);

        using var file = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var archive = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: false);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long totalBytes = 0;
        var buffer = new byte[81920];

        foreach (var entry in archive.Entries)
        {
            var normalized = entry.FullName.Replace('\\', '/');
            if (string.IsNullOrWhiteSpace(normalized) ||
                normalized.StartsWith('/') ||
                (normalized.Length >= 2 && char.IsLetter(normalized[0]) && normalized[1] == ':') ||
                normalized.Split('/').Any(part => part == ".."))
                throw new InvalidDataException($"Unsafe ZIP entry path: {entry.FullName}");

            if (!names.Add(normalized))
                throw new InvalidDataException($"Duplicate ZIP entry: {entry.FullName}");

            // Unix file type 0120000 identifies a symbolic link. Do not certify
            // archives that could recreate links when extracted by other tools.
            var unixMode = (entry.ExternalAttributes >> 16) & 0xF000;
            if (unixMode == 0xA000)
                throw new InvalidDataException($"Symbolic-link entry is not allowed: {entry.FullName}");

            using var entryStream = entry.Open();
            long entryBytes = 0;
            int read;
            while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0)
            {
                entryBytes = checked(entryBytes + read);
                totalBytes = checked(totalBytes + read);
            }

            if (entryBytes != entry.Length)
                throw new InvalidDataException($"Uncompressed size mismatch for entry: {entry.FullName}");
        }

        return new ZipLangArchiveVerification(archive.Entries.Count, totalBytes);
    }
}
