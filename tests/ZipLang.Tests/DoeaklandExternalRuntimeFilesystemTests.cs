using Xunit;

public sealed class DoeaklandExternalRuntimeFilesystemTests
{
    [Fact]
    public void RuntimeTempDirectoryIsPrivateToCurrentUserOnUnix()
    {
        if (OperatingSystem.IsWindows())
            return;

        var path = Path.Combine(Path.GetTempPath(), "ziplang-private-runtime-" + Guid.NewGuid().ToString("N"));
        try
        {
            DoeaklandExternalRuntime.CreatePrivateTempDirectory(path);

            var mode = File.GetUnixFileMode(path);
            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                mode & (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
                    | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute));
        }
        finally
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
    }

    [Fact]
    public void RuntimeTempDirectoryIsCreatedOnAllPlatforms()
    {
        var path = Path.Combine(Path.GetTempPath(), "ziplang-runtime-temp-" + Guid.NewGuid().ToString("N"));
        try
        {
            DoeaklandExternalRuntime.CreatePrivateTempDirectory(path);
            Assert.True(Directory.Exists(path));
        }
        finally
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
    }
}
