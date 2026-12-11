# ZipLang Language Specification

**Specification version:** 0.2.2  
**Status:** Current implemented subset  
**File extension:** `.zl`

This document describes the syntax that the current ZipLang 0.2.2 implementation accepts. It is intentionally conservative: a construct is not part of the language merely because it resembles Python. Planned v0.3 language features are listed separately and are not accepted by the current interpreter unless explicitly implemented later.

## 1. Language model

ZipLang is a Python-inspired, declarative project-description language used by a local-first project builder. A `.zl` file describes project files and optional UI output. It is not currently a general-purpose programming language.

The current runtime is line-oriented. It does **not** provide a general expression parser, lexical scopes, user-defined functions, runtime variables, conditional statements, loops, or source-level imports.

## 2. Source encoding and lexical conventions

- Source files are UTF-8 text.
- A blank line is ignored.
- A line whose first non-whitespace character is `#` is a comment.
- Inline comments are recognized outside quoted strings by the current syntax checker.
- Double-quoted and single-quoted literal text is supported in the documented directive positions.
- Triple double quotes (`"""`) delimit multiline file content in `addfile` and `codezip`.
- Indentation is used to group UI child elements. It is not a general block scope.
- Braced `ui` and `codezip` blocks end with a standalone `}` or `},`.

The current implementation does not define Python-compatible escaping, interpolation, Unicode identifier rules, or arbitrary nested expressions. Do not rely on those behaviors.

## 3. Project directives

| Form | Meaning | Current behavior |
|---|---|---|
| `namezip = "Name"` | Set output ZIP base name | Used by build/pack flow |

`namezip` is a filename, not a filesystem path. The `pack` command rejects path separators, traversal, drive/ADS syntax, and non-portable names; use the explicit `zip` command when selecting a separate output path.
| `createfolder "path"` | Create a directory | Resolved under project root |
| `createfile "path"` | Create an empty file | Parent directories are created |
| `addfile "path" = "content"` | Create or replace a file | Writes UTF-8 without BOM |
| `addfile "path" = """..."""` | Write multiline content | Ends at closing triple quote |
| `codezip = { ... }` | Declare multiple project files | Each entry maps a quoted path to a literal string |
| `buttondownloadzip = True` | Enable ZIP download intent in UI output | Boolean literal |
| `github = "https://github.com/owner/repo"` | Store repository metadata | Does not perform a network operation |
| `theme = "dark"` | Set a theme name | Consumed by supported theme handling |
| `output = "web"` | Declare output metadata | Actual target is selected by CLI `--target` |

Git operations are explicit CLI operations. `githubimport` and `githubpush`-like text in a `.zl` file is not a substitute for the authenticated CLI commands and must not be treated as an automatic network action.

### 3.1 `codezip` block

Example:

```zl
codezip = {
    "src/main.py": """print('Hello')""",
    "README.md": """# Example project
Created with ZipLang."""
}
```

Each entry is a quoted relative path followed by a colon and a literal content value. The current implementation writes entries into the current project directory. Paths must remain inside the project root.

### 3.2 UI theme block

Example:

```zl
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

The block is a set of literal key/value properties. It is not an expression or object-construction language. Only properties recognized by the current theme/generator code affect output; unknown-property behavior is not a stable extension contract.

## 4. UI declaration syntax

The current UI declaration forms are:

- `window "Title":`
- `card "Title":`
- `button "Label":`
- `embed "Name":`
- `image "Source":`
- `video "Source":`
- `link "Label":`
- `badge "Label":`
- `text "Content"`
- `input "Placeholder"`
- `divider`

Example:

```zl
window "Welcome":
    theme = "dark"
    width = 960
    height = 640
    text "Hello from ZipLang"
    input "Your name"
    card "Actions":
        text "Choose an action"
        button "Save":
            color = "#7857ff"
            textcolor = "white"
            radius = 12
            action = "alert"
            message = "Saved!"
```

UI elements and properties are limited to the current generator implementation. A property being syntactically accepted does not guarantee a live browser event handler. In particular, button action values are not a general event-binding system; custom action names may be metadata only.

## 5. Paths and filesystem effects

- Relative paths are interpreted under the project working directory.
- The runtime applies project-root path validation and rejects traversal outside that root.
- File-writing directives can create or overwrite project files.
- Use a separate working directory for builds that should not modify an existing project.
- A `.zl` file is executable in the limited sense that its file directives cause local filesystem writes. Review it before running it.

Package installation is source-only and is not a `.zl` language feature. ZipLang must not execute package-provided install scripts.

## 6. CLI boundary

The CLI owns operations that are not source-language statements, including:

- project initialization and build;
- ZIP packaging;
- GitHub repository import and push;
- package registry search, install, verify, remove, and uninstall;
- Workspace and preview server lifecycle.

Exact command options are documented in the repository README and CLI help. CLI commands must not be inferred from similarly named strings inside a `.zl` file.

## 7. Current non-features

The following syntax is **not implemented** in 0.2.2:

- runtime variable declarations and variable references;
- arbitrary expressions and operator precedence;
- arithmetic, comparison, and boolean expression evaluation;
- `if` / `else`;
- `for` / `while`;
- user-defined functions, parameters, and return values;
- source-level `import`;
- module resolution, import-cycle detection, and package namespaces;
- general Python compatibility.

Do not use these constructs in production `.zl` files until a later specification version and implementation explicitly add them.

## 8. Planned v0.3 language architecture

The v0.3 work is staged. The intended pipeline is:

`Source text → Lexer → Tokens → Parser → AST → Semantic validation → Interpreter`

Planned implementation order:

1. [x] Token types with file, line, column, and source-span information.
2. [x] Initial lexer for identifiers, literals, operators, comments, indentation, and dedentation.
3. [x] AST nodes for the existing project directives, assignments, UI declarations, and codezip entries.
4. [x] Parser for the documented 0.2.2 syntax; `ziplang check` now validates through this parser.
5. [x] Structured lexical and parser diagnostics with source locations.
6. Expression grammar and typed literal values.
7. Variables and assignment semantics.
8. Arithmetic, comparison, and boolean operators.
9. Scoped conditionals and bounded loops.
10. Functions and parameters.
11. Explicit imports with project-root confinement and cycle detection.

The parser milestone does not replace the legacy interpreter. Build/run still executes through the existing interpreter after the parser-backed syntax check; execution migration is a separate step.

Each stage must add unit tests and update this specification before the feature is considered supported. The implementation must not silently reinterpret existing valid 0.2.2 files.

## 9. Compatibility and versioning

- A new syntax construct requires a specification update, tests, and an example.
- Breaking syntax changes require a language/specification version change and migration notes.
- The project manifest schema version is separate from the language specification version.
- Unknown fields in future manifests should be handled according to the manifest's forward-compatibility policy; this does not imply unknown `.zl` statements are accepted.
