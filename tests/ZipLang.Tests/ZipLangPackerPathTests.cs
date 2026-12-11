using Xunit;

public sealed class ZipLangPackerPathTests
{
    [Fact]
    public void RejectsLinkedWebOutputDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-packer-root-" + Guid.NewGuid().ToString("N"));
        var outside = Path.Combine(Path.GetTempPath(), "ziplang-packer-outside-" + Guid.NewGuid().ToString("N"));
        var webOut = Path.Combine(root, "dist", "web");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);
        Directory.CreateDirectory(Path.GetDirectoryName(webOut)!);
        try
        {
            try
            {
                Directory.CreateSymbolicLink(webOut, outside);
            }
            catch (Exception error) when (error is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
            {
                return;
            }

            Assert.Throws<IOException>(() =>
                ZipLangPacker.ValidateWebOutputPaths(root, webOut, Path.Combine(webOut, "project.zip")));
        }
        finally
        {
            if (Directory.Exists(webOut))
                Directory.Delete(webOut);
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
            if (Directory.Exists(outside))
                Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public void RejectsLinkedWebIndexFile()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-packer-index-" + Guid.NewGuid().ToString("N"));
        var webOut = Path.Combine(root, "dist", "web");
        var outside = Path.Combine(Path.GetTempPath(), "ziplang-packer-index-target-" + Guid.NewGuid().ToString("N"));
        var index = Path.Combine(webOut, "index.html");
        Directory.CreateDirectory(webOut);
        File.WriteAllText(outside, "outside");
        try
        {
            try
            {
                File.CreateSymbolicLink(index, outside);
            }
            catch (Exception error) when (error is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
            {
                return;
            }

            Assert.Throws<IOException>(() =>
                ZipLangPacker.ValidateWebOutputPaths(root, webOut, Path.Combine(webOut, "project.zip")));
        }
        finally
        {
            if (File.Exists(index))
                File.Delete(index);
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
            if (File.Exists(outside))
                File.Delete(outside);
        }
    }

    [Fact]
    public void RejectsLinkedWebZipDestination()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-packer-zip-" + Guid.NewGuid().ToString("N"));
        var webOut = Path.Combine(root, "dist", "web");
        var outside = Path.Combine(Path.GetTempPath(), "ziplang-packer-zip-target-" + Guid.NewGuid().ToString("N"));
        var zip = Path.Combine(webOut, "project.zip");
        Directory.CreateDirectory(webOut);
        File.WriteAllText(outside, "outside");
        try
        {
            try
            {
                File.CreateSymbolicLink(zip, outside);
            }
            catch (Exception error) when (error is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
            {
                return;
            }

            Assert.Throws<IOException>(() =>
                ZipLangPacker.ValidateWebOutputPaths(root, webOut, zip));
        }
        finally
        {
            if (File.Exists(zip))
                File.Delete(zip);
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
            if (File.Exists(outside))
                File.Delete(outside);
        }
    }
}
