# Doeakland key integration in ZipLang

ZipLang has two separate execution paths. Existing .zl syntax and calcutol:<language>(...) calls retain their current compatibility behavior and do not require a Doeakland monthly key. Doeakland language, library, sandbox, and direct-runtime features require a valid Doeakland-scoped key. Authentication/bootstrap commands (help, createkey, resetkey, auth status) remain available without a key.

See the shared key contract in the Doeakland repository: https://github.com/idkshdcs/doeakland/blob/feat/monthly-key-language-runtime/docs/KEY_SYSTEM.md

## Compatibility matrix

| Feature | Key required |
|---|---|
| ZipLang-native .zl declarative projects | Yes — ZipLang scope |
| ZipLang-native ZIP creation, verification, Workspace, and project editing | Yes — ZipLang scope |
| Existing calcutol:python/nodejs/java/c/cpp/go(...) | No — explicit exception |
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

A key is scoped to exactly one product. A ZipLang key gates ZipLang-native features; a Doeakland key gates Doeakland language, library, sandbox, and direct-runtime features. Existing calcutol calls are the explicit no-key exception. The issuer binds the key to the installation identity and public IP observed at issuance. An IP change enters a recovery/rebind flow. Protected Doeakland operations stop within 10 seconds after expiry while active. The token is displayed once in CMD after issuance/reset, then stored through the OS credential store; status commands never reveal it.

## Launcher

summer.cmd is the intended double-clickable launcher in this repository. It opens a persistent CMD window and invokes the official ZipLang CLI. It is not itself a trust authority and must not treat a plaintext local file as a valid key.

## Status

This document is a contract, not an implementation claim. Production use requires a deployed issuer, signed token format, client verification, credential storage, recovery, expiry enforcement, and Windows integration tests. Until then, do not advertise createkey, resetkey, or summer.cmd as working authentication features.

## Implemented client commands (issuer deployment required)

~~~cmd
createkey --zipland
createkey --doeakland
resetkey --cd https://github.com/idkshdcs/ziplang
resetkey --cd https://github.com/idkshdcs/doeakland

ziplang key install
ziplang key status
ziplang key remove

doeakland key install
doeakland key status
doeakland key remove
~~~

Configure the issuer with PRODUCT_KEY_ISSUER_URL=https://your-issuer.example. Maintainer-only issuance/reset additionally requires PRODUCT_KEY_ISSUER_ADMIN_TOKEN; never distribute this secret. createkey prints the newly issued token once and stores it in the current Windows Credential Manager. End-user ZipLang installation prompts without echo and stores the token in the ZipLang credential store. Doeakland tokens must be installed through the Doeakland CLI so its Python keyring backend owns the credential.

ZipLang verifies online on each protected command. ZipLang key storage currently requires Windows Credential Manager. Doeakland's Python client uses its configured OS keyring backend. The issuer validates product scope, machine installation ID, current observed IP, expiry, and revocation. A 30-day token is issued per product and issuing/resetting a new token revokes the previous token for the same product and installation.

The clients now perform an online heartbeat every 10 seconds while protected commands remain active. Admin reset revokes the prior product/install key and issues a replacement bound to the currently observed IP. Still pending: actual issuer hosting, secret provisioning, monitoring, and production deployment verification. Do not advertise the monthly-key system as production-supported until the issuer is deployed and operationally tested.
