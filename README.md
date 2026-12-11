# ZipLang

<p align="center">
  <img src="assets/brand/ziplang-avatar.svg" alt="ZipLang monochrome avatar" width="180" />
</p>

**ZipLang** is an open-source, local-first developer environment and code orchestrator for humans and AI tools. It provides a compact `.zl` control layer, project/runtime tools, and no-shell adapters that can delegate code to installed languages such as Python, Node.js, Java, C, C++, and Go. It does not need to replace every language with a separate general-purpose language of its own. ZIP creation remains a built-in capability; protected commands validate the product-scoped key against the deployed issuer before running.

> Current implementation status: **ZipLang 0.3.1**. The release promotes the typed `.zl` runtime into the standard `check`, `analyze`, and `run` commands while preserving the existing declarative 0.2 project workflow. The runtime uses a single Doeakland 0.202 adapter host for Python, Node.js, Java, C, C++, and Go. Newly packed ZIPs include a SHA-256 manifest and can be verified strictly. Cross-module exports, package-backed resolution, and the AI interface remain future work. A separate Doeakland language/runtime path is available through the Doeakland 0.202 CLI. Product-scoped key clients, issuer API source, online revocation/IP checks, and five-minute heartbeats are implemented; the issuer still must be deployed and provisioned before real keys can be issued.

> Product direction and boundaries: read the [ecosystem architecture](docs/ECOSYSTEM_ARCHITECTURE.md), [ecosystem roadmap](docs/ROADMAP.md), and [language design draft](docs/LANGUAGE_DESIGN_V0.3.md). Existing local ZIP and project workflows must remain usable offline.

## Runtime modes

- **CLI:** run locally with the .NET 10 SDK.
- **GitHub Actions:** build `.zl` projects in a repository using the included workflow.

## Releases and artifact integrity

The runtime release workflow publishes self-contained `win-x64` and `linux-x64` archives. Each archive is smoke-tested, accompanied by a SHA-256 checksum, and receives a GitHub build-provenance attestation.

Verify the downloaded archive before extracting it:

- Windows: compare `(Get-FileHash .\\ZipLang-win-x64.zip -Algorithm SHA256).Hash` with the value in `ZipLang-win-x64.zip.sha256`.
- Linux: run `sha256sum -c ZipLang-linux-x64.tar.gz.sha256`.

For project ZIP contents, run `ziplang verify project.zip` before extraction. New CLI and Workspace exports include a versioned per-file SHA-256 manifest; legacy archives without one require the explicit `--allow-legacy` option for structural verification.

The Windows executable is **not currently Authenticode code-signed** because the project has no signing certificate. GitHub provenance attests how the archive was built; it is not a replacement for Windows publisher signing or an antivirus scan.

## UI output modes

- **Web:** generates `dist/web/index.html` with CSS and JavaScript. Build and pack reject symbolic links/reparse points in generated `dist/web` and `dist/desktop` output paths, and the pack step also validates its ZIP-copy destination and `index.html` before synchronizing generated output.
- **Desktop:** generates a WPF + WebView2 project under `dist/desktop` for Windows 10/11. Build that generated project on Windows with .NET 10 and the WebView2 Runtime installed.
- **Both:** generates both outputs.

## Quick start

Install the .NET 10 SDK, then (Windows users can run `build.bat` and call `ziplang.bat`):

```bash
dotnet build src/ZipLang.Cli/ZipLang.Cli.csproj -c Release
# Windows: src\ZipLang.Cli\bin\Release\net10.0\ziplang.exe init MyProject
# Cross-platform: dotnet run --project src/ZipLang.Cli -- init MyProject
cd MyProject
# Or use the Windows wrapper from this project folder:
..\ziplang.bat build main.zl --target both
..\ziplang.bat pack main.zl
# Cross-platform direct invocation:
dotnet ../src/ZipLang.Cli/bin/Release/net10.0/ziplang.dll build main.zl --target both
```

Build the sample in an isolated workspace (so generated files do not mix with the ZipLang source repository):

```bash
mkdir -p HelloZipLang
cp examples/hello.zl HelloZipLang/main.zl
cd HelloZipLang
dotnet ../src/ZipLang.Cli/bin/Release/net10.0/ziplang.dll build main.zl --target both
dotnet ../src/ZipLang.Cli/bin/Release/net10.0/ziplang.dll pack main.zl
```

