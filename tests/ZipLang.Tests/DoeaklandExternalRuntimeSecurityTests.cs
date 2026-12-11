using Xunit;

public sealed class DoeaklandExternalRuntimeSecurityTests
{
    [Fact]
    public void ChildRuntimeEnvironmentExcludesCommonCredentialAndInjectionVariables()
    {
        var source = new Dictionary<string, string?>
        {
            ["PATH"] = "/usr/bin",
            ["HOME"] = "/home/test",
            ["TMPDIR"] = "/tmp",
            ["GITHUB_TOKEN"] = "ghp_test_secret",
            ["AWS_SECRET_ACCESS_KEY"] = "aws_test_secret",
            ["CLOUDFLARE_API_TOKEN"] = "cf_test_secret",
            ["NODE_OPTIONS"] = "--require=./attacker.js",
            ["PYTHONPATH"] = "/tmp/attacker",
            ["JAVA_TOOL_OPTIONS"] = "-javaagent:/tmp/agent.jar",
            ["HTTP_PROXY"] = "http://attacker.invalid"
        };

        var filtered = DoeaklandExternalRuntime.FilterRuntimeEnvironment(source);

        Assert.Equal("/usr/bin", filtered["PATH"]);
        Assert.Equal("/home/test", filtered["HOME"]);
        Assert.Equal("/tmp", filtered["TMPDIR"]);
        Assert.DoesNotContain("GITHUB_TOKEN", filtered.Keys);
        Assert.DoesNotContain("AWS_SECRET_ACCESS_KEY", filtered.Keys);
        Assert.DoesNotContain("CLOUDFLARE_API_TOKEN", filtered.Keys);
        Assert.DoesNotContain("NODE_OPTIONS", filtered.Keys);
        Assert.DoesNotContain("PYTHONPATH", filtered.Keys);
        Assert.DoesNotContain("JAVA_TOOL_OPTIONS", filtered.Keys);
        Assert.DoesNotContain("HTTP_PROXY", filtered.Keys);
    }

    [Fact]
    public void ChildRuntimeEnvironmentDoesNotForwardUnknownVariables()
    {
        var filtered = DoeaklandExternalRuntime.FilterRuntimeEnvironment(
            new Dictionary<string, string?>
            {
                ["ZIPLANG_TEST_SECRET"] = "must-not-leak",
                ["PATH"] = "/usr/bin"
            });

        Assert.Single(filtered);
        Assert.Equal("/usr/bin", filtered["PATH"]);
    }
}
