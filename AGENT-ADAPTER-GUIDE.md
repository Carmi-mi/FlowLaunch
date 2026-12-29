# 用 AI 适配其他 Agent

当前版本内置自动投递仅适配 Antigravity、Codex、ZCode。其他应用现在即可选择「手动点选」，点击正文输入框粘贴；不要用已有客户端的名字冒充新应用。

## 开始适配

1. 从 [GitHub 仓库](https://github.com/Carmi-mi/FlowLaunch-App) 获取源码，向有本机文件编辑与 Windows 操作能力的 AI 提供源码目录，以及同目录的 `AI-ADAPTER-PROMPT.md`。下载 ZIP 里的两份指南也可直接交给 AI；实际修改和构建需要仓库的 `src` 目录。
2. 告诉 AI 应用名称、版本、安装方式、界面语言；确认新任务、项目选择、聚焦正文和发送的真实快捷键。不要提供账号密码、Cookie、Token 或私人会话。
3. 在新建的空白任务中，用仓库 `tools/inspect-agent.ps1 -ProcessName ExampleAgent` 检查 Windows 可访问性控件；它只读控件名称和状态，不读输入框值，不启动程序、不点击、不写剪贴板。
4. 先生成适配补丁与隔离测试，再编译。不要在原程序上直接试验：构建输出放到独立目录，个人配置也用独立目录。
5. 首轮只允许粘贴带标记的测试正文，核对项目与回读，确认未发送。真实重启客户端前，先取得用户对该测试的授权。

## 源码位置

仓库 `src/ClientDelivery.cs` 包含默认客户端、配置校验、启动发现、工作区识别、项目匹配和投递顺序。`src/NativeAgentDelivery.cs` 包含按键、焦点、正文投递及剪贴板事务。`src/PromptComposer.cs` 包含投递选择与设置。`src/ClientDeliveryTests.cs` 包含可移植的流程与配置回归；`src/CommunityTests.cs` 核验发布程序和个人数据隔离。

当前配置只接受三个内置 ID；不能只在 clientProfiles.json 里追加第四项。AI 需要新增独立 profile ID，修改 `ClientProfileStore.Defaults`、`Load` 和 `Validate`，保留内置三项及重复 ID 拒绝规则，为已保存的三项配置补入新项并保留原有自定义值，拒绝未知或重复 ID。补齐新的启动入口、就绪标识、搜索框/正文框名称及测试。不要覆盖已有 profile 来伪装兼容，也不要把专用 Codex/ZCode 分支硬套到新应用。复杂项目菜单应实现专用路由；未知 UI 必须退回人工确认。

内置程序中的默认绑定与 UI 名称只对应 `CLIENTS.md` 列出的版本；单纯修改显示名或等待时间不能证明适配成功。客户端设置页可覆盖现有三项的 EXE、AUMID、快捷键和等待时间。

## 本机构建与隔离验证

在仓库根目录用 Windows PowerShell 运行：

```powershell
$dist = Join-Path $PWD 'dist'
./src/build-community.ps1 -OutputDirectory $dist
./src/test-community.ps1 -PackageDirectory (Join-Path $dist 'FlowLaunch') -OutputDirectory (Join-Path $PWD 'test-output')
$env:FLOWLAUNCH_PROMPTS_DATA_DIR = Join-Path $PWD 'adapter-test-profile'
./dist/FlowLaunch/FlowLaunch.exe
```

测试完成后清除该临时环境变量。它仅影响当前终端启动的进程；不要指向已有个人数据目录。源码构建需要 Windows 10/11 x64 与 .NET Framework 4.8，不需要模型 API Key。

验收至少覆盖：运行中/冷启动、延迟加载、登录或更新拦截、缺失/重复/前缀相近项目、多窗口、非空草稿、焦点转移、Esc 取消、剪贴板被用户更新。只选择唯一同名项目；正文只写一次；冷启动自动定位成功时保留发送请求，人工确认接管后不发送；失败不自动重试，不覆盖用户新剪贴板。不支持自动识别的控件应明确要求人工操作，不能猜坐标后宣称成功。

## 自动化方式与边界

投递使用 Windows 窗口发现、SendInput 键盘/鼠标输入、剪贴板与 UI Automation。UIA 用于识别控件、读取项目和就绪状态、聚焦及展开菜单，并非所有动作都只是快捷键。它不会为平台提供「真人操作」保证。

实现中没有 Agent 私有网络接口调用、登录凭据提取、进程代码注入、验证码/限流绕过或风控规避。UI Automation 和 SendInput 是 Windows 标准接口，但不等于某平台允许所有自动化，也不能承诺零风控。用户仍须遵守对应产品的条款、配额和组织规则，不要增加无人值守批量发送或自动重试。测试页面可能使用 WebView2；发布程序不依赖它，也不连接 Agent 的 DOM、CDP 或调试端口。

Windows 官方说明：[SendInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput)、[UI Automation](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-uiautomationoverview)。

## 防止新聊天继承上一个项目

在已有项目 A 的聊天中启动一次无目录工作流。即使新输入框已经空白，客户端仍可能把消息发给项目 A。适配时要分别确认项目归属和正文框状态。

1. 从 `WorkflowStore.ProjectDirectoryFor` 读取目录。未配置时禁用目标项目并显示“普通会话”。明确填写的无效路径应报错，不能退回普通会话或安装目录。
2. 在 `ClientDelivery.Run` 的普通会话分支新建聊天。核实新客户端的项目入口和界面语言，单独配置 `NoProjectLabel` 和 `SelectNoProject`。不能直接继承内置客户端的默认标签。
3. 打开项目弹窗，直接点固定项。不要输入固定项文字搜索，也不要打开目录对话框。仅当残留筛选妨碍显示时，清空已确认的弹窗筛选框。
4. 通过焦点所在的弹窗或菜单限定匹配范围。只接受唯一、可用、名称完全匹配的操作项。若控件在列表下方，使用 ScrollItemPattern.ScrollIntoView 后复核可见性、名称、归属和焦点。已勾选时避免重复切换。
5. 检查原弹窗关闭、项目状态和唯一空白可编辑正文框。无法确定时通过同窗接管卡片提示用户具体操作。确认后仅粘贴，取消则返回填写页。丢失焦点或无法确认粘贴结果时停止，避免重复发送。

### 本机遇到过的三种界面

| 客户端 | 固定项 | 适配要点 |
|---|---|---|
| Codex | 不在项目中工作 | 页面按钮和弹窗列表项可能同名。用 ProjectPopup 限定范围。关闭弹窗后页面按钮仍可见。 |
| Antigravity | 未关联项目、部分版本为不关联项目 | 列表项可能位于可视区域外。先读取弹窗中完整列表，再滚动到目标。 |
| ZCode | 不在项目中工作 | 展开正文区的项目菜单，在菜单内检查复选框状态。 |

### 只读查看项目弹窗

在隔离的空白会话中运行以下命令，五秒内切回目标客户端并展开项目列表。把 ExampleAgent 换成进程名。只输出获得焦点的弹窗或菜单中的控件，不读取输入框值。输出可能包含项目名，分享前请脱敏。

```powershell
./tools/inspect-agent.ps1 -ProcessName ExampleAgent -Picker -DelaySeconds 5
```

检查 `offscreen`、`enabled` 和 `patterns`。如果无法识别弹窗边界，请先核对实际控件树。不要扩大到整个窗口自动点击同名文字。

### 验收普通会话

参照 `src/OrdinaryConversationTests.cs` 与 `src/ClientDeliveryTests.cs`。模拟新聊天继续关联项目 A，记录写入正文时的项目状态。覆盖页面同名按钮、列表底部固定项、筛选残留、已选中、缺失、重复、非空正文和手动取消。验证从有目录切到无目录再切回后，指定项目仍能正确选择。每个客户端分别记录已验证版本、语言和未验证分支。