## ZipLang 0.3.1 language

Typed source is automatically detected by the standard CLI. Existing declarative 0.2 project files continue to use the compatible project pipeline:

```zl
name-ru: string = output("Your name: ")
input("Hello, " + name-ru)

age-ru: number = 18
active-ru: boolean = true

re(name-ru = "Alex") {
    input("Welcome back")
}
rit {
    input("Nice to meet you")
}

rep {
    input("ZipLang repeats this")
}:} riot 1 -> 3
```

Run it with `ziplang run main.zl` and check variable declarations/references with `ziplang check main.zl` or `ziplang analyze main.zl`. Variables require explicit types: `number`, `string`, `boolean`, or `any`. This runtime is supported for the documented language subset. Delegate snippets with `calcutol:python(...)`, `calcutol:nodejs(...)`, `calcutol:java(...)`, `calcutol:c(...)`, `calcutol:cpp(...)`, or `calcutol:go(...)`. Python and Node.js use local runtimes; Java requires Java 11+ source-file support; C and C++ require a local GCC/Clang toolchain; Go requires the local Go toolchain. Install these yourself and place them on PATH—ZipLang never downloads runtimes or compilers. Each snippet is limited to 64 KiB, execution to 30 seconds, and stdout/stderr to 1 MiB each. Foreign code inherits the current user's OS permissions and is not sandboxed, so run trusted code only. Verify the local Doeakland contract with `ziplang registry verify`. For isolated foreign-language execution, install Doeakland 0.202 with Docker and use `ziplang sandbox run --language python ./main.py` (also supports Node.js, Java, C, C++, and Go). This explicit sandbox command does not silently change existing `calcutol` execution. See [Doeakland integration](docs/DOEAKLAND_INTEGRATION.md). To load a local module, add `ru("modules/greetings.zl")`; module paths are relative to the calling file, nested modules resolve relative to their parent, and each module runs at most once per execution. Only relative `.zl` files inside the project root are allowed; path traversal and symlink escapes are rejected. The loader currently limits a run to 128 modules and each module to 2 MiB. Modules are self-contained for now; cross-module variable exports and package-registry resolution are not implemented. Existing declarative 0.2 project files keep their current behavior.

## Create a ZIP from any folder

You do **not** need a `.zl` file or an AI-generated archive. ZipLang can package an ordinary folder directly:

```cmd
ziplang zip "C:\Projects\MyProject" --output "C:\Exports\MyProject.zip"
```

From inside the folder, the short form is:

```cmd
ziplang zip . --output MyProject.zip
```

If `--output` is omitted, ZipLang creates `<folder-name>.zip` in the current working directory. Existing output files are protected; add `--force` only when you intend to replace one. User-owned ZIP assets are included, while symbolic links, common build metadata folders, and ZipLang's project secret key are excluded.

See [the ZIP Builder guide](docs/ZIP_BUILDER.md) for Windows and cross-platform examples. The builder also applies safe credential exclusions and supports a project-level `.ziplangignore` file.

## Windows 10: beginner-friendly launchers

You can start the local visual Workspace with three commands after installing the free .NET 10 SDK:

```cmd
git clone https://github.com/idkshdcs/ziplang.git
cd ziplang
ziplang-start.bat
```

The launcher checks for .NET 10, builds the CLI when needed, starts the Workspace in a separate CMD window, and opens `http://127.0.0.1:4783`. Keep the server window open while using Workspace. No GitHub sign-in is required to browse or import public repositories.

Create a starter project with one command from the ZipLang repository folder:

```cmd
new-project.bat HelloWorld
cd HelloWorld
..\ziplang.bat check main.zl
..\ziplang.bat preview main.zl
```

The generated project is local. To publish or share it through GitHub, configure your own repository and credentials; ZipLang does not upload projects without your action. The launchers do not install the .NET SDK automatically.

## Workspace Dashboard

The local Workspace also includes a beginner-friendly **Dashboard**. Start it with `ziplang-start.bat`, open `http://127.0.0.1:4783`, then select **Dashboard** in the top bar. It summarizes file count, total project size, registered packages, recently changed files, file types, and the local project folder. Use **Refresh data** after making changes. The dashboard is read-only and keeps project information on the local machine.

