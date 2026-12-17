# Deploy TaskBridge Help

[简体中文](DEPLOY.zh.md)

## Requirements

- An operator-controlled HTTPS hostname and reverse proxy. The server binds only to IPv4 loopback; you can expose IPv6 at the reverse proxy after validating it.
- Python 3.11 or newer. The HTTP server uses only the standard library. Run one worker behind the proxy; sessions and join codes are held in process memory.
- Optional local tool: Windows x64, .NET Framework 4.8, and local fixed NTFS. It is not needed for text tasks. PowerShell 7 for building; install Playwright and Chromium yourself only if running browser verification.

## Set up the site

1. Create a new, versioned release directory for the site, such as `/opt/taskbridge-help/releases/release-id`. Copy in `assist.py`, `serve.py`, and `web/`. Copy `deploy/tool.env.example` into that directory as `tool.env`; its empty checksum means **browser-only**. The service account may read this directory but must not write to it. Do not point Nginx at a repository, home folder, or credential directory.
2. Create a protected environment file outside the source tree using `deploy/approved.env.example`. Generate a unique 20–160 character ASCII admission code with no spaces. Share it only privately with the people authorized to use this instance. No code, no public-mode startup.
3. Configure your verified hostname and certificate. Replace `support.example.com` and certificate paths in `deploy/nginx.conf.example`; load it as a separate virtual host. Nginx must overwrite `Host` and `X-Real-IP` as shown. Never trust an incoming client header. Do not expose the backend port or an unauthenticated direct path to it. For ACME, load the HTTP challenge section first if the TLS certificate does not yet exist.
4. Use `deploy/taskbridge-help.service` as a systemd example. Replace **every** `release-id` with the same version, set the verified hostname from step 3, and keep the same loopback port. Load the protected instance environment first and the versioned `tool.env` last. Keep the invitation and any model secrets outside the release; the tool checksum is release-specific. Run the server unprivileged, keep request bodies out of logs, and use `nginx -t` before enabling the vhost. On other platforms use the equivalent environment ordering and pin the command to that release’s directory:

```sh
python -B serve.py --public-host support.example.com --port 18946
```

5. Start without AI and verify canonical HTTPS, valid admission, incorrect admission, origin checks, connection expiration, successful text formatting, and that other sites still work. For a normal loopback-only development instance, omit `--public-host` and use `--port 0`. Don't present loopback tests as successful public deployment.

## Optional: AI and payment

No default model. Set `RB_HELP_MODEL_APPROVAL=approved-for-public-help` only for an operator-authorized upstream allowed to receive this instance's approved inputs. Use `RB_HELP_ENDPOINT=https://<your-approved-provider>/v1/chat/completions` with the same `RB_HELP_APPROVED_HOST`, `RB_HELP_MODEL`, and a dedicated `RB_HELP_KEY`. A compatible DeepSeek endpoint may be used with explicit authorization. Select your upstream by policy, not by end-user input. Keep credentials out of the browser and Git. Set spend limits at the provider; the app's per-minute limits are not a financial cap. The server refuses non-public upstream addresses, does not follow redirects, and rejects token-sharing or private-network relays as deployment choices. The interface names the provider before consent.

No default checkout. `RB_HELP_BILLING=off` permits free processing. Any other value without an implemented billing gate fails closed. `approve(GateTicket)` runs before processing or issuing a file lease, after user confirmation. The hook receives a transaction ID, mode, and character count, not source text or local filenames. Treat production billing as a separate implementation and test: retries, refunds, price disclosures and charge settlement are not implemented.

## Optional: Windows tool

Build an instance-specific package on a trusted Windows x64 machine:

```powershell
./windows/build.ps1 -ServerHost 'support.example.com' -OutputDirectory '<new local build directory>'
```

The EXE is bound to that exact HTTPS hostname and validates its certificate. It has no production host override. Review the package and preferably sign it with your trusted code-signing certificate. If signed, check the final publisher and signature in Windows. Copy the **final bytes**, after signing and any other packaging, to `windows/TaskBridge-Local.exe` inside that same release directory. Set `RB_HELP_TOOL_SHA256` in the release’s `tool.env` to the exact, lowercase, 64-character SHA-256 of those bytes. For example, in PowerShell:

```powershell
(Get-FileHash -Algorithm SHA256 -LiteralPath './TaskBridge-Local.exe').Hash.ToLowerInvariant()
```

SHA-256 checks byte equality, not the publisher or the code signature. The website does not claim to verify the signature. Do not ask recipients to bypass Windows warnings. If the tool is not ready to distribute, publish a browser-only release with `RB_HELP_TOOL_SHA256=` and omit the EXE. Even if a stray EXE is present, an empty checksum disables the download and pairing. A non-empty checksum with a missing, unreadable, empty, or mismatched file prevents startup; the server does not silently fall back. This repository ships no prebuilt instance-specific binary.

The tool does not move or delete directories. Scans list directories empty at scan time; results can become stale if something creates a file. Rename only affects the first level. Changes are per-file, not one atomic transaction; disconnecting before the server has seen it may leave part of a batch renamed. A read-only scan never creates a receipt. Rename receipts are encrypted for the current Windows account with DPAPI and stored in `%LOCALAPPDATA%\TaskBridge-Receipts`; after a crash, the app offers a preview to recover actual changes without overwriting. Save or remove your own historic receipts as needed; nothing runs forever after the app closes.

## Preflight, activate, and roll back

- Before activation, run the staged `serve.py` with `--check-config`, the same hostname/port arguments and the same ordered environment files the service will use. This reads the local settings/package and exits without listening or contacting a model. It is not an HTTPS, port availability, Windows signature, billing, or model-availability test.
- Keep each release and its `tool.env` immutable. Check the new unit definition and replace it as one file (use an atomic rename in the same directory), rather than flipping a `current` symlink separately from the checksum. This pins the command and checksum to one release even across restart or rollback. Keep the shared credentials file unchanged during this switch.
- Reload the service manager and restart only TaskBridge Help. Active sessions and pairing codes end on restart. Verify the HTTPS entry, access code, browser text flow and, for a packaged release, the download digest and pairing with that hostname. For a browser-only release, verify that download and pairing are absent. If activation fails, restore the previous unit definition pointing to its intact release and `tool.env`, reload and restart. Do not overwrite the deployed EXE or “fix” a mismatch by entering the digest of unreviewed bytes.

## Development verification

```powershell
./windows/verify.ps1 -OutputDirectory '<new disposable NTFS directory>'
```

Run this on a development PC with Python Playwright and Chromium available, not on production or a user's active support session. It creates small synthetic fixtures and intentionally ends its own isolated child after a write, then tests restoring the first file. It tests browser-only and packaged startup, wrong/missing packages, verified download bytes (without executing downloaded files), browser and Windows lease integration with a loopback-only test build, and off-screen WinForms layout. It never sends customer data or contacts a model endpoint. Test builds are never served.
