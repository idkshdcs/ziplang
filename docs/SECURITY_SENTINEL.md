# ZipLang Security Sentinel

Security Sentinel is a local integrity tripwire for project workspaces.

## Commands

```sh
ziplang sentinel init [project-root] [marker-count]
ziplang sentinel scan [project-root]
```

Initialization creates 1–32 random, inert canary text files under `.ziplang/sentinel/canaries/` and records their SHA-256 digests in a local manifest. The default is eight markers. Initialization refuses to overwrite an existing manifest.

A scan reports:
- **Missing** — a canary file was deleted or is no longer present.
- **Modified** — a canary file's content no longer matches its recorded digest.
- **Copied** — matching canary content was found elsewhere in the project tree.

The scan skips symbolic links/reparse points, excludes its own metadata directory, caps the scan at 10,000 files and 64 MiB of scanned content, and hashes only files up to 1 MiB. Exit codes are 0 for no findings, 2 for findings, and 1 for an operational error.

## Security boundary

Canaries are inert text markers; they contain no credentials, executable payload, or remote callback. Sentinel does not execute files, transmit data, or monitor process activity. It detects integrity changes and copies only when a scan runs.

**This is not read auditing.** Ordinary application-level file scanning cannot reliably detect that another process merely opened or read a file. Read auditing requires operating-system audit facilities and suitable permissions.

The manifest is local project metadata, not a tamper-proof trust anchor. A user or process able to modify the project can alter both canaries and manifest. Sentinel is a detection aid against accidental or unsophisticated tampering, not a security boundary against a hostile process with the same user privileges. Same-user filesystem races and hard-link behavior are not claimed to be eliminated.
