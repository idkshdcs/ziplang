using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

public sealed record ZipLangArchiveVerification(
    int EntryCount,
    long UncompressedBytes,
    bool ManifestVerified,
    int HashedEntryCount);

public static class ZipLangArchiveVerifier
{
    public const string ManifestPath = "META-INF/ziplang-manifest.json";
    private const int MaximumEntries = 100_000;
    private const int MaximumManifestBytes = 32 * 1024 * 1024;
    private const long MaximumEntryBytes = 1024L * 1024 * 1024;
    private const long MaximumTotalBytes = 4L * 1024 * 1024 * 1024;

    private sealed record VerifiedEntry(long Length, string Sha256);

    public static ZipLangArchiveVerification Verify(string archivePath, bool requireManifest = false)
    {
        if (string.IsNullOrWhiteSpace(archivePath))
            throw new ArgumentException("A ZIP file path is required.", nameof(archivePath));

        var fullPath = Path.GetFullPath(archivePath);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException($"ZIP file not found: {fullPath}", fullPath);

        using var file = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var archive = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: false);
        if (archive.Entries.Count > MaximumEntries)
            throw new InvalidDataException($"ZIP contains more than {MaximumEntries} entries.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var descendantParents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var verified = new Dictionary<string, VerifiedEntry>(StringComparer.OrdinalIgnoreCase);
        long totalBytes = 0;
        byte[]? manifestBytes = null;
        var buffer = new byte[81920];

        foreach (var entry in archive.Entries)
        {
            var normalized = ValidateEntryName(entry.FullName);
            if (!names.Add(normalized))
                throw new InvalidDataException($"Duplicate ZIP entry: {entry.FullName}");

            var isDirectory = normalized.EndsWith("/", StringComparison.Ordinal);
            var logicalName = isDirectory ? normalized[..^1] : normalized;
            var segments = logicalName.Split('/');
            for (var index = 1; index < segments.Length; index++)
            {
                var parent = string.Join("/", segments[..index]);
                if (fileNames.Contains(parent))
                    throw new InvalidDataException($"ZIP entry is nested beneath a file entry: {entry.FullName}");
            }
            if (isDirectory)
            {
                if (fileNames.Contains(logicalName))
                    throw new InvalidDataException($"ZIP path is declared as both a file and directory: {logicalName}");
                directoryNames.Add(logicalName);
            }
            else
            {
                if (directoryNames.Contains(logicalName) || descendantParents.Contains(logicalName))
                    throw new InvalidDataException($"ZIP file path conflicts with an existing directory or child entry: {logicalName}");
                fileNames.Add(logicalName);
            }
            for (var index = 1; index < segments.Length; index++)
                descendantParents.Add(string.Join("/", segments[..index]));

            var unixMode = (entry.ExternalAttributes >> 16) & 0xF000;
            if (unixMode == 0xA000)
                throw new InvalidDataException($"Symbolic-link entry is not allowed: {entry.FullName}");
            if (unixMode != 0 && unixMode is not (0x8000 or 0x4000))
                throw new InvalidDataException($"Special filesystem entry is not allowed: {entry.FullName}");
            if ((entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"Windows reparse-point entry is not allowed: {entry.FullName}");

            if (entry.Length < 0 || entry.Length > MaximumEntryBytes)
                throw new InvalidDataException($"ZIP entry exceeds the 1 GiB per-entry limit: {entry.FullName}");
            if (entry.CompressedLength == 0 && entry.Length > 0)
                throw new InvalidDataException($"ZIP entry has an invalid compressed size: {entry.FullName}");
            if (entry.Length > 1024 * 1024 && entry.CompressedLength > 0 &&
                (double)entry.Length / entry.CompressedLength > 1000)
                throw new InvalidDataException($"ZIP entry exceeds the maximum compression ratio: {entry.FullName}");

            using var entryStream = entry.Open();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var manifestBuffer = normalized.Equals(ManifestPath, StringComparison.OrdinalIgnoreCase)
                ? new MemoryStream()
                : null;

            long entryBytes = 0;
            int read;
            while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0)
            {
                entryBytes = checked(entryBytes + read);
                totalBytes = checked(totalBytes + read);
                if (entryBytes > MaximumEntryBytes || totalBytes > MaximumTotalBytes)
                    throw new InvalidDataException("ZIP exceeds configured uncompressed size limits.");

                if (manifestBuffer is not null)
                {
                    if (entryBytes > MaximumManifestBytes)
                        throw new InvalidDataException("ZipLang integrity manifest exceeds 32 MiB.");
                    manifestBuffer.Write(buffer, 0, read);
                }
                else
                {
                    hash.AppendData(buffer, 0, read);
                }
            }

            if (entryBytes != entry.Length)
                throw new InvalidDataException($"Uncompressed size mismatch for entry: {entry.FullName}");

            if (manifestBuffer is not null)
                manifestBytes = manifestBuffer.ToArray();
            else
                verified.Add(normalized, new VerifiedEntry(entryBytes,
                    Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant()));
        }

        if (manifestBytes is null)
        {
            if (requireManifest)
                throw new InvalidDataException("ZIP has no ZipLang SHA-256 integrity manifest. Repack it with ZipLang 0.3.0.");
            return new ZipLangArchiveVerification(archive.Entries.Count, totalBytes, false, 0);
        }

        VerifyManifest(manifestBytes, verified);
        return new ZipLangArchiveVerification(archive.Entries.Count, totalBytes, true, verified.Count);
    }

