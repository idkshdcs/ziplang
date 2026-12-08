# ZipLang language reference (0.2.2)

> Normative reference for the currently implemented syntax: [SPECIFICATION.md](SPECIFICATION.md). The next milestones are tracked in [ROADMAP.md](ROADMAP.md).

> **Current scope:** `.zl` is a declarative project-description syntax, not a general-purpose programming language. It supports the documented project directives, literal configuration assignments, and indented UI blocks. General expressions, runtime variables, user-defined functions, conditionals, loops, and source-level import statements are not implemented yet. GitHub repository import is a CLI operation, not a `.zl` language statement. The `check` command validates the supported ZipLang syntax through the lexer and AST parser; it does not parse Python. The interpreter remains on the legacy execution path during the v0.3 migration.

ZipLang source files use the `.zl` extension. Syntax is intentionally Python-like: indentation groups UI blocks and `#` starts a comment.

## Project directives

| Syntax | Purpose |
|---|---|
| `namezip = "Name"` | Default ZIP filename (without extension) |
| `createfolder "path"` | Create a directory inside the project root |
| `createfile "path"` | Create an empty file |
| `addfile "path" = "content"` | Write/replace a file |
| `addfile "path" = """..."""` | Write multiline content |
| `codezip = { ... }` | Map multiple paths to contents in one block |
| `buttondownloadzip = True` | Declare ZIP-download intent in the UI project |
| `github = "https://github.com/owner/repo"` | Store repository metadata; use CLI `import` to clone |

Example mapping block:

```python
codezip = {
    "src/main.py": """print('Hello')""",
    "README.md": """# My project\nCreated with ZipLang."""
}
```

All file paths are resolved relative to the working directory. Path traversal outside the project root is rejected.

## Global UI theme

```python
ui = {
    theme = "dark"
    background = "#10131c"
    panel = "#1b2030"
    accent = "#7857ff"
    color = "#f4f5fb"
    font = "Inter,system-ui,sans-serif"
    radius = 14
    maxwidth = 960
}
```

## UI blocks

```python
window "Window title":
    theme = "dark"
    background = "#10131c"
    width = 960
    height = 640
    text "A paragraph"
    input "Your name"
    card "Card title":
        text "Card content"
    button "Save":
        color = "#7857ff"
        textcolor = "white"
        radius = 12
        icon = "save"
        action = "alert"
        message = "Saved!"
    button "Open website":
        action = "openurl"
        url = "https://github.com/"
    embed "ReleaseEmbed":
        title = "Release 1"
        description = "Release details"
        color = "#7857ff"
        footer = "ZipLang"
        image = "https://example.com/banner.png"
        url = "https://github.com/"
```

Built-in button actions in v0.1.0: `downloadzip`, `alert`, and `openurl`. Embed fields `title`, `description`, `color`, `footer`, `image`, and `url` are supported. The `icon` property is currently rendered as text; icon-pack support is planned.

`window`, `card`, `button`, and `embed` support indented properties. In v0.1.0, button `action` is metadata; the `downloadzip` action downloads the ZIP file after it has been created by `ziplang pack`. Other custom action names are currently metadata only. Full event binding is on the roadmap.

## CLI

See the root README for commands and environment variables. `--target` accepts `web`, `desktop`, or `both`.
