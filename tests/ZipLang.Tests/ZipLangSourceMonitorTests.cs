using ZipLang.Runtime;
using Xunit;

public sealed class ZipLangSourceMonitorTests
{
    [Fact]
    public async Task CancelsWhenSourceFileIsModified()
    {
        using var temp = new TemporaryDirectory();
        var source = Path.Combine(temp.Path, "main.zl");
        await File.WriteAllTextAsync(source, "input(\"before\")");

        using var monitor = new ZipLangSourceMonitor(source);
        await File.WriteAllTextAsync(source, "input(\"after\")");

        await monitor.Token.WaitHandle.WaitOneAsync(TimeSpan.FromSeconds(5));
        Assert.True(monitor.HasChanged);
    }

    [Fact]
    public async Task IgnoresChangesToSiblingFiles()
    {
        using var temp = new TemporaryDirectory();
        var source = Path.Combine(temp.Path, "main.zl");
        await File.WriteAllTextAsync(source, "input(\"source\")");

        using var monitor = new ZipLangSourceMonitor(source);
        await File.WriteAllTextAsync(Path.Combine(temp.Path, "other.zl"), "input(\"other\")");
        await Task.Delay(250);

        Assert.False(monitor.HasChanged);
    }

    [Fact]
    public async Task CancelsWhenSourceFileIsDeleted()
    {
        using var temp = new TemporaryDirectory();
        var source = Path.Combine(temp.Path, "main.zl");
        await File.WriteAllTextAsync(source, "input(\\"source\\")");

        using var monitor = new ZipLangSourceMonitor(source);
        File.Delete(source);

        await monitor.Token.WaitHandle.WaitOneAsync(TimeSpan.FromSeconds(5));
        Assert.True(monitor.HasChanged);
    }

    [Fact]
    public async Task CancelsWhenSourceFileIsRenamed()
    {
        using var temp = new TemporaryDirectory();
        var source = Path.Combine(temp.Path, "main.zl");
        await File.WriteAllTextAsync(source, "input(\\"source\\")");

        using var monitor = new ZipLangSourceMonitor(source);
        File.Move(source, Path.Combine(temp.Path, "renamed.zl"));

        await monitor.Token.WaitHandle.WaitOneAsync(TimeSpan.FromSeconds(5));
        Assert.True(monitor.HasChanged);
    }

    [Fact]
    public void RejectsMissingSourceFile()
    {
        using var temp = new TemporaryDirectory();
        var missing = Path.Combine(temp.Path, "missing.zl");

        Assert.Throws<FileNotFoundException>(() => new ZipLangSourceMonitor(missing));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), "ziplang-watch-" + Guid.NewGuid().ToString("N"));

        public TemporaryDirectory() => Directory.CreateDirectory(Path);

        public void Dispose()
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
    }
}

internal static class CancellationTokenWaitHandleExtensions
{
    public static Task WaitOneAsync(this WaitHandle handle, TimeSpan timeout) =>
        Task.Run(() =>
        {
            if (!handle.WaitOne(timeout))
                throw new TimeoutException("The source change was not detected in time.");
        });
}
