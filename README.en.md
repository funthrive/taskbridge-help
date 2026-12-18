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

1. Open the website with the operator's access code. Choose a text or file task. Text tasks work on phones too. A standalone owner-only site can offer [passkey sign-in](docs/OWNER.md) instead of entering a code.
2. Review the scope. Download and open the operator's Windows x64 app first, or reuse the copy already open. Use a trusted source and follow Windows security prompts. The SHA-256 confirms the file matches the site’s release; it does not verify a code signature. This repository does not ship an instance-specific binary.
3. **Get the PC ready before requesting the code.** In the app, choose Bulk rename (批量改文件名) or Scan empty folders (read-only) / 扫描空目录（只读）, use Choose folder (选择文件夹), and set the prefix for renaming. Leave the app and this page open. Select **PC ready? Get code** on the site.
4. The code is single-use and expires **90 seconds after issuance**. Paste it into Pairing code (连接码), then immediately select Preview (生成预览) or Scan (扫描空目录). Pasting alone does not connect. If the code expires, request a new one on the same page; keep the same app and folder. The app follows the Windows display language (Chinese or English, with English for other languages). Use the upper-right language button to switch without resetting your folder or connection. The system folder picker follows the Windows display language.
5. Review the rename and choose Save receipt and apply (保存撤销收据并执行). After the connection expires, no new unauthorized rename begins. Use Restore last changes (恢复上次变更) to review and reverse completed changes. Read-only scans create no receipt. The site never receives file names, paths, files, or scan results.

**Restore last changes** still prioritizes unfinished work. **Choose receipt** lets you preview and explicitly recover an older, independent completed batch. Related folders or files, aliases, and newer receipts that cannot be verified are never bypassed. A conflict does not overwrite a file or archive the blocked receipt.

Disconnecting does not delete the downloaded EXE, TXT files you saved, or receipts you agreed to retain. No installed service, background task receiver, or persisted pairing token. File operations require Windows x64, .NET Framework 4.8, and a local fixed NTFS drive. No overwrite, swaps, or junction traversal. Pause any sync software before renaming.

Review sends the original text and instructions to this site. Rule-based tasks never send them to an AI provider; for AI tasks, that happens only when you confirm. Discussion is sent separately, without the original.

Drafts are not saved automatically. A brief drop can recover; a timed-out connection or a task reaching 20 minutes clears the original. Use **Copy original** if you want to keep it. The passkey sign-in is separate from the task, so a signed-in owner can start a new one directly.

### Run and deploy

The default mode requires Python 3.11+ and has no extra runtime dependencies.

```sh
python -B serve.py --port 0
python -B -m unittest test_help
```

Open the loopback link printed in the terminal. Text tasks work immediately. Build the optional Windows client for your own verified HTTPS hostname. See the [deployment guide](docs/DEPLOY.md) or [中文部署指南](docs/DEPLOY.zh.md). Optional passkey mode adds a dependency and supports the browser-based text entry only.

### Verify it

The synthetic checks cover text with no AI provider, expired pairing, reconnection and partial-rename recovery, destination collisions, hidden files, links, and responsive bilingual layout. See the deployment guide for the Windows verification script. No real provider or payment calls are made by the tests.

[License](LICENSE) · [Notices](NOTICE)
