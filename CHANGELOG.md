# Changelog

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
