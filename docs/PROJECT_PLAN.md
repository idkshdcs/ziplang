# ZipLang project plan

> Status: implementation plan, drafted 2026-12-08. Release scope and acceptance gates are tracked in [ROADMAP.md](ROADMAP.md); the current `.zl` contract is defined in [SPECIFICATION.md](SPECIFICATION.md).

## 1. Product definition

**ZipLang is a local-first project builder and ZIP package tool with a small Python-inspired declarative language.**

The primary workflow is:

1. Create or import a project.
2. Describe files and optional UI in a `.zl` file.
3. Validate and build the project.
4. Package the project as a normal `.zip`.
5. Optionally install source-only community packages into the project.

The CLI is the core product. The local Workspace is a convenience UI over the same project operations; it is not a separate platform. GitHub, Community Registry, encryption, LAN preview, and quota enforcement are optional integrations, not the product's center.

### What ZipLang is not (yet)

- Not a general-purpose Python replacement or fully featured programming language.
- Not an IDE competing with VS Code.
- Not a hosted SaaS, social network, or package marketplace with a moderation team.
- Not a malware scanner or trust authority for downloaded packages.
- Not a production-grade multi-tenant quota service.
- Not a promise that arbitrary generated desktop projects work on every Windows machine.

Use the phrase **"Python-inspired project description language"** in public descriptions until the parser supports real expressions, variables, functions, control flow, and imports.

## 2. Priority order

### P0 — Stabilize the existing product (next milestone)

- Keep `init`, `check`, `build`, `pack`, `import/use`, and package install/uninstall working.
- Make version output, help text, README, CHANGELOG, and VERSION agree.
- Add automated tests for path traversal, ZIP contents, package install/uninstall, malformed input, and failure recovery.
- Establish a reproducible Windows and Ubuntu build/test matrix.
- Document what is implemented versus planned; remove claims that imply a feature is production-ready when it is not.

### P1 — Make the core maintainable

Split the monolithic CLI/interpreter implementation into explicit components without changing command behavior:

- CLI command routing and argument parsing.
- Language lexer/parser and syntax diagnostics.
- Project execution and safe file operations.
- UI model and web/desktop generators.
- ZIP packer.
- GitHub import/push integration.
- Package manager and registry client.
- Workspace and preview servers.
- Vault encryption as an isolated optional module.

Introduce interfaces only where they create a real boundary or enable tests. Avoid a large plugin framework or premature dependency injection.

### P2 — Security and trust boundaries

- Treat all GitHub/community content as untrusted input.
- Never execute package scripts during install; keep packages source-only.
- Enforce canonical destination-root checks for every extracted/imported path.
- Reject ZIP slip paths, unsafe symlinks/reparse points, oversized archives, and suspicious file counts.
- Keep Git tokens and encryption secrets out of source files, manifests, logs, and command-line arguments.
- Keep Workspace bound to loopback by default. LAN preview must remain opt-in, read-only, token-protected, and clearly documented as HTTP on a trusted network only.
- Do not trust forwarded IP headers unless the immediate proxy is explicitly trusted.
- Treat the current JSON quota store as single-process development infrastructure, not a scalable production limiter.
- Add security tests before advertising any feature as safe.

### P3 — Grow the language only after the core is tested

Recommended language implementation sequence:

1. Tokenizer with source locations.
2. Expression parser and typed syntax tree.
3. Literal values, variables, and assignments.
4. Arithmetic, comparison, and boolean operators.
5. Scoped blocks and conditionals.
6. Functions and parameters.
7. Bounded loops and iteration limits.
8. Imports with explicit project-root resolution and cycle detection.

Do not add all language features at once. Each stage needs parser tests, runtime tests, error-location tests, and a documented grammar.

### Deferred — Freeze these until P0/P1 are healthy

- New IDE/editor features.
- Third-party executable plugins.
- Large hosted Community features or social features.
- Public production IP quota service.
- New encryption formats, key management, or cloud sync.
- More language starter branches and integrations.
- New UI component catalog expansion.

Existing implementations remain available where they work; this is a feature freeze, not a forced deletion.

## 3. Target repository layout

This is the intended destination, not a demand to move every file in one commit:

```text
src/
  ZipLang.Cli/
    Commands/             command handlers and CLI entry point
    Runtime/              tokenizer, parser, AST, interpreter
    Project/              project model and safe file operations
    Generators/
      Web/
      Desktop/
    Packaging/            ZIP creation and validation
    Integrations/
      GitHub/
      Registry/
    Packages/             package install, verify, uninstall
    Workspace/            local workspace and preview servers
    Security/              vault and shared security helpers
  ZipLang.LimitServer/    optional, isolated quota API
tests/
  ZipLang.Tests/
  ZipLang.Cli.Tests/
docs/
examples/
registry/
.github/
```

Move one cohesive area at a time. Keep public CLI commands stable during the refactor. Do not rename namespaces or public APIs without tests and a migration note.

## 4. Definition of done for the stabilization milestone

- A clean checkout builds with the documented .NET SDK.
- Windows and Ubuntu CI both pass.
- A sample project can be initialized, checked, built, and packed.
- ZIP output contains only intended project files and cannot include the output ZIP recursively or leak secret files.
- Import/package extraction cannot write outside its destination.
- Package install, verify, remove, and uninstall have explicit and tested semantics.
- Workspace and preview default to localhost; LAN mode requires explicit opt-in.
- Help, README, language reference, and actual CLI behavior match.
- Every feature is labelled as implemented, experimental, or planned.

## 5. Naming and positioning

"ZipLang" may be confused with compression utilities or unrelated language projects. Keep the repository name for now to avoid breaking links, but always pair the name with a descriptive tagline:

**ZipLang — a local-first project builder and ZIP packaging language.**

Before publishing a release, check name availability and trademark/search confusion. A rename should be a deliberate project-wide decision, not an incidental code cleanup.

## 6. Working rules

- One milestone and one primary objective per pull request.
- No new feature work while a P0 regression is open.
- Every behavior change needs an automated test or a documented reason why it cannot be tested yet.
- Never mark Windows support complete based only on Linux CI.
- Never describe structural package verification as malware scanning.
- Keep the main branch releasable; use short-lived feature branches and reviewable pull requests.
