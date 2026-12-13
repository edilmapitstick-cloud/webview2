# webview2 · 轻量浏览器与本地网页读取工具

**让 Codex 等 AI 助手在后台持续获取网页信息，不占用你的鼠标、键盘和窗口焦点。**

webview2 是一款为 AI 后台操作网页设计的轻量级 Windows 浏览器。你在浏览器中登录网站后，AI 助手就能在登录状态有效期间复用该会话，并行浏览多个页面、提取正文和表格，或通过截图和 OCR 识别文字。

你可以让 AI 每天查看政府网站，整理新发布的政策文件，也可以批量收集搜索下拉词，分析用户需求，或持续跟踪商品价格变化。**定时任务由 AI 助手或外部调度程序安排**，浏览器本身不会定时访问网站。

![默认首页，使用独立测试环境生成](docs/home.png)

## 适合做什么

- **读公告**　把公开网页的标题、正文、日期、链接和表格保存为 JSON，同时保留截图方便核对。
- **整理搜索建议**　按关键词依次输入，等待建议列表更新，按词保存结果。需要针对具体网站配置选择器。
- **协助 AI 工作**　从命令行管理多个独立页面。AI 助手可以根据截图和结构化内容继续操作。程序本身不需要模型密钥，也不会自行调用模型。

## 安装

需要 Windows 10 或 11 x64。程序包已编译，普通用户无需安装开发工具。

**方式一 · 让 Codex 安装**　将下面这段话发给有本机操作权限的 Codex。

> 请从 https://github.com/edilmapitstick-cloud/webview2 获取完整仓库，阅读 README 和 install.ps1，在当前 Windows 用户下执行默认安装，验证桌面入口、后台读取和中文 OCR。不要改动已有浏览器配置，也不要代替我登录网站。

**方式二 · 自己安装**　下载 [当前版本 ZIP](https://github.com/edilmapitstick-cloud/webview2/archive/refs/heads/main.zip)，完整解压后在包含 install.ps1 的目录打开 PowerShell，运行

~~~powershell
powershell.exe -NoProfile -File .\install.ps1
~~~

安装目录默认为 `%LOCALAPPDATA%\Programs\CodexWebView2`。脚本校验程序包，检查 WebView2 Runtime 和 Python 3.11 x64，缺少时尝试通过 winget 安装。OCR 依赖通过 PyPI 安装到独立虚拟环境。首次安装需要联网，部分机器还需要 Microsoft VC++ x64 运行库。若设备受组织管理，请遵循管理员的软件安装要求。

| 可选参数 | 用途 |
| --- | --- |
| `-BrowserOnly` | 仅使用前台浏览器，跳过 Python 环境 |
| `-SkipOCR` | 保留后台命令行，跳过文字识别依赖 |
| `-NoShortcut` | 不创建桌面快捷方式 |
| `-InstallDir` | 指定新的安装目录 |

## 第一次运行

双击桌面的 **webview2** 即可使用浏览器。想试试后台功能，先运行下面的本地示例。它不访问外部网站，也无需登录。

~~~powershell
$wv = "$env:LOCALAPPDATA\Programs\CodexWebView2\wv.cmd"
$out = Join-Path $env:TEMP ("webview-demo-" + [guid]::NewGuid())
& $wv test --read --out $out
(Get-Content "$out\02.json" -Raw -Encoding UTF8 | ConvertFrom-Json).content.tables
~~~

看到示例表格里的「深圳」「开放」就表示读取成功。打开输出目录可以对照 PNG 和同名 JSON。进一步了解 [交互命令、批量任务和断点续跑](app/使用说明.md)，或查看 [本地批量示例](app/工具/示例任务.json)。

## 隐私与限制

- 前台与后台页面分开运行，但正式页面共享此工具的本机登录状态。只让可信脚本操作已登录的网页，别把密码或令牌放进命令行。
- 用户资料位于 `%LOCALAPPDATA%\LocalWebView2\BrowserProfile`。程序不会读取日常 Edge、Chrome 的个人配置。把截图、输出文件或页面文字交给外部 AI 前，请检查是否含个人信息。
- 后台使用同源 HTTPS 页面，附件仅支持同站公开直链。动态内容、嵌入网页和 OCR 可能有遗漏。请只访问有权使用的内容，遵守网站规则，遇到登录或验证提示时暂停。
- 日期是从正文匹配的候选值。涉及政策有效期或办理条件时，请核对原始通知。

## 更新、卸载与开发

关闭此工具及其后台任务后，在新版本目录再次运行安装命令即可更新。卸载时删除对应安装目录和快捷方式。用户资料独立存放，移除它会丢失本机登录状态及自定义首页。

安装后的 app 目录包含源码和编译所需的运行文件。在 app 下运行 `工具\build.ps1` 可以重新编译。使用安装目录中的虚拟环境运行 `工具\test_tasks.py` 和 `工具\test_session.py` 可测试本地交互、失败恢复和多会话。

本项目基于 Microsoft Edge WebView2 开发，由个人维护。Microsoft WebView2 组件的[许可与第三方声明](third-party/WebView2)仅适用于对应组件。反馈问题时请提供 Windows 版本、重现步骤和脱敏后的错误提示。
