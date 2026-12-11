# Workspace Dashboard and beginner-friendly workflow

The local ZipLang Workspace includes a **Dashboard** view for a quick, read-only overview of the current project.

## Open the Dashboard

1. From the ZipLang repository folder on Windows, run `ziplang-start.bat`.
2. Wait for the browser to open `http://127.0.0.1:4783`.
3. Select **Dashboard** in the top bar.
4. Select **Refresh data** after adding, deleting, or saving project files.

## What the Dashboard shows

| Section | Meaning |
| --- | --- |
| Files | Number of project files currently visible to the Workspace |
| Total size | Combined size of those files |
| Registered packages | Package registrations found in `.ziplang/packages.json` |
| Recently changed files | Up to 12 files, newest modification first |
| File types | Most common file extensions and their counts |
| Project location | Local Workspace project directory |

The dashboard excludes `.ziplang/secret.key` from its statistics. It does not upload project data or expose a public dashboard. It reads the current local Workspace through its localhost API.

## Everyday workflow

| Goal | What to do |
| --- | --- |
| Start a project | Import a public GitHub repository, or create a project with `new-project.bat MyProject` |
| Edit a file | Select it in **Project files**, edit the content, then select **Save file** |
| Check project size and contents | Open **Dashboard** |
| Refresh the file list | Select **Refresh** |
| Download a shareable project | Select **Export ZIP** |
| Browse community examples | Select **Community** |

## Notes and limitations

- The Dashboard is informational; it does not yet run builds, install packages, or uninstall packages.
- The registered-package count is read from the local package manifest. It is not a security or malware assessment.
- The Workspace currently binds to localhost. This dashboard does not enable Wi-Fi/LAN access.
- The Workspace remains local-first; no project contents are sent to a hosted ZipLang service by the dashboard.


## Local API request limits

The Workspace API accepts request bodies up to 8 MiB (including requests without a declared `Content-Length`, such as chunked/streamed bodies). Saved file content remains limited to 2 MiB, and file paths and GitHub import URLs have independent length limits. The local server processes at most 32 requests concurrently; additional connections wait for an available slot. Each request body must finish arriving within 15 seconds.

The request-body cap is enforced while reading the stream, not only from the HTTP header. This protects the local Workspace from unbounded request buffering, but it is not a substitute for keeping the Workspace bound to loopback and maintaining its origin/CSRF checks.
