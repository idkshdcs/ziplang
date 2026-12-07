# ZipLang architecture

- **ZipLang.Cli**: command dispatcher, `.zl` interpreter, safe project-file writer, HTML generator, WPF/WebView2 project generator, ZIP packer, and Git CLI integration.
- **ZipLang.LimitServer**: optional shared ASP.NET Core service. It records timestamps per observed client IP in a JSON store and enforces a rolling one-hour window of ten exports.
- **GitHub Actions**: builds the CLI and sample `.zl` project on GitHub-hosted runners and uploads the generated output.

## Trust boundaries

- `.zl` file creation is confined to the current working directory.
- GitHub credentials are read from `GITHUB_TOKEN`; never serialize them into project files.
- The quota service trusts the TCP peer IP by default. Reverse-proxy deployments may set `ZIPLANG_TRUSTED_PROXY` to one trusted proxy IP; do not blindly trust arbitrary `X-Forwarded-For` values.
- GitHub Actions runner IPs are not the end user's IP. A hosted workflow cannot enforce a user's home-IP quota without a trusted identity/edge service.
