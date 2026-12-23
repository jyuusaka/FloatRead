# 浮阅 · FloatRead

浮阅是一款 Windows 桌面悬浮小说阅读器，支持本地 TXT 和无加密的文字型 EPUB。点击正文，轻敲字母、数字或符号就能向下阅读。双击正文可隐藏工具栏和背景，只留下文字。

FloatRead is a floating Windows reader for local TXT and DRM-free EPUB books. Tap a letter, number or punctuation key to scroll. Double-click the text for a text-only view. The interface is in Simplified Chinese.

[下载 / Download](https://github.com/jyuusaka/FloatRead/releases/latest) · [English guide](#english-guide)

## 安卓与云书架预览 / Android and cloud preview

[下载预览版 / Preview downloads](https://github.com/jyuusaka/FloatRead/releases/tag/v1.2.0-preview.1) · [更新说明 / Preview notes](docs/releases/v1.2.0-preview.1.md) · [部署与配对 / Setup](docs/cloud.md)

在安卓 9 及以上设备上可本地阅读 TXT 和无加密文字 EPUB。想在电脑和手机之间接着读，可在自己的 Windows x64 服务器上部署云书架。电脑从「云书架」、手机从「同步」配对一次，即可自动同步。配对会上传书籍原件和进度，包括 Windows 最近 100 条记录中仍可用的书、安卓本机书架和后续新增的书。

Read locally on Android 9 or newer. To continue across devices, pair both readers with your own Windows x64 server. Pairing uploads books and progress from the last 100 Windows entries, the Android shelf and subsequent imports. Sync is optional.

## 界面 / Screenshots

| 普通模式 · Reader | 纯文字模式 · Text only |
| --- | --- |
| ![普通阅读窗口](docs/images/reader.png) | ![纯文字阅读](docs/images/text.png) |

![外观设置 / Appearance settings](docs/images/settings.png)

## 下载与安装

支持 Windows 10 和 11 x64。已安装 **.NET 10 桌面运行时（x64）** 的电脑推荐轻量版，下载不到 1 MB。不确定是否安装时，选独立版即可。[前往下载页](https://github.com/jyuusaka/FloatRead/releases/latest)

| 版本 | 使用方式 | 设置和阅读记录的位置 |
| --- | --- | --- |
| 轻量版 `lite.exe` | 需要 .NET 10 桌面运行时（x64） | `%LOCALAPPDATA%\FloatRead` |
| 独立版 `standalone.exe` | 自带运行时，下载后直接运行 | `%LOCALAPPDATA%\FloatRead` |
| 便携版 `portable.zip` | 自带运行时，解压到可写目录，保留 `portable.flag`，运行 `FloatRead.exe` | 程序旁的 `Data` 文件夹 |

轻量版和独立版功能相同，可以直接切换，设置和阅读进度会保留。升级便携版时，请保留原来的 `Data` 文件夹。

## 开始阅读

1. **打开小说**　将 TXT 或 EPUB 拖入窗口，或点击左上角的文件夹。下次启动时，浮阅会自动打开最近一本仍在原位置的书。
2. **翻读和跳转**　点击正文后按键下滚，或用滚轮前后阅读。鼠标移入窗口即可看到控件。点击顶部章节名打开目录，用右下角的箭头切换章节，拖动底部滑块跳转进度。左侧的时钟可打开最近读过的书。
3. **调整窗口**　拖动正文或标题栏移动窗口。在普通模式下，拖动窗口边缘调整大小。
4. **调整外观**　点击左下角的设置按钮，在「外观」中切换深浅主题，分别设置文字和背景的颜色与不透明度。在「文字排版」中调整字体、字号、字重、行距和字距，实时查看效果。
5. **管理窗口**　浮阅默认置顶，关闭后会隐藏到系统托盘。在「按键与窗口」中可以开启任务栏图标或关闭控件自动隐藏。右键托盘图标，选择「退出浮阅」即可完全退出。

## 快捷键

| 操作 | 默认行为 |
| --- | --- |
| 字母、数字、小键盘或普通符号 | 每次向下滚动 40 像素，按住可连续滚动 |
| 空格 | 向下滚动，可在设置中关闭 |
| Ctrl + Alt + H | 在任何应用中隐藏或恢复浮阅 |
| 双击正文 | 切换普通模式和纯文字模式 |
| 双击托盘图标 | 显示或隐藏窗口 |

普通按键仅在正文获得焦点时滚动。在设置或其他程序中输入，或按住 Ctrl、Alt、Shift、Win 时，正文不会滚动。

在「按键与窗口」中可将每次滚动距离调为 1–600 像素。要更换全局快捷键，请点击快捷键框，按下 Ctrl、Alt 或 Win 配合字母、数字或功能键，也可加上 Shift。新组合已被占用时，原快捷键仍然有效。

## 阅读提示

- **纯文字模式**　点击字格内的任意位置即可继续按键阅读，双击可恢复普通模式。行间和行尾的空白允许点击下方窗口。
- **阅读进度**　浮阅在本机分别保存每本书的进度。仅在本地阅读时，移动或重命名文件会被视为新书。云书架按文件内容识别同一本书。
- **文件格式**　TXT 自动识别 UTF-8、UTF-16 和 GB18030 等编码。EPUB 仅显示正文，不显示图片或原书版式，不支持加密书籍。

## English guide

### Install

[Download FloatRead](https://github.com/jyuusaka/FloatRead/releases/latest) for Windows 10 or 11 x64. Choose Lite if you already have the **.NET 10 Desktop Runtime (x64)**. If unsure, choose Standalone.

- **Lite EXE** — Under 1 MB. Uses the installed .NET 10 Desktop Runtime (x64).
- **Standalone EXE** — Includes the runtime. Lite and Standalone have the same features and share settings and reading progress in `%LOCALAPPDATA%\FloatRead`.
- **Portable ZIP** — Includes the runtime. Extract to a writable folder and keep `portable.flag` beside `FloatRead.exe`. Preserve the adjacent `Data` folder when upgrading.

### Read and customize

Drag a TXT or EPUB file into the window or click the folder icon. Move the pointer over the window to reveal the controls. Use the clock for recent books, the chapter title for the contents and the bottom arrows to switch chapters. Drag the slider to jump through the book. Drag the text or title bar to move the window, or drag an edge in normal mode to resize it.

Open settings at the bottom left. **外观** switches between dark and light themes and lets you adjust text and background colors and opacity independently. **文字排版** previews font, weight, size and spacing. **按键与窗口** controls the taskbar icon, auto-hide, scroll distance (1–600 pixels), Space and the global shortcut. If a new shortcut is taken, the previous one stays active.

| Action | Default behavior |
| --- | --- |
| Letter, digit, punctuation key or Space | Scroll down 40 pixels. Hold to repeat |
| Mouse wheel | Scroll in either direction |
| Ctrl + Alt + H | Hide or restore the reader from any app |
| Double-click the text | Toggle text-only mode |
| Double-click the tray icon | Show or hide the window |

Click the text before using the keyboard to scroll. Modified keys and typing in settings or other apps do not scroll the book. In text-only mode, click anywhere within a character’s bounds. Clicks between lines or past the end of a line reach the window underneath.

FloatRead saves progress locally for each file and reopens your last available book on startup. Local history uses file paths. The optional cloud shelf recognizes identical files even after renaming. EPUB support is limited to unencrypted text without images or original formatting.

Closing the window hides it in the system tray by default. To quit, right-click the tray icon and select **退出浮阅**.

## License

[MIT](LICENSE) © 2026 FloatRead contributors