See [Workspace Dashboard guide](docs/WORKSPACE_DASHBOARD.md) for the full walkthrough and current limitations.

## Community packages

ZipLang includes a lightweight, project-local package registry. Package sources are public GitHub repositories; installing a package does not require a GitHub account for public repositories.

```cmd
ziplang pkg add ui-kit https://github.com/community/ui-kit
ziplang pkg install ui-kit
ziplang pkg list
```

Packages are installed under `packages/<name>/`. The manifest is stored in `.ziplang/packages.json`, so package registrations travel with the project. To install every registered package, run `ziplang pkg install`. To remove a registration while keeping its installed files, run `ziplang pkg remove ui-kit`. To fully uninstall an installed package, run `ziplang pkg uninstall ui-kit`; ZipLang asks for confirmation and displays a 0–100% progress bar while removing only the package-owned `packages/ui-kit/` directory. For AI/automation, use `ziplang pkg uninstall ui-kit --yes`. The package manifest entry is removed only after file cleanup succeeds. Project ZIP files, source code outside that package directory, `.ziplang` settings, and other packages are preserved. Symbolic-link/reparse-point package roots are rejected, and nested links are removed as links without traversing their targets.

Package repositories are downloaded as source files only. ZipLang does not execute package install scripts or automatically run downloaded code. Review community source before using it. Private GitHub repositories require a suitable `GITHUB_TOKEN`.

The shared catalog is hosted as a public JSON file in this repository; no paid service or GitHub sign-in is needed to browse public packages. Search and install by name:

```cmd
ziplang pkg search ui
ziplang pkg info ui-kit
ziplang pkg install ui-kit
```

The first two commands read `registry/index.json`. Installing a name not already registered in the project resolves it from the Community Registry automatically. The initial catalog is intentionally empty until community submissions are reviewed. To submit a package, open a Pull Request following [registry/README.md](registry/README.md). New submissions must be `NOT VERIFIED`; only maintainers can grant the registry's `VERIFIED` status after review. This review label is separate from the local snapshot check performed by `ziplang pkg verify`.

Verify packages before using them:

```cmd
ziplang pkg verify ui-kit
ziplang pkg list
```

`NOT VERIFIED` means no verification has been run. `VERIFYING` is shown while checks are in progress. `VERIFIED` means the repository archive passed ZipLang import/path-integrity checks, contains files, and has a recorded SHA-256 content fingerprint. `VERIFICATION FAILED` means the checks could not complete; the reason is shown in `pkg list`. Verification also flags common executable/script file extensions for manual review. This is a structural integrity check, **not** a malware scan, code audit, or guarantee that a package is safe. Re-run verification after changing the repository version.

## UI themes and components

Choose a built-in theme for the current project:

```cmd
ziplang ui theme list
ziplang ui theme use ocean
ziplang ui theme show
```

Available themes: `midnight`, `ocean`, `forest`, `sunrise`, and `minimal`. The selection is saved in `.ziplang/theme.json` and is project-local. Run `ziplang build main.zl` or `ziplang preview main.zl` again to regenerate the UI. A `ui = { ... }` block in `main.zl` takes precedence over saved theme values for properties it defines.

List the built-in UI components:

```cmd
ziplang ui components
```

The current declarative component catalog includes `window`, `text`, `button`, `card`, `input`, `embed`, `image`, `video`, `link`, `badge`, and `divider`. Media and external-link sources must be absolute `http://` or `https://` URLs. Components can be used at the top level or nested inside supported containers. Component templates and third-party executable plugins are not part of this phase; downloaded packages remain source-only and are never automatically executed.

Example media components:

```python
window "Project showcase":
    text "Watch the demo"
    image "https://example.com/preview.png":
        alt = "Project preview"
    video "https://example.com/demo.mp4":
        poster = "https://example.com/poster.png"
    link "Open the project":
        url = "https://example.com"
    badge "BETA"
    divider
```


## Language quick reference

```python
namezip = "MyProject"

createfolder "src"
createfile "src/main.py"
addfile "src/main.py" = """
print("Hello from ZipLang!")
"""

window "My App":
    theme = "dark"
    background = "#10131c"
    width = 960
    height = 640
    text "Welcome!"
    button "Download ZIP":
        color = "#7857ff"
        icon = "download"
        action = "downloadzip"
    embed "ProjectInfo":
        title = "My project"
        description = "Created with ZipLang"
        color = "#7857ff"
        footer = "ZipLang"

buttondownloadzip = True
```

