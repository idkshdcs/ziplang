using System.Security.Cryptography;
using System.Text.Json;

internal enum SentinelFindingKind
{
    Missing,
    Modified,
    Copied
}

internal sealed record SentinelFinding(SentinelFindingKind Kind, string RelativePath, int Count = 1);
internal sealed record SentinelScanResult(int ScannedFiles, long ScannedBytes, IReadOnlyList<SentinelFinding> Findings);

internal static class ZipLangSentinel
{
    private const int MaxMarkers = 32;
    private const int MaxFiles = 10_000;
    private const int MaxDirectories = 10_000;
    private const int MaxEntries = 20_000;
    private const long MaxTotalBytes = 64L * 1024 * 1024;
    private const int MaxFileBytes = 1024 * 1024;
    private const string StateDirectory = ".ziplang/sentinel";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private sealed record Marker(string Id, string RelativePath, string Sha256);
    private sealed record State(int Version, List<Marker> Markers);

    public static int Initialize(string projectRoot, int markerCount = 8)
    {
        if (markerCount is < 1 or > MaxMarkers)
            throw new ArgumentOutOfRangeException(nameof(markerCount), $"Marker count must be between 1 and {MaxMarkers}.");

        var root = Path.GetFullPath(projectRoot);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException("Project directory does not exist.");
        var stateDirectory = SafePath(root, Path.Combine(root, StateDirectory.Replace('/', Path.DirectorySeparatorChar)));
        var canaryDirectory = SafePath(root, Path.Combine(stateDirectory, "canaries"));
        Directory.CreateDirectory(canaryDirectory);
        var manifest = SafePath(root, Path.Combine(stateDirectory, "manifest.json"));
        if (File.Exists(manifest)) throw new IOException("Sentinel is already initialized. Existing state was not overwritten.");

        var markers = new List<Marker>();
        var createdCanaries = new List<string>();
        string? temp = null;
        try
        {
            for (var i = 0; i < markerCount; i++)
            {
                var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
                var relative = Path.Combine(StateDirectory, "canaries", id + ".txt").Replace(Path.DirectorySeparatorChar, '/');
                var markerPath = SafePath(root, Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
                var payload = "ZIPLANG-SENTINEL-CANARY-V1\\n" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) + "\\n";
                var bytes = System.Text.Encoding.UTF8.GetBytes(payload);
                using (var stream = new FileStream(markerPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    stream.Write(bytes);
                createdCanaries.Add(markerPath);
                markers.Add(new Marker(id, relative, Convert.ToHexString(SHA256.HashData(bytes))));
            }

            var state = new State(1, markers);
            var json = JsonSerializer.Serialize(state, JsonOptions);
            temp = manifest + "." + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)) + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, manifest, overwrite: false);
            temp = null;
            return markers.Count;
        }
        catch
        {
            foreach (var path in createdCanaries)
            {
                try { File.Delete(path); }
                catch { /* Preserve the original initialization failure. */ }
            }
            throw;
        }
        finally
        {
            if (temp is not null && File.Exists(temp))
            {
                try { File.Delete(temp); }
                catch { /* Preserve the original initialization failure. */ }
            }
        }
    }

    public static SentinelScanResult Scan(string projectRoot)
    {
        var root = Path.GetFullPath(projectRoot);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException("Project directory does not exist.");
        var manifestPath = SafePath(root, Path.Combine(root, StateDirectory.Replace('/', Path.DirectorySeparatorChar), "manifest.json"));
        if (!File.Exists(manifestPath)) throw new FileNotFoundException("Sentinel is not initialized. Run 'ziplang sentinel init' first.");
        if (new FileInfo(manifestPath).Length > 64 * 1024)
            throw new InvalidDataException("Sentinel manifest exceeds the 64 KiB limit.");
        State state;
        try
        {
            state = JsonSerializer.Deserialize<State>(File.ReadAllText(manifestPath))
                ?? throw new InvalidDataException("Sentinel manifest is invalid.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Sentinel manifest is not valid JSON.", ex);
        }
        if (state.Version != 1 || state.Markers is null || state.Markers.Count is < 1 or > MaxMarkers)
            throw new InvalidDataException("Sentinel manifest version or marker count is invalid.");
        var markerIds = new HashSet<string>(StringComparer.Ordinal);
        var markerHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var marker in state.Markers)
        {
            if (marker is null
                || string.IsNullOrEmpty(marker.Id)
                || marker.Id.Length != 24
                || marker.Id.Any(ch => !Uri.IsHexDigit(ch))
                || string.IsNullOrEmpty(marker.Sha256)
                || marker.Sha256.Length != 64
                || marker.Sha256.Any(ch => !Uri.IsHexDigit(ch))
                || string.IsNullOrEmpty(marker.RelativePath)
                || !markerIds.Add(marker.Id)
                || !markerHashes.Add(marker.Sha256))
                throw new InvalidDataException("Sentinel manifest contains an invalid or duplicate marker.");
            var expectedPath = Path.Combine(StateDirectory, "canaries", marker.Id + ".txt").Replace(Path.DirectorySeparatorChar, '/');
            if (!StringComparer.Ordinal.Equals(marker.RelativePath, expectedPath))
                throw new InvalidDataException("Sentinel manifest contains an unexpected marker path.");
        }

        var byHash = state.Markers.ToDictionary(m => m.Sha256, StringComparer.OrdinalIgnoreCase);
        var occurrences = byHash.Keys.ToDictionary(k => k, _ => new List<string>(), StringComparer.OrdinalIgnoreCase);
        var scannedFiles = 0;
        long scannedBytes = 0;

        foreach (var path in EnumerateRegularFiles(root))
        {
            var relative = Path.GetRelativePath(root, path);
            if (relative.StartsWith(StateDirectory.Replace('/', Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, PathComparison()))
                continue;
            if (++scannedFiles > MaxFiles) throw new IOException($"Sentinel scan stopped: file limit ({MaxFiles}) exceeded.");
            var info = new FileInfo(path);
            if (info.Length > MaxFileBytes) continue;
            if (scannedBytes + info.Length > MaxTotalBytes)
                throw new IOException($"Sentinel scan stopped: byte budget ({MaxTotalBytes}) exceeded.");
            scannedBytes += info.Length;
            var hash = HashBounded(path);
            if (byHash.ContainsKey(hash)) occurrences[hash].Add(relative);
        }

        var findings = new List<SentinelFinding>();
        foreach (var marker in state.Markers)
        {
            var original = SafePath(root, Path.Combine(root, marker.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
            var exists = File.Exists(original);
            var originalHash = exists && new FileInfo(original).Length <= MaxFileBytes ? HashBounded(original) : null;
            if (!exists)
                findings.Add(new SentinelFinding(SentinelFindingKind.Missing, marker.RelativePath));
            else if (!StringComparer.OrdinalIgnoreCase.Equals(originalHash, marker.Sha256))
                findings.Add(new SentinelFinding(SentinelFindingKind.Modified, marker.RelativePath));

            var copies = occurrences[marker.Sha256].Where(p =>
                !Path.GetFullPath(Path.Combine(root, p)).Equals(Path.GetFullPath(original), PathComparison())).ToArray();
            if (copies.Length > 0)
                findings.Add(new SentinelFinding(SentinelFindingKind.Copied, copies[0], copies.Length));
        }

        return new SentinelScanResult(scannedFiles, scannedBytes, findings);
    }

    private static IEnumerable<string> EnumerateRegularFiles(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        var visitedDirectories = 0;
        var visitedEntries = 0;
        while (pending.Count > 0)
        {
            if (++visitedDirectories > MaxDirectories)
                throw new IOException($"Sentinel scan stopped: directory limit ({MaxDirectories}) exceeded.");
            var directory = pending.Pop();
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                if (++visitedEntries > MaxEntries)
                    throw new IOException($"Sentinel scan stopped: entry limit ({MaxEntries}) exceeded.");
                FileAttributes attributes;
                try { attributes = File.GetAttributes(entry); }
                catch (FileNotFoundException) { continue; }
                catch (DirectoryNotFoundException) { continue; }
                if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                if ((attributes & FileAttributes.Directory) != 0) pending.Push(entry);
                else yield return entry;
            }
        }
    }

    private static string HashBounded(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaxFileBytes) return string.Empty;
        using var sha = SHA256.Create();
        var buffer = new byte[8192];
        var total = 0;
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
            if (total > MaxFileBytes) return string.Empty;
            sha.TransformBlock(buffer, 0, read, buffer, 0);
        }
        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(sha.Hash!);
    }

    private static string SafePath(string root, string path) => ZipLangPathGuard.EnsureWithinRoot(root, path);
    private static StringComparison PathComparison() => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
}
