using Xunit;

public sealed class ZipLangPathGuardTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ziplang-path-guard-" + Guid.NewGuid().ToString("N"));
    private readonly string _outside = Path.Combine(Path.GetTempPath(), "ziplang-path-outside-" + Guid.NewGuid().ToString("N"));

    public ZipLangPathGuardTests()
    {
        Directory.CreateDirectory(_root);
        Directory.CreateDirectory(_outside);
    }

    [Fact]
    public void AllowsPathsInsideProjectRoot()
    {
        var candidate = Path.Combine(_root, "src", "main.zl");

        Assert.Equal(Path.GetFullPath(candidate), ZipLangPathGuard.EnsureWithinRoot(_root, candidate));
    }

    [Fact]
    public void RejectsParentDirectoryTraversal()
    {
        var candidate = Path.Combine(_root, "..", Path.GetFileName(_outside), "escape.txt");

        Assert.Throws<InvalidOperationException>(() =>
            ZipLangPathGuard.EnsureWithinRoot(_root, candidate));
    }

    [Fact]
    public void RejectsSymbolicLinkDirectories()
    {
        var link = Path.Combine(_root, "linked");
        try
        {
            Directory.CreateSymbolicLink(link, _outside);
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            return;
        }

        Assert.Throws<IOException>(() =>
            ZipLangPathGuard.EnsureWithinRoot(_root, Path.Combine(link, "escape.txt")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
        if (Directory.Exists(_outside))
            Directory.Delete(_outside, recursive: true);
    }
}
