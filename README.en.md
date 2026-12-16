# TaskBridge Help

[简体中文](README.md) · [Apache-2.0](LICENSE)

**Review the scope before anything changes.** Organize text in a browser, or preview and confirm changes to files on your own Windows PC. No remote desktop, remote shell, or file uploads.

| Task | Available today |
| --- | --- |
| Text | Turn text into a checklist or clean up paragraphs. Copy the result or save a TXT. No AI needed. |
| AI | Optional: discuss the request, summarize, or rewrite. Disabled until the operator configures a compatible provider authorized for this use. Review the scope and recipient before sending. |
| Files | Preview bulk prefixes and numbering on the PC, preserving extensions. Rename and undo locally. Recursively find empty folders without moving or deleting them. |
| Planned | Suggest names from contents, standardize irregular names, translate names, and integrate a billing gate. No file suggestions or charges today. |

### Use it

1. Open the website with the operator's access code. Choose a text or file task. Text tasks work on phones too.
2. Review the scope. For file tasks, download the operator's Windows x64 tool and verify its source and SHA-256. This repository does not ship a binary tied to a particular website.
3. Copy the single-use pairing code into the PC tool within 90 seconds. Select the folder on your PC. The site never receives your filenames, paths, files, or scan results.
4. Review and confirm a rename. TaskBridge asks before saving an encrypted recovery receipt. When the connection expires, no new unauthorized rename begins. Use the recovery preview to review and reverse completed renames. Empty-folder scans are read-only and create no receipt.

Disconnecting does not delete the downloaded EXE, TXT files you saved, or receipts you agreed to retain. No installed service, background task receiver, or persisted pairing token. File operations require Windows x64, .NET Framework 4.8, and a local fixed NTFS drive. No overwrite, swaps, or junction traversal. Pause any sync software before renaming.

### Run and deploy

Requires Python 3.11+; no server runtime dependencies.

```sh
python -B serve.py --port 0
python -B -m unittest test_help
```

Open the loopback link printed in the terminal. Text tasks work immediately. Build the optional Windows client for your own verified HTTPS hostname. See the [deployment guide](docs/DEPLOY.md) or [中文部署指南](docs/DEPLOY.zh.md).

### Verify it

The synthetic checks cover text with no AI provider, expired pairing, reconnection and partial-rename recovery, destination collisions, hidden files, links, and responsive bilingual layout. See the deployment guide for the Windows verification script. No real provider or payment calls are made by the tests.

[License](LICENSE) · [Notices](NOTICE)
