using System.Text.Json;

internal sealed record DoeaklandPythonAdapter(
    IReadOnlyList<string> Executables,
    int TimeoutSeconds,
    string SourceRepository,
    string SourceBranchUrl);

internal static class DoeaklandLanguageRegistry
{
    private const int MaximumRegistryBytes = 1024 * 1024;
    private const string PythonRepository = "https://github.com/python/cpython";
    private const string PythonBranchUrl = "https://github.com/python/cpython/tree/main";

    public static DoeaklandPythonAdapter LoadPython(string projectRoot)
    {
        var configuredPath = Environment.GetEnvironmentVariable("DOEAKLAND_REGISTRY_PATH");
        var registryPath = !string.IsNullOrWhiteSpace(configuredPath)
            ? Path.GetFullPath(configuredPath)
            : FindProjectRegistry(projectRoot);

        if (registryPath is null)
            return BuiltInPythonAdapter();

        if (!File.Exists(registryPath))
            throw new FileNotFoundException("DOEAKLAND_REGISTRY_PATH points to a missing registry file.", registryPath);
        if (new FileInfo(registryPath).Length > MaximumRegistryBytes)
            throw new InvalidDataException("Doeakland language registry exceeds the 1 MiB size limit.");

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(registryPath),
                new JsonDocumentOptions { MaxDepth = 16 });
            var root = document.RootElement;
            if (RequiredInt(root, "schemaVersion") != 1 ||
                RequiredString(root, "registry") != "Doeakland")
                throw new InvalidDataException("Unsupported Doeakland registry format.");

            if (!root.TryGetProperty("languages", out var languages) ||
                languages.ValueKind != JsonValueKind.Array ||
                languages.GetArrayLength() is < 1 or > 128)
                throw new InvalidDataException("Doeakland registry must contain 1 to 128 language entries.");

