# ZipLang Ecosystem Roadmap

**Product:** ZipLang — an independent, local-first programming ecosystem with its own language.  
**Baseline:** Existing 0.2.x CLI, project-description language, Workspace, packages, GitHub import, and ZIP tools.  
**Roadmap status:** Ecosystem direction adopted 2026-12-09.

ZipLang is built for both humans and AI tools. They use the same language, runtime, project formats, and permission checks. AI is an optional interface, not a dependency. ZIP creation remains an offline-capable feature inside the ecosystem rather than the product's sole identity.

See [ECOSYSTEM_ARCHITECTURE.md](ECOSYSTEM_ARCHITECTURE.md) for boundaries, trust rules, and the current-versus-target implementation map.

## Product invariants

1. Local language execution, local project work, and ZIP creation work without network access after installation.
2. Monthly tokens, when implemented, gate only explicitly authenticated remote services.
3. Existing working CLI, import, package, Workspace, and ZIP behavior is preserved until replacements pass tests.
4. No downloaded community package or imported project script is executed automatically.
5. No performance, memory, security, or platform-support claim is made without repeatable evidence.
6. Windows and Ubuntu CI are required for runtime and language changes.

## Staged roadmap

### Stage 0 — Stabilize the current foundation

**Goal:** Make the existing repository a reliable base for the larger ecosystem.

- [x] Local ZIP creation with SHA-256 per-file manifests and strict manifest verification.
- [x] GitHub project import kept separate from full ZipLang installation.
- [x] Source-only package install, verification, remove, and uninstall.
- [x] Local Workspace and developer preview.
- [x] Windows, Ubuntu, and macOS CI workflows, including actual six-language adapter execution.
- [ ] Keep all required CI jobs green on the release branch before merging.
- [x] Resolve lexer source-span regressions and keep source-located diagnostics in the release test suite.
- [x] Separate implemented features from design targets in the 0.3.0 language and ecosystem docs.

### Stage 1 — Language foundation

**Goal:** Make ZipLang a real general-purpose language without breaking existing declarative project files.

- [x] Source-aware lexer and token source spans (foundation).
- [x] Initial parser and AST foundations for existing syntax.
- [x] Finalize grammar and compatibility/mode detection for the implemented 0.3 subset.
- [x] Parse variable declarations and references with mandatory `-ru`.
- [x] Add explicit `number`, `string`, `boolean`, and `any` types, expression evaluation, and diagnostics.
- [x] Implement `re` / `rit` conditions.
- [x] Implement `input(...)` display and `output(...)` prompt/read semantics.
- [x] Implement `rep { ... }:} riot start -> end` with inclusive range semantics.
- [ ] Finalize and publish an iteration value name/scope; no public loop variable is exposed yet.
- [x] Add parser, semantic, interpreter, and compatibility tests.

### Stage 2 — Runtime and resource system

**Goal:** Separate language semantics from execution services.

- [x] Implement the local v0.3 runtime pipeline and a unified no-shell host for Doeakland adapters.
- [x] Implement `ru` selective local .zl module resolution and loading.
- [ ] Specify module versioning, dependency resolution, cross-module exports, caching, lifetime, and unloading.
- [x] Add safe cancellation checkpoints.
- [x] Watch the active main source and each loaded module while it executes; stop safely when a watched file changes and do not silently restart.
- [x] Add source, module-count, output, and process-time limits with deterministic temporary-file cleanup.
- [ ] Benchmark startup, peak memory, allocations, and throughput against documented workloads.

### Stage 2.1 — Doeakland supported language adapters

**Goal:** Make external language delegation a versioned, local, reproducible runtime feature.

- [x] Release Doeakland 0.202 with registry schema version 2.
- [x] Publish supported adapters for Python, Node.js, Java, C, C++, and Go with explicit upstream repository and branch provenance.
- [x] Pin each language's argument contract, platform executable allowlist, manual-install policy, timeout, cancellation, and output capture.
- [x] Execute all six languages through one ZipLang 0.3.0 process host without shell interpolation.
- [x] Test the real Doeakland registry and all six runtimes on Linux, Windows, and macOS CI.
- [x] Synchronize one ZipLang example and one adapter note for every supported language.
- [ ] Add stronger OS-level sandboxing before any claim that foreign code is isolated; current code inherits the user's OS permissions.

