# ZipLang architecture

## Product boundary

ZipLang is a **local-first project builder and ZIP packaging language**. The CLI is the core product. Workspace and Preview are local interfaces over the same project; GitHub, Registry, Vault, Community, and quota are optional integrations.

See [PROJECT_PLAN.md](PROJECT_PLAN.md) for scope, priorities, target layout, and the staged refactor plan.

## Current implementation (repository snapshot)

The current code is intentionally compact and has not yet been split into all target modules:

- **ZipLang.Cli**: command dispatcher in `Program.cs`; syntax checking/interpreter and UI generation in `ZipLangSyntax.cs`; package, registry, GitHub import, workspace, preview, theme, and vault helpers in separate source files.
- **ZipLang.LimitServer**: optional ASP.NET Core endpoint. It stores timestamps by observed client IP in a local JSON file and serializes requests only within one process.
- **GitHub Actions**: builds CLI and sample projects on hosted runners. Workflow coverage is not a substitute for a dedicated unit/integration test suite.

## Target module boundaries

The gradual target structure is:

- **Commands** — CLI argument parsing and command handlers only.
- **Runtime** — tokenizer, parser, syntax tree, interpreter and diagnostics.
- **Project** — project model, path-safe file creation and project configuration.
- **Generators** — web and desktop output.
- **Packaging** — ZIP creation, archive validation and package contents.
- **Integrations** — GitHub import/push and remote registry access.
- **Packages** — source-only install, verify, remove and uninstall.
- **Workspace** — loopback workspace and preview server.
- **Security** — shared path/archive validation and Vault cryptography.
- **LimitServer** — optional standalone service, not required for local ZipLang use.

Do not move all files in one large change. Extract one boundary at a time while preserving CLI behavior and adding tests.

## Trust boundaries

- All repository, registry, package, and imported project content is untrusted.
- Package installation downloads source files only; it must never execute package scripts.
- Every path derived from source or an archive must be canonicalized and proven to remain inside its destination root.
- GitHub credentials come from environment-based authentication such as `GITHUB_TOKEN`; never serialize credentials into project files, manifests, commits, or logs.
- Secrets such as `.ziplang/secret.key` and Vault passwords must not be packaged or logged.
- Workspace must bind to loopback by default. LAN preview is a separate explicit opt-in and must remain read-only and token-protected.
- Forwarded client IP headers are untrusted unless the immediate proxy is explicitly configured as trusted.
- The quota JSON store is single-process development infrastructure. It is not safe to describe as a production multi-instance rate limiter.

## Runtime modes

- **CLI**: local .NET runtime; primary supported workflow.
- **GitHub Actions**: CI/build integration; not a hosted execution service.
- **Workspace**: local developer UI; not a multi-user hosted IDE.
- **Preview**: local generated web output; LAN access is opt-in.

## Compatibility policy

Keep command names and project file formats stable during structural refactoring. Any breaking syntax or manifest change requires a versioned migration note and tests.
