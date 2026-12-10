# ZipLang ecosystem architecture

**Intended product direction (not a completed implementation):** a local-first language ecosystem. Doeakland is intended to become an independent language foundation with its own syntax/runtime, library system, and foreign-language sandbox. ZipLang keeps its `.zl` language and project/ZIP workflow while consuming selected Doeakland capabilities; `calcutol:<language>(...)` remains ZipLang-specific adapter syntax. The accepted Doeakland vocabulary is recorded in the Doeakland repository; its lexer, parser, and full runtime are not delivered by this bridge PR.

ZipLang is not defined by ZIP creation. ZIP packaging remains a useful built-in capability, but it is one tool inside a larger ecosystem.

## Product principles

1. **One ecosystem, two primary audiences.** Humans and AI agents use the same documented language, runtime, project formats, and safe tools. AI is an interface/client, not a required service or hidden runtime dependency.
2. **Local execution by default.** Language execution, project work, and ZIP creation run locally; entitlement-gated commands still require online key validation. Offline entitlement mode is not implemented.
3. **Network use is explicit.** GitHub access, remote module retrieval, community services, and product-key validation use the network. Protected commands fail closed if the issuer is unavailable; local files are not uploaded unless the user requests it.
4. **Open and inspectable.** Syntax, file formats, module manifests, security boundaries, and build steps are documented. No security guarantee may depend on keeping public syntax secret.
5. **Incremental compatibility.** Existing project-description files and working ZIP/import behavior are preserved while the general-purpose language and ecosystem services are built in tested stages.
6. **Evidence before claims.** Performance, low memory use, security, and platform support are measured in repeatable tests before being advertised.

## Logical architecture

```text
                    HUMAN TOOLS       AI INTERFACE
                         \                 /
                          \               /
                       CLI / Workspace / SDK
                                  |
                         ZIPLANG ECOSYSTEM API
                                  |
       +----------------+--------+---------+----------------+
       |                |                  |                |
   LANGUAGE          RUNTIME          RESOURCE &        DEVELOPER
   TOOLCHAIN         SERVICES          PACKAGES           TOOLS
 Lexer / Parser      Execution         ru resolver       Workspace
 AST / Checks        File / Process    Package manager   Debug / Test
 Compiler (later)    Cancellation      Cache             ZIP / Import
       |                |                  |                |
       +----------------+--------+---------+----------------+
                                  |
                         SECURITY BOUNDARY
                  Local identity / permissions / secrets
                                  |
                    OPTIONAL NETWORK CONNECTORS
                  GitHub / Registry / Token validation
```

The diagram describes target boundaries, not a claim that every component is already implemented.

## System layers

### 1. ZipLang source and orchestration layer

Owns the compact `.zl` grammar and the contract for coordinating project work and language adapters. It is not intended to replace Python, C++, Java, Node.js, or every other language with a parallel implementation:

- Source-aware lexer and parser.
- AST and semantic validation.
- Diagnostics with file, line, and column.
- Expressions, variables, functions, conditions, and bounded repetition.
- The agreed ZipLang vocabulary: `-ru`, `re`, `rit`, `rep`, `:}`, `riot`, and `ru`.
- Compatibility rules for existing declarative `.zl` project files.

The current `.zl` project-description behavior remains supported during migration. The v0.3 interpreter is experimental and opt-in; feature status and limitations are tracked in [LANGUAGE_DESIGN_V0.3.md](LANGUAGE_DESIGN_V0.3.md).

### 2. ZipLang Runtime and adapter host

Owns execution of `.zl` orchestration and the safe process boundary for external runtimes, not the grammar of those external languages:

- Executes validated program representations.
- Exposes a small, explicit standard-library surface.
- Provides cancellation and safe stop checkpoints.
- Detects changes to the active source file and stops safely rather than silently running changed code.
- Applies resource limits to recursion, concurrency, memory-sensitive operations, and file/archive work.
- Cleans up handles and temporary resources deterministically.

