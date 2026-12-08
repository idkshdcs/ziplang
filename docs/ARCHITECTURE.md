# ZipLang architecture

## Product boundary

ZipLang is a **local-first project builder and ZIP packaging language**. The CLI is the core product. Workspace and Preview are local interfaces over the same project; GitHub, Registry, Vault, Community, and quota are optional integrations.

See [ROADMAP.md](ROADMAP.md) for release scope and gates, [PROJECT_PLAN.md](PROJECT_PLAN.md) for implementation priorities, and [SPECIFICATION.md](SPECIFICATION.md) for the current language contract.

## Current source layout

The CLI project uses SDK-style recursive source inclusion; files are grouped by responsibility without changing the global type names or public command surface:

- `Program.cs` — minimal process entry point.
- `Commands/Cli.cs` — command dispatch and user-facing CLI behavior.
- `Runtime/` — source-aware lexer, AST node model, parser for the documented 0.2.2 syntax, and the legacy interpreter. The `check` command now validates through the parser; build execution still uses the legacy interpreter.
- `Project/` — starter project examples.
- `Generators/UI/` — UI theme and component catalog.
- `Packages/` — source-only package install, verify, remove, and uninstall.
- `Packaging/` — ZIP creation, safe archive enumeration, and generated-web ZIP delivery.
- `Integrations/GitHub/` — Git operations, repository import, and project registry sync.
- `Integrations/Registry/` and `Integrations/Community/` — community catalog and service integration.
- `Integrations/Quota/` — optional quota client.
- `Workspace/` — local Workspace and generated-site preview servers.
- `Security/` — ZipLang Vault encryption and shared path/reparse-point guards.
- `ZipLang.LimitServer` — optional standalone quota API, not required for local ZipLang use.

This is a structural grouping step. It does not yet claim that each area has an independent public API or that the interpreter is a full general-purpose language.

## Brand assets

- `assets/brand/ziplang-avatar.svg` is the source-of-truth monochrome avatar. The same SVG is embedded into the CLI so the portable Workspace does not depend on an external asset path.
- `Brand/ZipLangIcons.cs` provides the Workspace's reusable inline SVG icon set. Workspace HTML uses named icon placeholders that are resolved before the page is served; UI icons must use this set rather than emoji glyphs.

## Runtime modes

- **CLI**: local .NET runtime; primary supported workflow.
- **GitHub Actions**: CI/build integration; not a hosted execution service.
- **Workspace**: local developer UI; loopback only by default.
- **Preview**: local generated web output; LAN access is opt-in and token-protected.

## Trust boundaries

- All repository, registry, package, and imported project content is untrusted.
- Package installation downloads source files only; it must never execute package scripts.
- Every path derived from source or an archive must be canonicalized and proven to remain inside its destination root.
- GitHub credentials come from environment-based authentication such as `GITHUB_TOKEN`; never serialize credentials into project files, manifests, commits, or logs.
- Secrets such as `.ziplang/secret.key` and Vault passwords must not be packaged or logged.
- Workspace must bind to loopback by default. LAN preview is a separate explicit opt-in and must remain read-only and token-protected.
- Forwarded client IP headers are untrusted unless the immediate proxy is explicitly configured as trusted.
- The quota JSON store is single-process development infrastructure. It is not a production multi-instance rate limiter.

## Language and data contracts

- `docs/SPECIFICATION.md` is the normative description of accepted `.zl` syntax for the current release.
- `docs/LANGUAGE.md` provides user-facing examples and CLI usage.
- `docs/ROADMAP.md` defines release milestones and deferred scope.
- Project manifest schema versions are independent of language specification versions.

## Compatibility policy

The folder move preserves global type names, command names, and project file formats. Any later syntax or manifest change requires a versioned migration note and tests.
