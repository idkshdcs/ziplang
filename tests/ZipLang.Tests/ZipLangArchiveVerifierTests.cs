using System.IO.Compression;
using System.Text;
using System.Security.Cryptography;
using System.Text.Json;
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
    [InlineData("folder/file.txt:stream")]
    [InlineData("CON.txt")]
    [InlineData("folder./file.txt")]
    [InlineData("folder /file.txt")]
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

    [Theory]
    [InlineData("node", "node/child.txt")]
    [InlineData("node/child.txt", "node")]
    [InlineData("folder/", "folder")]
    [InlineData("folder", "folder/")]
    public void RejectsFileDirectoryPathCollisions(string first, string second)
    {
        var path = CreateArchive((first, "one"), (second, "two"));
        try { Assert.Throws<InvalidDataException>(() => ZipLangArchiveVerifier.Verify(path)); }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RejectsUnicodeNormalizationAliases()
    {
        var path = CreateArchive(("caf\u00e9.txt", "one"), ("cafe\u0301.txt", "two"));
        try { Assert.Throws<InvalidDataException>(() => ZipLangArchiveVerifier.Verify(path)); }
        finally { File.Delete(path); }
    }

    [Fact]
    public void VerifiesVersionTwoManifestProducerMetadata()
    {
        var path = CreateManifestArchive(("src/app.txt", "payload"), ("README.md", "docs"), schemaVersion: 2);
        try
        {
            var result = ZipLangArchiveVerifier.Verify(path, requireManifest: true);
            Assert.True(result.ManifestVerified);
            Assert.Equal(2, result.HashedEntryCount);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RejectsInvalidVersionTwoManifestProducerMetadata()
    {
        var path = CreateManifestArchive(("src/app.txt", "payload"), ("README.md", "docs"),
            schemaVersion: 2, product: "Other");
        try
        {
            var error = Assert.Throws<InvalidDataException>(() =>
                ZipLangArchiveVerifier.Verify(path, requireManifest: true));
            Assert.Contains("producer metadata", error.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RejectsUnixSymbolicLinkEntries()
    {
        var path = CreateArchiveWithAttributes("link", "target", 0xA000 << 16);
        try { Assert.Throws<InvalidDataException>(() => ZipLangArchiveVerifier.Verify(path)); }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RejectsWindowsReparsePointEntries()
    {
        var path = CreateArchiveWithAttributes("linked.txt", "target", (int)FileAttributes.ReparsePoint);
        try { Assert.Throws<InvalidDataException>(() => ZipLangArchiveVerifier.Verify(path)); }
        finally { File.Delete(path); }
    }

    [Fact]
    public void VerifiesSha256ManifestAndReportsHashedFiles()
    {
        var content = "verified payload";
        var path = CreateManifestArchive(("src/app.txt", content), ("README.md", "docs"));
        try
        {
            var result = ZipLangArchiveVerifier.Verify(path, requireManifest: true);
            Assert.True(result.ManifestVerified);
            Assert.Equal(2, result.HashedEntryCount);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RejectsContentThatDoesNotMatchSha256Manifest()
    {
        var path = CreateManifestArchive(("src/app.txt", "actual content"), ("README.md", "docs"),
            manifestContentOverride: "tampered");
        try
        {
            var error = Assert.Throws<InvalidDataException>(() =>
                ZipLangArchiveVerifier.Verify(path, requireManifest: true));
            Assert.Contains("SHA-256 integrity check failed", error.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void StrictVerificationRejectsLegacyArchiveWithoutManifest()
    {
        var path = CreateArchive(("README.md", "legacy"));
        try
        {
            Assert.Throws<InvalidDataException>(() =>
                ZipLangArchiveVerifier.Verify(path, requireManifest: true));
        }
        finally { File.Delete(path); }
    }

    private static string CreateManifestArchive(
        (string Name, string Content) first,
        (string Name, string Content) second,
        string? manifestContentOverride = null,
        int schemaVersion = 1,
        string product = "ZipLang",
        string productVersion = "0.3.1")
    {
        var path = Path.Combine(Path.GetTempPath(), $"ziplang-manifest-{Guid.NewGuid():N}.zip");
        var files = new[] { first, second };
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, content) in files)
        {
            var entry = archive.CreateEntry(name);
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write(content);
        }

        var manifestEntries = files.Select(file => new
        {
            Path = file.Name,
            Length = Encoding.UTF8.GetByteCount(file.Content),
            Sha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                file.Name == first.Name && manifestContentOverride is not null ? manifestContentOverride : file.Content))).ToLowerInvariant()
        }).ToArray();
        var manifest = schemaVersion == 1
            ? JsonSerializer.Serialize(new { SchemaVersion = 1, Algorithm = "SHA-256", Entries = manifestEntries })
            : JsonSerializer.Serialize(new { SchemaVersion = 2, Algorithm = "SHA-256", Product = product, ProductVersion = productVersion, Entries = manifestEntries });
        var manifestEntry = archive.CreateEntry(ZipLangArchiveVerifier.ManifestPath);
        using (var writer = new StreamWriter(manifestEntry.Open(), new UTF8Encoding(false)))
            writer.Write(manifest);
        return path;
    }

    private static string CreateArchiveWithAttributes(string name, string content, int attributes)
    {
        var path = Path.Combine(Path.GetTempPath(), $"ziplang-verify-attributes-{Guid.NewGuid():N}.zip");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        var entry = archive.CreateEntry(name);
        entry.ExternalAttributes = attributes;
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
        return path;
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
