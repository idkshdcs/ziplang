# ZipLang Community Registry

This folder is the public, Git-backed package catalog used by `ziplang pkg search`, `ziplang pkg info`, and `ziplang pkg install`.

## Submit a package

Open a Pull Request that adds one entry to `index.json`:

```json
{
  "name": "example-kit",
  "description": "A short, accurate description of the library.",
  "repository": "https://github.com/owner/example-kit",
  "language": "C#",
  "latestVersion": "1.0.0",
  "verificationStatus": "NOT VERIFIED"
}
```

Names must be unique and use letters, numbers, dots, underscores, or hyphens. Repository URLs must use HTTPS and point to GitHub. Do not include access tokens, secrets, or private repository URLs.

## Verification policy

- New submissions must start as `NOT VERIFIED`.
- Submitters cannot grant themselves a `VERIFIED` status. Only registry maintainers may change that field after review.
- A maintainer should review the source, confirm the repository/version, inspect suspicious scripts and binaries, and record a verification timestamp and content fingerprint before setting `VERIFIED`.
- Set `VERIFICATION FAILED` when a reviewed package fails required checks; explain the reason in the PR.
- Registry status is a maintainer-curated review signal, not a malware-free guarantee. Users can run `ziplang pkg verify <name>` after download to validate the actual repository snapshot and record its SHA-256 fingerprint locally.

The catalog is static JSON hosted by GitHub. No paid registry server or GitHub sign-in is needed to search or install public packages.
