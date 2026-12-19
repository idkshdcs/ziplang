# Workspace Human Verification

The local Workspace includes a short arithmetic interaction check before GitHub project import and ZIP export.

## Challenge format

- The server generates a random addition or subtraction expression.
- The arithmetic expression and a random A–Z letter are displayed; the expected result remains server-side and is not included in the challenge JSON.
- The user enters the letter followed by the result spelled in Vietnamese (for example, `K mười bốn` or `K muoi bon`; tone marks are optional).
- Challenge tokens expire after two minutes and allow at most three attempts.
- Challenge issuance is limited to ten per client address per minute.
- Client IPs used for the issuance rate limit are normalized, Base64-encoded, then SHA-256 hashed. A random process-local pepper is included before the Base64 step so common IP addresses cannot be cheaply enumerated from the digest. Only the resulting 64-character hex digest is used as the in-memory rate-limit key; raw IPs are not retained by this feature.
- A successful answer creates a ten-minute server-side session token. File-save (PUT), import, and export endpoints require that token.

## Security boundary

This is a lightweight interaction gate for the local Workspace, not a CAPTCHA service or a security boundary against automation. The expected result is not disclosed in the challenge JSON, but the arithmetic expression is; an automated client can parse and solve it. This change prevents direct answer disclosure but does not provide meaningful bot resistance. It must not be used as authentication, authorization for remote users, or proof that a human is present. The Workspace remains bound to loopback, retains its origin checks and request limits, and rejects mutation requests without a declared bounded Content-Length.
The IP fingerprint is pseudonymization, not encryption or a durable identity. Its pepper changes when the Workspace process restarts, which is appropriate because rate-limit counters are also in-memory. Because the listener is loopback-only, clients connecting from the same local machine normally appear as loopback addresses; this does not identify their LAN or public IP.
