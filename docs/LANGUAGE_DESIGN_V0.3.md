# ZipLang 0.3 Language Design

**Status:** Implemented in ZipLang 0.3.1 — typed variables, console I/O, conditions, counted repetition, guarded local `ru` module loading, and local Doeakland adapters are available; package-backed resolution and cross-module exports remain future work  
**Baseline:** ZipLang 0.3.1  
**Target:** The next general-purpose language layer, developed without breaking existing project-description files.

This document records the ZipLang 0.3.1 language contract. Items listed as implemented describe the supported language subset; candidates and future-work items are not promised syntax.

## 1. Design principles

- Keep useful, familiar syntax where it improves clarity; do not rename every Python construct just to look different.
- Give ZipLang a distinct, compact vocabulary for the constructs that have been deliberately redesigned.
- Keep the language learnable through a gradual feature set.
- Prefer a small runtime and demand-loaded resources. Short source code alone does not guarantee low memory use; runtime architecture and module boundaries determine that.
- Preserve existing declarative 0.2 project-description syntax and behavior while the general-purpose language runs through the unified CLI.

## 2. Agreed ZipLang vocabulary

| Syntax | Intended meaning | Notes |
|---|---|---|
| ru | Resource utilization / selective module loading | Experimental form: `ru("relative/module.zl")`; loads a local `.zl` module once per run. Package-backed/component resolution remains future work. |
| -ru | Required variable declaration marker | A variable declaration without this suffix must produce a source-located ZipLang error. |
| re | Conditional branch (similar to if) | Used with a condition and a block. |
| rit | Alternative branch (similar to else) | Paired with re. |
| input("...") | Display text/output to the console | This is intentionally the reverse of Python's naming. |
| output("...") | Read user input, using the string as the prompt | Returns the entered value. |
| rep | Repetition block | Holds the body that is written once. |
| :} | Closes the rep body header | The agreed marker immediately follows the closing brace. |
| riot start -> end | Repetition range modifier for rep | The range is inclusive; e.g. 1 through 100 runs 100 times. |

### 2.1 Variables

The declaration marker is mandatory in both declarations and every reference:

~~~zl
name-ru: string = "Alex"
age-ru: number = 18
active-ru: boolean = true
~~~

A declaration and every reference must retain the -ru suffix. Declarations must include an explicit type before the equals sign. After declaration, use `name-ru = "Grace"` to reassign the value without repeating its type. Reassignment is allowed only after declaration and must preserve the original type. Supported types are `number`, `string`, `boolean`, and `any`; a missing type, use-before-declaration, or mismatched value is an error.

### 2.2 Conditions

~~~zl
re(score-ru > 50) {
    input("Passed")
}
rit {
    input("Try again")
}
~~~

The runtime currently accepts >, <, >=, <=, =, !=, &&, and ||. The agreed equality spelling = is accepted in expression context. Assignment and equality are distinguished by syntactic context: a variable declaration uses assignment position, while an expression inside a condition uses comparison position.

### 2.3 Console input and output

~~~zl
input("Welcome to ZipLang")
name-ru = output("Your name: ")
input(name-ru)
~~~

- input(...) displays its argument.
- output(...) prompts and reads a value.
- Both use parentheses. String literals use quotes; expressions can be accepted as arguments once expression parsing is implemented.

The existing 0.2 UI directive input "Placeholder" and project setting output = "web" remain in the legacy parser. The CLI auto-detects typed v0.3 source for `ziplang check` and `ziplang run`; existing declarative project files remain on the legacy project pipeline.

### 2.4 Repetition and range

~~~zl
rep {
    input("I love you")
}:} riot 1 -> 100
~~~

- The body is authored once.
- riot supplies an inclusive range.
- The runtime executes the body for each range value in ZipLang 0.3.1.
- The range controls the iteration count and the body is written once. The built-in iteration value and its scope still need a finalized public spelling; do not invent a public variable name in the implementation.

### 2.5 Resource utilization

~~~zl
ru "math"
~~~

The v0.3 runtime accepts `ru("relative/module.zl")`. It loads only the named local source module when execution reaches that statement; it does not scan or preload the project. Resolution rules:
- Paths are relative to the file containing the `ru` statement; nested modules resolve relative to their parent module.
- Only relative `.zl` files inside the top-level project directory are allowed. Absolute paths, parent traversal, and symlink/reparse-point escapes are rejected.
- A successfully loaded module runs at most once per execution. Recursive module cycles are reported.
- A run may load at most 128 modules; each module source is limited to 2 MiB.
- Module files are watched while their code executes; a detected edit requests cancellation at interpreter checkpoints.
- The current phase executes self-contained module code in the active runtime. Cross-module variable exports, package registry lookup, named component selection, and explicit unloading are not implemented yet.
- Module loading is local and offline; it does not fetch or execute remote package scripts.

## 3. Runtime behavior requirements

### 3.1 Source-change stop

When the source file currently being executed changes on disk, the runtime should detect the change and request a safe stop of that execution without requiring the user to press Ctrl+C. It must not forcibly interrupt an unsafe operation or silently execute the modified source. Automatic restart is not part of the agreed behavior.

Implementation requirements:
- Watch the active source file and handle editor save patterns such as temporary-file replacement.
- Cancel at safe interpreter checkpoints.
- Report that the source changed and identify the file.
- Avoid leaving file handles, temporary resources, or partial runtime state behind.
- Define whether loaded dependent source/module files are also watched before advertising full hot-reload coverage.

### 3.2 Diagnostics

A missing required -ru declaration should produce a ZipLang-specific diagnostic with the source line, for example:

~~~text
error 404-zipland:
Missing required -ru declaration
Line: 5
~~~

The 404-zipland label is a language-specific error family, not an HTTP status. Diagnostics should also retain file and column information internally and distinguish syntax, name-resolution, type, and runtime errors.

## 4. Familiar syntax to retain

ZipLang should not replace every Python-like construct. Keep established forms when they are useful and do not conflict with the agreed vocabulary. Candidate constructs for the later language core include:

- arithmetic operators and parentheses;
- lists, dictionaries, and strings;
- functions and return values;
- break, continue, and pass;
- try / except / finally;
- classes and object methods, if the runtime model justifies them;
- async / await, only after a clear concurrency and cancellation model exists.

These are candidates, not implemented features or final syntax commitments. The language should adopt only the subset that has a clear use case and tests.


## 4.1 Concepts to borrow from C++, Java, and Node.js

ZipLang should combine selected engineering ideas, not embed three language runtimes or copy their entire syntax.

| Inspiration | Useful concept for ZipLang | Guardrail |
|---|---|---|
| C++ | Predictable resource ownership, deterministic cleanup, efficient value handling, optional static types | Prefer safe ownership and scoped cleanup; do not expose unsafe pointers or manual memory operations as the default. |
| Java | Explicit types where useful, clear interfaces, predictable exceptions, strong tooling and diagnostics | Do not require a heavyweight JVM or copy its runtime footprint. |
| Node.js | Small modular packages, event-driven I/O, async workflows for network and file operations | Use bounded concurrency and cancellation; avoid an always-on event loop when a program does not need one. |
| Python | Readable high-level collections, concise functions, approachable standard library | Keep only the constructs that fit ZipLang's grammar and runtime goals. |

### 4.2 Performance, memory, and safety targets

- Use one lexer/parser pipeline and a compact AST; avoid reparsing the same source during a single run.
- Keep module loading lazy and component-aware through ru. Cache resolved modules within a run, avoid duplicate loads, and define explicit cleanup/lifetime behavior.
- Prefer streaming file and archive operations over loading whole files into memory.
- Bound parallel work, buffers, recursion, collection growth, and archive extraction sizes.
- Use deterministic resource cleanup and safe filesystem APIs; never execute package install scripts implicitly.
- Offer static type checks as an optional or gradual layer only after type inference and compatibility rules are defined.
- Measure startup time, peak working set, allocation volume, and throughput against repeatable workloads before making performance claims.
- Treat safety and reproducibility as requirements, not optional speed trade-offs.

These are architectural targets. They do not claim that ZipLang currently outperforms Python, C++, Java, or Node.js.

## 5. Implementation status

The following capabilities are implemented in ZipLang 0.3.1:

- [x] Preserve the declarative 0.2 project parser and interpreter as a compatibility path.
- [x] Lex and parse typed declarations, suffixed variable references, console calls, conditions, repetition blocks, local module calls, and foreign adapter calls.
- [x] Enforce explicit types, typed reassignment, the mandatory -ru suffix, duplicate declaration checks, use-before-declaration checks, and source-located diagnostics.
- [x] Execute the supported expression and control-flow subset through the 0.3 runtime.
- [x] Load local .zl modules with path, traversal, symlink, cycle, size, and module-count protections.
- [x] Delegate Python, Node.js, Java, C, C++, and Go through the Doeakland 0.202 registry and one no-shell child-process host.
- [x] Auto-detect typed source in the standard ziplang check, analyze, and run commands.
- [x] Run required language integration tests on Linux, Windows, and macOS CI runners.

Remaining language work includes cross-module variable exports, package-backed resolution, named component selection, explicit module unloading, broader standard-library support, and richer data structures/functions. These remain future work and are not part of the supported 0.3.1 syntax contract.

Do not claim lower memory usage or higher performance than other languages until measured against documented workloads and baselines.

## 5.1 Explicit types and external language adapters

Variable declarations use an explicit type annotation:

~~~zl
age-ru: number = 18
name-ru: string = "Ada"
active-ru: boolean = true
payload-ru: any = "text or another supported value"
~~~

The runtime validates the assigned value against the declared type. The supported types are `number`, `string`, `boolean`, and `any`.

ZipLang delegates explicitly marked snippets to locally installed external runtimes:

~~~zl
calcutol:python("print('Hello from Python')")
calcutol:nodejs("console.log('Hello from Node.js')")
calcutol:java("class Main { public static void main(String[] args) { System.out.println(\"Hello from Java\"); } }")
calcutol:c("int puts(const char*); int main(void) { puts(\"Hello from C\"); return 0; }")
calcutol:cpp("extern \"C\" int puts(const char*); int main() { puts(\"Hello from C++\"); return 0; }")
calcutol:go("package main; import \"fmt\"; func main() { fmt.Println(\"Hello from Go\") }")
~~~

The adapters use the local `python`/`python3`, `node`, Java 11+ source-file launcher, GCC/Clang C and C++ compilers, or `go` toolchain as appropriate. All processes start directly without a shell, use fixed per-language argument contracts, capture stdout/stderr, honor cancellation, and share a 30-second overall limit. Snippets are limited to 64 KiB and each output stream to 1 MiB. ZipLang does not download runtimes or compilers. Foreign code inherits the current user's operating-system permissions and is not sandboxed; only run trusted source. The adapter manifests and canonical upstream branches are tracked in [Doeakland integration](DOEAKLAND_INTEGRATION.md). Run `ziplang registry verify` to validate the complete Doeakland 0.202 contract.