Global UI theme can be customized with a `ui = { ... }` block (background, panel, accent, text color, font, radius and max width). Buttons support `downloadzip`, `alert`, and `openurl` actions. Embeds support title, description, color, footer, image and URL.

Supported in v0.1.0: `namezip`, `createfolder`, `createfile`, `addfile` (single or triple-quoted content), `window`, `text`, `card`, `input`, `button`, `embed`, `buttondownloadzip`, `codezip` file-map blocks, `github` metadata assignment, comments, and nested UI properties. UI properties are currently rendered as a starter set; more styling and event behavior will be added in later releases.

## Language branches

ZipLang keeps language starter packs on separate Git branches so users can choose only the ecosystem they want. The shared CLI/runtime stays on `main`; language branches add examples and starter files under `templates/<language>/`.

Available branches:

| Branch | Language / project type |
| --- | --- |
| `lang/python` | Python |
| `lang/javascript` | JavaScript / Node.js |
| `lang/typescript` | TypeScript / Node.js |
| `lang/html-css` | HTML, CSS and browser JavaScript |
| `lang/csharp` | C# / .NET |
| `lang/java` | Java |
| `lang/go` | Go |
| `lang/rust` | Rust |
| `lang/php` | PHP |
| `lang/ruby` | Ruby |
| `lang/kotlin` | Kotlin |
| `lang/swift` | Swift |

Import a language branch as a local project snapshot (no Git client or GitHub login needed for public repos):

```bash
ziplang use https://github.com/idkshdcs/ziplang/tree/lang/python MyPythonProject --template
ziplang use https://github.com/idkshdcs/ziplang/tree/lang/javascript MyJsProject --template
```

The `use` command is an alias for `import`. It downloads the selected branch into a new/empty destination folder. Add `--template` to extract that branch's `templates/<language>/` starter directly into the destination root. It does not install dependencies or execute imported code. Each language starter includes a `run.bat` launcher for Windows 10; install its runtime/toolchain first when required. To inspect the branch directly with Git, use `git clone -b lang/python https://github.com/idkshdcs/ziplang.git`.

## ZipLang Registry: one file can use a different language branch

The CLI can use the official ZipLang repository (or another public GitHub repository) as a free source registry. This does not require a Git client, GitHub account, paid server, or cloud hosting for public repositories. Run commands from your project folder:

```powershell
cd MyProject
ziplang "https://github.com/idkshdcs/ziplang"

# Map each local file to a different language branch and source file
ziplang branch add src/main.py lang/python templates/python/src/main.py
ziplang branch add web/app.js lang/javascript templates/javascript/src/index.js
ziplang branch add desktop/Program.cs lang/csharp templates/csharp/Program.cs

# Download/update all mapped files from their own branches
ziplang branch list
ziplang sync
```

The command creates `.ziplang/manifest.json` with a random public Project ID (for example `ZL-A1B2C3D4E5`) and a separate random 256-bit project secret in `.ziplang/secret.key`. The secret file is automatically added to `.gitignore`. The ID identifies the project; it is not an encryption key. Each mapped file has its own `lang/<language>` branch and source path, so one project can combine Python, JavaScript, C#, HTML/CSS, and other starter packs. Public GitHub source files can be downloaded without logging in. Private repositories need a suitable `GITHUB_TOKEN`.

### Encrypted project packages

Create a ZIP first, then encrypt it into the ZipLang `.zlp` container:

```powershell
ziplang pack main.zl --name MyProject.zip
ziplang secure-pack MyProject.zip MyProject.zlp
ziplang key
```

Send `MyProject.zlp` and the secret key through separate channels. On the receiving computer, set the key and decrypt:

```powershell
$env:ZIPLANG_PROJECT_KEY = "paste-the-secret-key-here"
ziplang secure-unpack MyProject.zlp MyProject.zip
```

The package uses the existing ZipLang Vault envelope (AES-256-GCM, PBKDF2-HMAC-SHA256, fresh random salt and nonce per encryption). Re-running secure-pack produces a new randomized encrypted payload. Keep the secret key private: anyone who has both the encrypted package and key can decrypt it; losing the key means the package cannot be recovered. The Project ID is public metadata and does not replace the secret key.

