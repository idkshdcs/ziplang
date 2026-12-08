# Windows Portable CLI

ZipLang provides a self-contained Windows x64 CLI build through the **Windows Portable CLI** GitHub Actions workflow.

## Download

1. Open the repository's Actions tab.
2. Select the latest successful **Windows Portable CLI** run.
3. Download the `ziplang-windows-x64-portable` artifact.
4. Extract it to a folder you trust.
5. Open CMD in that folder and run `ziplang.exe help`.

The portable build includes the .NET runtime, so users do not need to install the .NET SDK or runtime separately. It is currently built for **64-bit Windows (x64)**; it is not an ARM64 build.

## Quick usage

```cmd
ziplang.exe version
ziplang.exe zip "D:\Projects\Demo" --output "D:\Exports\Demo.zip"
ziplang.exe verify "D:\Exports\Demo.zip"
```

The ZIP is created locally. No AI session, GitHub account, API key, or network connection is required for the standalone `zip` and `verify` commands. Other features that explicitly access GitHub or a configured service still require network access.

## Trust and verification

Download artifacts only from the official `idkshdcs/ziplang` repository and verify the workflow run belongs to the expected commit. The portable workflow smoke-tests startup, ZIP creation, and ZIP verification before uploading its artifact.

An Actions artifact is a testing/distribution artifact with a 14-day retention period; it is not a permanent versioned release. A future tagged release should publish versioned assets and SHA-256 checksums after release testing.
