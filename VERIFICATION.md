# v2.0.0 · FlowLaunch · 启流发布验证

新版从公开 `src` 构建。13 组回归共 **1,340 项通过**，另有 **6 项原生窗口专项通过**；后者直接验证人工确认后只粘贴、发送计数不变和富文本剪贴板恢复。测试使用隔离数据与可丢弃窗口，本轮未向真实 Agent 投递内容或重启客户端。

| 检查 | 通过项数 |
|---|---:|
| community checks | 94 |
| FlowLaunch navigation/migration checks | 41 |
| client delivery checks | 485 |
| workflow management checks | 75 |
| preset checks | 44 |
| shared-variable checks | 25 |
| optional-variable and expanded-preview checks | 32 |
| variable-editor checks | 28 |
| inline-management checks | 39 |
| UI consistency checks | 198 |
| scrollbar checks | 39 |
| variable-layout checks | 217 |
| terminal theme checks | 23 |

新增检查覆盖工作流侧栏、搜索、模板切换、跨工作流草稿与手工预览、管理后刷新、中文名称、共用目录的项目选择，以及旧 JANUS 数据复制、新目录不覆盖和旧环境变量兼容。

布局检查覆盖最小 1000×720 及多种较大窗口，并单独检查 1120、1159、1160 像素宽度的投递栏换行。长中文及英文变量名、滚动到最后一项、预览展开编辑、输入焦点及原有共享/联动/选填规则继续回归。主按钮普通与悬停状态的文本对比度分别为 5.311:1 与 4.556:1。实际截图在当前 Windows 系统 DPI 下生成；本轮未覆盖不同 DPI 显示器间的切换。

三个发行截图由 `src/CaptureScreenshots.cs` 从当次构建的程序自动生成，使用通用 WRITING / CODING 示例和隔离输入，不使用设计效果图。额外生成最小尺寸截图留在构建目录。

发行包检查覆盖严格 ZIP 白名单、全部包内文件 SHA-256、包与目录内容一致、截图加载、个人路径排除，以及 Windows PowerShell 5.1 的 JSON 接口包装器。

保留 v1.3.1 投递行为：只有用户明确选择发送、非冷启动、自动项目选择成功且未进入人工确认时才保留发送键；冷启动及任何人工接管均仅粘贴。三个内置适配的已核实版本及后续复测要求见 [CLIENTS.md](CLIENTS.md)。

本次仅更新公开源码、文档、截图和 GitHub 发行包；原有本地 JANUS / ResearchDock 程序及配置保持原样，记录的五个文件哈希及原有进程身份核验通过。没有安装或启动使用默认个人目录的 FlowLaunch。

FlowLaunch.zip SHA-256：`5e8df0ef9d82a7187ebbef82260feb5434acfc0259ef71c38c26a6bcc10e2aa1`。

```powershell
./src/build-community.ps1 -OutputDirectory ./dist
./src/test-community.ps1 -PackageDirectory ./dist/FlowLaunch -OutputDirectory ./test-output
# 只核验下载包及 Windows PowerShell 包装器：
./src/test-community.ps1 -PackageDirectory ./dist/FlowLaunch -OutputDirectory ./package-check -PackageOnly
```
