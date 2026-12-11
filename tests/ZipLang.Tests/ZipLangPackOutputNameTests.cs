using Xunit;

public sealed class ZipLangPackOutputNameTests
{
    [Theory]
    [InlineData("../outside.zip")]
    [InlineData("folder/outside.zip")]
    [InlineData(@"folder\outside.zip")]
    [InlineData("/tmp/outside.zip")]
    [InlineData(@"C:\outside.zip")]
    [InlineData("file.zip:stream")]
    [InlineData("CON.zip")]
    [InlineData("name.")]
    [InlineData("name ")]
    public void RejectsPathTraversalAndNonPortablePackNames(string name)
    {
        var error = Record.Exception(() => ZipLangPacker.ValidatePackOutputName(name));
        Assert.NotNull(error);
        Assert.True(error is InvalidDataException or ArgumentException, error.ToString());
    }

    [Theory]
    [InlineData("Project")]
    [InlineData("My Project")]
    [InlineData("Project-2026.zip")]
    [InlineData("café.zip")]
    public void AcceptsPortableSingleFileNames(string name)
    {
        Assert.Equal(name, ZipLangPacker.ValidatePackOutputName(name));
    }
}
