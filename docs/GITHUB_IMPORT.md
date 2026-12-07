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
