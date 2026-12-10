# ZipLang ZIP Builder

ZipLang can create a standard `.zip` archive from any existing folder. This command is independent of the ZipLang language runtime: the source folder does not need a `main.zl` file, generated UI, or a GitHub repository.

## Windows CMD

Build the CLI once from the ZipLang repository:

```cmd
dotnet build src\ZipLang.Cli\ZipLang.Cli.csproj -c Release
```

Then create an archive:

```cmd
ziplang zip "C:\Projects\My Project" --output "C:\Exports\My Project.zip"
```

If using the repository's batch wrapper:

```cmd
ziplang.bat zip "C:\Projects\My Project" --output "C:\Exports\My Project.zip"
```

From inside the folder you want to package:

```cmd
ziplang zip . --output MyProject.zip
```

## Cross-platform

After building the CLI:

```bash
dotnet src/ZipLang.Cli/bin/Release/net10.0/ziplang.dll zip ./my-project --output ./artifacts/my-project.zip
```

## Output behavior

- If `--output` is omitted, ZipLang writes `<folder-name>.zip` in the current working directory.
- ZipLang refuses to overwrite an existing archive by default. Use `--force` to explicitly replace it.
- Source files are not changed or deleted; ZipLang only creates the requested output archive.
- User-owned nested `.zip` files, empty files, Unicode names, and nested folders are preserved.
- Symbolic links and Windows reparse points are not followed.
- `.git`, `bin`, `obj`, `.vs`, and `.ziplang/secret.key` are excluded.
- Temporary output is created beside the destination and moved into place only after the archive is complete.

## Examples

```cmd
ziplang zip . 
ziplang zip "D:\Work\Demo" --output "D:\Share\Demo.zip"
ziplang zip "D:\Work\Demo" --output "D:\Share\Demo.zip" --force
```

The output is a regular ZIP archive and can be opened by Windows File Explorer, 7-Zip, Python's `zipfile`, and other standard ZIP tools.

## Safe defaults and `.ziplangignore`

ZipLang automatically skips common generated folders (`.git`, `.vs`, `bin`, `obj`, `node_modules`, Python virtual environments/caches) and common credential material such as `.env`, private-key files, and local package-manager credential files. Example environment files `.env.example`, `.env.sample`, and `.env.template` remain packageable. These defaults cannot be overridden by `.ziplangignore`.

Add a `.ziplangignore` file at the source folder root to exclude additional paths. It supports blank lines, comments beginning with `#`, `*` and `?` wildcards, and directory/path patterns. Patterns match case-insensitively for cross-platform consistency. Negation (`!`) is deliberately unsupported so ignore rules cannot accidentally re-include sensitive files.

Example:

```gitignore
# Generated logs and caches
logs/
*.log
*.cache

# Local test output
test-results/
coverage/
```

The ignore file itself is included in the ZIP so collaborators can see the project's packaging rules.


## Verify an archive

After creating or receiving a ZIP, inspect it with:

```cmd
ziplang verify "C:\Exports\My Project.zip"
```

New ZIPs include `META-INF/ziplang-manifest.json`, containing the SHA-256 digest and byte length of every packaged file plus the producing ZipLang release. Manifest schema 2 identifies the product and version; the verifier remains backward-compatible with schema 1 manifests. CLI project packaging, folder ZIP creation, and Workspace export all use the same manifest-aware packer.

Verification is strict by default:

```cmd
ziplang verify "C:\Exports\My Project.zip"
```

The verifier checks path traversal, portable-name rules, duplicate names, Unicode-normalization aliases, file/directory path collisions, symbolic links and reparse points, decompression and actual byte counts, compression-ratio limits, entry/total size limits, and every manifest SHA-256 digest. A ZIP without a manifest is rejected by default. Use `--allow-legacy` only when you intentionally need a structural/readability check for an older archive; it does not claim SHA-256 integrity verification.

A manifest is an integrity check, not a publisher signature, malware scan, or proof that the archive is trustworthy. Only extract archives from sources you trust.
