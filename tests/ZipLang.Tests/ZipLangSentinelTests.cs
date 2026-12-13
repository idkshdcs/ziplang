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
        Assert.Equal(0, result.Findings.Count);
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

    private sealed class TemporaryProject : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "ziplang-sentinel-" + Guid.NewGuid().ToString("N"));
        public TemporaryProject() => Directory.CreateDirectory(Root);
        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}
