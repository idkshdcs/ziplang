using System.IO.Compression;
using System.Text;
using Xunit;

public sealed class ZipLangArchiveVerifierTests
{
    [Fact]
    public void VerifiesReadableArchiveAndReportsEntryTotals()
    {
        var path = CreateArchive(("README.md", "hello"), ("src/main.txt", "world!"));
        try
        {
            var result = ZipLangArchiveVerifier.Verify(path);
            Assert.Equal(2, result.EntryCount);
            Assert.Equal(11, result.UncompressedBytes);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void VerifiesUnicodeNamesEmptyFilesAndDirectoryEntries()
    {
        var path = CreateArchive(("資料/你好.txt", "Xin chào 👋"), ("empty.txt", ""), ("empty-folder/", ""));
        try
        {
            var result = ZipLangArchiveVerifier.Verify(path);
            Assert.Equal(3, result.EntryCount);
            Assert.Equal(Encoding.UTF8.GetByteCount("Xin chào 👋"), result.UncompressedBytes);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ReadsEntriesLargerThanItsInternalBuffer()
    {
        var content = string.Concat(Enumerable.Repeat("ZipLang-đóng-gói-🚀\n", 20_000));
        var path = CreateArchive(("large/data.txt", content));
        try
        {
            var result = ZipLangArchiveVerifier.Verify(path);
            Assert.Equal(1, result.EntryCount);
            Assert.Equal(Encoding.UTF8.GetByteCount(content), result.UncompressedBytes);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("/rooted.txt")]
    [InlineData("C:/outside.txt")]
    [InlineData("folder/../../outside.txt")]
    public void RejectsUnsafeEntryPaths(string entryName)
    {
        var path = CreateArchive((entryName, "unsafe"));
        try { Assert.Throws<InvalidDataException>(() => ZipLangArchiveVerifier.Verify(path)); }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RejectsDuplicateEntryNamesCaseInsensitively()
    {
        var path = CreateArchive(("Readme.txt", "one"), ("README.TXT", "two"));
        try { Assert.Throws<InvalidDataException>(() => ZipLangArchiveVerifier.Verify(path)); }
        finally { File.Delete(path); }
    }

    private static string CreateArchive(params (string Name, string Content)[] entries)
    {
        var path = Path.Combine(Path.GetTempPath(), $"ziplang-verify-{Guid.NewGuid():N}.zip");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, content) in entries)
        {
            var entry = archive.CreateEntry(name);
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write(content);
        }
        return path;
    }
}
