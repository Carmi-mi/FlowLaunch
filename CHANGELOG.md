# 更新记录

## v1.3.0

JANUS v1.3.0 新增本地 Agent 自动投递，并提供用 AI 适配其他客户端的源码与指南。

- 内置 Antigravity、Codex、ZCode：自动唤起、等待界面就绪、新建草稿、按唯一同名项目选择并粘贴。
- Codex 冷启动等待本地工作区、模式及新草稿输入框就绪，启动阶段各等待上限 60 秒，支持取消与焦点变化中止。冷启动只粘贴。
- 客户端设置可调整启动入口、快捷键与等待时间，并提供「适配其他 Agent」指南入口。
- 新增 AGENT-ADAPTER-GUIDE.md、AI-ADAPTER-PROMPT.md、可构建的 src 目录，以及只读 Windows 控件检查工具 tools/inspect-agent.ps1。
- 目前仅三个内置客户端完成适配；其他应用可使用手动点选粘贴。新增自动适配需要源码修改与验证，不能只追加 JSON 或修改显示名。
- 自动投递使用 Windows 快捷键、剪贴板、鼠标与 UI Automation；没有 Agent 私有接口、登录凭据提取、进程代码注入或验证码/限流绕过。标准桌面自动化不代表平台授权，不承诺零风控。

测试使用隔离数据与窗口，发行包仅附通用示例，不含个人模板、预设或客户端配置。个人数据仍位于 %LOCALAPPDATA%\JANUS\Prompts\，升级时退出 JANUS 后替换发行文件即可。

Windows 10/11 x64，.NET Framework 4.8。下载 JANUS.zip 后完整解压，运行 JANUS.exe；JANUS.zip.sha256 用于核验安装包。

源码与适配文档：https://github.com/Carmi-mi/JANUS/tree/v1.3.0

## v1.2.0

统一深色填写与管理界面，优化变量布局、填写进度与展开编辑。
