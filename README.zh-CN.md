<p align="center">
  <img src="assets/bootscope-icon.png" width="128" alt="BootScope 图标"/>
</p>

<h1 align="center">BootScope · 开机解剖</h1>

<p align="center"><b>你的开机时间，都花在哪了？</b></p>

<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a>
</p>

---

Windows 其实每次开机都会自己计时，并把结果写进事件日志——只是从来不给你看。BootScope 把这份记录读出来，翻译成一张能看懂的图：这次开机到桌面可用用了多久、时间花在哪个阶段、哪个应用/驱动/服务被 Windows 自己点名拖慢了、和你平时的开机相比慢了多少。

它是体检报告，不是优化工具：不禁用启动项、不改任何设置、不装驱动、不上传任何数据。

## 它能告诉你什么

- **先给结论**——「这次开机 21.4 秒到桌面，比以往中位数（16.9 秒）慢了 4.5 秒。」绝对值没意义，差值才是故事。
- **阶段瀑布图**——引导加载、内核、驱动、设备、会话、关键服务、用户配置、桌面初始化、开机后沉降，按开机顺序阶梯排布，最长阶段高亮。
- **点名元凶**——被 Windows 标记的应用（事件 101）、驱动（102）、服务（103），跨多次开机累计排序，惯犯排最前，并给出累计多耗时。
- **开机历史**——每次开机一条，变慢的开机有红点；点任意一条，瀑布图切到那一次。
- **启动项与自动服务**——注册表与启动文件夹的完整清单，包括指向已不存在文件的残留项；一键跳转系统设置/服务管理器。BootScope 只列清单，关不关你决定。
- **导出 Markdown 报告**——结论、阶段、元凶、历史一份文件，发给售后或贴论坛都方便。

## 数据从哪来

每次开机几分钟后，Windows 会往 `Microsoft-Windows-Diagnostics-Performance/Operational` 写一条事件 **100**，包含完整的阶段耗时（到桌面时间、沉降时间、驱动/设备/服务/配置/桌面各阶段、启动应用数、是否变慢）。如果某个应用、驱动或服务拖慢了开机，还会写 **101/102/103** 点名它，并记录它多花了多少毫秒。

所以 BootScope 不需要驱动、不需要 ETW 跟踪、更不需要为了「测量」专门重启：打开就能看到过去的开机记录。如果日志是空的（新装系统、日志被清），它会明说，并用明确标注的示例数据演示界面，绝不拿假数据冒充。

两个必须说清的 caveat，应用里也写了：

- 开机阶段大量**并行**。瀑布图条长是各阶段自身耗时、按顺序排布，不等于关键路径，所以各阶段相加会大于总时间。
- **快速启动**开启时，关机再开机是内核会话恢复，不是冷启动。BootScope 会显示快速启动状态，避免拿不可比的开机互相比较。

## 下载

- **完整版**（`BootScope-Windows-x64.zip`）——自包含单文件 `BootScope.exe`，Windows 10/11 64 位，不需要安装 .NET。未签名，首次运行 SmartScreen 可能拦截（点「更多信息」→「仍要运行」）。
- **Lite 版**（`BootScope-Lite-Windows-x64.zip`）——只有几百 KB，需要先装 [.NET 8 桌面运行时](https://dotnet.microsoft.com/download/dotnet/8.0)。

## 从源码构建

用 Visual Studio 2022 打开 `BootScope.sln`，或命令行：

```powershell
dotnet publish src/BootScope -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true
dotnet run --project tests/BootScope.Tests -c Release   # 核心解析/分析测试
```

`BootScope.Core`（事件解析、中位数结论、元凶聚合、报告生成）是纯 `net8.0`，不依赖 Windows，测试在哪都能跑。WPF 界面是 `net8.0-windows`。

## 路线图

- ETW 启动跟踪（Autologger），做真正的关键路径瀑布图
- 每个元凶的历史曲线（「它以前只要 0.2 秒，从周二开始变成 3 秒」）
- 关机/待机性能（200/300 系列事件）

## 许可证

[MIT](LICENSE)

由 GitHub [YouQiaa](https://github.com/YouQiaa) 开源 · Xuexue 开发