### Stage 3 — Ecosystem package and developer APIs

**Goal:** Make the runtime and tools usable as one coherent platform.

- [ ] Versioned project and package manifests.
- [ ] Stable module manifest with integrity digests and runtime compatibility.
- [ ] Verified local module cache and explicit version pinning.
- [ ] Shared project inspection/editing APIs used by CLI and Workspace.
- [ ] Improve diagnostics, debugging, testing, and project navigation.
- [ ] Keep package installation source-only; do not introduce implicit install-script execution.
- [ ] Keep ZIP Builder local, safe, reproducible, and independent of remote services.

### Stage 4 — AI interface

**Goal:** Let AI agents work with ZipLang projects safely through the same public capabilities as humans.

- [ ] Machine-readable help, diagnostics, and command results.
- [ ] Structured project inspection and editing operations.
- [ ] Explicit capability and filesystem permissions.
- [ ] Safe non-interactive command modes for automation.
- [ ] Audit-friendly results without exposing secrets.
- [ ] Tests proving AI-facing operations cannot bypass human-facing validation.
- [ ] No required model API or hosted AI service in the core runtime.

### Stage 5 — Security and remote identity

**Goal:** Add optional remote identity without making local ZipLang dependent on a token.

- [ ] Threat model and protocol review before implementation.
- [ ] Cryptographically secure token generation and server-side expiry validation.
- [ ] Requested one-month lifetime and requested two-part token display format.
- [ ] Store credentials using OS-protected storage where available; never put real credentials in source, repository, ZIPs, or logs.
- [ ] Define device binding and revocation semantics without relying on a fragile hardware fingerprint.
- [ ] Define the `.zlp` file as a strict declarative, allowlisted format beginning with `@zipland-echo`.
- [ ] Support the requested reset operations: ZipLang, reset token, token active, and network.
- [ ] Revoke the old token at reset start, then activate the replacement only after secure local storage succeeds.
- [ ] Provide a separately authenticated recovery/bootstrap path so network interruption cannot permanently lock out a user.
- [ ] Build the progress and one-time copy UI only after the protocol is safe.
- [ ] Ensure expired tokens never block offline execution, editing, or ZIP creation.

The token format, one-month lifetime, immediate revocation, and `.zlp` UX are requirements under design, not implemented features.

### Stage 6 — Optional network and community capabilities

**Goal:** Make network integrations modular and safe.

- [ ] Minimal bootstrap for on-demand command/module access.
- [ ] Fetch only the requested versioned module.
- [ ] Verify trusted manifests and module digests before loading.
- [ ] Cache verified modules for offline reuse.
- [ ] Support explicit version pinning and cache inspection/removal.
- [ ] Keep GitHub import, runtime installation, and on-demand module access as separate workflows.
- [ ] Continue community registry review and source-only distribution.

### Stage 7 — Stable ecosystem release

Release only when all gates are met:

- Clean checkout builds and tests on Windows, Linux, and macOS.
- The language specification matches parser and runtime behavior.
- Existing project-description compatibility is tested.
- Local core features work offline.
- Module integrity, package safety, path safety, and secret handling have automated tests.
- AI-facing operations follow the same permission model.
- ZIP and import extraction pass security and reproducibility tests.
- Runtime performance claims have reproducible benchmarks.
- Release archives have checksums and documented provenance.
- All known limitations and optional network requirements are documented.

## Working rules

1. One coherent milestone per pull request; split work when review or testing would become unclear.
2. Never merge while required CI checks are failing.
3. Never replace a working subsystem solely for stylistic reasons.
4. Every user-visible syntax or behavior change needs tests, examples, and documentation.
5. Keep design drafts visibly separate from implemented features.
6. Do not execute arbitrary scripts from imported projects or community packages.
7. Do not commit real tokens, private keys, or credentials.
8. Prefer simple, inspectable boundaries over premature microservices or plugin complexity.
