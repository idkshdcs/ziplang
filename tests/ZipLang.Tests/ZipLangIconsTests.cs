using System.Text;
using Xunit;

public sealed class ZipLangIconsTests
{
    [Fact]
    public void WorkspaceBrandingResolvesAvatarAndSvgIconPlaceholders()
    {
        var html = ZipLangIcons.ApplyToWorkspace(
            "<header><img src=\"{{avatar}}\">{{icon:dashboard}}{{icon:community}}{{icon:file}}</header>");

        Assert.Contains("data:image/svg+xml;base64,", html);
        Assert.Contains("<svg class=\"zl-icon\"", html);
        Assert.DoesNotContain("{{avatar}}", html);
        Assert.DoesNotContain("{{icon:", html);

        var encodedAvatar = html.Split("data:image/svg+xml;base64,", StringSplitOptions.None)[1].Split('"')[0];
        var avatarSvg = Encoding.UTF8.GetString(Convert.FromBase64String(encodedAvatar));
        Assert.DoesNotContain("<text", avatarSvg, StringComparison.OrdinalIgnoreCase);
    }
}
