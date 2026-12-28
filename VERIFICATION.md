# v1.3.1 发布验证

本版本修复人工确认接管后仍可能发送的问题。发行包从 src 构建，通过 1,296 项检查；另通过 6 项独立 Windows 窗口专项，直接验证重名/缺失项目确认后仅粘贴、发送计数不变及剪贴板恢复。未向真实 Agent 发送内容。

| 检查 | 通过项数 |
|---|---:|
| community checks | 94 |
| client delivery checks | 485 |
| workflow management checks | 75 |
| preset checks | 44 |
| shared-variable checks | 25 |
| optional-variable and expanded-preview checks | 32 |
| variable-editor checks | 28 |
| inline-management checks | 39 |
| UI consistency checks | 192 |
| scrollbar checks | 39 |
| variable-layout checks | 220 |
| terminal theme checks | 23 |

发布包检查还覆盖 ZIP 白名单、包内文件哈希、Windows PowerShell 5.1 包装器、全部 15 项 API，以及个人配置与已有程序进程保护。

JANUS.zip SHA-256：`52423ce99369b92708ed305c68d7157dd9b5f6224d3ca53a6dac0a0c30623f8d`。

只有用户明确选择发送、非冷启动、自动选择项目成功且未进入人工确认时才保留发送键。人工确认窗口继续按钮为“项目已选好，仅粘贴”。

构建和回归命令见 [适配指南](AGENT-ADAPTER-GUIDE.md)。
