# ZipLang

**ZipLang** is an open-source, Python-inspired project language for creating files, building custom UI, importing/pushing GitHub repositories, and packaging projects as ZIP files.

> Current status: **v0.1.0 starter implementation**. The CLI, file directives, basic UI renderer, desktop project generator, Git helpers, and optional IP quota service are included. This is an early foundation, not yet a production-complete language or a hosted SaaS service.

## Runtime modes

- **CLI:** run locally with the .NET 10 SDK.
- **GitHub Actions:** build `.zl` projects in a repository using the included workflow.

## UI output modes

- **Web:** generates `dist/web/index.html` with CSS and JavaScript.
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

The workspace binds to localhost only and stores its current project in `ziplang-workspace/` under the current directory. It is a local developer tool, not a hosted multi-user service.

### ZipLang AI

The Workspace includes an optional AI coding assistant. It uses an OpenAI-compatible Chat Completions endpoint; the API key is read by the local runtime and is never written into the project.

PowerShell:

```powershell
$env:ZIPLANG_AI_API_KEY = "your-api-key"
# Optional: defaults to OpenAI's Chat Completions endpoint and gpt-4o-mini
$env:ZIPLANG_AI_MODEL = "gpt-4o-mini"
# For an OpenAI-compatible provider, set its full HTTPS Chat Completions URL:
# $env:ZIPLANG_AI_ENDPOINT = "https://your-provider.example/v1/chat/completions"
dotnet run --project src/ZipLang.Cli -- workspace
```

Linux/macOS:

```bash
export ZIPLANG_AI_API_KEY="your-api-key"
export ZIPLANG_AI_MODEL="gpt-4o-mini"
dotnet run --project src/ZipLang.Cli -- workspace
```

The assistant can use the currently open editor file as context (up to 12 KB). Do not place secrets in project files before asking AI to review them. AI usage is billed by the configured provider and subject to that provider's limits.

### ZipLang Community

Choose **Community** in Workspace to browse public submissions. The gallery reads public issues in this repository whose titles start with `Community:`. Choose **Share your project** to open the GitHub submission form. Submissions are public and require a GitHub account to post. A maintainer may review or close inappropriate submissions. This is a GitHub-backed community MVP, not yet a separate hosted social network with user accounts, likes, or comments.

Push the current local repository:

```bash
ziplang push "Update project"
```

For HTTPS push authentication, set `GITHUB_TOKEN` as an environment variable using a fine-grained token with the minimum repository permissions required. Never put tokens in `.zl` files, source code, commits, or workflow logs. The CLI does not create a remote repository automatically; initialize a repository and configure its `origin` first.

## ZIP export quota: 10 per public IP per hour

The optional `ZipLang.LimitServer` project provides a persistent JSON-backed endpoint:

```bash
dotnet run --project src/ZipLang.LimitServer
```

Set `ZIPLANG_LIMIT_URL` in the CLI environment to the endpoint, for example:

```powershell
$env:ZIPLANG_LIMIT_URL = "http://localhost:5000/api/zip/consume"
```

Then `ziplang pack` asks the server to consume one export before writing a ZIP. If no URL is configured, local development mode does not enforce a quota. **To enforce the limit for everyone, deploy one shared LimitServer and configure all clients to use it.** The server uses the connecting IP address; if deployed behind a reverse proxy, set `ZIPLANG_TRUSTED_PROXY` to that proxy's IP address so ASP.NET Core accepts forwarded client IP headers only from the configured proxy. GitHub-hosted Actions see the runner's public IP, not the end user's home IP, so a quota applied to Actions jobs is a runner-IP quota unless a trusted client identity is introduced.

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

The workflow at `.github/workflows/ziplang.yml` builds the CLI and sample project when `.zl` files or runtime source change. The Linux job uploads the web and generated desktop project artifacts; the Windows job compiles the generated WPF project.

## Repository layout

```text
src/ZipLang.Cli/          CLI + ZipLang interpreter + generators
src/ZipLang.LimitServer/  shared IP-based export quota API
build.bat                 Windows CLI build helper
ziplang.bat               Windows CLI command wrapper
start-limit-server.bat    Windows quota-server launcher
examples/                 sample .zl programs
.github/workflows/        GitHub Actions workflow
docs/                     language and roadmap documentation
```

## Roadmap

- [x] CLI command skeleton and Python-like `.zl` file format
- [x] Create folder/file and write file content
- [x] Basic UI tree: window, text, card, input, button, embed
- [x] Web output and WPF/WebView2 desktop project output
- [x] Git clone and authenticated git push helper
- [x] Optional 10 ZIP/hour/IP quota API
- [ ] Full expression parser, variables, functions, conditionals, loops, imports
- [x] `codezip` mapping literal for multi-file projects
- [ ] richer data types
- [ ] Theme/component/plugin package system
- [ ] Real button event bindings and interactive embed components
- [x] Public GitHub URL import and branch selection via `/tree/branch`
- [x] Local visual workspace: import, file list/editor, save, ZIP export
- [x] Optional AI coding assistant with user-supplied OpenAI-compatible API key
- [x] GitHub-backed community project gallery and public submission form
- [ ] GitHub API import for private repos, PR workflow
- [ ] Automated tests, signed releases, and Windows CI validation

## License

MIT. See [LICENSE](LICENSE).
