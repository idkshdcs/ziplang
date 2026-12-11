# Doeakland language integration

Doeakland currently provides the language-adapter catalog, reusable snippets, verified-library tooling, and an explicit Docker sandbox CLI. Its independent language vocabulary is being specified; a complete Doeakland lexer/parser/runtime is not yet part of this integration. ZipLang consumes registry metadata as **data**; it never treats registry fields as scripts, shell commands, or installer instructions.

## Canonical repositories

| Language | Source repository | Branch | Local runtime/toolchain |
|---|---|---|---|
| Python | https://github.com/python/cpython | https://github.com/python/cpython/tree/main | `python` / `python3` |
| Node.js | https://github.com/nodejs/node | https://github.com/nodejs/node/tree/main | `node` |
| Java | https://github.com/openjdk/jdk | https://github.com/openjdk/jdk/tree/master | `java -Dfile.encoding=UTF-8` (JDK 11+ source-file mode) |
| C | https://github.com/gcc-mirror/gcc | https://github.com/gcc-mirror/gcc/tree/master | `gcc` or `clang` |
| C++ | https://github.com/gcc-mirror/gcc | https://github.com/gcc-mirror/gcc/tree/master | `g++` or `clang++` |
| Go | https://github.com/golang/go | https://github.com/golang/go/tree/master | `go` |

