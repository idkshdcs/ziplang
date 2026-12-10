using Xunit;

public sealed class ZipLangV03RuntimeTests
{
    [Fact]
    public void DetectsTypedRuntimeSourceWithoutMisclassifyingLegacyProject()
    {
        Assert.True(ZipLangV03Runtime.IsV03Source("age-ru: number = 18\ninput(age-ru)"));
        Assert.True(ZipLangV03Runtime.IsV03Source("calcutol:nodejs(\"console.log('hi')\")"));
        Assert.True(ZipLangV03Runtime.IsV03Source("input(\"hello\")"));
        Assert.False(ZipLangV03Runtime.IsV03Source("namezip = \"LegacyProject\"\ntext \"hello\""));
    }

    [Fact]
    public void InputWritesToConsole()
    {
        var output = new StringWriter();
        new ZipLangV03Runtime().Execute("input(\"hello\")", output: output);
        Assert.Equal("hello" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void StringLiteralDecodesCommonEscapes()
    {
        var output = new StringWriter();
        new ZipLangV03Runtime().Execute("""input("first\n\"second\"")""", output: output);
        Assert.Equal("first\n" + "\"second\"" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void OutputPromptsAndReturnsEnteredValue()
    {
        var output = new StringWriter();
        var input = new StringReader("Ada\n");
        new ZipLangV03Runtime().Execute("name-ru: string = output(\"Name: \")\ninput(name-ru)", input, output);
        Assert.Equal("Name: Ada" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void ReassignmentUpdatesExistingVariable()
    {
        var output = new StringWriter();
        var source = "name-ru: string = \"Ada\"\\nname-ru = \"Grace\"\\ninput(name-ru)";
        new ZipLangV03Runtime().Execute(source, output: output);
        Assert.Equal("Grace" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void ReassignmentRejectsValueOfDifferentType()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            new ZipLangV03Runtime().Execute("count-ru: number = 1\\ncount-ru = \"two\""));
        Assert.Contains("expects number", error.Message);
    }

    [Fact]
    public void ReassignmentBeforeDeclarationIsRejectedBySemanticAnalysis()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            new ZipLangV03Runtime().Execute("count-ru = 2\\ncount-ru: number = 1"));
        Assert.Contains("406-zipland", error.Message);
    }

    [Fact]
    public void ReAndRitChooseOneBranch()
    {
        var output = new StringWriter();
        var source = "score-ru: number = 5\nre(score-ru > 10) { input(\"high\") }\nrit { input(\"low\") }";
        new ZipLangV03Runtime().Execute(source, output: output);
        Assert.Equal("low" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void RepRunsInclusiveRiotRange()
    {
        var output = new StringWriter();
        var source = "rep { input(\"again\") }:} riot 1 -> 3";
        new ZipLangV03Runtime().Execute(source, output: output);
        Assert.Equal(string.Concat(Enumerable.Repeat("again" + Environment.NewLine, 3)), output.ToString());
    }

    [Fact]
    public void EqualsIsEqualityInsideCondition()
    {
        var output = new StringWriter();
        var source = "answer-ru: number = 42\nre(answer-ru = 42) { input(\"yes\") }";
        new ZipLangV03Runtime().Execute(source, output: output);
        Assert.Equal("yes" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void RejectsUnsuffixedVariableReference()
    {
        var runtime = new ZipLangV03Runtime();
        var error = Assert.Throws<InvalidOperationException>(() => runtime.Execute("value-ru = 1\ninput(value)"));
        Assert.Contains("404-zipland", error.Message);
    }

    [Fact]
    public void RejectsUseBeforeDeclarationBeforeRunning()
    {
        var runtime = new ZipLangV03Runtime();
        var error = Assert.Throws<InvalidOperationException>(() =>
            runtime.Execute("input(value-ru)\nvalue-ru = 1"));
        Assert.Contains("406-zipland", error.Message);
    }
    [Fact]
    public void RuntimeDiagnosticsIncludeSourceFileAndLocation()
    {
        var runtime = new ZipLangV03Runtime();
        var error = Assert.Throws<InvalidOperationException>(() =>
            runtime.Execute("input(missing-ru)", fileName: "sample.zl"));
        Assert.Contains("sample.zl:1:", error.Message);
        Assert.Contains("406-zipland", error.Message);
    }


    [Fact]
    public void RepSupportsIndentedMultilineBlocks()
    {
        var output = new StringWriter();
        var source = "rep {\n    input(\"loop\")\n}:} riot 1 -> 2";
        new ZipLangV03Runtime().Execute(source, output: output);
        Assert.Equal(string.Concat(Enumerable.Repeat("loop" + Environment.NewLine, 2)), output.ToString());
    }

    [Fact]
    public void ReAndRitSupportIndentedMultilineBlocks()
    {
        var output = new StringWriter();
        var source = "score-ru: number = 2\nre(score-ru > 5) {\n    input(\"high\")\n}\nrit {\n    input(\"low\")\n}";
        new ZipLangV03Runtime().Execute(source, output: output);
        Assert.Equal("low" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void RuntimeHonorsCancellationAtStatementBoundary()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() =>
            new ZipLangV03Runtime().Execute("input(\"not reached\")", cancellationToken: cancellation.Token));
    }

    [Fact]
    public void RepRunsSingleValueAtIntegerMaximumWithoutOverflow()
    {
        var output = new StringWriter();
        new ZipLangV03Runtime().Execute(
            "rep { input(\"once\") }:} riot 2147483647 -> 2147483647",
            output: output);
        Assert.Equal("once" + Environment.NewLine, output.ToString());
    }


    [Fact]
    public void RuLoadsLocalModuleOnlyOnce()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-ru-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "module.zl"), "input(\"module loaded\")");
            var output = new StringWriter();
            new ZipLangV03Runtime().Execute(
                "ru(\"module.zl\")\nru(\"module.zl\")",
                output: output,
                fileName: Path.Combine(root, "main.zl"));
            Assert.Equal("module loaded" + Environment.NewLine, output.ToString());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void RuResolvesNestedModulesRelativeToTheirParentModule()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-ru-nested-" + Guid.NewGuid().ToString("N"));
        var nested = Path.Combine(root, "modules");
        Directory.CreateDirectory(nested);
        try
        {
            File.WriteAllText(Path.Combine(nested, "first.zl"), "ru(\"second.zl\")");
            File.WriteAllText(Path.Combine(nested, "second.zl"), "input(\"nested module\")");
            var output = new StringWriter();
            new ZipLangV03Runtime().Execute(
                "ru(\"modules/first.zl\")",
                output: output,
                fileName: Path.Combine(root, "main.zl"));
            Assert.Equal("nested module" + Environment.NewLine, output.ToString());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void RuRejectsPathsOutsideProjectRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-ru-guard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var error = Assert.Throws<InvalidOperationException>(() =>
                new ZipLangV03Runtime().Execute(
                    "ru(\"../outside.zl\")",
                    output: new StringWriter(),
                    fileName: Path.Combine(root, "main.zl")));
            Assert.Contains("escapes", error.Message);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void RuRejectsModuleCycles()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-ru-cycle-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "a.zl"), "ru(\"b.zl\")");
            File.WriteAllText(Path.Combine(root, "b.zl"), "ru(\"a.zl\")");
            var error = Assert.Throws<InvalidOperationException>(() =>
                new ZipLangV03Runtime().Execute(
                    "ru(\"a.zl\")",
                    output: new StringWriter(),
                    fileName: Path.Combine(root, "main.zl")));
            Assert.Contains("cycle", error.Message);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void RuRejectsNonZipLangModuleExtensions()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-ru-extension-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "module.txt"), "input(\"not loaded\")");
            Assert.Throws<InvalidOperationException>(() =>
                new ZipLangV03Runtime().Execute(
                    "ru(\"module.txt\")",
                    output: new StringWriter(),
                    fileName: Path.Combine(root, "main.zl")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }


    [Fact]
    public void RuRejectsAbsoluteModulePaths()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-ru-absolute-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var module = Path.Combine(root, "module.zl");
        File.WriteAllText(module, "input(\"not loaded\")");
        try
        {
            Assert.Throws<InvalidOperationException>(() =>
                new ZipLangV03Runtime().Execute(
                    $"ru(\"{module.Replace("\\", "\\\\")}\")",
                    output: new StringWriter(),
                    fileName: Path.Combine(root, "main.zl")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void RuRejectsOversizedModuleSources()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-ru-size-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "large.zl"), new string('x', 2 * 1024 * 1024 + 1));
            var error = Assert.Throws<InvalidOperationException>(() =>
                new ZipLangV03Runtime().Execute(
                    "ru(\"large.zl\")",
                    output: new StringWriter(),
                    fileName: Path.Combine(root, "main.zl")));
            Assert.Contains("2 MiB", error.Message);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }


    [Fact]
    public void RuCanLoadAnInstalledPackageModuleByProjectRelativePath()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-ru-package-" + Guid.NewGuid().ToString("N"));
        var packageSource = Path.Combine(root, "packages", "demo", "src");
        Directory.CreateDirectory(packageSource);
        try
        {
            File.WriteAllText(Path.Combine(packageSource, "main.zl"), "input(\"package module\")");
            var output = new StringWriter();
            new ZipLangV03Runtime().Execute(
                "ru(\"packages/demo/src/main.zl\")",
                output: output,
                fileName: Path.Combine(root, "main.zl"));
            Assert.Equal("package module" + Environment.NewLine, output.ToString());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }


    [Fact]
    public void ExplicitNumberTypeRuns()
    {
        var output = new StringWriter();
        var source = """
            age-ru: number = 18
            input(age-ru)
            """;
        new ZipLangV03Runtime().Execute(source, output: output);
        Assert.Equal("18" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void ExplicitStringTypeRuns()
    {
        var output = new StringWriter();
        var source = """
            name-ru: string = "Ada"
            input(name-ru)
            """;
        new ZipLangV03Runtime().Execute(source, output: output);
        Assert.Equal("Ada" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void ExplicitBooleanTypeRuns()
    {
        var output = new StringWriter();
        var source = """
            active-ru: boolean = true
            re(active-ru = true) { input("yes") }
            """;
        new ZipLangV03Runtime().Execute(source, output: output);
        Assert.Equal("yes" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void RejectsVariableDeclarationWithoutExplicitType()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            new ZipLangV03Runtime().Execute("age-ru = 18"));
        Assert.Contains("407-zipland", error.Message);
    }

    [Fact]
    public void RejectsValueThatDoesNotMatchDeclaredType()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            new ZipLangV03Runtime().Execute("age-ru: number = \"eighteen\""));
        Assert.Contains("expects number", error.Message);
    }

    [Fact]
    public void CalcutolPythonExecutesThroughLocalPythonRuntime()
    {
        var output = new StringWriter();
        var source = """calcutol:python("print('hello from Python')")""";
        ExecutePythonWithRegistry(source, output);
        Assert.Equal("hello from Python" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void CalcutolPythonReportsNonZeroExitAndStandardError()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            ExecutePythonWithRegistry(
                """calcutol:python("import sys; print('failure', file=sys.stderr); sys.exit(7)")""",
                new StringWriter()));
        Assert.Contains("code 7", error.Message);
        Assert.Contains("failure", error.Message);
    }

    [Fact]
    public void CalcutolPythonStopsWhenOutputExceedsLimit()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            ExecutePythonWithRegistry(
                """calcutol:python("print('x' * 1048577)")""",
                new StringWriter()));
        Assert.Contains("1 MiB", error.Message);
    }

    [Fact]
    public void CalcutolPythonEnforcesOutputLimitInUtf8Bytes()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            ExecutePythonWithRegistry(
                """calcutol:python("print('é' * 600000)")""",
                new StringWriter()));
        Assert.Contains("UTF-8", error.Message);
    }

    [Fact]
    public void CalcutolPythonHonorsCancellation()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));
        Assert.ThrowsAny<OperationCanceledException>(() =>
            ExecutePythonWithRegistry(
                """calcutol:python("import time; time.sleep(10)")""",
                new StringWriter(),
                cancellation.Token));
    }


    [Fact]
    public void RegistryVerificationRejectsIncompleteDoeaklandRelease()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-doeakland-verify-" + Guid.NewGuid().ToString("N"));
        var registryDirectory = Path.Combine(root, ".doeakland", "registry");
        Directory.CreateDirectory(registryDirectory);
        try
        {
            File.WriteAllText(Path.Combine(registryDirectory, "languages.json"), CreateDoeaklandRegistry());
            var error = Assert.Throws<InvalidDataException>(() =>
                DoeaklandExternalRuntime.VerifyRegistry(root));
            Assert.Contains("exactly the six supported", error.Message);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void CalcutolRejectsUnknownLanguageDuringValidation()
    {
        var error = Assert.Throws<ZipLangParseException>(() =>
            ZipLangV03Runtime.Validate("""calcutol:rust("println!(\"not supported\")")"""));
        Assert.Contains("Unsupported calcutol language 'rust'", error.Message);
    }

    [Fact]
    public void CalcutolPythonReadsDoeaklandRegistryFromProject()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-doeakland-" + Guid.NewGuid().ToString("N"));
        var registryDirectory = Path.Combine(root, ".doeakland", "registry");
        Directory.CreateDirectory(registryDirectory);
        try
        {
            File.WriteAllText(Path.Combine(registryDirectory, "languages.json"), CreateDoeaklandRegistry(timeoutSeconds: 1));
            var error = Assert.Throws<TimeoutException>(() =>
                new ZipLangV03Runtime().Execute(
                    """calcutol:python("import time; time.sleep(5)")""",
                    output: new StringWriter(),
                    fileName: Path.Combine(root, "main.zl")));
            Assert.Contains("1-second", error.Message);
            Assert.Contains("https://github.com/python/cpython/tree/main", error.Message);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void CalcutolPythonRejectsUnsafeDoeaklandRegistryPolicy()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-doeakland-invalid-" + Guid.NewGuid().ToString("N"));
        var registryDirectory = Path.Combine(root, ".doeakland", "registry");
        Directory.CreateDirectory(registryDirectory);
        try
        {
            File.WriteAllText(Path.Combine(registryDirectory, "languages.json"), CreateDoeaklandRegistry(shell: true));
            var error = Assert.Throws<InvalidDataException>(() =>
                new ZipLangV03Runtime().Execute(
                    """calcutol:python("print('must not run')")""",
                    output: new StringWriter(),
                    fileName: Path.Combine(root, "main.zl")));
            Assert.Contains("execution policy", error.Message);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void CalcutolRejectsOutdatedDoeaklandReleaseVersion()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-doeakland-old-" + Guid.NewGuid().ToString("N"));
        var registryDirectory = Path.Combine(root, ".doeakland", "registry");
        Directory.CreateDirectory(registryDirectory);
        try
        {
            var registry = CreateDoeaklandRegistry().Replace("\"version\": \"0.202\"", "\"version\": \"0.201\"", StringComparison.Ordinal);
            File.WriteAllText(Path.Combine(registryDirectory, "languages.json"), registry);
            var error = Assert.Throws<InvalidDataException>(() =>
                new ZipLangV03Runtime().Execute(
                    """calcutol:python("print('must not run')")""",
                    output: new StringWriter(),
                    fileName: Path.Combine(root, "main.zl")));
            Assert.Contains("registry format", error.Message);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void CalcutolRejectsChangedResourceLimits()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-doeakland-limits-" + Guid.NewGuid().ToString("N"));
        var registryDirectory = Path.Combine(root, ".doeakland", "registry");
        Directory.CreateDirectory(registryDirectory);
        try
        {
            var registry = CreateDoeaklandRegistry().Replace(
                "\"maxOutputBytesPerStream\": 1048576", "\"maxOutputBytesPerStream\": 2048", StringComparison.Ordinal);
            File.WriteAllText(Path.Combine(registryDirectory, "languages.json"), registry);
            var error = Assert.Throws<InvalidDataException>(() =>
                new ZipLangV03Runtime().Execute(
                    """calcutol:python("print('must not run')")""",
                    output: new StringWriter(),
                    fileName: Path.Combine(root, "main.zl")));
            Assert.Contains("resource and encoding contract", error.Message);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void CalcutolRejectsChangedSourceTransport()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-doeakland-transport-" + Guid.NewGuid().ToString("N"));
        var registryDirectory = Path.Combine(root, ".doeakland", "registry");
        Directory.CreateDirectory(registryDirectory);
        try
        {
            var registry = CreateDoeaklandRegistry().Replace(
                "\"sourceTransport\": \"argument\"", "\"sourceTransport\": \"temporary-file\"", StringComparison.Ordinal);
            File.WriteAllText(Path.Combine(registryDirectory, "languages.json"), registry);
            var error = Assert.Throws<InvalidDataException>(() =>
                new ZipLangV03Runtime().Execute(
                    """calcutol:python("print('must not run')")""",
                    output: new StringWriter(),
                    fileName: Path.Combine(root, "main.zl")));
            Assert.Contains("source transport contract", error.Message);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void CalcutolRejectsExperimentalAdapterStatus()
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-doeakland-status-" + Guid.NewGuid().ToString("N"));
        var registryDirectory = Path.Combine(root, ".doeakland", "registry");
        Directory.CreateDirectory(registryDirectory);
        try
        {
            var registry = CreateDoeaklandRegistry().Replace("\"status\": \"supported\"", "\"status\": \"experimental\"", StringComparison.Ordinal);
            File.WriteAllText(Path.Combine(registryDirectory, "languages.json"), registry);
            var error = Assert.Throws<InvalidDataException>(() =>
                new ZipLangV03Runtime().Execute(
                    """calcutol:python("print('must not run')")""",
                    output: new StringWriter(),
                    fileName: Path.Combine(root, "main.zl")));
            Assert.Contains("not supported", error.Message);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void CalcutolNodeJsExecutesThroughLocalNodeRuntime()
    {
        RunExternalLanguage("nodejs", "https://github.com/nodejs/node", "main",
            new[] { "node" }, new[] { "-e", "{code}" },
            "calcutol:nodejs(\"\"\"\nconsole.log('hello from Node.js')\n\"\"\")",
            "hello from Node.js");
    }

    [Fact]
    public void CalcutolJavaExecutesThroughLocalJavaRuntimeWhenInstalled()
    {
        if (!RequireCommandAvailable("java")) return;
        RunExternalLanguage("java", "https://github.com/openjdk/jdk", "master",
            new[] { "java" }, new[] { "-Dfile.encoding=UTF-8", "{source}" },
            """calcutol:java("class Main { public static void main(String[] args) { System.out.println(\"hello from Java\"); } }")""",
            "hello from Java");
    }

    [Fact]
    public void CalcutolCCompilesAndRunsThroughLocalCompilerWhenInstalled()
    {
        if (!RequireAnyCommandAvailable("gcc", "clang")) return;
        RunExternalLanguage("c", "https://github.com/gcc-mirror/gcc", "master",
            new[] { "gcc", "clang" }, new[] { "{source}", "-o", "{output}" },
            """calcutol:c("int puts(const char*); int main(void) { puts(\"hello from C\"); return 0; }")""",
            "hello from C");
    }

    [Fact]
    public void CalcutolCppCompilesAndRunsThroughLocalCompilerWhenInstalled()
    {
        if (!RequireAnyCommandAvailable("g++", "clang++")) return;
        RunExternalLanguage("cpp", "https://github.com/gcc-mirror/gcc", "master",
            new[] { "g++", "clang++" }, new[] { "-std=c++20", "{source}", "-o", "{output}" },
            """calcutol:cpp("extern \"C\" int puts(const char*); int main() { puts(\"hello from C++\"); return 0; }")""",
            "hello from C++");
    }

    [Fact]
    public void CalcutolGoExecutesThroughLocalGoRuntimeWhenInstalled()
    {
        if (!RequireCommandAvailable("go")) return;
        RunExternalLanguage("go", "https://github.com/golang/go", "master",
            new[] { "go" }, new[] { "run", "{source}" },
            """calcutol:go("package main; import \"fmt\"; func main() { fmt.Println(\"hello from Go\") }")""",
            "hello from Go");
    }

    private static void ExecutePythonWithRegistry(
        string ziplangSource, TextWriter output, CancellationToken cancellationToken = default)
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-python-" + Guid.NewGuid().ToString("N"));
        var registryDirectory = Path.Combine(root, ".doeakland", "registry");
        Directory.CreateDirectory(registryDirectory);
        try
        {
            File.WriteAllText(Path.Combine(registryDirectory, "languages.json"), CreateDoeaklandRegistry());
            new ZipLangV03Runtime().Execute(
                ziplangSource, output: output, cancellationToken: cancellationToken,
                fileName: Path.Combine(root, "main.zl"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void RunExternalLanguage(
        string language, string repository, string branch, string[] executables, string[] arguments,
        string ziplangSource, string expectedOutput)
    {
        var root = Path.Combine(Path.GetTempPath(), "ziplang-external-" + Guid.NewGuid().ToString("N"));
        var registryDirectory = Path.Combine(root, ".doeakland", "registry");
        Directory.CreateDirectory(registryDirectory);
        try
        {
            var languageEntry = new
            {
                id = language,
                displayName = language,
                status = "supported",
                upstream = new { repository, branch, branchUrl = repository + "/tree/" + branch },
                runtime = new
                {
                    executables = new Dictionary<string, string[]>
                    {
                        ["windows"] = executables, ["linux"] = executables, ["macos"] = executables
                    },
                    arguments,
                    automaticInstall = false,
                    sourceTransport = language is "python" or "nodejs" ? "argument" : "temporary-file"
                },
                ziplang = new { syntax = $"calcutol:{language}(code)", minimumVersion = "0.3.1", adapterStatus = "supported" },
                execution = new
                {
                    mode = "local-child-process", shell = false, timeoutSeconds = 30,
                    captures = new[] { "stdout", "stderr" }, supportsCancellation = true, inheritsUserPermissions = true,
                    maxSourceBytes = 65536, maxOutputBytesPerStream = 1048576, outputEncoding = "utf-8", workingDirectory = "project"
                },
                documentation = $"https://github.com/idkshdcs/doeakland/blob/main/adapters/{language}/README.md"
            };
            var registry = System.Text.Json.JsonSerializer.Serialize(new
            {
                schemaVersion = 2, version = "0.202", registry = "Doeakland", languages = new[] { languageEntry }
            });
            File.WriteAllText(Path.Combine(registryDirectory, "languages.json"), registry);
            var output = new StringWriter();
            new ZipLangV03Runtime().Execute(ziplangSource, output: output, fileName: Path.Combine(root, "main.zl"));
            Assert.Equal(expectedOutput + "\n", output.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static bool RequireCommandAvailable(string command)
    {
        if (CommandAvailable(command)) return true;
        if (Environment.GetEnvironmentVariable("ZIPLANG_REQUIRE_ALL_RUNTIMES") == "1")
            Assert.Fail($"CI runtime prerequisite missing from PATH: {command}");
        return false;
    }

    private static bool RequireAnyCommandAvailable(params string[] commands)
    {
        if (commands.Any(CommandAvailable)) return true;
        if (Environment.GetEnvironmentVariable("ZIPLANG_REQUIRE_ALL_RUNTIMES") == "1")
            Assert.Fail($"CI runtime prerequisite missing from PATH: {string.Join(" or ", commands)}");
        return false;
    }

    private static bool CommandAvailable(string command)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (File.Exists(Path.Combine(directory, command))) return true;
            if (OperatingSystem.IsWindows() &&
                (File.Exists(Path.Combine(directory, command + ".exe")) ||
                 File.Exists(Path.Combine(directory, command + ".cmd"))))
                return true;
        }
        return false;
    }

    private static string CreateDoeaklandRegistry(int timeoutSeconds = 30, bool shell = false) => $$"""
    {
      "schemaVersion": 2,
      "version": "0.202",
      "registry": "Doeakland",
      "languages": [{
        "id": "python",
        "displayName": "Python",
        "status": "supported",
        "upstream": {
          "repository": "https://github.com/python/cpython",
          "branch": "main",
          "branchUrl": "https://github.com/python/cpython/tree/main"
        },
        "runtime": {
          "executables": {
            "windows": ["python"],
            "linux": ["python3", "python"],
            "macos": ["python3", "python"]
          },
          "arguments": ["-c", "{code}"],
          "automaticInstall": false,
          "sourceTransport": "argument"
        },
        "ziplang": {
          "syntax": "calcutol:python(code)",
          "minimumVersion": "0.3.1",
          "adapterStatus": "supported"
        },
        "execution": {
          "mode": "local-child-process",
          "shell": {{shell.ToString().ToLowerInvariant()}},
          "timeoutSeconds": {{timeoutSeconds}},
          "captures": ["stdout", "stderr"],
          "supportsCancellation": true,
          "inheritsUserPermissions": true,
          "maxSourceBytes": 65536,
          "maxOutputBytesPerStream": 1048576,
          "outputEncoding": "utf-8",
          "workingDirectory": "project"
        },
        "documentation": "https://github.com/idkshdcs/doeakland/blob/main/adapters/python/README.md"
      }]
    }
    """;

}
