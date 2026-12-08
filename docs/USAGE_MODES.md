# ZipLang usage modes

ZipLang is local-first. These are three separate entry paths, not three names for the same operation.

## 1. Full runtime

Download the self-contained archive for your operating system from [GitHub Releases](https://github.com/idkshdcs/ziplang/releases), verify its SHA-256 checksum, extract it, and put the executable on your PATH.

This gives you the complete CLI and is the recommended option for regular use. Once installed, core local operations such as checking, building, and creating ZIP files work offline.

## 2. Import a GitHub project

Import source code into a local directory:

```cmd
ziplang import https://github.com/owner/repository MyProject
```

This imports a snapshot of the repository. It does not install ZipLang, configure a Git remote, or execute the imported project's scripts. See [GitHub Import](GITHUB_IMPORT.md).

## 3. On-demand GitHub command access

**Design target for PR #32; not available as a released command yet.**

The intended workflow is a small CMD bootstrap that resolves only the requested ZipLang capability from the official GitHub repository. The bootstrap will:

- Fetch a versioned component manifest and only the module required by the requested command.
- Verify the module against a SHA-256 digest before loading it.
- Cache verified modules so subsequent calls can reuse them.
- Support explicit version pinning and clear cache management.
- Avoid running arbitrary scripts from third-party repositories.
- Explain when network access is required and when a cached module can run offline.

The module format and bootstrap command will be published only after the module boundaries, integrity checks, and Windows/Linux tests are in place. No example command is advertised as working until then.

## Choosing a mode

| Goal | Use |
|---|---|
| Use all ZipLang features regularly | Full runtime |
| Bring a project from GitHub onto your machine | GitHub import |
| Call one ZipLang capability without installing the full runtime | On-demand command access (planned) |
