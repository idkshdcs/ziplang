namespace ZipLang.Runtime;

/// <summary>
/// Watches one source file and cancels its token when that file is edited,
/// replaced, renamed, or deleted. Runtime loops should check <see cref="Token"/>
/// at safe execution checkpoints; this monitor never interrupts a thread.
/// </summary>
public sealed class ZipLangSourceMonitor : IDisposable
{
    private readonly FileSystemWatcher _watcher;
    private readonly CancellationTokenSource _changed = new();
    private readonly string _sourcePath;
    private bool _disposed;

    public ZipLangSourceMonitor(string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        _sourcePath = Path.GetFullPath(sourcePath);

        if (!File.Exists(_sourcePath))
            throw new FileNotFoundException("ZipLang source file was not found.", _sourcePath);

        var directory = Path.GetDirectoryName(_sourcePath)
            ?? throw new ArgumentException("Source path must include a directory.", nameof(sourcePath));

        _watcher = new FileSystemWatcher(directory, "*")
        {
            NotifyFilter = NotifyFilters.FileName
                | NotifyFilters.LastWrite
                | NotifyFilters.Size
                | NotifyFilters.CreationTime,
            IncludeSubdirectories = false,
            EnableRaisingEvents = false
        };

        _watcher.Changed += OnChanged;
        _watcher.Created += OnChanged;
        _watcher.Deleted += OnChanged;
        _watcher.Renamed += OnRenamed;
        _watcher.Error += OnError;
        _watcher.EnableRaisingEvents = true;
    }

    /// <summary>Signals that the watched source file changed.</summary>
    public CancellationToken Token => _changed.Token;

    public bool HasChanged => _changed.IsCancellationRequested;

    private void OnChanged(object sender, FileSystemEventArgs args)
    {
        if (Matches(args.Name))
            Cancel();
    }

    private void OnRenamed(object sender, RenamedEventArgs args)
    {
        if (Matches(args.Name) || Matches(args.OldName))
            Cancel();
    }

    private void OnError(object sender, ErrorEventArgs args) => Cancel();

    private bool Matches(string? name) =>
        name is not null &&
        string.Equals(name, Path.GetFileName(_sourcePath),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private void Cancel()
    {
        try
        {
            _changed.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // A queued filesystem event may arrive during disposal.
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _watcher.EnableRaisingEvents = false;
        _watcher.Dispose();
        _changed.Dispose();
    }
}
