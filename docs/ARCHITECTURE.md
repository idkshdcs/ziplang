# ZipLang architecture

ZipLang is an **independent, local-first programming ecosystem with its own language**. ZIP creation is one built-in capability, not the product's entire purpose.

The target architecture, component responsibilities, current implementation status, trust boundaries, and migration strategy are documented in [ECOSYSTEM_ARCHITECTURE.md](ECOSYSTEM_ARCHITECTURE.md).

## Current implementation layout

The repository currently groups the existing CLI by responsibility:

- `Program.cs` — minimal process entry point.
- `Commands/` — CLI command routing and handlers.
- `Runtime/` — lexer, token model, parser/AST foundations, and the existing project-description execution path.
- `Project/` — starter project definitions.
- `Generators/UI/` — UI theme and component catalog.
- `Packages/` — source-only package install, verify, remove, and uninstall.
- `Packaging/` — local ZIP creation, safe archive enumeration, and generated-web ZIP delivery.
- `Integrations/GitHub/` — Git operations, repository import, and project registry sync.
- `Integrations/Registry/` and `Integrations/Community/` — community catalog and service integration.
- `Integrations/Quota/` — optional quota client.
- `Workspace/` — local Workspace and generated-site preview servers.
- `Security/` — Vault encryption and shared path/reparse-point guards.
- `assets/workspace/index.html` — embedded Workspace presentation.
- `assets/brand/ziplang-avatar.svg` — source-of-truth monochrome avatar.

This is the current source organization. It does not mean every target ecosystem layer already has a stable independent API.

## Compatibility and implementation status

- Existing 0.2.x declarative `.zl` project files remain supported during migration.
- The general-purpose language constructs in [LANGUAGE_DESIGN_V0.3.md](LANGUAGE_DESIGN_V0.3.md) are design targets until parser, semantic validation, runtime behavior, and tests are complete.
- ZIP Builder and local project operations remain offline-capable and must not depend on AI, network access, or monthly tokens.
- GitHub import is project-content import, not ZipLang installation.
- On-demand GitHub module access remains planned until bootstrap, versioned manifests, integrity checks, safe caching, and platform tests are complete.

## Runtime modes

- **Full runtime:** self-contained local CLI; core capabilities work offline.
- **GitHub project import:** downloads a repository snapshot into a local project folder.
- **On-demand module access:** planned capability retrieval; not a released command yet.
- **Workspace:** local developer interface, loopback-only by default.
- **Preview:** local generated web output; LAN access is explicit opt-in.
- **GitHub Actions:** CI/build integration, not a hosted ZipLang execution service.

## Core trust boundaries

- Repository, registry, package, and imported project content is untrusted.
- Package installation downloads source files only; it must never execute package scripts.
- Every path derived from source or an archive must be proven to remain inside its destination root.
- Credentials must not be serialized into project files, manifests, commits, ZIPs, or logs.
- A token may gate optional remote services only; it must not gate local language execution or local ZIP creation.
- `.zlp` reset files must be parsed as a strict allowlisted ZipLang format, never executed as shell or Batch scripts.
- Workspace binds to loopback by default. LAN preview is separate, explicit, read-only, and token-protected.

## Normative documents

- [ECOSYSTEM_ARCHITECTURE.md](ECOSYSTEM_ARCHITECTURE.md) — target system architecture and trust boundaries.
- [ROADMAP.md](ROADMAP.md) — staged milestones and release gates.
- [LANGUAGE_DESIGN_V0.3.md](LANGUAGE_DESIGN_V0.3.md) — proposed general-purpose language syntax.
- [SPECIFICATION.md](SPECIFICATION.md) — currently supported project-description syntax.
- [LANGUAGE.md](LANGUAGE.md) — user-facing language guide.
- [USAGE_MODES.md](USAGE_MODES.md) — installation, import, and planned on-demand access.

## Compatibility policy

Changes to source grammar, project manifests, package metadata, or public CLI behavior require explicit versioning, migration notes, and automated tests. Preserve working behavior until its replacement passes Windows and Linux validation.
