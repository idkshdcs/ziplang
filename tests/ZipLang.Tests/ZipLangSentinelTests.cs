using Xunit;

public sealed class ZipLangSentinelTests
{
    [Fact]
    public void InitializeCreatesBoundedCanariesAndCleanScanHasNoFindings()
    {
        using var temp = new TemporaryProject();
        var created = ZipLangSentinel.Initialize(temp.Root, 4);
        var result = ZipLangSentinel.Scan(temp.Root);

        Assert.Equal(4, created);
        Assert.Empty(result.Findings);
    }

    [Fact]
    public void ScanDetectsCopiedCanaryOutsideSentinelMetadata()
    {
        using var temp = new TemporaryProject();
        ZipLangSentinel.Initialize(temp.Root, 1);
        var marker = Directory.GetFiles(Path.Combine(temp.Root, ".ziplang", "sentinel", "canaries")).Single();
        File.Copy(marker, Path.Combine(temp.Root, "copied-canary.txt"));

        var result = ZipLangSentinel.Scan(temp.Root);

        Assert.Contains(result.Findings, finding => finding.Kind == SentinelFindingKind.Copied);
    }

    [Fact]
    public void ScanDetectsModifiedCanary()
    {
        using var temp = new TemporaryProject();
        ZipLangSentinel.Initialize(temp.Root, 1);
        var marker = Directory.GetFiles(Path.Combine(temp.Root, ".ziplang", "sentinel", "canaries")).Single();
        File.WriteAllText(marker, "changed");

        var result = ZipLangSentinel.Scan(temp.Root);

        Assert.Contains(result.Findings, finding => finding.Kind == SentinelFindingKind.Modified);
    }

    [Fact]
    public void ScanDetectsDeletedCanary()
    {
        using var temp = new TemporaryProject();
        ZipLangSentinel.Initialize(temp.Root, 1);
        var marker = Directory.GetFiles(Path.Combine(temp.Root, ".ziplang", "sentinel", "canaries")).Single();
        File.Delete(marker);

        var result = ZipLangSentinel.Scan(temp.Root);

        Assert.Contains(result.Findings, finding => finding.Kind == SentinelFindingKind.Missing);
    }

    [Fact]
    public void InitializeDoesNotOverwriteExistingSentinelState()
    {
        using var temp = new TemporaryProject();
        ZipLangSentinel.Initialize(temp.Root, 2);

        Assert.Throws<IOException>(() => ZipLangSentinel.Initialize(temp.Root, 2));
    }

    [Fact]
    public void InitializeRejectsInvalidMarkerCount()
    {
        using var temp = new TemporaryProject();

        Assert.Throws<ArgumentOutOfRangeException>(() => ZipLangSentinel.Initialize(temp.Root, 33));
    }


    [Fact]
    public void ScanRejectsManifestWithUnexpectedMarkerPath()
    {
        using var temp = new TemporaryProject();
        ZipLangSentinel.Initialize(temp.Root, 1);
        var manifest = Path.Combine(temp.Root, ".ziplang", "sentinel", "manifest.json");
        var json = File.ReadAllText(manifest).Replace(".ziplang/sentinel/canaries/", "../../", StringComparison.Ordinal);
        File.WriteAllText(manifest, json);

        Assert.Throws<InvalidDataException>(() => ZipLangSentinel.Scan(temp.Root));
    }

    [Fact]
    public void ScanRejectsOversizedManifest()
    {
        using var temp = new TemporaryProject();
        ZipLangSentinel.Initialize(temp.Root, 1);
        var manifest = Path.Combine(temp.Root, ".ziplang", "sentinel", "manifest.json");
        File.WriteAllText(manifest, new string('x', 65 * 1024));

        Assert.Throws<InvalidDataException>(() => ZipLangSentinel.Scan(temp.Root));
    }

    [Fact]
    public void ScanRejectsManifestWithNullMarkerFields()
    {
        using var temp = new TemporaryProject();
        ZipLangSentinel.Initialize(temp.Root, 1);
        var manifest = Path.Combine(temp.Root, ".ziplang", "sentinel", "manifest.json");
        File.WriteAllText(manifest,
            """{"Version":1,"Markers":[{"Id":null,"RelativePath":null,"Sha256":null}]}""");

        Assert.Throws<InvalidDataException>(() => ZipLangSentinel.Scan(temp.Root));
    }


    [Fact]
    public void ScanRejectsManifestWithDuplicateMarkerHashes()
    {
        using var temp = new TemporaryProject();
        ZipLangSentinel.Initialize(temp.Root, 2);
        var manifest = Path.Combine(temp.Root, ".ziplang", "sentinel", "manifest.json");
        var json = File.ReadAllText(manifest);
        using var document = System.Text.Json.JsonDocument.Parse(json);
        var markers = document.RootElement.GetProperty("Markers");
        var firstHash = markers[0].GetProperty("Sha256").GetString()!;
        var secondHash = markers[1].GetProperty("Sha256").GetString()!;
        File.WriteAllText(manifest, json.Replace(secondHash, firstHash, StringComparison.Ordinal));

        Assert.Throws<InvalidDataException>(() => ZipLangSentinel.Scan(temp.Root));
    }


    [Fact]
    public void ScanRejectsMalformedJsonManifestAsInvalidData()
    {
        using var temp = new TemporaryProject();
        ZipLangSentinel.Initialize(temp.Root, 1);
        var manifest = Path.Combine(temp.Root, ".ziplang", "sentinel", "manifest.json");
        File.WriteAllText(manifest, "{ this is not valid JSON");

        Assert.Throws<InvalidDataException>(() => ZipLangSentinel.Scan(temp.Root));
    }
\n    private sealed class TemporaryProject : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "ziplang-sentinel-" + Guid.NewGuid().ToString("N"));
        public TemporaryProject() => Directory.CreateDirectory(Root);
        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}
