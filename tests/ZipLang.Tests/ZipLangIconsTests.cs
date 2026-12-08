using Xunit;

public sealed class ZipLangIconsTests
{
    [Fact]
    public void WorkspaceBrandingResolvesAvatarAndSvgIconPlaceholders()
    {
        var html = ZipLangIcons.ApplyToWorkspace(
            "<header><img src=\"{{avatar}}\">{{icon:dashboard}}{{icon:community}}{{icon:file}}</header>");

        Assert.Contains("data:image/svg+xml;base64,", html, StringComparison.Ordinal);
        Assert.Contains("<svg class=\"zl-icon\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("{{avatar}}", html, StringComparison.Ordinal);
        Assert.DoesNotContain("{{icon:", html, StringComparison.Ordinal);
    }
}