## GitHub import and push

Import a public repository:

```bash
ziplang import https://github.com/owner/repository MyImportedProject
```

Open the visual local workspace (GitHub Import, file browser/editor, ZIP export):

```bash
ziplang workspace
# Open http://127.0.0.1:4783 in your browser
```

Build and preview the generated web UI locally:

```bash
ziplang preview main.zl
# Opens the generated dist/web site at http://127.0.0.1:4784
# Optional custom port: ziplang preview main.zl --port 8080
```

By default, preview binds to `127.0.0.1` and is private to this computer. To open the generated UI on a phone, tablet, or another computer connected to the same Wi-Fi, explicitly enable LAN mode:

```bash
ziplang preview main.zl --lan
```

ZipLang prints one private URL per detected LAN IPv4 address. Open that URL on the other device; the URL contains a random 256-bit access token. The first visit exchanges the token for a short-lived browser-session cookie, and unauthenticated requests are rejected. Keep the URL private. LAN mode serves read-only web assets (GET/HEAD only), uses HTTP without TLS, and is intended only for a trusted private Wi-Fi network. Your router/firewall must allow connections to the displayed port (default `4784`). The token is regenerated every time the preview server starts and stops working when it exits. Press Ctrl+C to stop the server.

This LAN option applies to the generated web preview. The developer workspace remains bound to localhost only.

The workspace binds to localhost only and stores its current project in `ziplang-workspace/` under the current directory. It is a local developer tool, not a hosted multi-user service.

### ZipLang Community

Choose **Community** in Workspace to browse public project submissions. Each submission includes a project name, public GitHub repository URL, main language, and description. The gallery supports search, language filtering, opening the source repository, downloading its ZIP through GitHub, and importing the project directly into an empty local Workspace. Submissions are public and require a GitHub account to post; a maintainer may review or close inappropriate entries. This first Community Hub uses GitHub Issues as its public catalog rather than a separate hosted social network. The supported catalog contains 12 language families; Python is 1 of 12 (8.3%), exceeding the 2% minimum.

Push the current local repository:

```bash
ziplang push "Update project"
```

For HTTPS push authentication, set `GITHUB_TOKEN` as an environment variable using a fine-grained token with the minimum repository permissions required. Never put tokens in `.zl` files, source code, commits, or workflow logs. The CLI does not create a remote repository automatically; initialize a repository and configure its `origin` first.

## ZipLang Vault (.zlv)

ZipLang includes a versioned encrypted-file container. It uses **AES-256-GCM** for authenticated encryption, a fresh random 16-byte salt and 12-byte nonce per file, **PBKDF2-HMAC-SHA256** (600,000 iterations) for password-based key derivation, and a Base64URL text envelope prefixed with `ZLV1.`. The versioned header and parameters are authenticated as AES-GCM additional data, so tampering is detected.

Set a strong password in the environment (at least 12 characters; prefer a long unique passphrase) and encrypt/decrypt files:

```powershell
$env:ZIPLANG_VAULT_PASSWORD = "a-long-unique-passphrase"
ziplang vault encrypt MyProject.zip MyProject.zlv
ziplang vault decrypt MyProject.zlv MyProject-restored.zip
```

The password is never accepted as a command-line argument, so it is less likely to appear in shell history or process listings. Keep it safe: there is no password recovery, and losing it means losing access to the encrypted data. Base64URL is an encoding layer, not encryption. The Vault format is ZipLang-specific; its cryptography uses established .NET primitives rather than a home-made cipher. This initial version encrypts one file as a whole and does not yet encrypt individual files inside a ZIP or provide key rotation.

## ZIP export quota: 10 per public IP per hour

The optional `ZipLang.LimitServer` project provides a persistent JSON-backed endpoint:

```bash
dotnet run --project src/ZipLang.LimitServer
```

Set `ZIPLANG_LIMIT_URL` in the CLI environment to the endpoint, for example:

```powershell
$env:ZIPLANG_LIMIT_URL = "http://localhost:5000/api/zip/consume"
```

