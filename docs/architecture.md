# 实现决策

## 输入与窗口

- 在主窗口 PreviewKeyDown 中读取 IsActive、正文控件 IsKeyboardFocused 和修饰键。通过 KeyInterop 转为虚拟键后交给 KeyboardPolicy。每个合格 KeyDown 直接滚动一次，包括系统产生的重复事件。正文是只绘制文字的 FrameworkElement，关闭正文输入法，没有可写文本框或普通键的全局监听。
- WindowsHotkey 独立处理 WM_HOTKEY，使用 MOD_NOREPEAT。变更时用另一注册 ID 先抢占新组合，成功再释放旧组合。隐藏保留 HWND，退出注销。托盘和全局热键共用显示切换逻辑。
- 窗口自身不调整 Opacity。PageBrush 和正文画刷分别设置不透明度，纯文字模式隐藏工具栏并让 PageBrush 完全透明。正文仍接受焦点、拖动与滚轮。保留文字最低 15% 不透明度，以便重新找到窗口。
- 界面行为、文件选择、WindowChrome 和托盘交给 WPF 层。ReaderViewModel 协调加载、进度、设置通知和保存。布局与快捷键策略可独立于窗口测试。

## 读取与定位

- 后台任务分块解码，换书时取消旧任务。TXT 先检测 BOM，再启发式检查 UTF-16，严格按 UTF-8 解码失败则回退 GB18030。换行转为 LF 后扫描中英文章节标题。
- EPUB 用 ZipArchive 从归档内读取 OPF 与 spine，XML 禁用外部解析，HtmlAgilityPack 提取纯文字，不执行脚本、不向外发请求。单个条目限制 32 MiB，累计读取上限 256 MiB。
- 建立段落和长段落分块的字符索引。分页引擎按 Unicode 文本元素测量，缓存至多 256 个块的行起点。WPF 限制绘制范围和字符缓存，滚动时仅请求可见行。按文本位置加顶行像素偏移恢复，改变宽度或字体时尽量保留原文锚点。
- 设置变更和滚动在 650 ms 定时窗口内合并写入，换书、隐藏与退出时立即写入。JSON 使用临时文件后替换，解析失败的配置备份到 .bak。SQLite 通过 Microsoft.Data.Sqlite.Core 和系统 winsqlite3 使用参数化语句，按书籍路径维护一条最新状态。最近阅读展示前 100 条，旧书进度仍可按路径恢复。
