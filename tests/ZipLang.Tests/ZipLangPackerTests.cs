using System.IO.Compression;
using Xunit;

public sealed class ZipLangPackerTests
{
    [Fact]
    public async Task CreatesVerifiableArchiveThatRoundTripsNestedUnicodeAndBinaryFiles()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-pack-test-" + Guid.NewGuid().ToString("N"));
        var source = Path.Combine(root, "source");
        var output = Path.Combine(root, "result.zip");
        var extracted = Path.Combine(root, "extracted");
        var binary = new byte[] { 0, 1, 2, 127, 128, 254, 255 };

        Directory.CreateDirectory(Path.Combine(source, "資料", "nested"));
        await File.WriteAllTextAsync(Path.Combine(source, "資料", "nested", "你好.txt"), "Xin chào 👋");
        await File.WriteAllBytesAsync(Path.Combine(source, "binary.dat"), binary);
        await File.WriteAllBytesAsync(Path.Combine(source, "empty.bin"), []);

        try
        {
            await ZipLangPacker.PackDirectoryAsync(source, output);

            var verification = ZipLangArchiveVerifier.Verify(output);
            Assert.Equal(4, verification.EntryCount);
            Assert.True(verification.ManifestVerified);
            Assert.Equal(3, verification.HashedEntryCount);
            using (var archive = ZipFile.OpenRead(output))
                Assert.Equal(archive.Entries.Sum(entry => entry.Length), verification.UncompressedBytes);

            ZipFile.ExtractToDirectory(output, extracted);
            Assert.Equal("Xin chào 👋", await File.ReadAllTextAsync(Path.Combine(extracted, "資料", "nested", "你好.txt")));
            Assert.Equal(binary, await File.ReadAllBytesAsync(Path.Combine(extracted, "binary.dat")));
            Assert.Empty(await File.ReadAllBytesAsync(Path.Combine(extracted, "empty.bin")));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("META-INF")]
    [InlineData("META-INF/ziplang-manifest.json/child.txt")]
    public async Task RejectsFilesThatConflictWithReservedIntegrityManifestPath(string relativePath)
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-pack-manifest-conflict-" + Guid.NewGuid().ToString("N"));
        var source = Path.Combine(root, "source");
        var output = Path.Combine(root, "result.zip");
        var file = Path.Combine(source, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "conflict");
        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => ZipLangPacker.PackDirectoryAsync(source, output));
            Assert.False(File.Exists(output));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task RefusesToOverwriteExistingArchiveWithoutForceAndPreservesIt()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-pack-test-" + Guid.NewGuid().ToString("N"));
        var source = Path.Combine(root, "source");
        var output = Path.Combine(root, "result.zip");
        Directory.CreateDirectory(source);
        await File.WriteAllTextAsync(Path.Combine(source, "hello.txt"), "hello");
        var original = new byte[] { 7, 8, 9 };
        await File.WriteAllBytesAsync(output, original);

        try
        {
            await Assert.ThrowsAsync<IOException>(() => ZipLangPacker.PackDirectoryAsync(source, output));
            Assert.Equal(original, await File.ReadAllBytesAsync(output));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }
    [Fact]
    public async Task SkipsIgnoredDirectoriesBeforeAddingTheirFilesToArchive()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-pack-test-" + Guid.NewGuid().ToString("N"));
        var source = Path.Combine(root, "source");
        var output = Path.Combine(root, "result.zip");
        Directory.CreateDirectory(Path.Combine(source, "node_modules", "large", "nested"));
        Directory.CreateDirectory(Path.Combine(source, "generated", "cache"));
        await File.WriteAllTextAsync(Path.Combine(source, "node_modules", "large", "nested", "dependency.js"), "dependency");
        await File.WriteAllTextAsync(Path.Combine(source, "generated", "cache", "output.txt"), "generated");
        await File.WriteAllTextAsync(Path.Combine(source, "src.txt"), "keep");
        await File.WriteAllTextAsync(Path.Combine(source, ".ziplangignore"), "generated/");

        try
        {
            await ZipLangPacker.PackDirectoryAsync(source, output);

            using var archive = ZipFile.OpenRead(output);
            var names = archive.Entries.Select(entry => entry.FullName).ToArray();
            Assert.Contains("src.txt", names);
            Assert.DoesNotContain(names, name => name.StartsWith("node_modules/", StringComparison.Ordinal));
            Assert.DoesNotContain(names, name => name.StartsWith("generated/", StringComparison.Ordinal));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void DirectoryEnumeratorDoesNotDescendIntoPrunedDirectories()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-enumeration-test-" + Guid.NewGuid().ToString("N"));
        var source = Path.Combine(root, "source");
        Directory.CreateDirectory(Path.Combine(source, "generated", "cache", "deep"));
        Directory.CreateDirectory(Path.Combine(source, "src"));
        File.WriteAllText(Path.Combine(source, "generated", "cache", "deep", "large.bin"), "ignored");
        File.WriteAllText(Path.Combine(source, "src", "main.zl"), "kept");
        var visitedDirectories = new List<string>();

        try
        {
            var files = ZipLangPathGuard.EnumerateFilesWithoutLinks(source, relative =>
            {
                visitedDirectories.Add(relative);
                return relative.Equals("generated", StringComparison.Ordinal);
            }).ToArray();

            Assert.Contains("generated", visitedDirectories);
            Assert.DoesNotContain("generated/cache", visitedDirectories);
            Assert.DoesNotContain(files, path => path.Contains($"{Path.DirectorySeparatorChar}generated{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
            Assert.Contains(files, path => path.EndsWith(Path.Combine("src", "main.zl"), StringComparison.Ordinal));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

}
