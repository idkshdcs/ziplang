# Doeakland language integration

Doeakland is the catalog and integration home for language adapters and reusable code snippets. ZipLang consumes the catalog as **data**; it never treats registry fields as scripts, shell commands, or installer instructions.

## Canonical repositories

| Language | Source repository | Branch | Runtime invocation |
|---|---|---|---|
| Python | https://github.com/python/cpython | https://github.com/python/cpython/tree/main | `python` on Windows; `python3` on Linux/macOS |

The machine-readable catalog is maintained in [Doeakland `registry/languages.json`](https://github.com/idkshdcs/doeakland/blob/main/registry/languages.json). Each entry records the upstream repository and exact branch URL so adapter provenance can be reviewed independently of the local runtime.

## How ZipLang resolves the registry

For a project rooted at the directory containing `main.zl`, ZipLang checks these locations in order:

1. `.doeakland/registry/languages.json`
2. `registry/languages.json`
3. `DOEAKLAND_REGISTRY_PATH` can explicitly point to a registry file and takes precedence over the project locations.

After Doeakland's registry PR is merged, a project can keep a local checkout alongside its source:

```sh
git clone https://github.com/idkshdcs/doeakland .doeakland
```

The registry is read at the time `calcutol:python(...)` executes, so local metadata changes take effect on the next run. No network request is made during program execution. If no local registry is present, ZipLang uses a small built-in Python metadata fallback so existing offline projects continue to work. A present but invalid registry fails closed; it does not silently fall back.

## What is validated

- Registry identity and schema version, JSON size (1 MiB), depth, language count, and unique language IDs.
- Python upstream repository and explicit branch URL must be HTTPS GitHub links and match each other.
- Adapter status, ZipLang syntax, runtime argument contract, and documentation link.
- Runtime installation must remain manual; the runtime must be a local child process with shell execution disabled.
- Executable names are restricted to `python` on Windows and `python3` / `python` on Linux/macOS.
- Timeout must be 1–30 seconds; stdout/stderr capture and cancellation are mandatory.

The registry cannot choose arbitrary executable paths, shell commands, or argument templates. ZipLang currently has an execution host for Python only; other language entries can be catalogued, but they are not executable until a dedicated, reviewed host is implemented.

## ZipLang syntax

```zl
calcutol:python("""
print("Hello from Python")
""")
```

This delegates the snippet to a locally installed Python interpreter. Python must already be on PATH; ZipLang does not download or install it. Source snippets are limited to 64 KiB, each output stream is capped at 1 MiB, and the process tree is stopped on cancellation, timeout, or output overflow. Python code inherits the current user's operating-system permissions, so only run trusted source.

## Scope

Doeakland is a lightweight, inspectable registry and snippet repository. It is not a cloud execution service and does not require an account or paid API. Core ZipLang features and ZIP creation remain local and offline-capable.
