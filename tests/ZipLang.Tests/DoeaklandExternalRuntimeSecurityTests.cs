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


    [Fact]
    public void ChildRuntimeEnvironmentAllowsOnlyDocumentedRuntimeVariables()
    {
        var filtered = DoeaklandExternalRuntime.FilterRuntimeEnvironment(
            new Dictionary<string, string?>
            {
                ["PATH"] = "/usr/bin",
                ["JAVA_HOME"] = "/opt/java",
                ["GOPATH"] = "/home/test/go",
                ["SDKROOT"] = "/sdk",
                ["DOTNET_ROOT"] = "/opt/dotnet",
                ["LD_PRELOAD"] = "/tmp/evil.so",
                ["DYLD_INSERT_LIBRARIES"] = "/tmp/evil.dylib",
                ["BASH_ENV"] = "/tmp/evil.sh",
                ["DOTNET_STARTUP_HOOKS"] = "/tmp/evil.dll",
                ["RUBYOPT"] = "-r/tmp/evil.rb",
                ["PERL5OPT"] = "-M/tmp/evil.pm",
                [""] = "invalid-key",
                ["NULL_VALUE"] = null
            });

        Assert.Equal("/usr/bin", filtered["PATH"]);
        Assert.Equal("/opt/java", filtered["JAVA_HOME"]);
        Assert.Equal("/home/test/go", filtered["GOPATH"]);
        Assert.Equal("/sdk", filtered["SDKROOT"]);
        Assert.Equal("/opt/dotnet", filtered["DOTNET_ROOT"]);
        Assert.DoesNotContain("LD_PRELOAD", filtered.Keys);
        Assert.DoesNotContain("DYLD_INSERT_LIBRARIES", filtered.Keys);
        Assert.DoesNotContain("BASH_ENV", filtered.Keys);
        Assert.DoesNotContain("DOTNET_STARTUP_HOOKS", filtered.Keys);
        Assert.DoesNotContain("RUBYOPT", filtered.Keys);
        Assert.DoesNotContain("PERL5OPT", filtered.Keys);
        Assert.DoesNotContain("", filtered.Keys);
        Assert.DoesNotContain("NULL_VALUE", filtered.Keys);
    }

    [Fact]
    public void ChildRuntimeEnvironmentUsesPlatformAppropriateKeyComparison()
    {
        var filtered = DoeaklandExternalRuntime.FilterRuntimeEnvironment(
            new Dictionary<string, string?> { ["path"] = "/usr/bin" });

        if (OperatingSystem.IsWindows())
            Assert.Equal("/usr/bin", filtered["PATH"]);
        else
            Assert.DoesNotContain("PATH", filtered.Keys);
    }

    [Fact]
    public void GoRuntimeGetsOfflineDefaultsWithoutInheritingGoInjectionVariables()
    {
        var environment = DoeaklandExternalRuntime.BuildRuntimeEnvironment(
            "go",
            new Dictionary<string, string?>
            {
                ["PATH"] = "/usr/bin",
                ["GOTOOLCHAIN"] = "auto",
                ["GOPROXY"] = "https://proxy.attacker.invalid",
                ["GOSUMDB"] = "sum.golang.org",
                ["GOFLAGS"] = "-overlay=/tmp/overlay.json"
            });

        Assert.Equal("local", environment["GOTOOLCHAIN"]);
        Assert.Equal("off", environment["GOPROXY"]);
        Assert.Equal("off", environment["GOSUMDB"]);
        Assert.DoesNotContain("GOFLAGS", environment.Keys);
    }

    [Fact]
    public void PythonRuntimeGetsUtf8DefaultsWithoutInheritingPythonInjectionVariables()
    {
        var environment = DoeaklandExternalRuntime.BuildRuntimeEnvironment(
            "python3",
            new Dictionary<string, string?>
            {
                ["PATH"] = "/usr/bin",
                ["PYTHONPATH"] = "/tmp/attacker",
                ["PYTHONHOME"] = "/tmp/attacker-home",
                ["PYTHONSTARTUP"] = "/tmp/attacker.py",
                ["PYTHONINSPECT"] = "1"
            });

        Assert.Equal("utf-8", environment["PYTHONIOENCODING"]);
        Assert.Equal("1", environment["PYTHONUTF8"]);
        Assert.DoesNotContain("PYTHONPATH", environment.Keys);
        Assert.DoesNotContain("PYTHONHOME", environment.Keys);
        Assert.DoesNotContain("PYTHONSTARTUP", environment.Keys);
        Assert.DoesNotContain("PYTHONINSPECT", environment.Keys);
    }
    [Fact]
    public void LaunchedChildProcessCannotReadParentCredentialVariables()
    {
        var inherited = Environment.GetEnvironmentVariables()
            .Cast<System.Collections.DictionaryEntry>()
            .ToDictionary(
                entry => Convert.ToString(entry.Key)!,
                entry => Convert.ToString(entry.Value),
                OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        inherited["GITHUB_TOKEN"] = "ziplang-integration-test-secret";
        inherited["AWS_SECRET_ACCESS_KEY"] = "ziplang-aws-test-secret";

        var environment = DoeaklandExternalRuntime.BuildRuntimeEnvironment(
            "security-probe",
            inherited.Select(pair => new KeyValuePair<string, string?>(pair.Key, pair.Value)));

        var startInfo = new System.Diagnostics.ProcessStartInfo
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        if (OperatingSystem.IsWindows())
        {
            startInfo.FileName = Environment.GetEnvironmentVariable("COMSPEC")
                ?? System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.System),
                    "cmd.exe");
            startInfo.ArgumentList.Add("/d");
            startInfo.ArgumentList.Add("/c");
            startInfo.ArgumentList.Add("if defined GITHUB_TOKEN (echo LEAKED) else if defined AWS_SECRET_ACCESS_KEY (echo LEAKED) else (echo CLEAN)");
        }
        else
        {
            startInfo.FileName = "/bin/sh";
            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add(
                "if [ \"${GITHUB_TOKEN+x}${AWS_SECRET_ACCESS_KEY+x}\" = xx ]; then printf LEAKED; else printf CLEAN; fi");
        }

        startInfo.Environment.Clear();
        foreach (var pair in environment)
            startInfo.Environment[pair.Key] = pair.Value;

        using var process = System.Diagnostics.Process.Start(startInfo);
        Assert.NotNull(process);

        try
        {
            var outputTask = process!.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();
            Assert.True(process.WaitForExit(5000), "The environment probe child process timed out.");
            var output = outputTask.GetAwaiter().GetResult().Trim();
            var error = errorTask.GetAwaiter().GetResult();

            Assert.True(process.ExitCode == 0, $"Child process failed: {error}");
            Assert.Equal("CLEAN", output);
        }
        finally
        {
            if (!process!.HasExited)
                process.Kill(entireProcessTree: true);
        }
    }
    [Fact]
    public void DoeaklandCliReceivesNonSecretConfigurationButNotLicenseOrAdminTokens()
    {
        var environment = DoeaklandExternalRuntime.BuildDoeaklandCliEnvironment(
            new Dictionary<string, string?>
            {
                ["PATH"] = "/usr/bin",
                ["PRODUCT_KEY_ISSUER_URL"] = "https://issuer.example.invalid",
                ["DOEAKLAND_LICENSE_ISSUER_URL"] = "https://license-issuer.example.invalid",
                ["DOEAKLAND_LICENSE_PUBLIC_KEY"] = "public-verification-key",
                ["DOEAKLAND_REGISTRY_PATH"] = "/workspace/registry/languages.json",
                ["DOEAKLAND_LICENSE_TOKEN"] = "license-secret",
                ["PRODUCT_KEY_ISSUER_ADMIN_TOKEN"] = "admin-secret",
                ["GITHUB_TOKEN"] = "github-secret"
            });

        Assert.Equal("https://issuer.example.invalid", environment["PRODUCT_KEY_ISSUER_URL"]);
        Assert.Equal("https://license-issuer.example.invalid", environment["DOEAKLAND_LICENSE_ISSUER_URL"]);
        Assert.Equal("public-verification-key", environment["DOEAKLAND_LICENSE_PUBLIC_KEY"]);
        Assert.Equal("/workspace/registry/languages.json", environment["DOEAKLAND_REGISTRY_PATH"]);
        Assert.DoesNotContain("DOEAKLAND_LICENSE_TOKEN", environment.Keys);
        Assert.DoesNotContain("PRODUCT_KEY_ISSUER_ADMIN_TOKEN", environment.Keys);
        Assert.DoesNotContain("GITHUB_TOKEN", environment.Keys);
    }

}
