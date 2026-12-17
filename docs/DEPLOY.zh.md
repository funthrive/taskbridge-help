# 部署 TaskBridge Help

[English](DEPLOY.md)

## 要求

- 独立 HTTPS 域名、证书和反向代理。服务端只监听 IPv4 回环地址；若确认 IPv6 正常，由反向代理提供 IPv6。
- Python 3.11 或以上，仅用标准库。服务为单进程内存会话，不无粘性地横向扩容。
- 文字处理无需安装。可选工具要求 Windows x64、.NET Framework 4.8、本机固定 NTFS 盘；编译用 PowerShell 7。浏览器验收另需 Playwright 和 Chromium。

## 启动和部署

1. 为站点新建独立的版本目录，例如 `/opt/taskbridge-help/releases/release-id`，复制 `assist.py`、`serve.py`、`web/`。将 `deploy/tool.env.example` 复制为版本目录中的 `tool.env`；哈希为空就是**纯浏览器版**。服务账号只能读取版本目录，不应有写权限。不要让 Web 服务器公开源码库、用户目录或密钥目录。
2. 按 `deploy/approved.env.example` 在源码树外创建仅管理员可读的环境文件。生成随机专用访问码（20–160 个无空格 ASCII 字符），仅私下给授权用户。公开模式没有访问码就不启动。
3. 将 `deploy/nginx.conf.example` 的 `support.example.com` 和证书路径换成你的真实配置。分开加载此虚拟主机。反代必须覆盖 `Host`、`X-Real-IP`，不得相信外部传入的这两个头，也不要开放回环端口。若证书尚未签发，单独配置 HTTP 验证再启用 TLS 段。
4. 参考 `deploy/taskbridge-help.service` 以普通服务用户运行。把**所有** `release-id` 换成同一个版本号，使用第 3 步的域名及相同回环端口。先读取受保护的站点环境文件，最后读取该版本的 `tool.env`。访问码和模型密钥仍留在版本目录外；工具哈希随版本走。关闭采集请求正文的日志，先 `nginx -t` 再启用独立站点。其他平台同样按此顺序加载配置，并从该版本目录执行：

```sh
python -B serve.py --public-host support.example.com --port 18946
```

5. 先不上 AI，验证 HTTPS、访问码、来源校验、限流、撤回、失联及普通文字处理，确认旧网站无变化。本机无模型开发环境可执行 `python -B serve.py --port 0`，打开打印的回环地址。不把回环结果当公网验收。

## 可选：接入模型与计费

默认不启用模型。只有已获得向该类受邀用户提供服务的授权，才设置 `RB_HELP_MODEL_APPROVAL=approved-for-public-help`，并填固定 HTTPS `RB_HELP_ENDPOINT=https://<已获准的服务方>/v1/chat/completions`、对应的 `RB_HELP_APPROVED_HOST`、`RB_HELP_MODEL` 和服务端专用 `RB_HELP_KEY`。经授权的 DeepSeek 兼容服务可接入。运行方选择上游，客户端不能改上游；不通过个人额度共享或内网中继部署。模型只接收已向用户显示并经确认的文本，不能调用命令。模型地址必须解析到公网并经 TLS 校验，不跟随跳转。建议在服务商设置额度上限；每分钟限流不是计费上限。

收费仅预留 `approve(GateTicket)`。`RB_HELP_BILLING=off` 默认免费；其他值在未接真实支付前拒绝处理。钩子在处理或发放本机连接码前检查，只传事务编号、模式和字数，不含正文和文件名。付款展示、结算、退款均未实现，不接受支付信息。

## 可选：构建 Windows 便携工具

```powershell
./windows/build.ps1 -ServerHost 'support.example.com' -OutputDirectory '<本机新的编译目录>'
```

工具把该 HTTPS 域名固定编译进 EXE，并校验证书。正式程序不支持更换站点。审核后建议用可信的代码签名证书签名；如果签名，在 Windows 核对最终发布者和签名状态。把签名等处理全部完成的**最终文件**放进同一版本目录下的 `windows/TaskBridge-Local.exe`，在该版本的 `tool.env` 中将 `RB_HELP_TOOL_SHA256` 设为最终文件的 SHA-256（64 个小写十六进制字符）。PowerShell 示例：

```powershell
(Get-FileHash -Algorithm SHA256 -LiteralPath './TaskBridge-Local.exe').Hash.ToLowerInvariant()
```

SHA-256 只校验字节是否一致，不证明发布者身份或代码签名；网页不校验签名。不要让接收者绕过 Windows 安全提示。工具还不适合分发时，发布纯浏览器版：保留 `RB_HELP_TOOL_SHA256=`，不放 EXE。就算目录误留了 EXE，哈希为空也不提供下载或配对。哈希非空但 EXE 缺失、不可读、为空或不匹配时，服务拒绝启动，不会自行降级。此仓库不分发绑定实例的预编译文件。

仅选普通本机 NTFS 文件夹。改名只改第一层文件，不覆盖、不互换、不跟随链接；逐个操作，断联时有可能只完成一部分，尚未感知断联的系统操作仍可能完成。恢复前重新预览实际发生的变更。收据保存在 `%LOCALAPPDATA%\TaskBridge-Receipts`，由当前 Windows 用户 DPAPI 加密；不含文件内容。空目录只读查找，不移动、删除或生成收据。下载、主动另存的内容和明确同意保存的收据不会自动删除。

## 预检、启用和回退

- 启用前，用新版本的 `serve.py --check-config`，带上服务实际使用的域名、端口和同样的环境文件加载顺序。它检查本地配置及工具字节后退出，不监听端口、不调用模型；并不核验公网 HTTPS、端口是否空闲、Windows 签名、实际收费或模型是否可用。
- 保留各版本和对应的 `tool.env`，部署后不原地修改。先验证新服务配置，再在同一目录内以原子重命名替换整份 unit 文件。不要先后分开切换 `current` 和哈希。这样启动及回退时，源文件和哈希总是指向同一个版本。切换过程中不要修改共享的凭据文件。
- 重载服务管理器，仅重启 TaskBridge Help。重启会结束现有会话，已发出的配对码也会失效。重新核验 HTTPS、访问码和网页文字流程；工具版还要核对下载哈希及对应域名的配对，纯浏览器版则核对没有下载和配对入口。失败时恢复指向旧版本及旧 `tool.env` 的 unit，重载后再启动。不要在运行目录替换 EXE，也不要把未经审核的 EXE 哈希填进去消除错误。

## 开发验收

```powershell
./windows/verify.ps1 -OutputDirectory '<短路径下新建的 NTFS 测试目录>'
```

在开发机执行，不占用真实受助者会话。以合成文件测试重名、部分操作、故意中断自建测试进程、恢复、断联与网页确认；再通过真实启动命令核验纯浏览器版、带工具版及缺包/错包。真实浏览器核对下载字节但不执行下载文件。本机 UI 用离屏渲染。验收版本只连回环测试服务，不是正式工具。测试不调真实模型、不扣款。
