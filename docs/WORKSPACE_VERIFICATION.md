# Workspace Human Verification

The local Workspace includes a short arithmetic interaction check before GitHub project import and ZIP export.

## Challenge format

- The server generates a random addition or subtraction expression.
- The result is displayed in the center with a small CSS rotation animation, alongside a random A–Z letter.
- The user enters the letter followed by the result spelled in Vietnamese (for example, `K mười bốn` or `K muoi bon`; tone marks are optional).
- Challenge tokens expire after two minutes and allow at most three attempts.
- Challenge issuance is limited to ten per client address per minute.
- A successful answer creates a ten-minute server-side session token. File-save (PUT), import, and export endpoints require that token.

## Security boundary

This is a lightweight interaction gate for the local Workspace, not a CAPTCHA service or a security boundary against a determined script. The challenge response includes the displayed values so the browser can render them; an automated client can inspect the response and calculate the expected answer. It must not be used as authentication, authorization for remote users, or proof that a human is present. The Workspace remains bound to loopback, retains its origin checks and request limits, and rejects mutation requests without a declared bounded Content-Length.