            var ids = new HashSet<string>(StringComparer.Ordinal);
            JsonElement? python = null;
            foreach (var language in languages.EnumerateArray())
            {
                var id = RequiredString(language, "id");
                if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-z][a-z0-9_-]*$") ||
                    !ids.Add(id))
                    throw new InvalidDataException($"Invalid or duplicate Doeakland language id '{id}'.");
                if (id == "python")
                    python = language;
            }

            if (python is null)
                throw new InvalidDataException("Doeakland registry does not contain the required 'python' adapter.");

            return ParsePythonAdapter(python.Value);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Doeakland language registry contains invalid JSON.", ex);
        }
        catch (KeyNotFoundException ex)
        {
            throw new InvalidDataException("Doeakland language registry is missing a required field.", ex);
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidDataException("Doeakland language registry contains a field with the wrong type.", ex);
        }
    }

    private static string? FindProjectRegistry(string projectRoot)
    {
        var candidates = new[]
        {
            Path.Combine(projectRoot, ".doeakland", "registry", "languages.json"),
            Path.Combine(projectRoot, "registry", "languages.json")
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    private static DoeaklandPythonAdapter ParsePythonAdapter(JsonElement language)
    {
        var status = RequiredString(language, "status");
        if (status is not ("experimental" or "supported"))
            throw new InvalidDataException($"Doeakland Python adapter status '{status}' is not executable.");

        var upstream = RequiredObject(language, "upstream");
        var repository = RequiredString(upstream, "repository");
        var branch = RequiredString(upstream, "branch");
        var branchUrl = RequiredString(upstream, "branchUrl");
        if (!IsGitHubRepository(repository) ||
            string.IsNullOrWhiteSpace(branch) ||
            branch.Contains("..", StringComparison.Ordinal) ||
            branchUrl != $"{repository.TrimEnd('/')}/tree/{branch}" ||
            !IsHttpsGitHubUrl(branchUrl))
            throw new InvalidDataException("Doeakland Python upstream repository and branch provenance are invalid.");

        var ziplang = RequiredObject(language, "ziplang");
        var adapterStatus = RequiredString(ziplang, "adapterStatus");
        if (RequiredString(ziplang, "syntax") != "calcutol:python(code)" ||
            adapterStatus is not ("experimental" or "supported"))
            throw new InvalidDataException("Doeakland Python ZipLang adapter metadata is unsupported.");
        _ = RequiredString(ziplang, "minimumVersion");
        if (!IsHttpsGitHubUrl(RequiredString(language, "documentation")))
            throw new InvalidDataException("Doeakland adapter documentation must link to GitHub over HTTPS.");

        var runtime = RequiredObject(language, "runtime");
        if (RequiredBool(runtime, "automaticInstall"))
            throw new InvalidDataException("Doeakland adapters must not install language runtimes automatically.");

        var arguments = RequiredStringArray(runtime, "arguments");
        if (!arguments.SequenceEqual(new[] { "-c", "{code}" }, StringComparer.Ordinal))
            throw new InvalidDataException("The Python adapter must use the fixed '-c {code}' argument contract.");

        var executablesByOs = RequiredObject(runtime, "executables");
        var osKey = OperatingSystem.IsWindows() ? "windows" :
            OperatingSystem.IsMacOS() ? "macos" : "linux";
        var executables = RequiredStringArray(executablesByOs, osKey);
        var allowed = OperatingSystem.IsWindows()
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "python" }
            : new HashSet<string>(StringComparer.Ordinal) { "python3", "python" };
        if (executables.Count == 0 || executables.Any(executable => !allowed.Contains(executable)))
            throw new InvalidDataException($"Doeakland Python executable list is not allowed for {osKey}.");

        var execution = RequiredObject(language, "execution");
        if (RequiredString(execution, "mode") != "local-child-process" ||
            RequiredBool(execution, "shell") ||
            !RequiredBool(execution, "supportsCancellation") ||
            !RequiredBool(execution, "inheritsUserPermissions"))
            throw new InvalidDataException("Doeakland Python execution policy does not meet ZipLang's process safety contract.");

        var timeout = RequiredInt(execution, "timeoutSeconds");
        if (timeout is < 1 or > 30)
            throw new InvalidDataException("Doeakland Python timeout must be between 1 and 30 seconds.");

        var captures = RequiredStringArray(execution, "captures");
        if (!captures.Contains("stdout", StringComparer.Ordinal) ||
            !captures.Contains("stderr", StringComparer.Ordinal))
            throw new InvalidDataException("Doeakland Python adapter must capture stdout and stderr.");

        return new DoeaklandPythonAdapter(executables, timeout, repository, branchUrl);
    }

    private static DoeaklandPythonAdapter BuiltInPythonAdapter() =>
        new(
            OperatingSystem.IsWindows() ? new[] { "python" } : new[] { "python3", "python" },
            30,
            PythonRepository,
            PythonBranchUrl);

    private static JsonElement RequiredObject(JsonElement parent, string name)
    {
        var value = parent.GetProperty(name);
        if (value.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"Doeakland field '{name}' must be an object.");
        return value;
    }

    private static string RequiredString(JsonElement parent, string name)
    {
        var value = parent.GetProperty(name);
        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            throw new InvalidDataException($"Doeakland field '{name}' must be a non-empty string.");
        return value.GetString()!;
    }

    private static int RequiredInt(JsonElement parent, string name)
    {
        var value = parent.GetProperty(name);
        if (!value.TryGetInt32(out var number))
            throw new InvalidDataException($"Doeakland field '{name}' must be an integer.");
        return number;
    }

    private static bool RequiredBool(JsonElement parent, string name)
    {
        var value = parent.GetProperty(name);
        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new InvalidDataException($"Doeakland field '{name}' must be a boolean.");
        return value.GetBoolean();
    }

    private static IReadOnlyList<string> RequiredStringArray(JsonElement parent, string name)
    {
        var value = parent.GetProperty(name);
        if (value.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException($"Doeakland field '{name}' must be an array.");
        var items = value.EnumerateArray().Select(item =>
        {
            if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
                throw new InvalidDataException($"Doeakland field '{name}' must contain only non-empty strings.");
            return item.GetString()!;
        }).ToArray();
        return items;
    }

    private static bool IsGitHubRepository(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
        uri.AbsolutePath.Trim('/').Split('/').Length == 2;

    private static bool IsHttpsGitHubUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase);
}
