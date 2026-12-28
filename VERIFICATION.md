# v2.1.1 图标修复验证

修复填写窗口未显式设置图标、导致 Windows 任务栏显示系统默认图标的问题。窗口、程序文件、悬浮球与托盘统一使用内嵌多尺寸 F 图标；图标与窗口同生命周期释放。

本轮五组相关回归共 **469 项通过**：35 项原生图标检查、94 项发行程序/API/桌面入口检查、88 项导航与迁移、58 项同窗编辑、194 项界面一致性检查。

原生图标检查同时覆盖源码构建及实际发行程序，从 Windows `WM_GETICON` 读取大、小图标并核验蓝青色 F 图案，覆盖首次显示、最小化恢复、窗口句柄重建和同窗管理切换。嵌入 ICO 含 16–256px 八档尺寸。v2.1.0 的 1,466 项完整回归与 6 项隔离投递检查作为此前基线保留，本轮未改动投递逻辑。

发行包 13 文件白名单、文件与 ZIP 哈希、三张截图、Windows PowerShell 5.1 API 包装器均通过。原本地 JANUS 保持原样。

FlowLaunch.zip SHA-256：`e5421891b2c560d14ec324642c823b26cd29f8a99db889809ddacc0f64ae8c06`。

```powershell
./src/build-community.ps1 -OutputDirectory ./dist
./src/test-community.ps1 -PackageDirectory ./dist/FlowLaunch -OutputDirectory ./test-output
```

运行桌面入口测试前请退出 FlowLaunch；单实例锁跨配置目录共用。JANUS 使用独立单实例锁。支持 Windows 10/11 x64、.NET Framework 4.8。
