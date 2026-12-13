using Xunit;

public sealed class GitHubImporterTests
{
    [Fact]
    public void PathComparerMatchesWindowsCaseInsensitiveFilesystemRules()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.True(GitHubImporter.PathComparer.Equals("README.md", "Readme.md"));
        }
        else
        {
            Assert.False(GitHubImporter.PathComparer.Equals("README.md", "Readme.md"));
        }
    }

    [Fact]
    public void PathComparerStillTreatsIdenticalPathsAsDuplicates()
    {
        Assert.True(GitHubImporter.PathComparer.Equals("src/main.zl", "src/main.zl"));
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("/rooted.txt")]
    [InlineData("C:/outside.txt")]
    [InlineData("folder/../../outside.txt")]
    [InlineData("folder//file.txt")]
    [InlineData("folder/file.txt:stream")]
    [InlineData("CON.txt")]
    [InlineData("folder./file.txt")]
    [InlineData("folder /file.txt")]
    public void RejectsUnsafeArchiveEntryPaths(string name)
    {
        Assert.Throws<InvalidDataException>(() =>
            GitHubImporter.ValidateArchiveEntrySet(new[] { (name, 0, false) }));
    }

    [Fact]
    public void RejectsUnixSymbolicLinksAndSpecialFilesystemEntries()
    {
        Assert.Throws<InvalidDataException>(() =>
            GitHubImporter.ValidateArchiveEntrySet(new[] { ("link", 0xA000 << 16, false) }));
        Assert.Throws<InvalidDataException>(() =>
            GitHubImporter.ValidateArchiveEntrySet(new[] { ("device", 0x2000 << 16, false) }));
    }

    [Fact]
    public void RejectsWindowsReparsePointEntries()
    {
        Assert.Throws<InvalidDataException>(() =>
            GitHubImporter.ValidateArchiveEntrySet(new[] {
                ("linked.txt", (int)FileAttributes.ReparsePoint, false)
            }));
    }

    [Fact]
    public void RejectsCaseInsensitiveAndUnicodeNormalizationAliasesOnEveryPlatform()
    {
        Assert.Throws<InvalidDataException>(() =>
            GitHubImporter.ValidateArchiveEntrySet(new[] {
                ("Readme.txt", 0, false),
                ("README.TXT", 0, false)
            }));

        Assert.Throws<InvalidDataException>(() =>
            GitHubImporter.ValidateArchiveEntrySet(new[] {
                ("caf\u00e9.txt", 0, false),
                ("cafe\u0301.txt", 0, false)
            }));
    }

    [Theory]
    [InlineData("node", "node/child.txt")]
    [InlineData("node/child.txt", "node")]
    [InlineData("folder/", "folder")]
    [InlineData("folder", "folder/")]
    public void RejectsFileDirectoryCollisions(string first, string second)
    {
        Assert.Throws<InvalidDataException>(() =>
            GitHubImporter.ValidateArchiveEntrySet(new[] {
                (first, 0, first.EndsWith("/", StringComparison.Ordinal)),
                (second, 0, second.EndsWith("/", StringComparison.Ordinal))
            }));
    }


    [Fact]
    public void RecognizesDirectoryEntriesFromUnixAndWindowsAttributes()
    {
        var unix = GitHubImporter.ValidateArchiveEntrySet(new[] {
            ("unix-folder", 0x4000 << 16, false)
        });
        var windows = GitHubImporter.ValidateArchiveEntrySet(new[] {
            ("windows-folder", (int)FileAttributes.Directory, false)
        });

        Assert.Equal(new[] { "unix-folder/" }, unix);
        Assert.Equal(new[] { "windows-folder/" }, windows);
    }

    [Fact]
    public void AllowsPortableDirectoryAndFileEntries()
    {
        var normalized = GitHubImporter.ValidateArchiveEntrySet(new[] {
            ("docs/", 0, true),
            ("docs/README.md", 0, false)
        });

        Assert.Equal(new[] { "docs/", "docs/README.md" }, normalized);
    }
}
