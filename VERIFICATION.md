# v1.3.0 发布验证

发行包从本仓库 src 独立构建，通过 1,216 项检查。所有持久化测试使用隔离配置，未向真实 Agent 发送内容。

| 检查 | 通过项数 |
|---|---:|
| community checks | 94 |
| client delivery checks | 405 |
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

此外已核对发行文件白名单、ZIP 条目与解压文件逐项哈希、Windows PowerShell 5.1 包装器及全部 15 项 API。更新截图来自实际程序的通用示例。

JANUS.zip SHA-256：`6e1ef127054c25e8ab265d015954b1348480496c3ecac69164f454749c0ca8c1`。

构建和检查命令见 [适配指南](AGENT-ADAPTER-GUIDE.md)。
