# FloatRead 项目约定

- 更新 GitHub 时，从独立的 `codex/` 分支提交 Pull Request 到 `main`，并确认 PR 已创建。已有对应 PR 时继续推送到该分支。不要直接推送到 `main`。检查通过后自行合并 PR。发布新版本时，合并后公开对应的 GitHub Release，预览版标为 Pre-release。
- 测试不得在用户桌面上显示、聚焦或激活窗口。使用离屏控件进行渲染，仅通过隐藏的无头浏览器和 CDP 截图。
- 发布时保留原有阅读记录和设置。不要将个人书籍、Data、PrivateData、配对码或签名密钥提交或打包。
