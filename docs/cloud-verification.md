# 浮阅 1.2.0-preview.1 验证记录

## 范围

使用临时书籍、临时 SQLite 目录和回环 HTTPS 服务。没有读取或上传个人书籍，没有访问实际 ECS。未运行桌面阅读器主程序、模拟器或真机。客户端交互测试运行于无头 JVM 和 WPF 离屏渲染进程。

| 检查 | 本次结果 |
| --- | --- |
| Release 解决方案构建 | 9 个项目，0 错误，0 警告 |
| .NET 单元测试 | Core 19/19，Infrastructure 12/12 |
| WPF 离屏验证 | 4 个视图均没有窗口句柄。验证滚轮、键盘导航、文字命中区、主题和阅读进度。用无头 Edge CDP 截取 15 张图，包括云书架。 |
| 大文件 | 28,630,000 字节样书，首帧 356 ms，100 次离屏滚动和绘制 585 ms。仅为本次本机观测。 |
| 本地 HTTPS 跨端往返 | 通过。Windows 上传 TXT，Java 下载并从 12 回退到 3，上传 EPUB。Windows 接回进度并验证二章位置、拒绝旧记录、无效令牌和错误证书指纹。Java 读取 UTF-8、UTF-16 和 GB18030 样书。 |
| Windows 自动同步 | 通过。生产视图模型在临时目录配对上传、静置发送、重建实例恢复配对和进度、定时接收、退出前发送。 |
| Android 15 Robolectric | 2/2。切换主题、翻章、返回书架后重新读取文件，前台自动获取书架、打开云书、回翻一章并触发延时发送，独立客户端确认结果。 |
| 交付文件 | APK 通过 apksigner v3 和 zipalign 校验，最低 API 28，目标 35。Windows 副本和 ECS 包中程序与各自发布输出散列一致。 |

静态界面不能证明设备运行效果。真机安装、Android Keystore 配对持久化、移动网络切换、ECS 公网与防火墙、服务器开机任务仍需实地验证。没有测试在真实桌面获取焦点、激活或显示窗口。

## 本机复测

使用 PowerShell 7、.NET 10 目标框架、JDK 17 和 Android SDK 35。设置 JAVA_HOME 和 ANDROID_HOME。在此工作区，Android SDK、JDK、jsoup 和测试依赖留在已忽略的 artifacts/android 中。离线测试使用 robo 子目录内的 JUnit 4.13.2、Robolectric 4.14.1、相关依赖和 android-all-instrumented-15-robolectric-12650502-i7。测试期间需提供本地回环端口。

```powershell
dotnet build FloatRead.sln -c Release
dotnet test FloatRead.sln -c Release --no-build
dotnet tests/FloatRead.Rendering/bin/Release/net10.0-windows/FloatRead.Rendering.dll artifacts/render
node tests/screenshots.mjs artifacts/android/screens
$env:JAVA_HOME = (Get-ChildItem artifacts/android/jdk -Directory | Select-Object -First 1).FullName
$env:ANDROID_HOME = (Resolve-Path artifacts/android/sdk).Path
./scripts/build-android.ps1 -BuildToolsVersion android-15
dotnet publish src/FloatRead.Server -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:Version=1.2.0-preview.1 -o artifacts/android/server
./scripts/test-sync.ps1 -WithAndroidTests
```

用标准 SDK 安装目录时可省略 BuildToolsVersion 参数。签名文件在当前 Windows 用户的 LocalAppData 下的 FloatRead/AndroidSigning，更新同一安装请保留本机密钥，不要提交或打包。
