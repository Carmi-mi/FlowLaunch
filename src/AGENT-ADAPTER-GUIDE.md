# 用 AI 适配其他 Agent

v1.3.0 内置自动投递仅适配 Antigravity、Codex、ZCode。其他应用现在即可选择「手动点选」，点击正文输入框粘贴；不要用已有客户端的名字冒充新应用。

## 开始适配

1. 从 [GitHub 仓库](https://github.com/Carmi-mi/FlowLaunch-App) 获取源码，向有本机文件编辑与 Windows 操作能力的 AI 提供源码目录，以及同目录的 `AI-ADAPTER-PROMPT.md`。下载 ZIP 里的两份指南也可直接交给 AI；实际修改和构建需要仓库的 `src` 目录。
2. 告诉 AI 应用名称、版本、安装方式、界面语言；确认新任务、项目选择、聚焦正文和发送的真实快捷键。不要提供账号密码、Cookie、Token 或私人会话。
3. 在新建的空白任务中，用仓库 `tools/inspect-agent.ps1 -ProcessName ExampleAgent` 检查 Windows 可访问性控件；它只读控件名称和状态，不读输入框值，不启动程序、不点击、不写剪贴板。
4. 先生成适配补丁与隔离测试，再编译。不要在原程序上直接试验：构建输出放到独立目录，个人配置也用独立目录。
5. 首轮只允许粘贴带标记的测试正文，核对项目与回读，确认未发送。真实重启客户端前，先取得用户对该测试的授权。

## 源码位置

仓库 `src/ClientDelivery.cs` 包含默认客户端、配置校验、启动发现、工作区识别、项目匹配和投递顺序。`src/NativeAgentDelivery.cs` 包含按键、焦点、正文投递及剪贴板事务。`src/PromptComposer.cs` 包含投递选择与设置。`src/ClientDeliveryTests.cs` 包含可移植的流程与配置回归；`src/CommunityTests.cs` 核验发布程序和个人数据隔离。

当前配置只接受三个内置 ID；不能只在 clientProfiles.json 里追加第四项。AI 需要新增独立 profile ID，修改 `ClientProfileStore.Defaults` 和 `Validate`，保留内置三项及重复 ID 拒绝规则，并补齐新的启动入口、就绪标识、搜索框/正文框名称及测试。不要覆盖已有 profile 来伪装兼容，也不要把专用 Codex/ZCode 分支硬套到新应用。复杂项目菜单应实现专用路由；未知 UI 必须退回人工确认。

内置程序中的默认绑定与 UI 名称只对应 `CLIENTS.md` 列出的版本；单纯修改显示名或等待时间不能证明适配成功。客户端设置页可覆盖现有三项的 EXE、AUMID、快捷键和等待时间。

## 本机构建与隔离验证

在仓库根目录用 Windows PowerShell 运行：

```powershell
./src/build-community.ps1 -OutputDirectory ./dist
./src/test-community.ps1 -PackageDirectory ./dist/FlowLaunch -OutputDirectory ./test-output
$env:FLOWLAUNCH_PROMPTS_DATA_DIR = Join-Path $PWD 'adapter-test-profile'
./dist/FlowLaunch/FlowLaunch.exe
```

测试完成后清除该临时环境变量。它仅影响当前终端启动的进程；不要指向已有个人数据目录。源码构建需要 Windows 10/11 x64 与 .NET Framework 4.8，不需要模型 API Key。

验收至少覆盖：运行中/冷启动、延迟加载、登录或更新拦截、缺失/重复/前缀相近项目、多窗口、非空草稿、焦点转移、Esc 取消、剪贴板被用户更新。只选择唯一同名项目；正文只写一次；冷启动自动定位成功时保留发送请求，人工确认接管后不发送；失败不自动重试，不覆盖用户新剪贴板。不支持自动识别的控件应明确要求人工操作，不能猜坐标后宣称成功。

## 自动化方式与边界

投递使用 Windows 窗口发现、SendInput 键盘/鼠标输入、剪贴板与 UI Automation。UIA 用于识别控件、读取项目和就绪状态、聚焦及展开菜单，并非所有动作都只是快捷键。它不会为平台提供「真人操作」保证。

实现中没有 Agent 私有网络接口调用、登录凭据提取、进程代码注入、验证码/限流绕过或风控规避。UI Automation 和 SendInput 是 Windows 标准接口，但不等于某平台允许所有自动化，也不能承诺零风控。用户仍须遵守对应产品的条款、配额和组织规则，不要增加无人值守批量发送或自动重试。测试页面可能使用 WebView2；发布程序不依赖它，也不连接 Agent 的 DOM、CDP 或调试端口。

Windows 官方说明：[SendInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput)、[UI Automation](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-uiautomationoverview)。

## 空工作目录的投递约束

投递项目应读取 `WorkflowStore.ProjectDirectoryFor`，不要用 `DirectoryFor` 的存储根目录回退值。无目录时禁用项目选择并传入空项目，新建聊天后打开项目选择器并明确选择无项目选项，防止继承上一会话的项目。不得搜索项目或打开文件夹。有目录但无效时应在投递前报错。普通会话仍须确认空白正文框，人工接管后仅粘贴。回归应覆盖两种路线、切换工作流后的旧项目清理，以及人工确认取消。
