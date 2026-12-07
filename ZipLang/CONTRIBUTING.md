# Contributing to ZipLang

1. Fork the repository and create a feature branch.
2. Keep the `.zl` syntax readable and document every new statement in `docs/LANGUAGE.md`.
3. Add or update an example under `examples/`.
4. Run the CLI smoke test on a machine with the .NET 10 SDK; build the generated WPF project on Windows when changing desktop output.
5. Never commit GitHub tokens, private repository URLs containing credentials, or user ZIP quota data.
6. Open a pull request describing syntax changes, generated output changes, and compatibility impact.

Custom theme and component package APIs are planned; until they are released, avoid assuming a stable plugin ABI.
