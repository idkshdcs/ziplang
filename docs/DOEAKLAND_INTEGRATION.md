# Doeakland language integration

Doeakland is the catalog and integration home for language adapters and reusable code snippets. ZipLang remains the local orchestration/runtime entry point; Doeakland does not replace ZipLang or silently install third-party runtimes.

## Canonical repositories

| Language | Source repository | Branch | Runtime invocation |
|---|---|---|---|
| Python | https://github.com/python/cpython | https://github.com/python/cpython/tree/main | `python` on Windows; `python3` on Linux/macOS |

The machine-readable catalog is maintained in [Doeakland `registry/languages.json`](https://github.com/idkshdcs/doeakland/blob/main/registry/languages.json). The branch is explicit so the source of each language adapter can be audited and updated deliberately.

## ZipLang syntax

```zl
calcutol:python("""
print("Hello from Python")
""")
```

This delegates the snippet to a locally installed Python interpreter. It does not fetch or build CPython from GitHub. If Python is absent, ZipLang reports that the runtime is missing instead of downloading or executing an unreviewed installer.

## Adapter contract

Each Doeakland language entry records:
- stable language identifier and display name;
- upstream repository URL and explicit branch URL;
- local runtime executable and arguments;
- supported operating systems;
- invocation syntax and adapter status;
- security notes and whether runtime installation is automatic (currently false).

Adapters are explicit child-process boundaries. They must not invoke a shell with interpolated source, must capture output and errors, support cancellation, enforce a 30-second execution limit and a 1 MiB cap for each output stream, terminate the child process tree on cancellation/timeout/output overflow, and document that foreign code inherits the user's OS permissions.

## Scope

Doeakland begins as a lightweight, inspectable registry and snippet repository. Its JSON catalog and snippets can be copied into projects or consumed by tools as data. It is not a cloud execution service and does not require an account or paid API. Local ZipLang features and ZIP creation remain offline-capable.
