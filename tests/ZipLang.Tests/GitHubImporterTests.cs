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
}
