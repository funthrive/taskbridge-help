# 部署 TaskBridge Help

[English](DEPLOY.md)

## 要求

- 独立 HTTPS 域名、证书和反向代理。服务端只监听 IPv4 回环地址；若确认 IPv6 正常，由反向代理提供 IPv6。
- Python 3.11 或以上，仅用标准库。服务为单进程内存会话，不无粘性地横向扩容。
- 文字处理无需安装。可选工具要求 Windows x64、.NET Framework 4.8、本机固定 NTFS 盘；编译用 PowerShell 7。浏览器验收另需 Playwright 和 Chromium。

## 启动和部署

1. 把 `assist.py`、`serve.py`、`web/` 放在你拥有的独立只读部署目录。不要让 Web 服务器公开源码库、用户目录或密钥目录。
2. 按 `deploy/approved.env.example` 在源码树外创建仅管理员可读的环境文件。生成随机专用访问码（20–160 个无空格 ASCII 字符），仅私下给授权用户。公开模式没有访问码就不启动。
3. 将 `deploy/nginx.conf.example` 的 `support.example.com` 和证书路径换成你的真实配置。分开加载此虚拟主机。反代必须覆盖 `Host`、`X-Real-IP`，不得相信外部传入的这两个头，也不要开放回环端口。若证书尚未签发，单独配置 HTTP 验证再启用 TLS 段。
4. 参考 `deploy/taskbridge-help.service` 以普通服务用户运行。环境文件保护好，关闭采集请求正文的日志；确认回环端口未占、站点独立。修改后先 `nginx -t`，再仅启用本产品入口。其他平台可用进程管理器执行：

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

工具将 HTTPS 域名固定编译进 `TaskBridge-Local.exe`，正式程序没有更换站点的参数。核对来源，建议签名（哈希不能替代签名），把审核后的 EXE 放在部署的 `windows/TaskBridge-Local.exe`，设置签名后的 `RB_HELP_TOOL_SHA256` 为小写 SHA-256。不要建议接收者绕过 Windows 安全提示。如果还不适合分发，仅上线文字部分。仓库不包含绑定生产域名的二进制。

仅选普通本机 NTFS 文件夹。改名只改第一层文件，不覆盖、不互换、不跟随链接；逐个操作，断联时有可能只完成一部分，尚未感知断联的系统操作仍可能完成。恢复前重新预览实际发生的变更。收据保存在 `%LOCALAPPDATA%\TaskBridge-Receipts`，由当前 Windows 用户 DPAPI 加密；不含文件内容。空目录只读查找，不移动、删除或生成收据。下载、主动另存的内容和明确同意保存的收据不会自动删除。

## 验证

```powershell
./windows/verify.ps1 -OutputDirectory '<短路径下新建的 NTFS 测试目录>'
```

在开发机执行，不占用真实受助者会话。以合成文件测试重名、部分操作、故意中断自建测试进程、恢复、断联与网页确认；真实浏览器核对下载字节但不执行下载文件。本机 UI 用离屏渲染。验收版本只连回环测试服务，不是正式工具。测试不调真实模型、不扣款。
