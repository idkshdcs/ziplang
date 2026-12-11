using Xunit;

public sealed class ZipLangPackagesPathTests
{
    [Fact]
    public void RejectsLinkedZipLangMetadataDirectory()
    {
        var sandbox = Path.Combine(Path.GetTempPath(), "ziplang-package-path-" + Guid.NewGuid().ToString("N"));
        var outside = Path.Combine(sandbox, "outside");
        var root = Path.Combine(sandbox, ".ziplang");
        Directory.CreateDirectory(outside);
        try
        {
            try
            {
                Directory.CreateSymbolicLink(root, outside);
            }
            catch (Exception error) when (error is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
            {
                return;
            }

            Assert.Throws<IOException>(() =>
                ZipLangPackages.EnsureManifestLocationSafe(root, Path.Combine(root, "packages.json")));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root);
            if (Directory.Exists(sandbox))
                Directory.Delete(sandbox, recursive: true);
        }
    }

    [Fact]
    public void RejectsLinkedPackageManifestFile()
    {
        var sandbox = Path.Combine(Path.GetTempPath(), "ziplang-package-manifest-" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(sandbox, ".ziplang");
        var outside = Path.Combine(sandbox, "outside.json");
        var manifest = Path.Combine(root, "packages.json");
        Directory.CreateDirectory(root);
        File.WriteAllText(outside, "{}");
        try
        {
            try
            {
                File.CreateSymbolicLink(manifest, outside);
            }
            catch (Exception error) when (error is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
            {
                return;
            }

            Assert.Throws<IOException>(() =>
                ZipLangPackages.EnsureManifestLocationSafe(root, manifest));
        }
        finally
        {
            if (File.Exists(manifest))
                File.Delete(manifest);
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
            if (Directory.Exists(sandbox))
                Directory.Delete(sandbox, recursive: true);
        }
    }
}