The machine-readable catalog is Doeakland **0.202**, registry schema version 2, maintained in [Doeakland `registry/languages.json`](https://github.com/idkshdcs/doeakland/blob/main/registry/languages.json). Each entry records the upstream repository and exact branch URL so adapter provenance can be reviewed independently of the local runtime.

## How ZipLang resolves the registry

For a project rooted at the directory containing `main.zl`, ZipLang checks these locations in order:

1. `.doeakland/registry/languages.json`
2. `registry/languages.json`
3. `DOEAKLAND_REGISTRY_PATH` can explicitly point to a registry file and takes precedence over the project locations.

After Doeakland's registry PR is merged, a project can keep a local checkout alongside its source:

```sh
git clone https://github.com/idkshdcs/doeakland .doeakland
```

The registry is read at the time a `calcutol:<language>(...)` call executes, so local metadata changes take effect on the next run. Run `ziplang registry verify` to validate the complete Doeakland 0.202 six-adapter release before execution. No network request is made during program execution. ZipLang 0.3.1 requires a local Doeakland 0.202 registry for every `calcutol:<language>(...)` adapter call. A missing, old, unsupported, or invalid registry fails closed; ZipLang does not silently substitute stale metadata or fetch a registry online.

## What is validated

- Registry identity, Doeakland release version `0.202`, schema version 2, JSON size (1 MiB), depth, language count, and unique language IDs.
- Each language's upstream repository and exact branch URL are checked against the adapter's fixed provenance.
- Only `supported` adapter entries are executable; ZipLang validates the syntax, minimum runtime version, exact argument contract, source transport (`argument` or `temporary-file`), documentation metadata, and upstream provenance.
- The registry fixes source at 64 KiB, stdout/stderr at 1 MiB per stream, UTF-8 output, and the project working directory; ZipLang rejects any changed resource contract.
- Runtime installation remains manual; every host is a local child process with shell execution disabled.
- Executable names are restricted to a per-language, per-platform allowlist.
- Timeout must be 1–30 seconds; stdout/stderr capture and cancellation are mandatory.

The registry cannot choose arbitrary executable paths, shell commands, or argument templates. ZipLang has local execution hosts for all six catalogued languages. C and C++ compile to a temporary executable before running; Java, Go, and Node.js use their local runtime launchers.

## ZipLang syntax

```zl
calcutol:python("print('Hello from Python')")
calcutol:nodejs("console.log('Hello from Node.js')")
calcutol:java("class Main { public static void main(String[] args) { System.out.println(\"Hello from Java\"); } }")
calcutol:c("int puts(const char*); int main(void) { puts(\"Hello from C\"); return 0; }")
calcutol:cpp("extern \"C\" int puts(const char*); int main() { puts(\"Hello from C++\"); return 0; }")
calcutol:go("package main; import \"fmt\"; func main() { fmt.Println(\"Hello from Go\") }")
```

Each snippet is delegated to its locally installed runtime/toolchain. Java requires Java 11+ source-file mode; C and C++ compile in a private temporary directory and then run the resulting executable. Go runs with `GOTOOLCHAIN=local`, `GOPROXY=off`, and `GOSUMDB=off` so the Go command cannot download a toolchain or modules implicitly. Every adapter uses direct argument arrays without a shell, a 30-second overall limit, cancellation, a 64 KiB source cap, and a 1 MiB UTF-8 cap for each output stream. ZipLang does not download or install runtimes. Foreign code inherits the current user's OS permissions and is not sandboxed, so only run trusted source.

## Doeakland sandbox bridge

The Doeakland tooling branch adds a local CLI with Docker-backed execution and verified library creation. Install the Doeakland package from its repository and preload the documented language images before running:

```sh
ziplang sandbox run --language python ./main.py
ziplang sandbox run --language nodejs ./main.js
ziplang sandbox run --language java ./Main.java
ziplang sandbox run --language c ./main.c
ziplang sandbox run --language cpp ./main.cpp
ziplang sandbox run --language go ./main.go
```

ZipLang forwards arguments directly to the Doeakland executable without invoking a shell. The sandbox refuses to fall back to host execution. It is an explicit CLI operation; existing `calcutol:<language>(...)` calls continue to use the legacy local adapter host and are **not** sandboxed by this bridge. Automatic sandbox routing for `calcutol` is a separate runtime integration and must not be implied by this command.

## Doeakland language and monthly key boundary

Doeakland's direct language/runtime set is Python, Windows Batch, and PowerShell. The initial interpreter subset is implemented in Doeakland. Invoke it through ZipLang with `ziplang doeakland check main.doe` and `ziplang doeakland run main.doe`. The current supported subset includes typed variables, output, conditions, numeric and array loops, functions, arrays, objects, imports, error handling, and direct Python/Batch/PowerShell launch statements. The language remains under staged implementation; unsupported grammar must fail with a diagnostic.

The direct runtime source form is:

~~~doe
run python "scripts/task.py"
run batch "scripts/build.bat"
run powershell "scripts/deploy.ps1"
~~~

These are Doeakland statements and do not use ZipLang's calcutol syntax. The Doeakland language, library, and Docker sandbox features are intended to require a Doeakland-scoped monthly key. Authentication/bootstrap commands are intended to remain available without a key. Production key issuance and enforcement are not yet connected to the CLI.

ZipLang's existing calcutol:<language>(...) path remains the no-Doeakland-key compatibility route for Python, Node.js, Java, C, C++, and Go. The explicit ziplang sandbox bridge invokes Doeakland's sandbox and is intended to require a Doeakland-scoped key; enforcement is not yet connected. No automatic rerouting of calcutol calls is introduced.

Batch and PowerShell are host-process execution, not a sandbox. Batch is Windows-only; PowerShell requires an installed PowerShell host. Both inherit the user's OS permissions.

See the [Doeakland language specification](https://github.com/idkshdcs/doeakland/blob/main/docs/DOEAKLAND_LANGUAGE.md) and [monthly key contract](https://github.com/idkshdcs/doeakland/blob/main/docs/KEY_SYSTEM.md). The first interpreter subset is shipped on Doeakland main; the complete language roadmap and production key issuer are not yet shipped.


## Child runtime environment boundary

The local `calcutol:<language>(...)` adapters and the `ziplang doeakland` / `ziplang sandbox` CLI bridges start child processes with an explicit environment-variable allowlist. The child receives only variables needed for executable lookup, temporary directories, user-home paths, locale, and supported compiler/runtime toolchains. The Doeakland CLI bridge additionally forwards the non-secret `PRODUCT_KEY_ISSUER_URL`, `DOEAKLAND_LICENSE_ISSUER_URL`, `DOEAKLAND_LICENSE_PUBLIC_KEY`, and `DOEAKLAND_REGISTRY_PATH` settings required by the ZipLang and Doeakland clients. License and issuer-admin tokens are never forwarded; install the Doeakland license in the OS credential store before using the CLI bridge if it is currently supplied only through `DOEAKLAND_LICENSE_TOKEN`. Common credentials and runtime-injection variables (for example `GITHUB_TOKEN`, cloud access keys, `NODE_OPTIONS`, `PYTHONPATH`, and `JAVA_TOOL_OPTIONS`) are not inherited by default.

This reduces accidental exposure of secrets stored in the ZipLang process environment; it is not a sandbox. Child programs still run with the current user's OS permissions and may access files and network resources available to that user. Do not run untrusted source with the local adapters; use an appropriately isolated execution boundary.
