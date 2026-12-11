using Xunit;

public sealed class ZipLangRegistryPathTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ziplang-registry-root-" + Guid.NewGuid().ToString("N"));
    private readonly string _outside = Path.Combine(Path.GetTempPath(), "ziplang-registry-outside-" + Guid.NewGuid().ToString("N"));

    public ZipLangRegistryPathTests()
    {
        Directory.CreateDirectory(_root);
        Directory.CreateDirectory(_outside);
    }

    [Fact]
    public void AllowsOrdinaryRegistrySyncDestination()
    {
        var path = ZipLangRegistry.ResolveSafeSyncDestination(_root, "src/main.zl");

        Assert.Equal(Path.Combine(_root, "src", "main.zl"), path);
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("nested/../../outside.txt")]
    [InlineData("/tmp/outside.txt")]
    public void RejectsEscapingRegistrySyncDestination(string relative)
    {
        Assert.ThrowsAny<Exception>(() =>
            ZipLangRegistry.ResolveSafeSyncDestination(_root, relative));
    }

    [Fact]
    public void RejectsRegistrySyncThroughLinkedParentDirectory()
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
            ZipLangRegistry.ResolveSafeSyncDestination(_root, "linked/payload.zl"));
        Assert.False(File.Exists(Path.Combine(_outside, "payload.zl")));
    }

    [Fact]
    public void RejectsRegistrySyncOverLinkedDestinationFile()
    {
        var outsideFile = Path.Combine(_outside, "important.txt");
        File.WriteAllText(outsideFile, "preserve");
        var link = Path.Combine(_root, "payload.zl");
        try
        {
            File.CreateSymbolicLink(link, outsideFile);
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            return;
        }

        Assert.Throws<IOException>(() =>
            ZipLangRegistry.ResolveSafeSyncDestination(_root, "payload.zl"));
        Assert.Equal("preserve", File.ReadAllText(outsideFile));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
        if (Directory.Exists(_outside))
            Directory.Delete(_outside, recursive: true);
    }
}
