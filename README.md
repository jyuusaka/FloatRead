# 浮阅 · FloatRead

Windows 桌面悬浮小说阅读器，支持 TXT 和无 DRM 的文字型 EPUB。双击正文可以收起界面，只留下文字。阅读、设置和历史记录都保留在本机。

A floating Windows reader for local TXT and DRM-free, text-based EPUB books. Double-click the page for a text-only view. Books, settings and progress stay on your computer. The interface is in Simplified Chinese.

[English guide](#english-guide) · [更新说明 / Release notes](docs/releases/v1.0.0.md) · [实现决策 / Design](docs/architecture.md) · [验证记录 / Test report](docs/testing.md)

## 界面 / Screenshots

| 普通模式 · Reader | 纯文字模式 · Text only |
| --- | --- |
| ![普通阅读窗口](docs/images/reader.png) | ![纯文字阅读](docs/images/text.png) |

![文字与背景设置 / Typography and colors](docs/images/settings.png)

真实 WPF 控件离屏渲染后由无头 Edge 通过 CDP 截图。纯文字图下方的浅绿色来自预览底板。设置图仅显示客户区。

Detached WPF controls captured via CDP in headless Edge. The text-only preview sits on a pale green backdrop. The settings image shows the client area.

## 安装与使用

需要 Windows 10 或 11 x64。两种发行包均自带 .NET 10。下载后可执行 `Get-FileHash 文件名 -Algorithm SHA256`，与同版本的 `SHA256SUMS.txt` 对照。

| v1.0.0 文件 | 使用方式 | 设置和书籍记录 |
| --- | --- | --- |
| `FloatRead-1.0.0-win-x64.exe` | 直接运行 | `%LOCALAPPDATA%\FloatRead` |
| `FloatRead-1.0.0-win-x64-portable.zip` | 解压至可写目录，保留 `portable.flag`，运行 `FloatRead.exe` | 程序旁的 `Data` |

1. 拖入小说，点击工具栏的打开按钮，或将文件路径作为第一个命令行参数。支持 UTF-8、带 BOM 的 Unicode 文本、常见无 BOM 的 UTF-16 以及 GB18030。
2. 点击正文获得键盘焦点。滚轮可前后阅读。底部滑块可以跳到全书的大致位置。通过目录选择章节，或在最近阅读中换书。
3. 拖动正文或标题栏移动窗口，拖动普通模式的边缘调整大小。齿轮打开设置，字体、字号、字重、行距、字距、文字颜色与背景颜色实时生效。两项不透明度互相独立。
4. 默认置顶，关闭时隐藏到托盘。右键托盘图标可以切换模式、打开书籍、修改设置或彻底退出。重启自动打开最近一本仍存在的书。

| 操作 | 默认行为 |
| --- | --- |
| A–Z、0–9、小键盘、普通符号 | 正文获得焦点时每次下滚 40 个 WPF 逻辑像素。按住跟随系统重复频率 |
| 空格 | 同上，可关闭 |
| Ctrl / Alt / Shift / Win 或含修饰键的普通组合 | 不触发正文滚动 |
| Ctrl + Alt + H | 全局隐藏或恢复，注册冲突会提示 |
| 双击正文 | 普通模式与纯文字模式切换 |
| 双击托盘图标 | 显示或隐藏 |

「按键与窗口」允许设置 1–600 的滚动距离。点击快捷键框，按 Ctrl、Alt 或 Win 配合字母、数字或功能键，可附加 Shift。若组合已被占用，保留原快捷键。设置窗口和其他程序中的普通输入不会触发正文滚动。

### 数据与限制

- `settings.json` 保存偏好和窗口位置。SQLite `library.db` 以完整路径标识书籍，保存标题、最近阅读时间、字符位置和行内偏移。移走小说后需从新路径打开。便携包不会复制小说文件。
- 纯文字模式将背景降至全透明，不设置鼠标穿透样式。请点击或拖动字形本身。Windows 分层窗口的全透明空白处可能点击到下层窗口。
- EPUB 使用书脊顺序提取文字，每个非空正文文件作为一个目录项，不复刻 CSS、图片、复杂版式或 DRM。无 BOM 文本的编码识别可能存在歧义。
- 全书解码后驻留内存，按需计算可见行。超长无换行段落约每 2,048 个 UTF-16 代码单元引入排版边界。适合中文小说，复杂连写文字的字形连接有限。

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

版本在 `Directory.Build.props` 中维护。GitHub Actions 在 main 推送和拉取请求时验证，发布标签须匹配版本并包含 `docs/releases/v版本号.md`。推送 `v1.0.0` 标签会触发打包与 Release 创建，发布现有 Release 也可触发附件更新。

## English guide

- **Install** on Windows 10/11 x64. Run the standalone EXE for local application data, or extract the portable ZIP into a writable folder and keep `portable.flag` beside the executable. Both include the .NET 10 runtime. Verify the downloads against `SHA256SUMS.txt`.
- **Read** by dropping a book on the reader or using the first toolbar button. The clock opens recent books, the list opens chapters, and the gear opens live typography, spacing, color, opacity, keyboard and window settings. Drag the page to move the window. Resize from its edges in normal mode.
- **Scroll** by clicking the text and pressing an unmodified letter, digit, punctuation key or optionally Space. Each keydown advances 40 logical pixels by default, adjustable from 1 to 600. Holding a key follows system repeat. The mouse wheel works in both directions. Modified keys, settings input and typing in other applications do not advance the book.
- **Toggle** text-only mode by double-clicking a glyph. Text opacity stays independent of the background. Transparent gaps may pass clicks to the application underneath. Use **Ctrl + Alt + H** anywhere to hide or restore the reader. Rebind in the second settings tab. A conflicting replacement preserves the previous binding. Closing hides to the tray by default. Right-click the tray icon to quit.
- **Resume** from per-path SQLite history. Settings use JSON. Data lives under `%LOCALAPPDATA%\FloatRead` or the portable `Data` directory. The reader retains decoded text in memory and wraps the viewport on demand. It extracts EPUB spine text without DRM, images or CSS. Encoding detection for BOM-less TXT is heuristic.
- **Develop** using the build commands above. The Windows workflow restores, builds, tests and packages the application. Push a matching version tag with release notes to create a GitHub Release.

## 开发计划 / Roadmap

- 手动切换 TXT 编码 / Manual TXT encoding selection
- 书签与全文搜索 / Bookmarks and full-text search
- EPUB 多级目录和更细的章节定位 / Nested EPUB navigation and anchors
- 超大文件按需解码 / On-demand decoding for very large books

## License

[MIT](LICENSE) © 2026 FloatRead contributors
