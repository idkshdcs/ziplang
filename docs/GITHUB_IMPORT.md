# GitHub Import

ZipLang imports a GitHub repository like a ZIP file. It downloads the repository archive and extracts it locally; Git is not required.

## Usage

```powershell
ziplang import https://github.com/owner/repository
ziplang import https://github.com/owner/repository C:\\Projects\\MyCopy
ziplang import https://github.com/owner/repository/tree/main
```

- A repository URL uses its default branch.
- A `/tree/branch-name` URL imports that branch. URL-encode unusual branch characters where needed.
- Public repositories do not require a GitHub account, login, or token.
- Private repositories require a personal access token with read access to that repository. Set it in the `GITHUB_TOKEN` environment variable; never put tokens in a project file or share them.
- The destination folder must be empty or not exist.
- Import downloads source files only. It does not run scripts, install dependencies, or execute imported code.

## Safety limits

The importer accepts HTTPS URLs on `github.com` only, limits the downloaded archive to 250 MB, limits extracted content to 1 GB and 20,000 entries, and rejects paths that would escape the destination directory. Review imported code before running it.

## Supported URL forms

- `https://github.com/owner/repository`
- `https://github.com/owner/repository.git`
- `https://github.com/owner/repository/tree/branch-name`

This feature imports a snapshot. It does not configure a Git remote or push changes back to GitHub. Use the separate `ziplang push` workflow when working in a Git checkout.


## Visual workspace

Start the local browser workspace:

```powershell
ziplang workspace
```

Then open http://127.0.0.1:4783 in your browser. You can import one repository into the workspace, browse and edit text files (up to 2 MB per file), refresh the file list, and export the saved project as a ZIP. Choose another port with `ziplang workspace --port 5001`.

The workspace binds only to the loopback interface (127.0.0.1); it is intended for the local computer and is not a hosted multi-user website. The current workspace stores one project in the `ziplang-workspace` folder under the current working directory. Save changes before exporting; unsaved editor content is not included in the ZIP.


### Archive entry validation

Each entry is limited to 256 MiB, total extracted data remains limited to 1 GiB, and entries larger than 1 MiB are rejected when their compression ratio exceeds 1000:1. The importer also rejects symbolic links, Windows reparse points, special filesystem entries, traversal/invalid paths, duplicate paths, case-insensitive aliases, Unicode-normalization aliases, and file/directory path collisions.

These checks reduce archive extraction risks; they do not make imported source code safe to execute. Imported projects still run with the local user's permissions when launched.
