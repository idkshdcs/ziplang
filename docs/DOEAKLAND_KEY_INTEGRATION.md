# Doeakland key integration in ZipLang

ZipLang has two separate execution paths. Existing .zl syntax and calcutol:<language>(...) calls retain their current compatibility behavior and do not require a Doeakland monthly key. Doeakland language, library, sandbox, and direct-runtime features require a valid Doeakland-scoped key. Authentication/bootstrap commands (help, createkey, resetkey, auth status) remain available without a key.

See the shared key contract in the Doeakland repository: https://github.com/idkshdcs/doeakland/blob/main/docs/KEY_SYSTEM.md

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

A key is scoped to exactly one product. The issuer binds the key to the installation identity and public IP observed at issuance. An IP change requires maintainer recovery/reset. Tokens last 30 days.

## Issuer deployment

The recommended no-cost issuer host is Cloudflare Workers + D1 Free. Doeakland contains the Worker implementation, D1 migration, and deployment guide:
https://github.com/idkshdcs/doeakland/tree/main/issuer

The Worker must be deployed and provisioned by the account owner before real keys can be issued. The repository currently contains deployment-ready source, not a live issuer endpoint.

## Client commands

~~~cmd
ziplang key install
ziplang key status
ziplang key remove

doeakland key install
doeakland key status
doeakland key remove
~~~

Configure `PRODUCT_KEY_ISSUER_URL` on ZipLang clients and maintainers. Maintainer-only issuance/reset additionally requires `PRODUCT_KEY_ISSUER_ADMIN_TOKEN`; never distribute this secret. Doeakland clients additionally need `DOEAKLAND_LICENSE_ISSUER_URL` and `DOEAKLAND_LICENSE_PUBLIC_KEY`.

`createkey` prints the newly issued token once. ZipLang keys are stored in the ZipLang credential store. Doeakland tokens must be installed through the Doeakland CLI so its Python keyring backend owns the credential.

## Online validation and heartbeat

ZipLang verifies online on each protected command. Both clients perform an online heartbeat every **5 minutes** while protected operations remain active. This reduces free-tier request usage; a revocation or IP change may take up to approximately five minutes to stop an already-running process. New protected commands still verify immediately. If the issuer cannot be reached or rejects the key, protected execution fails closed.

Offline mode is not implemented. The online issuer checks product scope, machine installation ID, current observed IP, expiry, and revocation. A 30-day token is issued per product and issuing/resetting a new token revokes the previous token for the same product and installation.

## Production status

The client code, issuer API source, Cloudflare Worker, D1 schema, and automated issuer tests are in the repositories. The live service is still pending account-owner deployment and secret provisioning. Do not describe the entitlement system as production-live until the Worker is deployed and issue/verify/reset flows have been tested against that live endpoint.


## Rate-limit and issuer-unavailable responses

The issuer applies server-side rate limits to issue/reset, verification, and public-key requests. A client receiving HTTP `429` must wait for the `Retry-After` interval (60 seconds if the header is absent) before retrying. A 429 is temporary throttling; it does **not** mean the key is invalid or revoked.

HTTP `503` means the issuer is unavailable or a required server-side rate-limit binding is missing. Protected operations remain fail-closed, but the client reports this as an issuer availability/configuration problem rather than mislabeling the key as invalid. No offline entitlement mode is introduced.
