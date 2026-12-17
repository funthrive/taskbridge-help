# Private owner sign-in / 本人通行密钥

Owner mode is optional, for one owner and their backup devices. It does not open
an anonymous task endpoint, use a school/model credential, or control devices.
It is independent of both Windows file pairing and Remote Bridge.

此模式供同一位站主及其备用设备使用，不开放匿名任务，不使用学校或模型密钥，
与 Windows 文件配对和 Remote Bridge 远控无关。

## Staged transition / 分两步迁移

1. Keep the current release running while setting up the new release on a
   different loopback port. Install `requirements-owner.txt` in the new release's
   private virtual environment. Use a dedicated HTTPS hostname (its exact host
   is the WebAuthn RP ID) and the service's dedicated, private state directory.
   As the service account, run `python owner.py --state <private-dir> init`.
   This directory and its database on Unix must not be accessible to other
   users. Keep it across deployments; never put it in Git, a public archive,
   or the web root. For systemd, a service-owned `StateDirectory=` with
   `StateDirectoryMode=0700` is suitable; initialize in `ExecStartPre` with
   `UMask=0077`. Use the same Python environment for the registry commands.
2. Run the new release's `serve.py --public-host <hostname> --owner-state <private-dir> --owner-migration --check-config`
   with the previous `RB_HELP_INVITE` and leave `RB_HELP_TOOL_SHA256` empty.
   Preserve the existing hostname, certificate and task settings. Enable the
   scoped proxy setting `proxy_set_header Cookie $http_cookie;` only in this
   Help vhost (the default no-Passkey deployment strips cookies). Keep logs
   disabled, retain Host/Origin checks, validate the proxy configuration, and
   keep the old upstream available for rollback. A correct old code still works
   through the secondary option, but the owner does not use it.
3. From a verified administrative connection to the host, as the service
   account run `python owner.py --state <private-dir> issue <hostname>`.
   Open the generated URL **privately**, ideally through a local launcher.
   The fragment is never sent as a URL to the public proxy; it is removed
   from the browser address immediately. Do not copy the link into chats,
   pasteboards, telemetry or shell command arguments. The five-minute grant
   works once and reissuing it invalidates any old, unused link. Choose
   **Add a passkey**, then complete the browser's system verification.
4. Verify repeat sign-in and the independent recovery path before switching.
   Add a backup using another private enrollment if necessary. In the final
   exclusive owner deployment remove `--owner-migration` and leave
   `RB_HELP_INVITE` empty. Validate first, switch only the dedicated Help
   upstream, and keep rollback to the previous known-good release until the
   owner has verified both registered credentials.

迁移时旧版服务继续运行。新版用独立回环端口、同一个 HTTPS 域名和仅服务用户
可读写的状态目录；用 `owner.py init` 初始化。迁移模式保留旧访问码作为备用，
不会把原访问码变成每天要输入的第二段密码。只修改 Help 专属反代允许该站
Cookie，验证新入口后再切上游。管理员签发的登记链接五分钟有效、仅一次，重复签发
会让旧链接作废，不要贴到聊天或日志。用新入口绑定首次通行密钥并验明可重复登录；
再登记备用或确认管理员恢复，然后才关闭原访问码。当前浏览器模式不分发 Windows
执行文件。

## Device and recovery / 设备与恢复

The browser or system handles fingerprints, face verification, security keys,
screen-lock credentials and passkey synchronization. The site receives no
biometric data. It stores only the public credential and counter; signed-in
sessions expire in 12 hours, or when you sign out, the server restarts, or the
passkey is revoked. Sign-out also erases linked browser tasks. Use
`owner.py --state <private-dir> list` to identify a registration and
`owner.py --state <private-dir> revoke <alias>` to remove it from the site.
The password manager can then separately remove its local copy if desired.
If no passkey is available, the server administrator can issue a fresh
private enrollment grant. There is no public account reset.

通行密钥由浏览器和系统保管，本站不接触指纹、人脸或设备 PIN。不同平台可能用
不同的密码管理器：不要假定 Windows 的通行密钥会自动出现在安卓，必要时在
安卓独立登记。登录有效期为 12 小时，也会在退出、服务重启或凭据撤销时结束；
退出同时清除关联任务。管理员可用 `list` 查看登记、用 `revoke` 撤销，遗失
全部设备时再从已验证的管理员入口签发登记，不开放匿名重置。

