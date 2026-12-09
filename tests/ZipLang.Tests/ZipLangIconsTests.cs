using System.Text;
using Xunit;

public sealed class ZipLangIconsTests
{
    [Fact]
    public void WorkspaceBrandingResolvesAvatarAndSvgIconPlaceholders()
    {
        const string template = "<header><img src=\"{{avatar}}\">{{icon:dashboard}}{{icon:community}}{{icon:file}}</header>";

        var html = ZipLangIcons.ApplyToWorkspace(template);

        Assert.Contains("data:image/svg+xml;base64,", html);
        Assert.Contains("<svg class=\"zl-icon\"", html);
        Assert.DoesNotContain("{{avatar}}", html);
        Assert.DoesNotContain("{{icon:", html);

        var encodedAvatar = html.Split("data:image/svg+xml;base64,", StringSplitOptions.None)[1].Split('"')[0];
        var avatarSvg = Encoding.UTF8.GetString(Convert.FromBase64String(encodedAvatar));
        Assert.DoesNotContain("<text", avatarSvg, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void WorkspaceBrandingCachesAvatarAndLeavesUnknownPlaceholdersUntouched()
    {
        const string template = "{{avatar}}|{{avatar}}|{{icon:unknown}}";

        var html = ZipLangIcons.ApplyToWorkspace(template);
        var avatar = html.Split('|');

        Assert.Equal(3, avatar.Length);
        Assert.Equal(avatar[0], avatar[1]);
        Assert.Equal("{{icon:unknown}}", avatar[2]);
    }

    [Fact]
    public void WorkspaceHtmlIsLoadedFromEmbeddedAsset()
    {
        var html = WorkspaceAssets.Html;

        Assert.Contains("<!doctype html>", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("{{avatar}}", html);
        Assert.Contains("{{icon:dashboard}}", html);
        Assert.Contains("id=\"files\"", html);
    }

    [Fact]
    public void WorkspaceBrandingRejectsNullHtml()
    {
        Assert.Throws<ArgumentNullException>(() => ZipLangIcons.ApplyToWorkspace(null!));
    }
}