Then `ziplang pack` asks the server to consume one export before writing a ZIP. If no URL is configured, local development mode does not enforce a quota. **To enforce the limit for everyone, deploy one shared LimitServer and configure all clients to use it.** The server uses the connecting IP address; if deployed behind reverse proxies, set `ZIPLANG_TRUSTED_PROXY` to a comma- or semicolon-separated list of trusted proxy IPs and `ZIPLANG_FORWARD_LIMIT` to the number of trusted forwarding hops (1–5). Never trust arbitrary forwarded headers from the public internet. The JSON store is protected against concurrent requests inside one process only; it is a single-instance development store, not a multi-worker/shared production database. For multiple instances or serverless deployments, replace it with a shared transactional store such as PostgreSQL or Redis. GitHub-hosted Actions see the runner's public IP, not the end user's home IP, so a quota applied to Actions jobs is a runner-IP quota unless a trusted client identity is introduced.

## Publish this source to your GitHub

Create an empty repository on GitHub (for example, `ZipLang`), unzip this source archive, open a terminal in the extracted `ZipLang` folder, then run:

```bash
git init
git add .
git commit -m "Initial ZipLang source"
git branch -M main
git remote add origin https://github.com/YOUR-USERNAME/ZipLang.git
git push -u origin main
```

Replace `YOUR-USERNAME` with your GitHub account. After the push, the included Actions workflow will run automatically when `.zl` files or runtime source changes. Open the repository's **Actions** tab to see the build and download its artifacts.

## GitHub Actions

The workflow at `.github/workflows/ziplang.yml` runs Windows and Ubuntu builds plus integration smoke tests for the CLI, GitHub import, package manager, Vault, Workspace, LAN preview, and ZIP packaging. The Windows job also compiles the generated WPF project. Release packaging is handled separately by `.github/workflows/release-runtime.yml`; tagged releases are configured to include SHA-256 checksums and GitHub build-provenance attestations. The release workflow has not yet been exercised on a public version tag.

## Repository layout

```text
src/ZipLang.Cli/
  Commands/               CLI command routing
  Runtime/                syntax checker and interpreter
  Project/                starter project definitions
  Generators/UI/          UI themes and component catalog
  Integrations/
    GitHub/               Git, import, and project registry
    Registry/             community package catalog
    Community/             community service client
    Quota/                optional quota client
  Packages/               package install, verify, remove, uninstall
  Packaging/               ZIP creation and archive output
  Workspace/              local Workspace and preview servers
  Security/                Vault and path/reparse-point guards
src/ZipLang.LimitServer/  optional experimental quota API
tests/                    dedicated unit tests and integration smoke scripts
examples/                 sample .zl programs
docs/                     ecosystem architecture, roadmap, and language specifications
.github/workflows/        CI and runtime release workflows
```

## Roadmap

- [x] Phase 9: project theme presets and built-in UI component catalog
- [x] Phase 9.1: Package Manager install, verify, remove, and safe uninstall
- [x] Phase 10: group CLI source into responsibility-based modules
- [x] Phase 11: shared path guard, Workspace origin checks, symlink protection, and secret-safe exports
- [x] Phase 12: release checksum and GitHub build-provenance workflow configured
- [x] CLI command skeleton and declarative Python-inspired `.zl` project-description syntax
- [x] Create folder/file and write file content
- [x] Basic UI tree and web/WPF output generation
- [x] Git clone and authenticated Git push helper
- [x] Optional 10 ZIP/hour/IP quota API (**experimental; not production-grade**)
- [x] Git-backed Community Package Registry (search, details, install by name)
- [x] Public and token-authenticated private GitHub repository import
- [x] Local visual Workspace: import, file list/editor, save, ZIP export
- [x] Community ZIP Hub MVP: submissions, language catalog, search/filter, repository ZIP download, and direct import
- [x] Windows and Ubuntu CI integration smoke tests, including WPF output and Workspace security checks
- [ ] Full expression parser, runtime variables, functions, conditionals, loops, and source-level imports
- [ ] Richer data types and scoped runtime semantics
- [ ] Dedicated unit-test project and coverage reporting
- [ ] Automated GitHub Pull Request creation workflow
- [ ] Theme/component/plugin package system and real UI event bindings
- [ ] Authenticode code signing for Windows binaries (requires a signing certificate)
- [ ] Exercise the release workflow on a tagged version before declaring public release publishing verified

## Documentation