A compiler or bytecode backend may be added after the interpreter semantics and compatibility contract are stable. The core `.zl` runtime and ZIP tools must not depend on external language runtimes. Only a program that explicitly calls an adapter requires that language's runtime.

### 3. Resource and Package System

Owns modules and reusable capabilities:

- `ru` resolves only requested resources; it is not a synonym for loading an entire package.
- Module manifests are versioned and declare dependencies, entry points, supported runtime versions, and cryptographic digests.
- Verified modules are cached locally and can be reused without another module download; protected execution still requires online entitlement validation.
- Duplicate resolution, version pinning, cache invalidation, module lifetime, and unload behavior are deterministic.
- Community packages are treated as untrusted source. Installation never runs arbitrary package scripts automatically.

### 4. Developer Tools

Owns the human-facing workflow:

- Full self-contained runtime install.
- CLI for creating, checking, running, importing, and packaging projects.
- Local Workspace, editor integration, diagnostics, and debugging.
- ZIP Builder, verification, and safe extraction.
- GitHub project import and optional on-demand module retrieval.

ZIP creation executes locally. Protected ZIP commands require online entitlement validation, and generated project ZIPs are not uploaded to GitHub by default.

### 5. Doeakland language foundation

[Doeakland](https://github.com/idkshdcs/doeakland) is the independent language foundation. Its vocabulary, proposed grammar, and direct Python/Batch/PowerShell runtime contract are documented in the Doeakland language specification. The current tooling provides verified libraries and a Docker-backed sandbox, but the complete Doeakland lexer/parser/runtime is not yet shipped. ZipLang keeps its own `.zl` syntax and legacy `calcutol:<language>(...)` adapters. Doeakland-native features require a Doeakland-scoped monthly key; the legacy `calcutol` path does not. Registry metadata remains data rather than executable code.

### 6. AI Interface

Owns a documented way for AI tools to work with ZipLang:

- Machine-readable command help and diagnostics.
- Stable project inspection and editing operations.
- Structured results and explicit permission boundaries.
- Repeatable, non-interactive modes where safe.
- No requirement for an AI provider, model API, or cloud account to use the core ecosystem.

AI tools must use the same validation and safety checks as human-facing CLI commands. An AI integration must not become a privileged bypass.

### 7. Security and identity

Owns local secrets, permissions, and optional remote identity:

- Keep credentials out of source files, Git history, project ZIPs, logs, and public manifests.
- Use the operating system's protected credential store where available.
- Use least-privilege credentials for GitHub and remote services.
- Treat downloaded manifests and modules as untrusted until integrity and compatibility checks pass.
- A public keyword such as `tokenprivate-active` is not a secret; security must come from cryptographic credentials and server-side validation.

#### Product-scoped monthly key — implementation status

A ZipLang-scoped key authorizes ZipLang-native CLI/runtime, project, Workspace, and ZIP features. A Doeakland-scoped key authorizes Doeakland language, library, sandbox, and direct-runtime features integrated into ZipLang or used standalone. The existing ZipLang calcutol:<language>(...) adapter path is the explicit no-key exception. Each key is scoped to exactly one product (zipland or doeakland) and expires 30 days after server issuance. The issuer records the public IP it observes and binds the key to the installation identity; IP changes require an explicit recovery/rebind flow.

The CLI provides createkey --zipland, createkey --doeakland, and resetkey --cd <canonical-repository-url>. The token is displayed once in CMD after issuance/reset and then stored in the OS credential store; status commands never reveal it. The reset URL selects one of the two official product repositories; it must never cause arbitrary repository code to execute. The double-clickable summer.cmd launcher opens a persistent CMD window and delegates key status checks to the official CLI and credential store.

A reset must authenticate the existing installation/recovery identity, obtain and verify a signed replacement, store it atomically, and only then retire the previous credential. A failed network request must not destroy the stored credential. Tokens are valid for 30 days. Protected commands verify online before execution and repeat verification every five minutes while active; expiry, revocation, or an IP change may therefore take up to approximately five minutes to stop an already-running protected process. A failed heartbeat or unavailable issuer fails closed. Expiry must not delete local data.

Issuer API and client-side key commands are implemented in source, but the Cloudflare Worker is not live until an account owner provisions D1, configures secrets, and deploys it. The `.zlp` reset-file workflow is not implemented and must not be advertised as supported.

## Trust boundaries and non-negotiable rules

- ZipLang-native CLI/runtime, project, Workspace, and ZIP features require a valid ZipLang-scoped key; existing legacy calcutol adapter calls are the explicit no-key exception.
- Doeakland-native language, library, sandbox, and direct-runtime features require a valid Doeakland-scoped key.
- A key for one product never authorizes the other. Protected commands require online verification; offline mode is not implemented, and issuer failure must fail closed.
- Network loss must not corrupt local projects or delete the last usable local runtime.
- GitHub import downloads project content; it does not install ZipLang or execute imported scripts.
- On-demand module retrieval must verify a signed or otherwise trusted manifest and module digest before loading.
- Secrets must never be printed in diagnostics, progress output, telemetry, or logs.
- `.zlp` files must use a strict allowlisted command grammar; never pass their contents to `cmd.exe`, PowerShell, a C++ compiler, or a shell.
- Workspace remains loopback-only by default. LAN access is a separate explicit opt-in with authentication.
- ZIP and archive paths must remain within their intended roots; links and reparse points must not be followed outside those roots.

## Current implementation versus target

| Area | Current state | Target |
|---|---|---|
| CLI and local ZIP tools | Existing implementation and tests | Keep local execution safe and reliable; protected commands require online entitlement validation |
| GitHub project import | Implemented | Keep separate from runtime installation |
| Workspace | Local developer UI | Evolve into the human-facing developer surface |
| Lexer / parser / AST | Foundations and existing declarative parser | Complete a tested general-purpose language pipeline |
| v0.3 orchestration runtime | Experimental opt-in interpreter; typed variables, Python adapter, and local Doeakland registry consumption are staged | Stabilize semantics and compatibility before default use |
| `ru` module loading | Experimental local `.zl` loader with path guards and limits | Versioned resolver, verified cache, lifecycle |
| AI interface | CLI can be invoked by automation | Stable structured interface with least privilege |
| Monthly product key, createkey, resetkey, and summer.cmd | Issuer/client source, online validation, and launcher status checks implemented; live Worker deployment pending; `.zlp` reset workflow not shipped | Deploy and provision issuer, test live issue/reset/revocation/recovery and platform credential storage |
| On-demand GitHub modules | Design target | Bootstrap, integrity checks, pinning, cache, offline reuse |

## Migration strategy

1. Stabilize the existing CLI, ZIP, import, package, and Workspace behavior.
2. Preserve the declarative 0.2 compatibility path while typed 0.3.0 source is auto-detected by the standard CLI.
3. Stabilize typed variables, diagnostics, conditions, repetition, and local module loading.
4. Harden and document the explicit external-runtime adapter boundary.
5. Consume Doeakland's local, inspectable registry with strict validation and no execution of registry data; add remote syncing only with explicit pinning and integrity checks.
6. Add the package and developer-tool APIs.
7. Add the AI interface with the same permission model as the CLI.
8. Deploy and independently review the product-scoped monthly key issuer; test live issue/reset/revocation/recovery, IP/installation binding, credential storage, and the summer.cmd launcher.
9. Release only after Windows and Linux CI, security tests, documentation, and reproducible performance measurements pass.

See [ROADMAP.md](ROADMAP.md), [LANGUAGE_DESIGN_V0.3.md](LANGUAGE_DESIGN_V0.3.md), [USAGE_MODES.md](USAGE_MODES.md), and [SPECIFICATION.md](SPECIFICATION.md).
