# ZipLang Roadmap

**Product:** ZipLang — a local-first project builder and ZIP packaging language.  
**Current baseline:** 0.2.2  
**Roadmap status:** Adopted 2026-12-08

This roadmap freezes scope around the core project-building workflow. New IDE, marketplace, cloud, and runtime-AI features are deferred until the 1.0 foundation is stable.

## Product scope for 1.0

ZipLang 1.0 is expected to provide:

- A local-first CLI project builder.
- A documented .zl language with lexer, parser, AST, and interpreter.
- Safe project file and directory creation.
- Web and Windows desktop project generation.
- Reproducible ZIP packaging.
- A basic source-only community package registry.
- Explicit GitHub repository import and push.
- Windows and Linux builds and automated tests.
- Versioned project manifest and project identity.

The CLI is the core product. Workspace is a local convenience interface, not a separate platform.

## Release sequence

### 0.2.x — Stability

**Goal:** Stabilize existing behavior without broadening product scope.

- Keep CLI, build, ZIP, GitHub import/push, package operations, and Workspace usable.
- Keep README, help, VERSION, CHANGELOG, and CI descriptions consistent.
- Fix regressions before new features.
- Keep security-sensitive integrations optional and clearly labelled.
- Maintain Windows and Ubuntu CI.

### 0.3 — Language Core

**Goal:** Replace ad-hoc line scanning with a real language pipeline and introduce a general-purpose ZipLang source mode without breaking existing declarative project files.

- [x] Initial source-aware lexer and token source spans (foundation only; not yet wired into production parsing).
- [x] Parser and AST for the existing syntax.
- [x] Structured syntax diagnostics.
- [ ] Finalize the new language grammar using docs/LANGUAGE_DESIGN_V0.3.md.
- [ ] Add mandatory -ru variable declarations, expressions, and scoped conditions (re / rit).
- [ ] Add console calls with the agreed input()/output() semantics.
- [ ] Add rep blocks with the inclusive riot range modifier.
- [ ] Add selective ru resource loading with deterministic resolution and explicit resource lifetime.
- [ ] Add safe source-change cancellation for active execution.
- [ ] Separate the new interpreter path from the existing 0.2.2 project-description execution path.
- [ ] Add Windows and Ubuntu tests for each grammar, runtime, and compatibility milestone.

The new syntax is a design draft until the relevant lexer, parser, semantic validation, and interpreter behavior are implemented and tested. Existing 0.2.2 files remain supported during migration.

### 0.4 — Project and Package Format

**Goal:** Make project identity and package metadata deterministic.

- Stable project ID using the ZL- prefix.
- One persistent project secret; never regenerate it during ordinary sync.
- Keep secrets outside Git, public ZIPs, logs, and .zl source.
- Versioned manifest/schema metadata.
- Forward-compatible handling of unknown manifest fields.
- Safe package install/verify/uninstall with no install-script execution.

### 0.5 — Test and Security Hardening

**Goal:** Establish repeatable evidence for core behavior.

- Dedicated automated test project(s).
- Parser, interpreter, filesystem, generator, ZIP, import, and package tests.
- ZIP-slip, traversal, symlink/reparse-point, archive-size, and file-count tests.
- LAN preview token and origin checks.
- GitHub credential handling tests.
- Windows and Linux CI with no ignored platform-specific failures.
- Document quota limitations after restart when using single-process in-memory/file storage.

### 1.0 — Stable Release

Release only when all gates are met:

- Clean checkout builds on Windows and Linux.
- Required CI jobs pass on the release commit.
- Core CLI workflow is covered by automated tests.
- Language and manifest specifications match implementation.
- ZIP and import extraction pass security tests.
- Windows desktop output is built and smoke-tested on Windows.
- Release archives have checksums and documented provenance.
- Known limitations and experimental integrations are disclosed.

## Deferred until after 1.0

- Complex plugin marketplace and third-party executable plugins.
- Cloud multiplayer and hosted collaboration.
- AI execution inside the runtime.
- Pull-request automation.
- Real-time interactive UI without a stable event/data model.
- Expanding the component catalog for its own sake.
- Production multi-instance quota infrastructure.

## Working rules

1. One primary objective per pull request.
2. No scope expansion while a core regression is open.
3. Every behavior change requires an automated test or a documented test limitation.
4. Never claim Windows support based only on Linux CI.
5. Never execute scripts supplied by community packages.
6. Update specification, examples, and changelog with user-visible syntax changes.
7. Merge only after required CI checks are green.