    internal static string ValidateEntryName(string name)
    {
        var normalized = name.Replace('\\', '/').Normalize(NormalizationForm.FormC);
        if (string.IsNullOrWhiteSpace(normalized) ||
            normalized.StartsWith("/", StringComparison.Ordinal) ||
            (normalized.Length >= 2 && char.IsLetter(normalized[0]) && normalized[1] == ':') ||
            normalized.Contains('\0'))
            throw new InvalidDataException($"Unsafe ZIP entry path: {name}");

        var path = normalized.EndsWith("/", StringComparison.Ordinal)
            ? normalized[..^1]
            : normalized;
        var parts = path.Split('/');
        if (parts.Length == 0 || parts.Any(part =>
                part.Length == 0 || part is "." or ".." ||
                part.EndsWith(' ') || part.EndsWith('.') ||
                part.Contains(':') || part.Any(char.IsControl) ||
                part.Any(character => "<>\"|?*".Contains(character)) ||
                IsWindowsReservedName(part)))
            throw new InvalidDataException($"Unsafe or non-portable ZIP entry path: {name}");

        return normalized;
    }

    private static bool IsWindowsReservedName(string segment)
    {
        var stem = segment.Split('.')[0];
        if (stem.Equals("CON", StringComparison.OrdinalIgnoreCase) ||
            stem.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
            stem.Equals("AUX", StringComparison.OrdinalIgnoreCase) ||
            stem.Equals("NUL", StringComparison.OrdinalIgnoreCase))
            return true;
        return Regex.IsMatch(stem, "^(COM|LPT)[1-9]$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static void VerifyManifest(byte[] bytes, IReadOnlyDictionary<string, VerifiedEntry> archiveEntries)
    {
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("SchemaVersion", out var schemaElement) ||
            schemaElement.ValueKind != JsonValueKind.Number ||
            !schemaElement.TryGetInt32(out var schemaVersion) ||
            schemaVersion is not (1 or 2) ||
            !root.TryGetProperty("Algorithm", out var algorithmElement) ||
            algorithmElement.ValueKind != JsonValueKind.String ||
            algorithmElement.GetString() != "SHA-256" ||
            !root.TryGetProperty("Entries", out var entries) ||
            entries.ValueKind != JsonValueKind.Array ||
            entries.GetArrayLength() > MaximumEntries)
            throw new InvalidDataException("ZipLang integrity manifest format is unsupported.");

        if (schemaVersion == 2 &&
            (!root.TryGetProperty("Product", out var product) || product.ValueKind != JsonValueKind.String || product.GetString() != "ZipLang" ||
             !root.TryGetProperty("ProductVersion", out var productVersion) ||
             productVersion.ValueKind != JsonValueKind.String ||
             !Regex.IsMatch(productVersion.GetString() ?? "", @"^[0-9]+[.][0-9]+[.][0-9]+$",
                 RegexOptions.CultureInvariant)))
            throw new InvalidDataException("ZipLang integrity manifest producer metadata is invalid.");

        var manifestEntries = new Dictionary<string, VerifiedEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in entries.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !item.TryGetProperty("Path", out var pathElement) || pathElement.ValueKind != JsonValueKind.String ||
                !item.TryGetProperty("Length", out var lengthElement) || !lengthElement.TryGetInt64(out var length) ||
                !item.TryGetProperty("Sha256", out var digestElement) || digestElement.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("ZipLang integrity manifest contains an invalid entry record.");

            var path = ValidateEntryName(pathElement.GetString() ?? "");
            if (path.Equals(ManifestPath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Integrity manifest cannot list itself.");
            var digest = digestElement.GetString() ?? "";
            if (length < 0 || !Regex.IsMatch(digest, "^[a-f0-9]{64}$", RegexOptions.CultureInvariant))
                throw new InvalidDataException($"Invalid integrity manifest entry: {path}");
            if (!manifestEntries.TryAdd(path, new VerifiedEntry(length, digest)))
                throw new InvalidDataException($"Duplicate integrity manifest path: {path}");
        }

        if (manifestEntries.Count != archiveEntries.Count)
            throw new InvalidDataException("ZipLang integrity manifest entry count does not match the ZIP.");

        foreach (var (path, expected) in manifestEntries)
        {
            if (!archiveEntries.TryGetValue(path, out var actual))
                throw new InvalidDataException($"ZIP is missing a manifest entry: {path}");
            if (actual.Length != expected.Length)
                throw new InvalidDataException($"ZIP file size does not match its manifest: {path}");
            if (!CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(actual.Sha256), Convert.FromHexString(expected.Sha256)))
                throw new InvalidDataException($"ZIP SHA-256 integrity check failed: {path}");
        }
    }
}