- [Roadmap and release gates](docs/ROADMAP.md)
- [Current language specification](docs/SPECIFICATION.md)
- [Language guide and examples](docs/LANGUAGE.md)
- [Architecture and trust boundaries](docs/ARCHITECTURE.md)
- [Ecosystem architecture](docs/ECOSYSTEM_ARCHITECTURE.md)
- [Ecosystem roadmap](docs/ROADMAP.md)

## License

MIT. See [LICENSE](LICENSE).

## Windows Portable CLI

Want to use ZipLang without installing the .NET SDK? See [Windows Portable CLI](docs/WINDOWS_PORTABLE.md) for the self-contained Windows x64 build and download instructions.


## Run Doeakland source through ZipLang

Install the Doeakland CLI (Python 3.11+), then use ZipLang's explicit bridge:

```sh
ziplang doeakland check main.doe
ziplang doeakland run main.doe
```

The bridge forwards arguments directly to the Doeakland CLI without shell interpolation. Doeakland's lexer/parser/interpreter currently supports the initial documented language subset. It is a separate .doe source path and does not alter the existing .zl parser or calcutol adapters.

## Doeakland language integration and monthly key

ZipLang keeps its own .zl language and legacy calcutol:<language>(...) adapter syntax. Doeakland is the independent language foundation used for the new language/runtime path; it does not replace existing ZipLang syntax.

**Execution boundary:**

| Path | Languages / behavior | Monthly key |
|---|---|---|
| ZipLang-native .zl, project, Workspace, and ZIP features | Existing native functionality | ZipLang-scoped key required |
| Existing calcutol adapters | Python, Node.js, Java, C, C++, Go | No — explicit compatibility exception |
| Doeakland language/runtime | Doeakland syntax, direct Python, Windows Batch, PowerShell | Yes — Doeakland scope |
| ZipLang's Doeakland integration | Opt-in use of Doeakland syntax/runtime from a ZipLang project | Yes — Doeakland scope |

Existing calcutol calls are not silently rerouted and remain the explicit no-monthly-key exception. ZipLang-native features use a ZipLang-scoped key; Doeakland-native features use a separate Doeakland-scoped key. Client enforcement is implemented. The issuer source, Cloudflare Worker, and D1 schema live in the Doeakland repository; live deployment still requires account-owner setup. Batch and PowerShell are direct Doeakland runtimes, not calcutol adapters. Batch is Windows-only and invokes cmd.exe; PowerShell requires pwsh or powershell.exe. These direct process launches inherit the user's OS permissions unless a separately supported sandbox is used.

The monthly key contract is one product per key and 30 days of validity. The implemented maintainer commands are:

~~~cmd
createkey --zipland
createkey --doeakland

resetkey --cd https://github.com/idkshdcs/ziplang
resetkey --cd https://github.com/idkshdcs/doeakland
~~~

The issuer binds each key to the requesting installation and the public IP observed at issuance. IP changes require maintainer reset/recovery. Both clients validate online before protected operations and repeat the check every five minutes while a protected process remains active; revocation or IP changes may therefore take up to approximately five minutes to stop an already-running process. Failed checks stop protected execution. summer.cmd opens a persistent CMD session and checks ZipLang and Doeakland key status through their official CLIs; it is a launcher, not a trust authority.

**Implementation status:** product-key client commands, issuer API source, online verification, IP binding, reset/revocation, and the launcher status checks are implemented. The Cloudflare issuer is not production-live until deployed and provisioned. Offline entitlement mode is not implemented; protected operations fail closed when the issuer is unreachable. The legacy calcutol adapter execution path remains the explicit no-key exception. See [Doeakland integration](docs/DOEAKLAND_INTEGRATION.md), [key integration](docs/DOEAKLAND_KEY_INTEGRATION.md), and [ecosystem architecture](docs/ECOSYSTEM_ARCHITECTURE.md).

## Product keys

ZipLang and Doeakland use separate 30-day product-scoped keys. The issuer must be deployed over HTTPS and configured through PRODUCT_KEY_ISSUER_URL. Maintainers can issue with createkey --zipland or createkey --doeakland, and reset using resetkey --cd <canonical-repository-url>. End users install/status/remove keys with ziplang key install|status|remove; Windows credentials are stored in Credential Manager. Existing legacy calcutol: adapter-only execution remains the no-key exception. See docs/DOEAKLAND_KEY_INTEGRATION.md and the Doeakland issuer deployment guide at https://github.com/idkshdcs/doeakland/blob/main/issuer/README.md.
