# 浮阅 v1.0.0 验证记录

2026-12-14，本机 Windows x64 10.0.26300，.NET SDK 11.0.101，目标 .NET 10，桌面运行时 10.0.16，Release 配置。时间为本机单次观测，不能视作其他机器的性能保证。

## 最终本地验证

| 检查 | 结果 | 范围 |
| --- | --- | --- |
| Restore、Build | 成功，0 警告、0 错误 | 7 个项目 |
| FloatRead.Core.Tests | 6 项通过 | 字母、数字、OEM 符号、小键盘、空格开关、修饰键和特殊键、重复调用、非活动或非正文焦点、快捷键冲突和切换、章节、布局、定位 |
| FloatRead.Infrastructure.Tests | 9 项通过 | UTF-8 有无 BOM、UTF-16 LE/BE、无 BOM UTF-16 LE 样本、GB18030、EPUB、JSON、SQLite、大文件 |
| FloatRead.Rendering | 通过 | 分离的 WPF 控件树，普通与纯文字切换、像素透明度、设置文本更新、逐书续读、滚动、首帧 |
| CDP 截图 | 3 张 | 无头 Edge，阅读窗口 528×384、纯文字 528×384、设置客户区 388×550 |
| 自包含和便携版 | 通过静态检查 | x64 Windows GUI、版本 1.0.0、463 项单文件清单、内嵌 .NET 和 Windows Desktop 10.0.16、ZIP CRC、EXE 字节一致、便携标记和 SHA-256 |

### 性能观测

- 30,050,000 字节的 TXT，50,000 个段落，加载和索引 202 ms。10,000 次 40 像素滚动并枚举可见行 56 ms，使用固定字宽，不含 WPF 绘制。
- 28,630,000 字节的 UTF-8 书籍，从打开到 528×384 的首张离屏图像 403 ms。执行 100 次 40 像素滚动并分别渲染为 WPF 位图，共 1,158 ms。这项测试在短篇样本预热后运行，包含软件位图创建，不代表显示器帧率或冷启动速度。
- 8,000,000 字符无换行样本直接跳转到第 7,000,000 个偏移，检查测量数量有界。可见行按需计算，解码文本和段落索引仍占用随书籍长度增长的内存。

## 边界与复现

交互限制提出前，早期开发构建曾在本机打开测试小说。按 A、7、句号后观察到正文下移，Ctrl+A 后未变化，Ctrl+Alt+H 后窗口从可用窗口列表消失。未观察到再次唤回，自动点击设置的结果也无法确认。这些是早期观察，不计作最终构建的端到端测试。

后续验证和仓库中的测试禁止显示、聚焦或激活用户桌面的窗口。渲染程序不进入应用启动流程，不显示窗口，只绘制从窗口分离的子控件，检查两个窗口的 HWND 均为零。设置测试更新文本框绑定，不注入键盘输入。截图程序仅用临时配置启动无头 Edge，以 CDP 捕获离屏结果，不读取桌面或浏览器个人资料。

全局快捷键切换、注销和冲突通过替代注册服务验证。其他应用前台和设置输入焦点以策略参数模拟。未在最终发行程序上实测系统按键重复频率、跨程序切焦、真实系统热键冲突与唤回、托盘、拖放、拖动缩放、透明区域命中和多屏 DPI。未启动发布 EXE。GitHub Actions 的实际结果需以远端运行记录为准。

在 Windows 仓库根目录执行以下命令可复现离屏测试。不要用正常应用启动作为无人值守测试。

```powershell
dotnet restore FloatRead.sln
dotnet build FloatRead.sln -c Release --no-restore
dotnet test FloatRead.sln -c Release --no-build --logger "console;verbosity=detailed"
dotnet run --project tests/FloatRead.Rendering -c Release --no-build
node tests/screenshots.mjs
./scripts/package.ps1
```

WPF 原始位图位于 `artifacts/render`。CDP 截图位于 `docs/images`。Edge 安装在其他位置时可设置 `EDGE_PATH`。
