# Deploy TaskBridge Help

[简体中文](DEPLOY.zh.md)

## Requirements

- An operator-controlled HTTPS hostname and reverse proxy. The server binds only to IPv4 loopback; you can expose IPv6 at the reverse proxy after validating it.
- Python 3.11 or newer. The HTTP server uses only the standard library. Run one worker behind the proxy; sessions and join codes are held in process memory.
- Optional local tool: Windows x64, .NET Framework 4.8, and local fixed NTFS. It is not needed for text tasks. PowerShell 7 for building; install Playwright and Chromium yourself only if running browser verification.

## Set up the site

1. Copy `assist.py`, `serve.py`, and `web/` to a dedicated, read-only deployment directory. Do not point Nginx at a repository, home folder, or credential directory.
2. Create a protected environment file outside the source tree using `deploy/approved.env.example`. Generate a unique 20–160 character ASCII admission code with no spaces. Share it only privately with the people authorized to use this instance. No code, no public-mode startup.
3. Configure your verified hostname and certificate. Replace `support.example.com` and certificate paths in `deploy/nginx.conf.example`; load it as a separate virtual host. Nginx must overwrite `Host` and `X-Real-IP` as shown. Never trust an incoming client header. Do not expose the backend port or an unauthenticated direct path to it. For ACME, load the HTTP challenge section first if the TLS certificate does not yet exist.
4. Use `deploy/taskbridge-help.service` as a systemd example. Replace the hostname with the same name as in step 3 and keep the exact same loopback port. Run the server as an unprivileged service, protect its process environment, and keep debug/proxy request logging off. Revalidate the port and use `nginx -t` before restarting your own vhost. On other platforms, the supervised command is:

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

This compiles the instance's hostname into the EXE, with certificate validation and no host override in production. Review and preferably sign the resulting `TaskBridge-Local.exe`. Copy it to the deployment's `windows/TaskBridge-Local.exe` and set `RB_HELP_TOOL_SHA256` to its lowercase SHA-256 (after signing). The server will not start if the local file differs. A checksum is not code signing. Do not instruct recipients to bypass Windows warnings. If this environment cannot distribute unsigned files safely, leave the tool disabled. There is no prebuilt publication-controlled binary in this repository.

The tool does not move or delete directories. Scans list directories empty at scan time; results can become stale if something creates a file. Rename only affects the first level. Changes are per-file, not one atomic transaction; disconnecting before the server has seen it may leave part of a batch renamed. A read-only scan never creates a receipt. Rename receipts are encrypted for the current Windows account with DPAPI and stored in `%LOCALAPPDATA%\TaskBridge-Receipts`; after a crash, the app offers a preview to recover actual changes without overwriting. Save or remove your own historic receipts as needed; nothing runs forever after the app closes.

## Verification

```powershell
./windows/verify.ps1 -OutputDirectory '<new disposable NTFS directory>'
```

Run this on a development PC with Python Playwright and Chromium available, not on production or a user's active support session. It creates small synthetic fixtures and intentionally ends its own isolated child after a write, then tests restoring the first file. It tests download bytes (not executing web downloads), browser and Windows lease integration with a loopback-only test build, and an off-screen WinForms render. It never sends customer data or contacts a model endpoint. Test builds are never served.
