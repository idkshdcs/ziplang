using System.IO;

internal static class ZipLangPathGuard
{
    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static string EnsureWithinRoot(string root, string candidate)
    {
        var fullRoot = Path.GetFullPath(root);
        var fullPath = Path.GetFullPath(candidate);
        var prefix = Path.EndsInDirectorySeparator(fullRoot)
            ? fullRoot
            : fullRoot + Path.DirectorySeparatorChar;

        if (!fullPath.Equals(fullRoot, PathComparison) && !fullPath.StartsWith(prefix, PathComparison))
            throw new InvalidOperationException("Path escapes its allowed root.");

        EnsureNoReparsePoints(fullRoot, fullPath);
        return fullPath;
    }

    public static bool IsSafePath(string root, string candidate)
    {
        try
        {
            EnsureWithinRoot(root, candidate);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static IEnumerable<string> EnumerateFilesWithoutLinks(string root, Func<string, bool>? shouldSkipDirectory = null)
    {
        var fullRoot = Path.GetFullPath(root);
        if (!Directory.Exists(fullRoot))
            yield break;

        if ((File.GetAttributes(fullRoot) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Refusing to enumerate a linked project root.");

        var pending = new Stack<string>();
        pending.Push(fullRoot);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                FileAttributes attributes;
                try { attributes = File.GetAttributes(entry); }
                catch (FileNotFoundException) { continue; }
                catch (DirectoryNotFoundException) { continue; }

                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    continue;

                if ((attributes & FileAttributes.Directory) != 0)
                {
                    var relativeDirectory = Path.GetRelativePath(fullRoot, entry).Replace('\\\\', '/');
                    if (shouldSkipDirectory?.Invoke(relativeDirectory) == true)
                        continue;
                    pending.Push(entry);
                }
                else
                    yield return entry;
            }
        }
    }

    private static void EnsureNoReparsePoints(string root, string candidate)
    {
        if (TryGetAttributes(root, out var rootAttributes)
            && (rootAttributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Refusing to access a linked project root.");

        var relative = Path.GetRelativePath(root, candidate);
        if (relative == ".")
            return;

        if (Path.IsPathRooted(relative)
            || relative.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                StringSplitOptions.RemoveEmptyEntries).Any(part => part == ".."))
            throw new InvalidOperationException("Path escapes its allowed root.");

        var current = root;
        foreach (var part in relative.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
            StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if (TryGetAttributes(current, out var attributes)
                && (attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Refusing to follow a symbolic link or reparse point.");
        }
    }

    private static bool TryGetAttributes(string path, out FileAttributes attributes)
    {
        try
        {
            attributes = File.GetAttributes(path);
            return true;
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        attributes = default;
        return false;
    }
}
