# Changelog

## Unreleased — Doeakland runtime integration

- Add `ziplang doeakland run|check` to forward commands to the installed Doeakland CLI without shell invocation.
- Record the initial Doeakland interpreter subset and direct Python, Windows Batch, and PowerShell execution path.
- Preserve existing ZipLang calcutol adapters as the no-Doeakland-key compatibility path.
- Specify product-scoped monthly keys, public-IP/installation binding, createkey/resetkey commands, five-minute online heartbeat and fail-closed expiry enforcement, and the summer.cmd launcher contract.
- Clarify that the Doeakland sandbox bridge is protected by a Doeakland-scoped key; authentication/bootstrap commands remain available without one.
- Add summer.cmd as a double-clickable persistent-CMD launcher prototype; it detects the ZipLang CLI but does not validate keys.
- The initial Doeakland interpreter subset is implemented; the production monthly key issuer and full language roadmap remain incomplete.


## Unreleased — Doeakland sandbox bridge

- Add `ziplang sandbox run --language <id> <source>` to forward foreign-language source execution to the Doeakland Docker sandbox without shell invocation.
- Document Doeakland as the primary language foundation and clarify that existing `calcutol` calls are not automatically sandboxed by this explicit CLI bridge.


## 0.3.1 — Doeakland contract verification and strict ZIP integrity (2026-12-10)

- Verify the complete Doeakland 0.202 registry as a six-adapter release, rather than validating only the adapter currently being invoked.
- Add `ziplang registry verify` for explicit offline registry/schema/provenance/argument-policy verification.
- Align the Java source-file invocation with the declared UTF-8 argument contract.
- Version new ZIP integrity manifests as schema 2 with ZipLang product/version identity while retaining schema 1 verification compatibility.
- Make `ziplang verify` require a valid integrity manifest by default; legacy structural verification requires explicit `--allow-legacy`.
- Reject Unicode-normalization aliases and file/directory prefix collisions in ZIP entry paths.


## 0.3.0 — Unified language runtime and ZIP integrity (2026-12-10)

- Promote typed .zl source detection and validation into the standard check, analyze, and run commands while preserving the declarative 0.2 project pipeline.
- Route Python, Node.js, Java, C, C++, and Go through one Doeakland 0.202 runtime host and require supported registry entries with schema version 2.
- Validate adapter provenance, fixed invocation contracts, executable allowlists, manual installation, no-shell execution, cancellation, timeout, and bounded UTF-8 output.
- Add release CI prerequisites and integration execution for all six language toolchains on Linux, Windows, and macOS.
- Embed a SHA-256 manifest in newly created ZIP archives and verify every packaged file against its recorded length and digest.
- Add strict ziplang verify <archive.zip> --require-manifest; legacy ZIPs remain structurally verifiable but are not reported as manifest-verified.
- Preserve existing declarative project files and ZIP assets; document that foreign code runs with the current user's OS permissions and is not sandboxed.

## 0.2.2 — Phase 11 Security Hardening (2026-12-08)

- Added shared project path validation and symbolic-link/reparse-point protection for Workspace, Preview, ZIP packing, GitHub import destinations, and package install roots.
- Hardened the local Workspace against cross-origin/cross-site mutations and oversized declared request bodies; kept it loopback-only.
- Excluded `.ziplang/secret.key` from Workspace exports and prevented ZIP/export enumeration from following symbolic links.
- Kept GitHub push credentials out of Git process command-line arguments.
- Added Windows/Ubuntu CI coverage for Workspace origin checks, path traversal, symlink escapes, and updated source paths.


## 0.2.1 — Phase 9.1 Package Manager & Safe Uninstall (2026-12-08)

- Added `ziplang pkg uninstall <name>` to remove an installed package from the project-local `packages/` directory with an explicit confirmation prompt.
- Added a 0–100% uninstall progress indicator and `--yes` for AI/automation workflows.
- Package manifest registration is removed only after filesystem cleanup succeeds; unregistered-only packages must still use `pkg remove`.
- Added path-boundary checks, rejection of linked install roots, safe removal of nested symbolic links without traversing their targets, and explicit cleanup of the package root directory.
- Preserved project source files, generated ZIP files, settings, and other packages; documented the difference between `pkg remove` and `pkg uninstall`.
- Expanded the package CLI smoke test to install and uninstall a real GitHub repository package.


## 0.2.0 — Phase 9 UI component catalog expansion (2026-12-08)

- Added responsive `image` and native `video` UI components with optional alt text and poster images.
- Added external `link`, `badge`, and `divider` components for richer project interfaces.
- Enabled the new components at the top level and inside nested UI containers.
- Restricted media and link sources to absolute HTTP/HTTPS URLs and encoded rendered HTML attributes.
- Added component catalog documentation and expanded cross-platform CI smoke coverage.

## 0.1.0 — initial source foundation

- Added `.zl` DSL interpreter and CLI command skeleton.
- Added file/folder creation, `addfile`, and `codezip` mapping blocks.
- Added basic custom UI tree, global theme, buttons, embeds, cards and inputs.
- Added web HTML output and generated Windows WPF/WebView2 desktop project.
- Added Git clone/push helpers using `GITHUB_TOKEN` for HTTPS authentication.
- Added optional persistent 10 exports/hour/IP limit API.
- Added GitHub Actions Linux and Windows workflows, examples and documentation.
