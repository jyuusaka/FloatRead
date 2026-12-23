# 实现决策

## 输入与窗口

- 在主窗口 PreviewKeyDown 中读取 IsActive、正文控件 IsKeyboardFocused 和修饰键。通过 KeyInterop 转为虚拟键后交给 KeyboardPolicy。每个合格 KeyDown 直接滚动一次，包括系统产生的重复事件。正文是只绘制文字的 FrameworkElement，关闭正文输入法，没有可写文本框或普通键的全局监听。
- WindowsHotkey 独立处理 WM_HOTKEY，使用 MOD_NOREPEAT。变更时用另一注册 ID 先抢占新组合，成功再释放旧组合。隐藏保留 HWND，退出注销。托盘和全局热键共用显示切换逻辑。
- 窗口自身不调整 Opacity。PageBrush 和正文画刷分别设置不透明度，纯文字模式隐藏工具栏并让 PageBrush 完全透明。正文仍接受焦点、拖动与滚轮。保留文字最低 15% 不透明度，以便重新找到窗口。
- Windows 分层窗口会让完全透明像素处的点击穿透。纯文字模式按行在字格下绘制 alpha 为 1/255 的矩形，末端止于最后一个非空白字符，不覆盖额外行距。普通模式不绘制该矩形。
- 工具栏显隐只改变透明度和鼠标命中状态，正文视口保持固定。深浅主题分别保存阅读配色，窗口控件使用动态资源切换。排版预览复用正文绘制逻辑，不写入书籍进度。
- 界面行为、文件选择、WindowChrome 和托盘交给 WPF 层。ReaderViewModel 协调加载、进度、设置通知和保存。布局与快捷键策略可独立于窗口测试。

## 读取与定位

- 后台任务分块解码，换书时取消旧任务。TXT 先检测 BOM，再启发式检查 UTF-16，严格按 UTF-8 解码失败则回退 GB18030。换行转为 LF 后扫描中英文章节标题。
- EPUB 用 ZipArchive 从归档内读取 OPF 与 spine，XML 禁用外部解析，HtmlAgilityPack 提取纯文字，不执行脚本、不向外发请求。单个条目限制 32 MiB，累计读取上限 256 MiB。
- 建立段落和长段落分块的字符索引。分页引擎按 Unicode 文本元素测量，缓存至多 256 个块的行起点。WPF 限制绘制范围和字符缓存，滚动时仅请求可见行。按文本位置加顶行像素偏移恢复，改变宽度或字体时尽量保留原文锚点。
- 设置变更和滚动在 650 ms 定时窗口内合并写入，换书、隐藏与退出时立即写入。JSON 使用临时文件后替换，解析失败的配置备份到 .bak。SQLite 通过 Microsoft.Data.Sqlite.Core 和系统 winsqlite3 使用参数化语句，按书籍路径维护一条最新状态。最近阅读展示前 100 条，旧书进度仍可按路径恢复。

## 架构与编译 / Architecture and build

| 目录 | 职责 / Responsibility |
| --- | --- |
| `src/FloatRead.App` | WPF、MVVM、视口绘制、托盘与原生热键 / WPF views, view model, viewport, tray, RegisterHotKey |
| `src/FloatRead.Core` | 按键策略、章节索引、虚拟排版 / Input policy, chapter lookup and viewport layout |
| `src/FloatRead.Infrastructure` | TXT、ZIP/XML/HTML 解析、JSON 与 SQLite / Book import and local persistence |
| `src/FloatRead.Models` | 书籍、阅读位置与可绑定偏好 / Book, position and observable preferences |
| `tests` | xUnit 单元与存储测试、无窗口渲染验证 / Unit, storage and detached rendering checks |

在 Windows x64 使用 .NET 10 SDK 或兼容版本。截图脚本另外需要 Node.js 22+ 和 Edge。

Use Windows x64 and .NET SDK 10 or a compatible newer SDK. Only the screenshot script requires Node.js 22+ and Edge.

```powershell
dotnet restore FloatRead.sln
dotnet build FloatRead.sln -c Release --no-restore
dotnet test FloatRead.sln -c Release --no-build
dotnet run --project tests/FloatRead.Rendering -c Release --no-build
node tests/screenshots.mjs
./scripts/package.ps1
```

### Windows x64 发行包

`scripts/package.ps1` 将每个版本的文件放入 `artifacts/release/<版本号>/`，同时生成 SHA-256 清单。

- Lite 使用系统的 .NET 10 Desktop Runtime。单文件包含应用和第三方依赖，体积超过 2 MiB 时打包失败。
- Standalone 自带运行时，启用 .NET 单文件压缩，附加语言资源仅保留简体中文。保留 WPF 和动态绑定使用的程序集，不做代码裁剪。独立版超过 85 MiB 时打包失败。
- Portable 复用 Standalone 可执行文件，附带 `portable.flag`、许可证、使用说明和相关截图及更新说明。保留本机版与便携版原有的数据目录规则。

版本在 `Directory.Build.props` 中维护。GitHub Actions 在 main 推送和拉取请求时验证，发布标签须匹配版本并包含 `docs/releases/v版本号.md`。推送对应的版本标签会触发打包与 Release 创建，发布现有 Release 也可触发附件更新。

[测试记录与截图生成方法 / Testing and screenshots](testing.md)

## 开发计划 / Roadmap

- 手动切换 TXT 编码 / Manual TXT encoding selection
- 书签与全文搜索 / Bookmarks and full-text search
- EPUB 多级目录和更细的章节定位 / Nested EPUB navigation and anchors
- 超大文件按需解码 / On-demand decoding for very large books

## 安卓和云书架预览版

先通过 PR 合并到 main。在已配置 JDK 17、Android SDK 35 和对应 Build Tools 的 Windows 上运行 `./scripts/package.ps1 -IncludeAndroid` 生成三款 Windows 客户端、自包含服务端 ZIP、签名 APK 和完整 SHA-256 清单。签名密钥存放于当前用户的 `%LOCALAPPDATA%\FloatRead\AndroidSigning`，请妥善备份并沿用同一密钥。设置 `JAVA_HOME` 和 `ANDROID_HOME` 后可用 `-BuildToolsVersion` 指定已安装的目录名。

预览版从合并后的提交创建 GitHub Pre-release 并上传全套文件。预览版可以从本机上传全套文件，也可以先在同版本的预发布草稿中上传签名 APK，再在 main 手动运行 Windows 工作流并勾选 `stage_preview`。工作流验证后向草稿上传 Windows 和服务端文件，合并 APK 摘要生成 SHA-256 清单。私钥留在本机。公开前核对草稿附件和清单，公开后工作流不再替换预览版文件。详见[同步验证记录](cloud-verification.md)。
