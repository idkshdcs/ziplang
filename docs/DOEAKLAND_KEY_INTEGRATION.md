# Doeakland key integration in ZipLang

ZipLang has two separate execution paths. Existing .zl syntax and calcutol:<language>(...) calls retain their current compatibility behavior and do not require a Doeakland monthly key. Doeakland language, library, sandbox, and direct-runtime features require a valid Doeakland-scoped key. Authentication/bootstrap commands (help, createkey, resetkey, auth status) remain available without a key.

See the shared key contract in the Doeakland repository: https://github.com/idkshdcs/doeakland/blob/feat/monthly-key-language-runtime/docs/KEY_SYSTEM.md

## Compatibility matrix

| Feature | Key required |
|---|---|
| Existing ZipLang .zl declarative projects | No |
| Existing ZipLang ZIP creation, verification, and project editing | No |
| Existing calcutol:python/nodejs/java/c/cpp/go(...) | No |
| Doeakland language syntax used inside ZipLang | Yes — Doeakland scope |
| Doeakland direct run python, run batch, run powershell | Yes — Doeakland scope |
| Doeakland library and Docker sandbox features | Yes — Doeakland scope |
| ziplang sandbox run (Doeakland sandbox bridge) | Yes — Doeakland scope |
| Authentication/bootstrap commands | No |
| Standalone Doeakland protected language/runtime features | Yes — Doeakland scope |

## CLI interface contract

~~~cmd
createkey --zipland
createkey --doeakland

resetkey --cd https://github.com/idkshdcs/ziplang
resetkey --cd https://github.com/idkshdcs/doeakland
~~~

A key is scoped to exactly one product. The issuer binds the key to the installation identity and public IP observed at issuance. An IP change enters a recovery/rebind flow. Protected Doeakland operations stop within 10 seconds after expiry while active. Credentials are never printed after issuance or renewal and are stored through the OS credential store.

## Launcher

summer.cmd is the intended double-clickable launcher in this repository. It opens a persistent CMD window and invokes the official ZipLang CLI. It is not itself a trust authority and must not treat a plaintext local file as a valid key.

## Status

This document is a contract, not an implementation claim. Production use requires a deployed issuer, signed token format, client verification, credential storage, recovery, expiry enforcement, and Windows integration tests. Until then, do not advertise createkey, resetkey, or summer.cmd as working authentication features.
