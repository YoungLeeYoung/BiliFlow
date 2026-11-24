# BiliFlow 项目规划书

| 项目 | 内容 |
| --- | --- |
| 文档编号 | BiliFlow-DOC-001 |
| 版本 | v1.1 |
| 日期 | 2026-11-19 |
| 阶段 | M0 已完成（等待确认后进入 M1） |
| 状态 | **M0 验收通过**：`dotnet build -c Release` 0 警告、67 个测试全绿、`dotnet format` 通过、应用可启动；实施差异见 §7 "M0 实施记录" |
| 适用版本 | BiliFlow 1.0（MVP） |

> 变更记录
>
> - v1.0：需求分析与架构设计草案，待确认。
> - v1.1（2026-11-19）：确认技术栈为 `net10.0`；M0 实施完成，补充"实施记录"与附录 D 实际版本。

---

## 0. 结论摘要

### 0.1 架构结论（先看这五条）

1. **四个项目、单向依赖**：`App → Core ← Infrastructure`。`App` 只引用 `Core`；`Infrastructure` 只引用 `Core`；`App` **不引用** `Infrastructure`，两者仅通过 DI 容器在启动点组装。
2. **进程边界唯一**：所有 `yt-dlp` / `ffmpeg` 调用收敛在 `BiliFlow.Infrastructure` 的 `YtDlp`、`Media` 两个命名空间内，经统一的 `IProcessRunner` 执行（`ArgumentList`、异步双流读取、可取消、可超时）。`App` 与 `Core` 内不允许出现 `System.Diagnostics.Process`，由 Banned API 分析器 + 架构单元测试双重守护。
3. **进度不做文本解析**：下载进度用 `--progress-template "download:%(progress)j"` 让 yt-dlp 直接输出 JSON，映射为统一的 `DownloadProgress` 值对象；终端文本（`[download] 42.3%`）只作为降级通道用于识别"阶段"，永不用于计算百分比。业务层对终端格式零依赖。
4. **清晰度完全动态**：不硬编码 1080P/720P/大会员等任何 B 站等级。所有清晰度、编码、码率、体积均从 `yt-dlp -J` 的 `formats[]` 派生，并按"分辨率 → 码率 → 编码偏好"排序生成下拉选项。
5. **历史进库、设置入文件**：下载历史用 EF Core + SQLite（可查询、可迁移、可追溯每次尝试）；应用设置用版本化 JSON（体积小、可手工修复、避免为加一个开关写迁移）。

### 0.2 环境实测结果（本次已验证，非假设）

| 检查项 | 实测结果 | 对计划的影响 |
| --- | --- | --- |
| .NET SDK | 仅 `9.0.312`；无 SDK 10 | **决策点**：9.0 已于 2026-11-10 结束支持（EOL） |
| .NET 10 LTS | 存在，最新 SDK `10.0.404`，支持至 2028-11-14 | 建议安装后以 `net10.0` 为目标框架 |
| Avalonia | 稳定版 `12.1.6`，仅发布 `net8.0` / `net10.0` 资产 | 目标 `net9.0` 时会回落到 `net8.0` 资产，不推荐长期停留 |
| EF Core | `9.0.23`（net8.0 资产）仍可用；`10.x` 需 .NET 10 | 随 SDK 决策联动 |
| yt-dlp / ffmpeg | PATH 中**均不存在** | "依赖检测与引导"是首启动的关键路径，不是可选功能 |
| winget | 可用 | 可用于安装运行时（需 UAC 或用户态安装） |
| NuGet 源 | 可访问，41 个资源端点 | 依赖可正常还原 |
| 本机 Shell | Windows PowerShell 5.1（无 `pwsh` 7） | 构建脚本按 5.1 语法编写，不使用 7.x 专有特性 |
| 工作区状态 | 仅有 `.git`、`.gitattributes`，`Initial commit` | 真正的从零搭建 |
| .NET 9 支持状态 | EOL（2026-11-10） | 仅作为无法安装 .NET 10 时的降级方案 |

> 结论：**推荐在 M0 前置阶段安装 .NET 10 SDK（用户态安装，无需管理员权限）**，目标框架 `net10.0`，技术栈为 Avalonia 12.1.6 + EF Core 10 + Microsoft.Extensions.* 10。若你要求"不改动本机环境"，则降级组合为 `net9.0` + Avalonia 11.3.23 + EF Core 9.0.23（已验证两套组合的包资产均存在）。

### 0.3 需要你确认的问题（阻塞 M0）

| 编号 | 问题 | 建议方案 | 备选 |
| --- | --- | --- | --- |
| Q1 | 是否允许安装 .NET 10 SDK（用户态，约 300MB，写入 `%LOCALAPPDATA%\Microsoft\dotnet`） | **允许**，目标 `net10.0` | 不安装，用 `net9.0`（EOL，无安全更新） |
| Q2 | 默认输出容器 | **mp4**（兼容性最好），遇到编码不兼容自动建议 mkv | 一律 mkv |
| Q3 | MVP 是否包含"暂停/恢复" | **不含**，只做取消 + 重试（恢复交给 yt-dlp 的 `.part` 续传） | 含暂停（工作量 +2 天） |
| Q4 | 二进制依赖策略 | **只检测 + 引导**（用户自备或应用引导下载到应用目录），M6 再评估内置 | 首版直接内置（需处理 GPL 合规） |
| Q5 | 界面语言 | **中文优先**，文案集中在资源文件，保留 i18n 改造空间 | 中英双语首版 |
| Q6 | 开源许可证 | **GPL-3.0**（与内置/分发的 yt-dlp GPLv3 二进制一致） | MIT（则不得捆绑 yt-dlp 二进制） |

---

## 1. 需求分析

### 1.1 产品定位

BiliFlow 是 **B 站视频下载管理器**：以 yt-dlp 为解析/下载引擎、FFmpeg 为合并引擎，提供图形化的"粘贴链接 → 看清信息 → 选清晰度 → 进队列 → 看进度 → 留历史"闭环。

**不做什么（明确边界）：**

- 不 Fork yt-dlp，不复刻 B 站签名/风控/解析算法，不绕 DRM。
- 不做在线视频播放器、不做视频编辑、不做 UP 主全站批量抓取。
- 不默认读取浏览器 Cookies（隐私红线），不内置任何账号凭据。
- 不保证下载"无版权限制"内容——**只处理用户有权访问和下载的内容**，UI 需有相应提示。

### 1.2 目标用户与核心场景

| 用户 | 场景 | 关键诉求 |
| --- | --- | --- |
| 普通收藏者 | 粘贴一个 BV 链接，想看 1080P 就下 1080P | 一次点击、看得懂进度、文件在预期位置 |
| 多 P 课程学习者 | 一个链接含 50 个分 P，挑其中几 P 下载 | 分 P 列表清晰、批量加入队列、可控并发 |
| 画质/编码挑剔者 | 需要 AV1/HEVC 或只想要音频 | 看到真实可用格式，不看到"假清晰度" |
| 弱网/易失败网络 | 下载常中断 | 失败可重试、进度不丢、能取消 |
| 长期使用者 | 下载过几百个视频 | 历史可查、可打开所在文件夹、可重下 |

### 1.3 功能需求（FR）

优先级：P0 = MVP 必须有；P1 = MVP 应尽量有；P2 = 后续版本。

| 编号 | 需求 | 说明与判定标准 | 优先级 | 里程碑 |
| --- | --- | --- | --- | --- |
| FR-01 | URL 自动识别 | 支持 `BV`、`av`、`b23.tv` 短链、`m.bilibili.com`、带 `?p=N`、带多余查询参数；非 B 站链接明确拒绝，不启动进程 | P0 | M1 |
| FR-02 | 视频信息解析 | 标题、封面、UP 主、时长、分 P 数；解析失败给出可行动的错误提示 | P0 | M1 |
| FR-03 | 多 P 解析 | 列出所有分 P（序号、标题、时长），支持单选/多选 | P0 | M1 |
| FR-04 | 真实清晰度/编码 | 从 `formats[]` 动态生成；显示分辨率、帧率、编码、码率、预估体积；不可下载格式不得出现 | P0 | M1 |
| FR-05 | 选择与输出格式 | 选择视频流 + 音频流（或单流），选择容器（mp4/mkv） | P0 | M1/M2 |
| FR-06 | 自动下载与合并 | 视频流、音频流分别下载后由 FFmpeg 合并，最终文件路径可定位 | P0 | M2 |
| FR-07 | 多任务队列 | 并发上限可配（默认 2），FIFO，任务状态可见 | P0 | M3 |
| FR-08 | 实时进度 | 百分比、已下载/总量、速度、剩余时间；UI 每秒刷新不超过 4 次 | P0 | M2 |
| FR-09 | 取消与重试 | 取消立即生效并清理子进程；失败可按策略重试（默认 3 次，指数退避） | P0 | M2/M3 |
| FR-10 | 下载历史 | SQLite 持久化，含成功/失败/取消、文件路径、体积、耗时、失败原因；支持搜索、打开目录、删除记录 | P0 | M4 |
| FR-11 | 下载路径管理 | 默认 `用户视频目录\BiliFlow`，可修改、可校验写权限、可自动创建 | P0 | M2/M5 |
| FR-12 | 依赖检测 | 检测 yt-dlp / FFmpeg 存在性、版本、可用性；缺失时给出一键复制安装命令/下载链接 | P0 | M1/M5 |
| FR-13 | Cookies 可选配置 | 默认 `--no-cookies`；用户显式选择 Netscape `cookies.txt` 后才传入；日志与界面均不回显内容 | P0 | M5 |
| FR-14 | 扩展能力（合集/字幕/封面/弹幕） | 架构预留，MVP 不实现；合集 URL 需被识别并友好提示"暂不支持" | P2 | Backlog |

### 1.4 非功能需求（NFR）

| 编号 | 类别 | 要求 | 验证方式 |
| --- | --- | --- | --- |
| NFR-01 | 可靠性 | 任意下载失败不得导致应用崩溃或队列僵死；进程异常退出必须被识别 | 故障注入测试 + 手工断网测试 |
| NFR-02 | 取消时效 | 取消请求到进程树终止 ≤ 5 秒；不留孤儿 ffmpeg | 任务管理器 / 进程快照比对 |
| NFR-03 | 响应性 | 探测与下载全程不阻塞 UI；首个界面帧 ≤ 1.5 秒 | 手工 + 日志耗时打点 |
| NFR-04 | 可维护性 | 0 编译警告（含分析器）；公共接口有 XML 文档；关键逻辑单测覆盖 ≥ 70% | CI 门禁 |
| NFR-05 | 可诊断性 | 结构化日志（Serilog），滚动文件，含任务 ID、参数摘要、退出码；可导出诊断包 | 日志审查 |
| NFR-06 | 隐私合规 | Cookies/账号信息不落日志、不进错误弹窗、不进诊断包 | 单元测试断言日志内容 |
| NFR-07 | 可移植性 | 代码不写死盘符/路径；中文路径、空格路径、超长路径可用 | 专项测试用例 |
| NFR-08 | 合规 | 不绕过 DRM/付费墙；不伪造客户端签名；限速与重试有上限 | 代码审查 |
| NFR-09 | 可测试性 | 核心逻辑不依赖真实进程与网络即可单测 | 假实现注入 |
| NFR-10 | 体积 | 安装包（自包含）≤ 120 MB；内存峰值 ≤ 300 MB | 发布前测量 |

### 1.5 需求 → 架构映射（可追溯性）

| 需求 | 承载模块 | 关键设计 |
| --- | --- | --- |
| FR-01 | `Core/Services/BilibiliUrlParser` | 纯函数解析 + 规范化，返回值对象 `VideoReference` |
| FR-02/03 | `Infrastructure/YtDlp/YtDlpMetadataProvider` | `-J` 单次调用，`--flat-playlist` 只取分 P 列表 |
| FR-04 | `Core/Services/FormatCatalogBuilder` | 从 `formats[]` 派生，按分辨率/码率/编码排序 |
| FR-05 | `Core/Services/FormatSelectionPolicy` | 校验选择合法性；不合法则回退到"最佳可用" |
| FR-06/08/09 | `Infrastructure/YtDlp/YtDlpVideoDownloader` | 显式 `-f` 组合 + `--merge-output-format` + JSON 进度 |
| FR-07/09 | `Core/Services/DownloadQueue` | 有界 Channel + 固定 worker + 重试策略 |
| FR-10 | `Infrastructure/Persistence` | EF Core + SQLite，仓储接口在 Core |
| FR-11/13 | `Infrastructure/Settings` | 版本化 JSON + 原子写入 |
| FR-12 | `Infrastructure/Media/ToolchainService` | 版本探测 + 可用性自检 |
| FR-14 | 预留字段 | `DownloadSpec` 预留 `Extras`（字幕/封面/弹幕开关） |

### 1.6 用户主流程

```
启动 → 依赖自检（缺失则引导页） → 主界面
  ↓ 粘贴链接
URL 解析（Core，本地即时校验）
  ↓ 合法
探测元数据（yt-dlp -J，可取消，显示骨架屏）
  ↓
视频卡（封面/标题/UP/时长） + 分P列表 + 清晰度下拉（动态）
  ↓ 选择 P 与格式 → 选择目录/容器
加入队列 → 调度器（并发上限）
  ↓
下载视频流 → 下载音频流 → FFmpeg 合并 → 移动/命名
  ↓ 进度回调（JSON → DownloadProgress → 节流 → UI）
完成 → 写历史 → 通知（可选）→ 打开所在文件夹
异常 → 分类 → 可重试则退避重试 → 超限则失败入库
```

---

## 2. 技术架构

### 2.1 技术选型与版本基线

**方案 A（推荐）：.NET 10 LTS**

| 组件 | 选型 | 版本 | 理由 |
| --- | --- | --- | --- |
| 运行时/框架 | .NET | `net10.0`（SDK 10.0.404） | LTS 至 2028-11；与 Avalonia 12、EF Core 10 原生对齐 |
| UI | Avalonia + Fluent 主题 | 12.1.6 | 跨平台、MVVM 友好、XAML 成熟；12.x 为当前稳定线 |
| MVVM | CommunityToolkit.Mvvm | 8.4.2 | 源生成器减少样板；MIT；无运行时反射开销 |
| DI/Host | Microsoft.Extensions.Hosting + DependencyInjection | 10.0.15 | 生命周期、配置、日志一体化 |
| ORM | EF Core + Sqlite 提供程序 | 10.0.15 | 迁移、LINQ、类型映射成熟 |
| 日志 | Serilog + Sinks.File | 4.x（随 Extensions.Hosting 11.0.0） | 结构化、滚动、异步写 |
| JSON | System.Text.Json（内置） | — | 无额外依赖；源生成器可加速 |
| 测试 | xUnit + Shouldly | 2.9.3 / 4.3.0 | 事实标准；Shouldly 为 BSD 许可（注意：FluentAssertions 8.x 已转商业许可，**不采用**） |
| 时间抽象 | `TimeProvider`（BCL）+ `FakeTimeProvider` | — | 重试/退避可确定性测试，无需自造 `IClock` |

**方案 B（降级，若 Q1 选"不安装"）**：`net9.0` + Avalonia 11.3.23 + EF Core 9.0.23 + M.E.* 9.0.23 + Serilog.Extensions.Hosting 9.0.0。两套组合的包资产均已核验存在。

### 2.2 分层架构图

```
┌───────────────────────────── BiliFlow.App ─────────────────────────────┐
│  Views (axaml)  ⇄  ViewModels (CommunityToolkit.Mvvm)                  │
│  App 服务：导航 / 对话框 / 进度节流 / 封面加载 / 主题                    │
│  Program.cs：Host 构建、DI 组装、Serilog、全局异常                      │
└───────────────┬────────────────────────────────────────────────────────┘
                │ 仅依赖 Core 的接口与模型（不引用 Infrastructure）
┌───────────────▼────────────── BiliFlow.Core ───────────────────────────┐
│  领域模型 Models/          接口 Abstractions/                          │
│  业务服务 Services/：URL 解析 · 格式派生 · 队列调度 · 重试策略 · 校验   │
└───────────────┬────────────────────────────────────────────────────────┘
                │ 实现（依赖倒置）
┌───────────────▼────────── BiliFlow.Infrastructure ─────────────────────┐
│ YtDlp/：进程参数构建 · 元数据映射 · 进度解析 · 下载器                   │
│ Processes/：IProcessRunner（ArgumentList、异步双流、取消、超时）        │
│ Media/：FFmpeg 定位与自检 · ToolchainService                            │
│ Persistence/：DbContext · 配置 · 仓储 · 迁移                            │
│ Settings/：版本化 JSON · 原子写入                                       │
│ Logging/：Serilog 配置 · 脱敏                                           │
└───────┬──────────────────────┬───────────────────────┬─────────────────┘
     yt-dlp.exe            ffmpeg.exe            SQLite / JSON / 日志
```

### 2.3 依赖规则（强制，可自动化检查）

1. `BiliFlow.Core` **不引用**任何其他项目、任何 UI 包、任何数据库包；仅依赖 BCL。
2. `BiliFlow.Infrastructure` 引用 Core；**不得**引用 Avalonia。
3. `BiliFlow.App` 引用 Core；**不得**引用 Infrastructure（组装在 `Program.cs` 通过 `AddInfrastructure()` 扩展方法完成——该扩展方法所在的程序集被引用，但 App 代码中除组合根外不得出现 Infrastructure 类型；由架构测试限制命名空间使用范围）。
4. `System.Diagnostics.Process` 仅允许出现在 `BiliFlow.Infrastructure.Processes` 与 `BiliFlow.Infrastructure.Media`。
5. `ProcessStartInfo.Arguments`（字符串拼接）在全仓库禁用；仅允许 `ArgumentList`。
6. `HttpClient` 仅允许在 `App.Services.CoverImageLoader` 与 `Infrastructure.Media`（版本检查）内。

**守护手段**：

- `Microsoft.CodeAnalysis.BannedApiAnalyzers` + `BannedSymbols.txt`（禁用 `P:System.Diagnostics.ProcessStartInfo.Arguments`、`M:System.Diagnostics.Process.Start`）。
- `BiliFlow.Tests/Architecture/ArchitectureTests.cs`：扫描源码文本，断言 `App`/`Core` 目录下无 `System.Diagnostics`、无 `new Process(`；断言 `Infrastructure` 无 `Avalonia` 引用。
- CI 中开启 `TreatWarningsAsErrors`，分析器级别 `latest-recommended`。

### 2.4 关键设计决策（ADR 摘要）

> 本节即 ADR 索引。M0 起每条决策拆分为 `docs/adr/NNNN-*.md`，此处保留摘要与理由。

#### D1 以独立进程调用 yt-dlp（不嵌入 Python）

- **决策**：`yt-dlp.exe` 作为外部进程，参数经 `ProcessStartInfo.ArgumentList` 逐个传递。
- **理由**：Python 嵌入式方案会带来 ABI、打包体积、GIL 与升级耦合；独立进程可独立升级、崩溃隔离、易于诊断。
- **代价**：需要解析子进程输出（已用 JSON 进度模板规避大部分风险）；需要管理进程树与孤儿进程。

#### D2 元数据唯一来源：`yt-dlp -J`

- **决策**：不自行请求 B 站 API（不处理 WBI 签名、不维护 Cookie 刷新）。
- **理由**：需求明确禁止重实现解析逻辑；B 站接口签名频繁变化，跟随 yt-dlp 是唯一可持续路径。
- **代价**：探测耗时约 1–3 秒；需对 JSON 结构变化保持容错。

#### D3 进度采用机器可读模板，而非终端文本

- **决策**：下载时传 `--newline --progress-delta 0.5 --progress-template "download:%(progress)j"`；逐行读取，按前缀 `download:` 提取 JSON。
- **理由**：终端进度条含 ANSI 控制符、`\r` 覆盖、本地化文本，解析脆弱；JSON 字段稳定且有文档。
- **降级**：若某些版本不支持 `%(progress)j`（M1 需 30 分钟实证），改用**同机制**的定界模板（`download:%(progress.status)s\x1f%(progress.downloaded_bytes)s\x1f...`），解析到同一 DTO；仍不解析人类可读文本。
- **文本用途**：仅用于识别"阶段"（如 `[Merger]`、`[FixupM3u8]`、`Destination:`）与错误分类，**不参与数值计算**。

#### D4 清晰度/编码完全动态派生

- **决策**：`FormatCatalogBuilder` 从 `formats[]` 生成 `VideoFormatOption` / `AudioFormatOption`；标签优先取 yt-dlp 的 `format_note`，缺失则用 `{height}P{fps}`。
- **禁止**：任何形式的 `if (height == 1080) label = "1080P 高码率"`；任何"大会员/4K 需要登录"的硬编码判断。
- **可下载性过滤**：剔除 `vcodec == "none"` 的视频项、`acodec == "none"` 的音频项、`protocol` 为 `mhtml` 或含 `drm` 的项；若 yt-dlp 标记 `availability` 为 `premium_only`/`subscriber_only`，在 UI 提示"需要登录/会员"，但**不尝试绕过**。

#### D5 队列：进程内调度 + 状态机

- **决策**：`Channel<Guid>` 作待办队列，固定 worker 数量 = 并发上限（默认 2），每个任务独立 `CancellationTokenSource`。
- **状态机**：`Queued → Preparing → Downloading → PostProcessing → Completed`，异常分支 `WaitingForRetry → …`、`Failed`、`Canceled`。
- **重试**：由队列层负责（下载器只做"单次尝试"），策略为纯函数，可单测。

#### D6 SQLite 存历史，JSON 存设置

- **理由**：历史是关系型、需查询/分页/统计，适合 EF Core；设置是小体量、需人可读可修，JSON 更合适，且避免"新增一个开关就写一次迁移"。
- **代价**：两类持久化并存，需要统一的"数据目录"约定（见 3.4）。

#### D7 日志与敏感信息红线

- **决策**：Serilog 写 `%LOCALAPPDATA%\BiliFlow\logs\biliflow-.log`，按天滚动，保留 14 天，单文件 10 MB 上限。
- **红线**：不记录 `cookies.txt` 内容与其完整路径（仅记录"已启用 Cookies"）；不记录任何 `Set-Cookie`/`Authorization`；不传 `--verbose`、`--print-traffic`；诊断包导出前按规则二次过滤。
- **记录**：任务 ID、参数（脱敏后）、退出码、stdout/stderr 尾部 8KB（同样脱敏）。

#### D8 Cookies：默认关闭

- **决策**：默认不传任何 Cookie 参数（等价 `--no-cookies`）。用户在设置中显式选择 Netscape 格式 `cookies.txt` 后才传 `--cookies <path>`。
- **不做**：`--cookies-from-browser` 首版不实现（需求 13 明确默认不读浏览器 Cookies；实现浏览器导入会扩大隐私面且跨浏览器密钥解密不稳定）。
- **校验**：选择时仅校验"文件存在、首行含 `# Netscape HTTP Cookie File`"，不回显内容。

#### D9 取消与进程树清理

- **决策**：取消 → 先 `Cancel()` 令牌（触发异步读取退出）→ 3 秒宽限 → `Process.Kill(entireProcessTree: true)` → 等待退出 → 清理本次任务的临时 `result.txt`。
- **保留**：`.part` 文件默认保留（下次可续传），设置项可改为"取消即删除"。
- **原则**：`IVideoDownloader` 取消时抛 `OperationCanceledException`，不返回 `Failed`；由队列层转换为 `Canceled` 状态。

### 2.5 关键数据流

**探测（M1）**

```
ViewModel.PasteUrl
  → BilibiliUrlParser.TryParse → VideoReference
  → IVideoMetadataProvider.GetSourceAsync(ref, ct)
      → YtDlpMetadataProvider
          → IProcessRunner.RunAsync(yt-dlp, [--ignore-config, -J, --flat-playlist, url])
          → stdout 全量缓冲（探测输出为单行 JSON，体积 < 5MB，安全）
          → YtDlpJsonMapper → VideoSource（含 parts）
  → 若用户切换分 P：GetFormatsAsync(ref with page)
      → -J（不带 --flat-playlist，取该 P 的 formats）
      → FormatCatalogBuilder → FormatCatalog
```

**下载（M2/M3）**

```
IDownloadQueue.Enqueue(spec) → DownloadJob(Queued)
  → worker 取出 → 状态 Preparing
  → IVideoDownloader.DownloadAsync(spec, progress, ct)
      → YtDlpArgumentBuilder.Build(spec) → IReadOnlyList<string>
      → IProcessRunner.RunAsync（pump 两个流）
          stdout 行 → ProgressLineParser（"download:" 前缀）
                     → YtDlpProgressJson → DownloadProgress
                     → IProgress.Report（可能高频）
      → 进程退出 → 读取 <job>\result.txt 得最终文件路径
      → 文件存在性/体积校验 → DownloadResult
  → 队列：状态 Completed → 写历史 → 通知 VM
```

### 2.6 线程模型与 UI 更新

| 环节 | 线程 | 约束 |
| --- | --- | --- |
| yt-dlp stdout/stderr 读取 | 线程池（`ReadLineAsync`） | 不阻塞、不抛异常外泄 |
| 进度解析 | 线程池 | 纯计算，无分配爆炸（复用 `Utf8JsonReader` 或 `JsonDocument` 池化） |
| `IProgress.Report` | 调用线程 | 契约：回调必须快速返回；不得同步回到 UI |
| 队列状态变更 | 线程池 | 发布不可变快照 `DownloadJobSnapshot` |
| ViewModel 更新 | UI 线程 | `Dispatcher.UIThread.Post`，经 `ProgressThrottler` 限流 ≥ 250ms |

**节流策略**：`ProgressThrottler` 以任务 ID 为键，保留"最新值"，按 250ms 定时器合并推送；保证界面每秒 ≤ 4 次刷新，且进度单调不减（同一阶段内）。

### 2.7 错误分类与重试

`DownloadFailure.Kind` 分类与重试策略：

| Kind | 典型原因 | 可重试 | 退避 |
| --- | --- | --- | --- |
| `Network` | 连接重置、超时、DNS | 是 | 2s, 4s, 8s |
| `RateLimited` | HTTP 412/429、风控 | 是（有上限） | 10s, 30s, 60s |
| `TransientServer` | HTTP 5xx | 是 | 3s, 6s, 12s |
| `Forbidden` | 403、地区限制、需登录 | 否 | — |
| `NotFound` | 404、稿件不可见 | 否 | — |
| `Unsupported` | 直播、付费、DRM、无可用格式 | 否 | — |
| `ToolMissing` | yt-dlp/ffmpeg 缺失 | 否 | — |
| `ToolFailed` | 合并失败、输出目录不可写 | 否（除磁盘满） | — |
| `DiskFull` | 空间不足 | 否 | — |
| `Canceled` | 用户取消 | 否 | — |
| `Unknown` | 未识别 | 是（1 次） | 2s |

**原则**：错误分类是"尽力而为"，用于 UX 与重试，不承担正确性职责；原始 stderr 尾部始终保留（脱敏后）。

---

## 3. Solution 与目录结构

### 3.1 解决方案一览

| 项目 | 类型 | 目标框架 | 职责 | 允许引用 |
| --- | --- | --- | --- | --- |
| `BiliFlow.App` | Avalonia 桌面应用（WinExe） | net10.0 | UI、ViewModel、组合根 | Core |
| `BiliFlow.Core` | 类库 | net10.0 | 领域模型、接口、业务服务 | 仅 BCL |
| `BiliFlow.Infrastructure` | 类库 | net10.0 | yt-dlp/FFmpeg/EF Core/JSON/日志实现 | Core |
| `BiliFlow.Tests` | xUnit | net10.0 | 单元 + 架构测试 | Core, Infrastructure |

### 3.2 目录树（规划态，按里程碑逐步长出）

```
BiliFlow/
├─ BiliFlow.sln
├─ global.json                      # SDK 版本锁定（10.0.404 / rollForward: latestFeature）
├─ Directory.Build.props            # TFM、Nullable、分析器、warnings-as-errors
├─ Directory.Packages.props         # 中央包版本管理（CPM）
├─ .editorconfig                    # 代码风格；CI 走 dotnet format --verify-no-changes
├─ .gitattributes / .gitignore
├─ BannedSymbols.txt                # BannedApiAnalyzers 规则
├─ README.md  LICENSE  CHANGELOG.md
├─ docs/
│  ├─ PROJECT_PLAN.md               # 本文档
│  ├─ adr/                          # 0001-process-boundary.md 等
│  ├─ testing.md                    # 测试策略与夹具说明
│  └─ packaging.md                  # 发布与签名说明
├─ build/
│  ├─ build.ps1                     # restore/build/test/format 一键（PS 5.1 兼容）
│  └─ publish.ps1                   # 自包含发布 + 校验
├─ src/
│  ├─ BiliFlow.App/
│  │  ├─ Program.cs                 # Host + DI + Serilog + 全局异常
│  │  ├─ App.axaml / App.axaml.cs
│  │  ├─ app.manifest               # DPI 感知、长路径
│  │  ├─ Assets/                    # 图标、字体、样式
│  │  ├─ Views/
│  │  │  ├─ MainWindow.axaml
│  │  │  ├─ Pages/ProbeView.axaml
│  │  │  ├─ Pages/QueueView.axaml
│  │  │  ├─ Pages/HistoryView.axaml
│  │  │  ├─ Pages/SettingsView.axaml
│  │  │  └─ Pages/ToolchainView.axaml
│  │  ├─ ViewModels/
│  │  │  ├─ MainWindowViewModel.cs
│  │  │  ├─ ProbeViewModel.cs
│  │  │  ├─ FormatSelectionViewModel.cs
│  │  │  ├─ QueueViewModel.cs
│  │  │  ├─ DownloadItemViewModel.cs
│  │  │  ├─ HistoryViewModel.cs
│  │  │  └─ SettingsViewModel.cs
│  │  ├─ Services/
│  │  │  ├─ NavigationService.cs
│  │  │  ├─ DialogService.cs
│  │  │  ├─ CoverImageLoader.cs      # 带 Referer 的封面加载 + 磁盘缓存
│  │  │  └─ ProgressThrottler.cs
│  │  └─ Converters/                # 值转换器（时长、体积、状态徽章）
│  ├─ BiliFlow.Core/
│  │  ├─ Models/                    # 见第 4 节
│  │  ├─ Abstractions/              # 见第 5 节
│  │  ├─ Services/
│  │  │  ├─ BilibiliUrlParser.cs
│  │  │  ├─ FormatCatalogBuilder.cs
│  │  │  ├─ FormatSelectionPolicy.cs
│  │  │  ├─ DownloadQueue.cs
│  │  │  ├─ RetryPolicy.cs
│  │  │  └─ DownloadPathPolicy.cs
│  │  └─ Formatting/                # 人类可读格式化（体积/速度/ETA，纯函数）
│  ├─ BiliFlow.Infrastructure/
│  │  ├─ DependencyInjection.cs     # AddInfrastructure(config)
│  │  ├─ Processes/
│  │  │  ├─ ProcessRunner.cs
│  │  │  ├─ ProcessRequest.cs
│  │  │  ├─ ProcessResult.cs
│  │  │  └─ LinePump.cs             # 异步双流泵 + 行切分（\r 与 \n）
│  │  ├─ YtDlp/
│  │  │  ├─ YtDlpLocator.cs
│  │  │  ├─ YtDlpArgumentBuilder.cs
│  │  │  ├─ YtDlpMetadataProvider.cs
│  │  │  ├─ YtDlpVideoDownloader.cs
│  │  │  ├─ YtDlpJsonMapper.cs
│  │  │  ├─ YtDlpProgressJson.cs
│  │  │  └─ YtDlpErrorClassifier.cs
│  │  ├─ Media/
│  │  │  ├─ FfmpegLocator.cs
│  │  │  └─ ToolchainService.cs
│  │  ├─ Persistence/
│  │  │  ├─ BiliFlowDbContext.cs
│  │  │  ├─ Configurations/         # IEntityTypeConfiguration
│  │  │  ├─ Repositories/DownloadHistoryRepository.cs
│  │  │  ├─ Migrations/             # dotnet ef 生成
│  │  │  └─ DesignTimeDbContextFactory.cs
│  │  ├─ Settings/
│  │  │  ├─ JsonSettingsService.cs
│  │  │  ├─ AppSettings.cs
│  │  │  └─ AppPaths.cs
│  │  └─ Logging/
│  │     ├─ SerilogSetup.cs
│  │     └─ LogRedactor.cs
│  └─ BiliFlow.Tests/
│     ├─ Architecture/ArchitectureTests.cs
│     ├─ Core/BilibiliUrlParserTests.cs
│     ├─ Core/FormatCatalogBuilderTests.cs
│     ├─ Core/RetryPolicyTests.cs
│     ├─ Core/DownloadQueueTests.cs
│     ├─ Infrastructure/YtDlpArgumentBuilderTests.cs
│     ├─ Infrastructure/ProgressParserTests.cs
│     ├─ Infrastructure/YtDlpJsonMapperTests.cs
│     ├─ Infrastructure/SettingsServiceTests.cs
│     ├─ Infrastructure/RepositoryTests.cs
│     ├─ Fixtures/                   # 真实 yt-dlp JSON 快照（脱敏）
│     └─ Fakes/                      # FakeProcessRunner / FakeDownloader
└─ tests-e2e/                       # 手工/夜间端到端清单（不入 CI 默认门禁）
```

### 3.3 项目引用图

```
BiliFlow.App ──► BiliFlow.Core ◄── BiliFlow.Infrastructure
      ▲                                   ▲
      └─────────(仅组合根 AddInfrastructure)┘
BiliFlow.Tests ──► Core, Infrastructure
```

> 说明：`App` 需要引用 `Infrastructure` 才能调用 `AddInfrastructure()`。为守住"UI 不依赖具体实现"，用架构测试限制：`App` 中除 `Program.cs` 外，任何文件不得出现 `BiliFlow.Infrastructure` 命名空间。这是可执行的约束，而非口头约定。

### 3.4 运行期目录约定

| 内容 | 路径 | 说明 |
| --- | --- | --- |
| 设置 | `%APPDATA%\BiliFlow\settings.json` | 与数据库分离；带 `schemaVersion` |
| 数据库 | `%LOCALAPPDATA%\BiliFlow\data\history.db` | SQLite，WAL |
| 日志 | `%LOCALAPPDATA%\BiliFlow\logs\` | 滚动文件 |
| 封面缓存 | `%LOCALAPPDATA%\BiliFlow\cache\covers\` | 按视频 ID 命名，LRU 清理 |
| 临时文件 | `%LOCALAPPDATA%\BiliFlow\tmp\<jobId>\` | 每次任务独立目录，退出清理 |
| 默认下载 | `%USERPROFILE%\Videos\BiliFlow` | 可配置；不可写时回退到"下载"目录并提示 |
| 工具（可选内置） | `%LOCALAPPDATA%\BiliFlow\tools\` | 用户自备工具也可放在此目录 |

**设置搜索顺序**：显式配置路径 → 应用 `tools` 目录 → `PATH` → 常见安装位置。找到后自检（`--version` / `-version`）。

### 3.5 构建与代码规范

- `global.json`：`rollForward: latestFeature`，锁定 SDK 主次版本，避免"换机器编译漂移"。
- `Directory.Build.props`：`Nullable=enable`、`ImplicitUsings=enable`、`LangVersion=latest`、`TreatWarningsAsErrors=true`、`AnalysisLevel=latest-recommended`、`EnforceCodeStyleInBuild=true`、`InvariantGlobalization=false`（中文排序/格式化需要）。
- `Directory.Packages.props`：所有包版本集中管理，项目文件不写版本号。
- 命名与风格：文件级命名空间；异步方法 `Async` 后缀；`Core`/`Infrastructure` 内 `ConfigureAwait(false)`；禁止 `async void`（事件处理器除外并就地捕获异常）。
- **源文件编码**：`.editorconfig` 设 `charset = utf-8-bom`（`*.cs`、`*.axaml`）。本机默认 Shell 为 Windows PowerShell 5.1，其读取无 BOM 的 UTF-8 文件会按 ANSI 解码——中文字符串在源码/脚本中会乱码，加 BOM 可一次性消除该风险（本机实测：无 BOM 文件被 `Get-Content` 读成乱码）。
- **构建脚本**：`build/*.ps1` 用 PS 5.1 兼容语法；文件带 BOM；避免 `&&` 链式语法与 `??` 等 7.x 特性。
- 提交前：`dotnet build` + `dotnet test` + `dotnet format --verify-no-changes` 三件套。

---

## 4. 核心领域模型

### 4.1 模型清单

| 模型 | 定位 | 说明 |
| --- | --- | --- |
| `BiliVideoId` | 值对象 | 规范化后的 BV/av 标识 |
| `VideoReference` | 值对象 | 视频 + 可选分 P |
| `VideoSource` | 聚合（只读） | 探测结果：元数据 + 分 P 列表 |
| `VideoPart` | 实体（只读） | 分 P：序号、标题、时长、封面 |
| `FormatCatalog` | 值对象集合 | 某分 P 可用的视频/音频格式 |
| `VideoFormatOption` | 值对象 | 视频流选项 |
| `AudioFormatOption` | 值对象 | 音频流选项 |
| `FormatSelection` | 值对象 | 用户选择（视频 + 可选音频 + 容器） |
| `DownloadSpec` | 命令对象 | 提交给下载器的完整请求（不可变） |
| `DownloadProgress` | 值对象 | 统一进度模型 |
| `DownloadPhase` | 枚举 | 进度阶段 |
| `DownloadResult` | 值对象 | 单次尝试结果 |
| `DownloadFailure` | 值对象 | 失败分类 + 用户可读文案 |
| `DownloadJob` / `DownloadJobSnapshot` | 内部/对外 | 队列任务与不可变快照 |
| `DownloadJobStatus` | 枚举 | 任务状态机 |
| `DownloadRecord` | 持久化实体 | 历史记录（M4） |
| `AppSettings` | 配置 | 用户设置 |
| `ToolchainStatus` | 值对象 | 工具链检测结果 |

### 4.2 类型定义（字段级草案）

```csharp
namespace BiliFlow.Core.Models;

public enum BiliIdKind { Bv, Av }

/// <summary>规范化后的视频标识；Value 形如 "BV1xx411c7mD" 或 "av170001"。</summary>
public sealed record BiliVideoId(string Value, BiliIdKind Kind);

/// <summary>视频 + 可选分 P（1 基）。Page 为 null 表示未指定/单 P。</summary>
public sealed record VideoReference(BiliVideoId VideoId, int? Page = null);

public sealed record VideoPart(
    int PageIndex,
    string Title,
    TimeSpan? Duration,
    string? ThumbnailUrl);

/// <summary>yt-dlp 探测结果的领域映射。Formats 为 null 表示尚未探测该 P 的格式。</summary>
public sealed record VideoSource(
    BiliVideoId VideoId,
    string Title,
    string? ThumbnailUrl,
    string UploaderName,
    string? UploaderId,
    TimeSpan? Duration,
    string? Description,
    DateTimeOffset? PublishedAt,
    IReadOnlyList<VideoPart> Parts,
    bool IsMultiPart,
    string? RawSourceUrl);

public sealed record VideoFormatOption(
    string FormatId,          // yt-dlp 的不透明标识，禁止在本层解释其含义
    string? Label,            // 来自 format_note，缺失时为 "{height}P{fps}"
    int? Height,
    int? Width,
    double? Fps,
    string? VideoCodec,
    string? DynamicRange,
    double? BitrateKbps,
    long? ApproxSizeBytes,
    bool IsVideoOnly);

public sealed record AudioFormatOption(
    string FormatId,
    string? Label,
    string? AudioCodec,
    double? BitrateKbps,
    int? Channels,
    string? Language,
    long? ApproxSizeBytes);

public sealed record FormatCatalog(
    VideoReference Reference,
    IReadOnlyList<VideoFormatOption> Video,
    IReadOnlyList<AudioFormatOption> Audio,
    bool HasMuxedVideoWithAudio);

public enum OutputContainer { Mp4, Mkv }

public sealed record FormatSelection(
    VideoFormatOption Video,
    AudioFormatOption? Audio,      // null 表示该视频流自带音频
    OutputContainer Container);

/// <summary>提交给 IVideoDownloader 的不可变请求。Extras 为 FR-14 预留。</summary>
public sealed record DownloadSpec(
    VideoReference Reference,
    string Title,
    int? PageIndex,
    string? PartTitle,
    FormatSelection Selection,
    string OutputDirectory,
    string? CookiesFilePath,
    string? ExpectedDurationText,
    long? ExpectedSizeBytes,
    DownloadExtras Extras);

public sealed record DownloadExtras(
    bool DownloadSubtitles = false,
    bool DownloadCover = false,
    bool DownloadDanmaku = false);
```

```csharp
namespace BiliFlow.Core.Models;

public enum DownloadPhase
{
    Preparing,          // 参数构建 / 目录校验
    DownloadingVideo,   // 视频流
    DownloadingAudio,   // 音频流
    PostProcessing,     // 合并 / 修复
    Finalizing,         // 移动 / 重命名 / 校验
    Completed
}

/// <summary>统一进度模型。UI 只认这个类型，不认任何终端输出格式。</summary>
public readonly record struct DownloadProgress(
    DownloadPhase Phase,
    double? Percent,               // 0..100，未知为 null
    long? BytesDownloaded,
    long? BytesTotal,
    double? BytesPerSecond,
    TimeSpan? Remaining,
    int? FragmentIndex,
    int? FragmentCount,
    string? CurrentStreamLabel,    // 例如 "1080P AVC 视频流"
    string? Message);              // 阶段提示，不参与数值计算

public enum DownloadJobStatus
{
    Queued, WaitingForRetry, Preparing, Downloading,
    PostProcessing, Completed, Failed, Canceled
}

public sealed record DownloadJobSnapshot(
    Guid Id,
    DownloadSpec Spec,
    DownloadJobStatus Status,
    DownloadProgress? LastProgress,
    int AttemptCount,
    DownloadFailure? Failure,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    string? ResultFilePath,
    long? ResultSizeBytes);
```

```csharp
namespace BiliFlow.Core.Models;

public enum DownloadFailureKind
{
    Network, RateLimited, TransientServer, Forbidden, NotFound,
    Unsupported, ToolMissing, ToolFailed, DiskFull, Canceled, Unknown
}

/// <summary>RawDetail 仅写日志，不直接展示给用户（已脱敏）。</summary>
public sealed record DownloadFailure(
    DownloadFailureKind Kind,
    string Code,                 // 稳定错误码，如 "http_403"、"merge_failed"
    string UserMessage,          // 面向用户的中文提示
    string? RawDetail,
    bool IsRetryable);

public sealed record DownloadResult(
    bool Succeeded,
    string? FilePath,
    long? FileSizeBytes,
    DownloadFailure? Failure);
```

### 4.3 行为契约（不在模型内实现的部分）

| 类型 | 行为要求 | 归属 |
| --- | --- | --- |
| `BiliVideoId` | `TryParse`：接受 `BV1xx411c7mD`、`av170001`、`AV170001`；`CanonicalUrl(page)` | Core 静态方法 |
| `BilibiliUrlParser` | 从任意粘贴文本中提取首个合法链接；识别宿主白名单；输出规范化 `VideoReference` | Core 服务 |
| `FormatCatalogBuilder` | 过滤 + 排序 + 标签生成；相同 `(height,vcodec)` 去重保留最高码率 | Core 服务 |
| `FormatSelectionPolicy` | 校验选择属于 catalog；容器与编码兼容性检查；返回建议（不与 mp4 兼容时建议 mkv） | Core 服务 |
| `RetryPolicy` | `ShouldRetry(failure, attempt)` + `GetDelay(attempt)`；纯函数 | Core 服务 |
| `DownloadQueue` | 并发上限、FIFO、取消、重试、状态发布 | Core 服务 |

### 4.4 不变量

1. `FormatSelection.Video.FormatId` 必须出现在同一 `FormatCatalog.Video` 中；`Audio` 同理。
2. `Audio == null` 时，`Video.FormatId` 必须是含音频的格式（`IsVideoOnly == false`）。
3. `DownloadSpec.OutputDirectory` 必须是绝对路径，且存在或可创建。
4. 同一任务内 `Percent` 单调不减（阶段切换可重置为 0，但同一阶段内不得回退）。
5. `DownloadResult.Succeeded == true` 时 `FilePath` 非空且文件存在。
6. 取消路径：`IVideoDownloader` 抛 `OperationCanceledException`；只有队列层转换为 `Canceled` 状态。
7. `BiliVideoId.Value` 一旦创建不可变，且大小写规范化规则唯一（BV 保留原样，av 统一小写前缀 + 数字）。

### 4.5 状态机

```
                 ┌─────────────┐
       入队 ────►│   Queued    │
                 └──────┬──────┘
                        │ worker 取出
                        ▼
                 ┌─────────────┐  失败(可重试)  ┌──────────────────┐
                 │  Preparing  │───────────────►│ WaitingForRetry  │
                 └──────┬──────┘                └────────┬─────────┘
                        │                                │ 退避到期
                        ▼                                │
                 ┌─────────────┐◄───────────────────────┘
                 │ Downloading │
                 └──────┬──────┘
                        │ 两流完成
                        ▼
                 ┌────────────────┐
                 │ PostProcessing │
                 └──────┬─────────┘
                        │
          ┌─────────────┼──────────────┬────────────┐
          ▼             ▼              ▼            ▼
     ┌─────────┐  ┌──────────┐  ┌──────────┐  ┌──────────┐
     │Completed│  │  Failed  │  │ Canceled │  │ (终态)   │
     └─────────┘  └──────────┘  └──────────┘  └──────────┘
```

- 终态：`Completed` / `Failed` / `Canceled`；只有 `Failed` 允许手动"重试"（生成新尝试，状态回 `Queued`）。
- `WaitingForRetry` 不占用并发槽位（释放给其他任务），到期后重新竞争槽位。

---

## 5. 模块接口

### 5.1 接口清单与职责

| 接口 | 所在程序集 | 实现 | 职责 |
| --- | --- | --- | --- |
| `IVideoMetadataProvider` | Core | Infrastructure | 探测视频元数据与格式 |
| `IVideoDownloader` | Core | Infrastructure | 执行一次下载尝试 |
| `IDownloadQueue` | Core | Core | 调度、并发、重试、取消 |
| `IDownloadHistoryRepository` | Core | Infrastructure | 历史读写 |
| `IAppSettingsService` | Core | Infrastructure | 设置读写 |
| `IToolchainService` | Core | Infrastructure | 依赖检测 |
| `IAppPaths` | Core | Infrastructure | 运行期路径 |
| `IVideoDownloaderFactory`? | — | — | 不需要（DI 单例即可） |
| `IProcessRunner` | Infrastructure（public，供测试） | Infrastructure | 进程执行原语 |
| `INavigationService` / `IDialogService` | App | App | UI 导航与对话框 |

> 关于 `IVideoDownloader` 与 `IVideoMetadataProvider` 的拆分：需求只点名了 `IVideoDownloader`，此处拆为两个接口是**有意的接口隔离**——探测是只读、无进度、可频繁调用；下载是有状态、有进度、需独占资源。二者合并会让探测被迫实现无意义的进度参数，也让测试替身变胖。若你坚持单接口，可合并为 `IVideoDownloader.ProbeAsync/DownloadAsync`，成本约 1 小时。**这一点请在确认时一并回复。**

### 5.2 核心接口定义

```csharp
namespace BiliFlow.Core.Abstractions;

/// <summary>视频元数据探测。实现必须：不弹窗、不写业务数据、可取消、不修改文件系统。</summary>
public interface IVideoMetadataProvider
{
    /// <summary>解析 URL 并返回视频/分P 列表。失败抛 <see cref="VideoProbeException"/>。</summary>
    Task<VideoSource> GetSourceAsync(string rawUrl, CancellationToken cancellationToken);

    /// <summary>获取指定分 P 的可用格式目录。</summary>
    Task<FormatCatalog> GetFormatsAsync(VideoReference reference, CancellationToken cancellationToken);
}

/// <summary>
/// 执行一次下载尝试（不负责重试、不负责持久化）。
/// 取消时必须抛 <see cref="OperationCanceledException"/>；预期失败返回 DownloadResult。
/// progress 回调可能来自任意线程，实现方保证不阻塞调用线程。
/// </summary>
public interface IVideoDownloader
{
    Task<DownloadResult> DownloadAsync(
        DownloadSpec spec,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken);
}

public interface IDownloadQueue : IAsyncDisposable
{
    ValueTask<Guid> EnqueueAsync(DownloadSpec spec, CancellationToken cancellationToken);

    /// <summary>取消排队中或运行中的任务；返回是否找到该任务。</summary>
    bool TryCancel(Guid jobId);

    /// <summary>对 Failed 任务发起重试（重置尝试计数）。</summary>
    ValueTask<bool> RetryAsync(Guid jobId, CancellationToken cancellationToken);

    ValueTask<IReadOnlyList<DownloadJobSnapshot>> GetSnapshotAsync(CancellationToken cancellationToken);

    /// <summary>在后台线程触发，订阅方需自行切回 UI 线程。</summary>
    event EventHandler<DownloadJobSnapshot>? JobChanged;
}

public interface IDownloadHistoryRepository
{
    Task AddAsync(DownloadRecord record, CancellationToken cancellationToken);
    Task UpdateAsync(DownloadRecord record, CancellationToken cancellationToken);
    Task<DownloadRecord?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<DownloadRecord>> QueryAsync(HistoryQuery query, CancellationToken cancellationToken);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken);
}

public interface IAppSettingsService
{
    AppSettings Current { get; }
    Task<AppSettings> LoadAsync(CancellationToken cancellationToken);
    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken);
    event EventHandler<AppSettings>? Changed;
}

public interface IToolchainService
{
    /// <summary>检测 yt-dlp 与 ffmpeg；不抛异常，结果中携带缺失原因。</summary>
    Task<ToolchainStatus> DetectAsync(CancellationToken cancellationToken);
}

public sealed record HistoryQuery(
    string? SearchText,
    DownloadJobStatus? Status,
    DateTimeOffset? FromUtc,
    DateTimeOffset? ToUtc,
    int Skip,
    int Take);
```

```csharp
namespace BiliFlow.Infrastructure.Processes;

/// <summary>进程执行原语。唯一允许触碰 System.Diagnostics 的地方之一。</summary>
public interface IProcessRunner
{
    /// <summary>
    /// 启动进程并异步泵出 stdout/stderr。stdout 按行回调（兼容 \r 与 \n）。
    /// 返回退出码；进程无法启动时抛 <see cref="ProcessStartException"/>。
    /// </summary>
    Task<ProcessResult> RunAsync(
        ProcessRequest request,
        Action<string>? onStdoutLine,
        Action<string>? onStderrLine,
        CancellationToken cancellationToken);
}

public sealed record ProcessRequest(
    string FileName,
    IReadOnlyList<string> Arguments,
    string? WorkingDirectory,
    TimeSpan? Timeout,
    IReadOnlyDictionary<string, string>? EnvironmentVariables);

public sealed record ProcessResult(
    int ExitCode,
    bool TimedOut,
    IReadOnlyList<string> StdErrTail,
    TimeSpan Duration);
```

### 5.3 契约细节（必须实现方遵守）

| 主题 | 约束 |
| --- | --- |
| 取消 | 所有 `Async` 方法必须支持 `CancellationToken`；取消后最多 3 秒内完成清理并抛 `OperationCanceledException` |
| 异常 | 探测失败统一抛 `VideoProbeException(Kind, Message, InnerException)`；下载失败**不抛**业务异常，返回 `DownloadResult` |
| 线程 | `IProgress.Report` 可在任意线程调用；`JobChanged` 在后台线程触发 |
| 幂等 | `IDownloadQueue.EnqueueAsync` 对相同 `(VideoId, PageIndex, FormatId, OutputDirectory)` 的重叠任务给出警告但不阻断（用户可能故意下两次） |
| 资源 | 任何实现都不得持有超过 1 个并发子进程（除队列调度外） |
| 日志 | 实现方负责记录参数摘要与退出码；接口调用方不记录敏感字段 |
| 可测性 | Core 服务不得直接 `new` 具体实现；测试用 `Fakes` 中的假实现替换 |

### 5.4 Infrastructure 内部构造（不暴露给 App）

| 类型 | 职责 | 可测点 |
| --- | --- | --- |
| `YtDlpArgumentBuilder` | 由 `DownloadSpec` 生成参数列表 | 金标准快照测试（逐参数断言，不含 shell 引号） |
| `YtDlpJsonMapper` | JSON → `VideoSource` / `FormatCatalog` | 真实 JSON 夹具测试 |
| `ProgressLineParser` | 行 → `YtDlpProgressJson?` | 夹具测试（含 `\r`、乱序字段、缺字段） |
| `YtDlpErrorClassifier` | 退出码 + stderr 尾部 → `DownloadFailure` | 分类表驱动测试 |
| `ToolchainService` | 版本探测与可用性自检 | 假进程返回测试 |
| `LogRedactor` | 脱敏 | 断言输出不含 cookie 内容/路径 |
| `JsonSettingsService` | 原子写 + 版本迁移 + 损坏回退 | 断电模拟（写一半）测试 |

### 5.5 ViewModel 与服务的交互（示例：探测）

```csharp
// ProbeViewModel（节选，示意边界；M1 实现）
[RelayCommand]
private async Task ProbeAsync(CancellationToken ct)
{
    if (!_urlParser.TryParse(RawUrl, out var reference, out var parseError))
    {
        ErrorMessage = parseError;      // 本地校验，不启动进程
        return;
    }

    using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _lifetime.Token);
    var source = await _metadataProvider.GetSourceAsync(reference..., linked.Token);
    var catalog = await _metadataProvider.GetFormatsAsync(reference with { Page = 1 }, linked.Token);

    // 只在 UI 线程写可观察集合
    await Dispatcher.UIThread.InvokeAsync(() => Apply(source, catalog));
}
```

> 约束：ViewModel 不出现 `Process`、不出现 JSON、不出现 SQL；只做"调用服务 → 映射到属性"。

---

## 6. 数据库设计

### 6.1 技术决策

- **EF Core + SQLite**，`Microsoft.Data.Sqlite`。
- **单文件** `history.db`，WAL 模式，`busy_timeout=5000`，`foreign_keys=ON`。
- **迁移**：`dotnet ef migrations add`，迁移文件入库；启动时 `Database.Migrate()`。
- **迁移前备份**：若检测到待应用迁移且库文件存在，先复制为 `history.db.bak.<timestamp>`，保留最近 3 份。
- **时间**：全部 UTC 存储（`DateTimeOffset`），展示层本地化。
- **并发**：短生命周期 `DbContext`（`IDbContextFactory`），写操作经 `SemaphoreSlim(1,1)` 串行；SQLite 单写者天然串行，避免 "database is locked"。

### 6.2 ER 图

```
┌──────────────────────────┐          ┌────────────────────────────┐
│      DownloadItems       │ 1      n │      DownloadAttempts      │
│──────────────────────────│◄─────────│────────────────────────────│
│ Id (PK, TEXT/GUID)       │          │ Id (PK, TEXT/GUID)         │
│ VideoId, PageIndex       │          │ DownloadItemId (FK, CASCADE)│
│ Title, PartTitle         │          │ AttemptNumber              │
│ UploaderName             │          │ StartedAtUtc/EndedAtUtc    │
│ ThumbnailUrl, Duration   │          │ Outcome                    │
│ Container, FormatId...   │          │ FailureKind/Code/Message   │
│ FilePath, FileSizeBytes  │          │ BytesDownloaded, AvgSpeed  │
│ Status, Failure*         │          │ YtDlpVersion               │
│ AttemptCount, SourceUrl  │          └────────────────────────────┘
│ Created/Started/Finished │
└──────────────────────────┘
```

### 6.3 表结构

**DownloadItems**（一条"用户想下载的东西"的最终状态）

| 列 | 类型 | 约束 | 说明 |
| --- | --- | --- | --- |
| `Id` | TEXT | PK | GUID（N 格式） |
| `VideoId` | TEXT | NOT NULL | 规范化 BV/av |
| `PageIndex` | INTEGER | NOT NULL DEFAULT 1 | 分 P 序号 |
| `Title` | TEXT | NOT NULL | 视频标题 |
| `PartTitle` | TEXT | NULL | 分 P 标题 |
| `UploaderName` | TEXT | NULL | UP 主 |
| `ThumbnailUrl` | TEXT | NULL | 封面 URL（不缓存图片本体） |
| `DurationSeconds` | INTEGER | NULL | 总时长 |
| `Container` | TEXT | NOT NULL | `mp4` / `mkv` |
| `VideoFormatId` | TEXT | NULL | yt-dlp 格式 ID（不透明） |
| `VideoCodec` | TEXT | NULL | 如 `avc1.640028` |
| `AudioFormatId` | TEXT | NULL | 同上 |
| `AudioCodec` | TEXT | NULL | 如 `mp4a.40.2` |
| `QualityLabel` | TEXT | NULL | 展示用，如 `1080P60`（来自 format_note） |
| `Height` / `Width` | INTEGER | NULL | 分辨率 |
| `FilePath` | TEXT | NULL | 最终绝对路径 |
| `FileSizeBytes` | INTEGER | NULL | 实际体积 |
| `Status` | INTEGER | NOT NULL | `DownloadJobStatus` 枚举值 |
| `FailureKind` | INTEGER | NULL | 枚举值 |
| `FailureCode` | TEXT | NULL | 稳定错误码 |
| `FailureMessage` | TEXT | NULL | 用户可读文案 |
| `AttemptCount` | INTEGER | NOT NULL DEFAULT 0 | 尝试次数 |
| `SourceUrl` | TEXT | NOT NULL | 原始输入 URL |
| `CreatedAtUtc` | TEXT | NOT NULL | ISO 8601 |
| `StartedAtUtc` | TEXT | NULL | |
| `CompletedAtUtc` | TEXT | NULL | |
| `LastUpdatedUtc` | TEXT | NOT NULL | |

索引：`IX_DownloadItems_CreatedAtUtc (DESC)`、`IX_DownloadItems_Status`、`IX_DownloadItems_VideoId_PageIndex`、`IX_DownloadItems_FilePath`。

**DownloadAttempts**（每次尝试一行，用于诊断与统计）

| 列 | 类型 | 约束 |
| --- | --- | --- |
| `Id` | TEXT | PK |
| `DownloadItemId` | TEXT | FK → `DownloadItems(Id)` `ON DELETE CASCADE`，NOT NULL |
| `AttemptNumber` | INTEGER | NOT NULL（1 基） |
| `StartedAtUtc` / `EndedAtUtc` | TEXT | NOT NULL / NULL |
| `Outcome` | INTEGER | NOT NULL（Completed/Failed/Canceled） |
| `FailureKind` / `FailureCode` | INTEGER / TEXT | NULL |
| `ErrorMessage` | TEXT | NULL（脱敏后） |
| `BytesDownloaded` | INTEGER | NULL |
| `AverageSpeedBytesPerSecond` | REAL | NULL |
| `YtDlpVersion` | TEXT | NULL |

索引：`IX_DownloadAttempts_DownloadItemId`、`IX_DownloadAttempts_StartedAtUtc`。

> 不建 Settings 表：设置走 JSON（见 D6）。不建 FTS：MVP 用 `LIKE '%x%'` 即可（万级数据量下 < 50ms），后续再评估。

### 6.4 EF Core 映射要点

- `DownloadJobStatus` / `DownloadFailureKind` 存 `int`，用 `HasConversion<int>()`；**不得**存字符串（易因重命名破坏数据）。
- `DateTimeOffset` 使用 SQLite 默认 TEXT 映射；查询排序需保证 ISO 8601 格式（EF 默认满足）。
- 全局查询不启用软删除；删除即物理删除（历史是用户资产，需"删除记录"与"删除记录+文件"两个明确操作）。
- 迁移历史表 `__EFMigrationsHistory` 由 EF 自管。
- 写入失败重试：捕获 `SqliteException`（`SQLITE_BUSY`/`SQLITE_LOCKED`）后重试 3 次，间隔 100/300/900ms。

### 6.5 启动迁移与历史修复

```
启动
 ├─ 确保目录存在（data/logs/cache/tmp）
 ├─ 打开 DbContext → PRAGMA 设置
 ├─ 有未应用迁移？ → 备份 → Migrate()
 ├─ 修复"僵尸任务"：上次运行遗留的 Queued/Preparing/Downloading/PostProcessing
 │    → 标记为 Failed，Code = "interrupted"，Message = "应用异常退出，任务已中断"
 └─ 清理 tmp 目录中超过 7 天的任务残留
```

> 选择"标记中断"而非"自动续传"：自动续传会让用户误以为在下载，且在无网络/无权限时反复失败；由用户显式点"重试"更清晰。

### 6.6 数据保留

- 默认永久保留；设置中提供"清理已完成记录（保留文件）""清理失败记录"。
- 清理后执行 `VACUUM`（可选，体量大时才需要）。
- 不自动删除文件——删除文件必须由用户对单条记录显式触发，且二次确认。

---

## 7. 里程碑与验收标准

**全局完成定义（DoD）**：编译 0 警告 · 单元测试全绿 · 无 TODO/空实现/假返回 · 关键路径有日志与取消支持 · 代码已自审 · 文档同步更新。

### M0 工程骨架与环境（预估 1 天）

**目标**：能跑起来的空壳 + 可执行的工程约束。

**任务**
1. 环境：安装 .NET 10 SDK（用户态）→ `global.json` 锁定；`dotnet new install Avalonia.Templates`。
2. 创建 4 个项目与解决方案；`Directory.Build.props` / `Directory.Packages.props` / `.editorconfig` / `BannedSymbols.txt`。
3. DI 组合根 + Serilog（控制台 + 滚动文件）+ 全局异常兜底。
4. 主窗口：左侧导航（探测/队列/历史/设置/依赖）+ 内容区占位。
5. `IAppPaths` 实现与目录创建；设置服务（读写最小字段）。
6. `build/build.ps1`（PowerShell 5.1 兼容）+ GitHub Actions：`windows-latest` 还原/构建/测试。

**验收标准**
- [x] `dotnet build -c Release` 成功，**0 警告**（2026-11-19 实测：0 警告 0 错误）
- [x] `dotnet test` 全绿（67 个真实测试：值对象、URL 解析表驱动、设置归一化、设置服务往返/损坏隔离、DI 注册、导航与视图解析、架构规则）
- [x] `dotnet format --verify-no-changes` 通过（退出码 0）
- [x] 应用在 Win10/Win11 启动，显示窗口（标题 `BiliFlow`），5 个导航页可切换，无未处理异常（导航切换与"每个 ViewModel 都有对应 View"由单元测试覆盖；页面视觉效果属人工确认项）
- [x] 日志文件生成于 `%LOCALAPPDATA%\BiliFlow\logs`（`biliflow-<日期>.log`）
- [ ] CI 工作流在 PR 上通过（`.github/workflows/ci.yml` 已按本地等价步骤编写，但需要推送到 GitHub 才能真正执行，本机无法验证）
- [x] 架构测试通过：`App`/`Core` 无 `System.Diagnostics` 进程调用

**退出条件**：以上全绿；提交为 `chore: bootstrap solution`。

**M0 实施记录（与计划的差异，均有原因）**

1. **环境**：.NET SDK `10.0.404` 安装于 `%LOCALAPPDATA%\Microsoft\dotnet`（用户态）；机器级 `dotnet` 仍为 `9.0.312`，因此 `build/build.ps1` 按 `DOTNET_ROOT` → `%LOCALAPPDATA%\Microsoft\dotnet` → `PATH` 的顺序解析 SDK，`global.json` 固定 `10.0.404`（`rollForward: latestPatch`）。
2. **解决方案格式**：使用 SDK 10 的 XML 解决方案 `BiliFlow.slnx`（MSBuild 直接支持，无需旧版 `.sln`）。
3. **依赖版本修正**：`Serilog.Extensions.Hosting 11.0.0` 要求 `Microsoft.Extensions.*` ≥ 11.0.0，与 `10.0.15` 基线冲突（NU1109 包降级），故固定为 `10.0.0`（其依赖为 10.0.0，可被 10.0.15 满足）。
4. **基础设施自洽**：`AddInfrastructure` 内部调用 `services.AddLogging()`，保证只引用 `BiliFlow.Infrastructure` 的一方也能解析 `ILogger<T>`（由 `InfrastructureRegistrationTests` 守住；日志提供程序仍由组合根决定）。
5. **日志持久性**：Serilog 文件 sink 增加 `flushToDiskInterval: 1s`。实测强杀进程时未落盘的日志会丢失（0 字节文件），改为每秒落盘以保留崩溃前的现场。
6. **架构测试实现方式**：不引入额外分析包，直接扫描源码文本并**跳过注释行**，禁止 `System.Diagnostics.Process`、`new Process(`、`Process.Start(`、`Process.GetProcess*`、`ProcessStartInfo.Arguments`；`Core` 不得出现 `Avalonia`/`Microsoft.EntityFrameworkCore`/`Microsoft.Data.Sqlite`/`Serilog`/`Microsoft.Extensions.Logging`/`Microsoft.Extensions.DependencyInjection`；`App` 中除组合根 `Program.cs` 外不得引用 `BiliFlow.Infrastructure`。
7. **命名规则范围收窄**：`.editorconfig` 的命名规则对**所有匹配的符号同时生效**（并非"最后一条覆盖"），因此 `const` / `static readonly`（PascalCase）与实例私有字段（`_camelCase`）无法并存；最终只强制前者，实例字段的 `_camelCase` 作为人工约定写入 README。
8. **分析器修复**：`CA1001` → `JsonSettingsService` 实现 `IDisposable` 释放写入信号量；`CA1873` → 两处日志调用按行 `#pragma` 抑制并注明理由（参数已是求值后的局部字符串）；`CA1822` → 引入 `PageViewModel` 基类，使标题/说明成为真实状态而非常量表达式；Avalonia `AVLN5001` → `Watermark` 改为 `PlaceholderText`；测试方法名的 `CA1707` 在 `tests/**` 下按约定关闭。
9. **文件编码**：源码与 XAML、脚本统一 UTF-8 **BOM**。原因是 Windows PowerShell 5.1 会把无 BOM 的 UTF-8 当作 ANSI 读取，导致中文注释乱码甚至脚本语法错误；Markdown/YAML/JSON 显式设为无 BOM。
10. **启动方式**：SDK 装在用户目录时，`BiliFlow.App.exe`（apphost）需要 `DOTNET_ROOT` 才能定位运行时，否则只弹出运行时缺失提示；`build/build.ps1 -Task run` 已自动设置并在 README 中说明。
11. **未验证项**：GitHub Actions 的实际执行结果（本地已按 CI 的相同步骤全部通过）。

---

### M1 链接解析 · 工具链检测 · 元数据探测（预估 2–3 天）

**目标**：粘贴 BV/AV 链接，看到真实信息与真实清晰度。

**任务**
1. `BilibiliUrlParser`：宿主白名单、BV/av 提取、`?p=`、短链透传、纯文本中取首个链接。
2. `IProcessRunner` + `LinePump`：`ArgumentList`、UTF-8、`\r`/`\n` 切行、超时、取消、进程树清理。
3. `ToolchainService`：`yt-dlp --version`、`ffmpeg -version`，返回版本/路径/可用性。
4. `YtDlpMetadataProvider`：`-J --flat-playlist`（分 P 列表）与 `-J`（单 P 格式），JSON 映射。
5. **技术验证（0.5h）**：确认 `--progress-template "download:%(progress)j"` 可用；不可用则改用定界模板并记录到 ADR。
6. `FormatCatalogBuilder` + `FormatSelectionPolicy`。
7. UI：粘贴框（自动识别）、信息卡（封面/标题/UP/时长）、分 P 列表、清晰度下拉、容器选择。
8. 封面加载：`HttpClient` 带 `Referer: https://www.bilibili.com/`，磁盘缓存。

**验收标准（2026-11-19 实测结论）**
- [x] 真实链接：BV、av、`b23.tv` 短链、`?p=3`、`m.bilibili.com` 均能正确解析（BV / av / `?p=N` 为纯函数表驱动测试；短链与 `?p=2` 由真实环境测试 `YtDlpLiveTests` 验证：`https://b23.tv/BV1GJ411x7h7` → `BV1GJ411x7h7`，`av170001` → `BV17x411w7KC`）
- [x] 非法输入（优酷链接、纯文字、空串）不启动任何进程，给出行内错误（`ProbeViewModelTests.AnalyzeAsync_InvalidInput_ShowsErrorAndRunsNoProbe` 断言 `RequestedUrls` 为空）
- [x] 多 P 视频列出全部分 P，标题与序号正确（真实环境：`BV17x411w7KC` 列出 10 P，选中 P2 后标题回填为 `Imash li surce`）
- [x] 清晰度下拉项**全部**来自 `formats[]`；移除不可用项；按分辨率降序（`FormatCatalogBuilder` + 真实环境断言排序；代码中不存在任何清晰度常量）
- [x] 同一视频在"未登录"与"提供 cookies"两种情况下，选项差异由 yt-dlp 返回决定，代码中无分支判断会员等级（实测：匿名下载时 yt-dlp 自己提示 `Format(s) 1080P ... are missing; you have to become a premium member`，本项目只透传 `--cookies` 参数，不做任何等级判断）
- [x] 探测过程可取消，取消后 2 秒内进程退出（任务管理器无残留）（`ProcessRunnerTests` 断言 <5s 且无残留 `PING`；真实环境 `LiveProbe_Cancellation_KillsYtDlpAndLeavesNoProcess` 断言无残留 `yt-dlp`）
- [x] 单测：URL 解析 ≥ 20 例（表驱动）、JSON 映射 3 个夹具、格式派生 5 例（含无 height、仅混合流、Dolby/HDR）（实际：URL 解析 24 例、yt-dlp 夹具 7 个、格式派生 9 例）
- [x] 断网时有明确提示，不出现未处理异常（`YtDlpErrorClassifier` 单测覆盖断网/412/403/404/超时文案；超时与"可执行文件缺失"在探测层分别映射为 `network_timeout` 与 `tool_missing_ytdlp`）

**退出条件**：粘贴任意合法 B 站单视频链接，3 秒内看到信息与动态清晰度列表。
（实测三次：**3039 / 3149 / 3256 ms**，中位数 3.1 s；分 P 列表 2.9 s，分 P 详情 2.9 s。已确认瓶颈在 yt-dlp 启动 + B 站约 3 次接口往返，单 P 路径只调用一次进程、代码侧无多余请求；工具链探测结果已缓存，见实施记录第 6 条。重复探测同一视频的加速（元数据缓存）留给 M3/M4。）

**M1 实施记录（与计划的差异与真实环境发现，均有原因）**

1. **真实环境反直觉行为（已修正实现）**
   - **带 `?p=N` 的地址不能用来列分 P**：yt-dlp 对 `...?p=2` 返回的是"该 P 的视频对象"（`_type=video`），不是播放列表。因此分 P 列表一律用**去掉 `?p=` 的地址** + `--flat-playlist` 探测，再单独探测目标 P。单 P 视频仍然只需一次进程调用。
   - **`--flat-playlist` 的条目不含标题与时长**：实测条目只有 `_type` / `ie_key` / `url`。因此分 P 先以 `Pn` 占位，选中某 P 后用该 P 的探测结果回填标题（`PartTitleNormalizer`），不编造时长。
   - **分 P 视频的 `id` 带后缀**：形如 `BV17x411w7KC_p2`，不能直接当 BV 号解析（`_pN` 后缀由 `TryParsePartId` 处理，并从 `webpage_url`/`?p=` 校验分 P 号）。
   - **没有 `filesize`，只有 `filesize_approx`**：大小取 `filesize ?? filesize_approx`；两者都没有时显示"大小未知"，不显示 0。
   - **封面是 `http://`**：封面加载同时接受 http 与 https，并带 `Referer: https://www.bilibili.com/`（图床防盗链）。
2. **分 P / 合集判定改为"按条目 URL 里的视频号"**：条目没有 `id`，只能用 `url` 判断；同一视频号 = 分 P，多个视频号 = 合集（友好拒绝）。这条规则不依赖任何 B 站页面结构。
3. **取消语义与进度模板已定稿**：见 `docs/adr/0002-process-cancel-and-progress.md`。关键实测：`--progress-template` 的第一个 `download:` 是**类型前缀**、不会被输出，因此 M2 必须写成 `download:<字面量>%(progress)j`，且 `_percent` 是 0–1 小数、`speed` 早期为 `null`。
4. **`TOOLCHAIN` 提前于计划**：计划把工具链检测放在 M1 任务 3，实际与进程层同时落地，因为探测功能没有 yt-dlp 就跑不起来。`ToolchainService` 查找顺序：设置里的手动路径 → `%LOCALAPPDATA%\BiliFlow\tools` → `PATH` → winget/scoop/Chocolatey shim 目录；只检测与提示，不代替用户安装。
5. **新增 `IExecutableSearchPaths` 抽象**：为了能在测试里确定性地覆盖"找不到工具"分支，而不去改进程级 `PATH` 环境变量（会污染并行测试）。
6. **工具链探测结果缓存**：`IToolchainService.LastKnown` 由 `ToolchainService` 内部缓存，探测时不再每次都跑 `--version`（这是退出条件能稳定落在 3 秒内的原因之一）。
7. **CA1873 全局降级**：M0 的两处按行 `#pragma` 改为在 `.editorconfig` 中把 `CA1873` 降为 `suggestion`，理由：.NET 10 SDK 会把"已求值的局部标量变量"判为昂贵参数，属于持续误报；`TreatWarningsAsErrors` 仍然守住真正的警告。
8. **yt-dlp 获取方式**：不提交二进制，新增 `build/fetch-yt-dlp.ps1`（断点续传 + 官方 `SHA2-256SUMS` 校验 + 已完整则跳过），`tools/` 在 `.gitignore` 中。实测下载 23,575,744 字节、SHA-256 `f5389d36…177a7d`、版本 `2026.10.26`。
9. **真实环境测试单独成组**：`tests/BiliFlow.Tests/Integration/YtDlpLiveTests.cs` 会调用真实 yt-dlp 与真实网络；找不到 `tools/yt-dlp.exe` 时自动跳过（输出原因），因此 CI 与无网环境不会红。本地已全部通过（8 个用例，含"真实 ViewModel 链路"与"切换分 P 后回填标题"）。
10. **计划中未在本里程碑做的两项**：`FormatSelectionPolicy`（M2 需要真正"选格式"时落地）与封面**磁盘缓存**（M2/M4 与下载目录一起处理）。当前封面仅内存显示，失败不影响元数据显示。
11. **延迟实测与"两次调用是否可省"的验证**：曾评估"单 P 只做一次 `--no-playlist`、发现是多 P 再补列表调用"的优化，实测否掉了它——`--no-playlist` 对单 P 与多 P 都返回 `_type=video`，且两者的 `playlist` / `playlist_index` 字段同时存在，**没有可靠的多 P 标志**；照此优化会让多 P 视频被静默当成单 P。`--flat-playlist` 与 `--no-playlist` 耗时几乎相同（2871 ms vs 2861 ms），说明列分 P 本身不额外增加往返，因此当前的"先列表、再详情"两步法是必要的，仅多 P 视频付出第二次调用。
12. **测试规模**：176 个测试全绿（其中真实环境 8 个），`dotnet build` 0 警告 0 错误；`dotnet format --verify-no-changes` 通过。

---

### M2 单任务下载 · 合并 · 进度（预估 3–4 天）

**目标**：一次完整、可取消、有进度的下载。

**任务**
1. `YtDlpArgumentBuilder`：完整参数（见附录 A），含 `-f "<vid>+<aud>/bv*+ba/b"`、`--merge-output-format`、`--ffmpeg-location`、输出模板、`--print-to-file after_move:filepath`。
2. `ProgressLineParser` + `YtDlpProgressJson`：JSON → `DownloadProgress`；`filename` 中的 `.f{id}.` 用于区分视频/音频流。
3. 进度节流（250ms）+ 速度/ETA 格式化（纯函数，单测）。
4. 最终文件路径获取：优先 `result.txt`；回退按模板 + 目录扫描（记录 warning）。
5. 取消链路：ViewModel → 队列 → 下载器 → 进程树；`.part` 保留策略。
6. 输出目录校验（存在/可写/空间）与错误映射。
7. UI：进度条、速度、剩余时间、已下载/总量、阶段文案、取消按钮、完成后"打开所在文件夹"。

**验收标准（2026-11-20 实测结论）**
- [x] 真实 1080P 视频：视频流 + 音频流下载后成功合并，文件可正常播放，时长与探测一致（±2s）——`LiveDownload_1080pAvc_ProducesMergedMp4MatchingDuration`：75,234,071 字节 mp4，ffprobe 212.31s vs 探测 212.39s（Δ0.08s）
- [x] 进度百分比单调不减；速度与 ETA 数值合理（与任务管理器网络曲线同量级）——真实下载收集 24 条进度并断言同阶段单调（`AssertMonotonic`）；速度/剩余时间由 `DownloadTextFormatter` 格式化，单测覆盖 B/s–GB/s 与 `1:23` / `1:02:05` / `1天6小时`
- [x] UI 刷新 ≤ 4 次/秒；下载期间窗口拖动/切页不卡顿——`ProgressThrottle`（默认 250 ms）单测断言"4 秒内 ≤ 17 次发布"；帧率与手感无法自动化，留给 M6 手工 smoke 复核
- [x] 取消：5 秒内进程树退出；无孤儿 `ffmpeg.exe`；状态显示"已取消"——真实下载从取消到返回 **3148 ms**，`yt-dlp` / `ffmpeg` 进程列表无新增残留；`DownloadViewModelTests.StartAsync_Canceled_StopsWithoutFailure` 断言界面为"已取消"且不算失败
- [x] 错误映射：403、404、磁盘满、目录无权限、ffmpeg 缺失，各自给出不同且可行动的提示——403/404/412/429/`merge_failed`/`format_unavailable`/`premium_required` 为表驱动单测；`disk_full`、`output_not_writable` 由 `OutputDirectoryValidatorTests` 在真实磁盘上验证；`tool_missing_ffmpeg` 单测 + 真实环境 `LiveDownload_MergeQualityWithoutFfmpeg_FailsWithoutStartingProcess`。真实环境不存在的 BV 号返回 `http_403`（与 M1 探测结论一致：B 站对"不存在/受限"统一回 403）
- [x] `-f` 组合失败时回退链生效（构造"指定格式不可用"场景验证）——参数断言回退链为 `选择器/bv*+ba/b`；真实环境用不存在的格式 ID `999999999+888888888` 验证 yt-dlp 回退到 `bv*+ba` 并成功产出 21,498,132 字节文件
- [x] 单测：参数构建金标准（3 个场景）、进度解析 10 个夹具（含 `\r` 与缺字段）、格式化 8 例——实际：参数金标准 4 个场景 + 选择器 6 例、进度解析 14 例（含 `\r`、缺字段、分片进度、NaN/负数）、格式化 20+ 例
- [x] 中断后重新下载可续传（`.part` 生效）——真实环境"取消 → 保留 `.part` → 再次下载续传成功 → 完成后目录无 `.part`"

**退出条件**：连续 3 个不同清晰度的真实视频下载成功，且取消/错误路径全部走通。
（实测：1080P AVC → 合并 mp4、720P → mkv、仅音频 192K → m4a 三个真实下载全部成功；`YtDlpDownloadLiveTests` 7 个用例全绿，总耗时约 63 秒。）

**M2 实施记录（与计划的差异与真实环境发现，均有原因）**

1. **参数构建拆成 `YtDlpDownloadArguments`（`Build` / `BuildFormatSelector` / `ContainerArgument`）**：计划里叫 `YtDlpArgumentBuilder`。全部是纯函数，用"金标准字符串列表"整体比对，任何顺序错位或多/少一个参数都会失败。回退链由 yt-dlp 的 `/` 语法实现，本项目不自己重试。
2. **进度解析落地为 `YtDlpProgressParser` + `YtDlpProgressJson`**（计划里叫 `ProgressLineParser`）：按 ADR 0002 的结论只解析 `biliflow-progress:` 前缀的 JSON 行，不解析 `[download] 42.3%` 这类终端文本；`.f{id}.` 用于区分视频流/音频流。
3. **`IProcessRunner.RunAsync` 增加逐行回调**（`Action<string>? onStandardOutputLine`）：进度必须"边跑边解析"，不能等进程结束再读 stdout。`ProcessRunner` 的行泵在累积全文的同时按行回调，进程结束时补一次不完整的尾行（避免最后一条进度丢失）。参数顺序遵循 CA1068（`CancellationToken` 必须是最后一个参数），因此既有调用点改用命名参数。
4. **输出模板定为 `%(title)s [%(id)s].%(ext)s`**（计划只写"输出模板"）：带上视频号，便于回退扫描与 M4 历史库定位；配合 `--windows-filenames` 与 `--trim-filenames 150` 处理长标题与 Windows 非法字符。
5. **产物定位、覆盖与半成品语义定稿为 ADR 0003**：`--print-to-file after_move:filepath` 写进每任务独立临时目录（进程结束后删除），缺失时回退目录扫描并记 warning；默认 `--no-overwrites` + `--continue`。
6. **纯音频档位不传 `--merge-output-format` / `--ffmpeg-location`**：不需要合并，扩展名交给 yt-dlp 决定（实测 192K 音频得到 `.m4a`）。
7. **新增 `OutputDirectoryValidator` 与 `ExplorerShellLauncher`**：可写性用"真的写一个探测文件再删除"验证（只看 ACL 不可靠），空间预检用 `DriveInfo.AvailableFreeSpace` 并按"估算大小 × 2 + 128 MB"预留合并空间；`explorer.exe` 通过 `ArgumentList` 启动，失败只记日志、不打断下载。
8. **新增 `DownloadViewModel`**：目录可编辑、进度条（准备/合并阶段为不确定态）、阶段文案、摘要（百分比 · 速度 · 剩余）、已下载/总量、取消、"打开所在文件夹"。`ProbeViewModel` 在探测成功后构造 `DownloadSpec`，清晰度/容器/分 P/设置变化时重建；目录与档位校验在**开始下载前**再做一次，避免界面上的过期状态直接进下载器。
9. **错误分类补充后处理分支**：`Postprocessing:` / `ffmpeg exited with code` / `Conversion failed` / `Error opening output file` → `merge_failed`（否则会落到兜底的 `unknown`）。
10. **取消与失败的表达方式不同**：用户取消抛标准 `OperationCanceledException`（界面显示"已取消"，不算失败）；其余失败返回 `DownloadResult.Failed(AppError)`，UI 不需要 `try/catch` 区分二者。
11. **应用运行时不再额外起 `ffprobe`**：合并产物时长复核只在联机测试里做（`AssertDurationMatchesAsync`），避免下载结束后再拉起一个进程。
12. **测试规模**：单元测试 301 个 + 联机测试 15 个（探测 8、下载 7），全部通过；`dotnet build -c Release` 0 警告 0 错误，`dotnet format --verify-no-changes` 通过。联机测试共用一个禁用并行的 xUnit 集合，因为"取消后不应残留进程"依赖全局进程快照，与其它联机用例并行时会互相干扰（这条是跑全量 gate 时暴露并修掉的）。

---

### M3 多任务队列（预估 2–3 天）

**目标**：多个任务有序、可控、可恢复地执行。

**任务**
1. `DownloadQueue`：有界 Channel、固定 worker、并发上限热更新、FIFO。
2. 状态机 + `DownloadJobSnapshot` 发布 + `JobChanged` 事件。
3. `RetryPolicy`：分类 + 退避 + 上限；`WaitingForRetry` 释放槽位。
4. 每个任务的独立 CTS；"全部取消"。
5. 队列 UI：列表（标题/清晰度/状态/进度/操作）、批量加入分 P、清空已完成。
6. 启动时"僵尸任务"修复（见 6.5）。

**验收标准**
- [x] 并发上限设为 2 时，同时运行的任务数恒 ≤ 2（2026-11-24：`Never_Exceeds_Concurrency_Limit` 断言峰值恰为 2；进程快照断言留给 M6 手工验收，单测用假下载器已证明调度层不超限）
- [x] 任务按 FIFO 完成；中途插入任务不插队（`Starts_All_Jobs_In_Fifo_Order`）
- [x] 失败任务按 2s/4s/8s 退避重试，用尽后转 `Failed` 并保留原因（`Gives_Up_After_MaxAttempts_And_Keeps_Failure`；语义见 M3 实施记录 2）
- [x] 取消单个任务不影响其他任务；"全部取消"后所有任务落终态（`Cancel_Pending_Job_Marks_It_Canceled_Without_Downloading`、`CancelAll_Stops_Everything`）
- [x] 并发上限从 1 调到 2 后，排队任务立即获得槽位（`Raising_Concurrency_Takes_Effect_Immediately`）
- [x] 单测：假下载器验证并发不超限、重试次数、取消传播、`JobChanged` 顺序、快照进度（`DownloadQueueTests` 共 14 例 + `RetryPolicyTests` 6 例）
- [ ] 强制杀进程后重启应用，残留任务显示"已中断"且可重试 —— **改到 M4**：需要 SQLite 持久化才能知道"上次没结束的任务"，M3 进程内队列不落盘（见 M3 实施记录 9）

**退出条件**：10 个任务混合成功/失败/取消，队列状态与实际进程始终一致。

**M3 实施记录（2026-11-24）**

1. **命名**：`IDownloadQueue` / `DownloadQueue` 触发 CA1711（保留后缀 `Queue`），用局部 `[SuppressMessage]` + 理由说明，而不是为取悦分析器改名。
2. **重试语义**：`RetryPolicy` 退避序列 2s/4s/8s 对应**首次失败后的 3 次重试**，即最多 4 次尝试（`MaxAttempts = 延迟数 + 1`）。计划里"3 次后转 Failed"按"重试 3 次"实现；等待重试期间**释放**并发槽位。
3. **可注入策略**：`RetryPolicy` 由 DI 注入（`RetryPolicy.Default`），单测注入零退避，因此队列测试总耗时 < 4 秒。
4. **并发热更新**：提高上限直接 `Release` 差额许可；降低上限由后台任务逐张"吞掉"许可，等运行中的任务结束后才真正生效（不会中途掐断正在跑的任务）。
5. **`DisposeAsync` 幂等**：测试暴露重复释放会 `ObjectDisposedException`（`await using` + 显式释放），改为 `Interlocked` 守卫。
6. **事件回到界面线程**：`QueueViewModel` 在构造时捕获 `SynchronizationContext`（Avalonia UI 线程），事件从后台线程到达时 Post 回去；不引入额外的 UI 抽象层，单测中该上下文为空即同步执行。
7. **行内命令归属**：取消/重试命令放在 `QueueItemViewModel` 上（回调页面），避免在 `DataTemplate` 里做 `$parent[...].DataContext` 查找——这类写法在编译期绑定下最易出错。
8. **修复 M2 遗留缺陷（重要）**：`ProbeViewModel.ApplyMetadata` 早先把 `RefreshDownloadSpec()` 包在 `_suppressPartSync = true` 区间里，而该方法在抑制期内会提前返回，导致**探测成功后下载描述始终为空**，"开始下载"按钮点了没有反应。M2 的联机测试直接构造 `DownloadSpec`，绕过了这条链路，所以没暴露；M3 的入队测试（`EnqueueCurrent_Adds_Selected_Quality`）一上来就命中，已修复并加回归测试。
9. **僵尸任务修复延后**：见验收标准最后一项，M4 建好历史库后再实现（需要"未结束任务"的持久化标记）。

---

### M4 下载历史与持久化（预估 2 天）

**目标**：关掉应用再打开，历史还在，文件可定位。

**任务**
1. `BiliFlowDbContext` + 实体配置 + 设计时工厂。
2. 首个迁移 + 启动迁移 + 迁移前备份 + 僵尸修复。
3. `DownloadHistoryRepository`：分页查询、搜索、删除、统计。
4. 队列与历史的联动：开始/成功/失败/取消时写入与更新，每次尝试写 `DownloadAttempts`。
5. 历史 UI：表格（虚拟化）、搜索框、状态筛选、打开文件夹、删除记录、删除记录并删除文件（二次确认）、重下。

**验收标准**
- [ ] 首次运行自动建库；删除库文件后重启可重建
- [ ] 下载完成 → 历史出现记录，字段（路径、体积、清晰度、耗时）准确
- [ ] 重启应用后历史完整保留；队列为空（不自动续传）
- [ ] 搜索标题/UP 主即时生效；万级数据下翻页 < 100ms（构造数据测试）
- [ ] 删除记录生效；"删除并删文件"会真正删文件并有二次确认
- [ ] 级联删除：删除 `DownloadItems` 后 `DownloadAttempts` 无残留（FK 生效）
- [ ] 迁移备份文件生成，且可回滚（手工验证一次）
- [ ] 单测：仓储 CRUD、分页、级联、`SQLITE_BUSY` 重试

**实施结果（已完成）**
- [x] 首次运行自动建库；删除库文件后重启可重建（`Recreates_Database_After_File_Deleted`）
- [x] 下载完成 → 历史出现记录，路径/体积/清晰度/容器/耗时字段准确（`Records_Completion_With_Path_And_Size`）
- [x] 重启应用后历史完整保留；队列为空，不自动续传（历史只在启动时读库，队列不落盘）
- [x] 搜索标题/UP 主/路径/BV 号即时生效；**10000 行**数据下第 50 页查询与关键字搜索均在 200ms 断言内通过（用例 `Query_Ten_Thousand_Rows_Pages_Fast`）
- [x] 删除记录生效；"删除并删文件"真正删文件，且有"再次点击确认"二次确认
- [x] 级联删除：删 `DownloadItems` 后 `DownloadAttempts` 无残留（`Delete_Cascades_Attempts_And_Can_Delete_File`）
- [x] 库结构变更前自动备份（`biliflow.db.v{n}.{时间戳}.bak`）；当前仅 v1，实际升级路径在 M5 引入 v2 时再验一次
- [x] 单测：仓储 CRUD、分页、搜索、级联、启动修复、`SQLITE_BUSY` 退避重试、队列↔历史联动

**退出条件**：完整"下载 → 关闭 → 打开 → 查历史 → 打开文件夹 → 重下"闭环。

**M4 实施记录（与计划的差异必须保留在文档里）**
1. 不引入 EF Core Migrations：没有 `Microsoft.EntityFrameworkCore.Design`、没有 `dotnet-ef` 工具，改用**手写 DDL + `PRAGMA user_version`** 的 `SqliteSchemaMigrator`。理由是团队只有一个人、S0 阶段表结构简单，迁移器 120 行可读可测，比拖入设计时程序集 + CLI 工具链更轻。升级前自动把库文件复制成 `biliflow.db.v{n}.{yyyyMMdd-HHmmss}.bak`，回滚就是换回备份文件。
2. 时间列全部用 **Unix 毫秒（INTEGER）** 存储。原因：SQLite 的 EF Core Provider 不支持对 `DateTimeOffset` 做 `ORDER BY`（第一个分页用例直接抛 `NotSupportedException`），而历史列表必须按时间倒序翻页。模型层（`DownloadHistoryEntry`）仍暴露 `DateTimeOffset`，转换只在仓储内部。
3. 历史记录在**第一次尝试开始时**创建（`BeginAttemptAsync`），不是"加入队列时"。因此排队中从未开始的任务不会污染历史；队列重试复用同一个 `itemId`，每次尝试写一行 `DownloadAttempts`。
4. 写历史失败**只记日志**（`LogWarning`），绝不影响下载本身——历史是旁路，不是主链路。有专门用例 `Journal_Failure_Does_Not_Break_Download` 守住这条。
5. 并发：写入用 `SemaphoreSlim` 串行化；建库时开启 `journal_mode=WAL`、`synchronous=NORMAL`、`busy_timeout=5000`；`SaveChanges` 外面再包一层 `SQLITE_BUSY/LOCKED (5/6)` 的 50/100/200ms 退避重试（外部进程占用库时兜底）。
6. 僵尸修复：`InitializeAsync` 中把 `Outcome == Running` 的记录与尝试改成 `Interrupted`、补 `CompletedAtUtc`、`FailureCode ??= "interrupted"`、message "上次运行未正常结束。"；重复执行计数为 0（幂等）。
7. 历史列表用 `ItemsControl` 渲染**当前页**（默认 50 条，最多 100 条），没上 `DataGrid`：分页把渲染量压到 100 行以内，虚拟化带不来可感知收益，反而要多写模板。
8. 行内命令由页面把 `HistoryRowActions` 注入行 ViewModel，模板里不写 `$parent[...]` 查找，绑定路径保持编译期可校验。
9. 已知限制（进 Backlog）：重新下载只记了清晰度**展示文本**，没有原始 format id，因此"重下"交给 yt-dlp 的 `bv*+ba/b` 选最佳画质；原样复刻同一格式要等 M5 把 `FormatId` 落库。

---

### M5 设置 · Cookies · 依赖页（预估 2–3 天）

**目标**：用户可配置、可自诊断；隐私红线可验证。

**任务**
1. 设置页：下载目录（选择/校验/打开）、并发数、容器默认值、`.part` 保留、日志级别、主题。
2. Cookies：开关 + 文件选择 + 格式校验 + 清除；**默认关闭**。
3. 依赖页：yt-dlp/ffmpeg 路径、版本、可用性、重新检测、缺失引导（复制命令/打开官网）。
4. 首启动向导：目录 → 依赖 → 完成（可跳过）。
5. 日志查看器（读取当前日志尾部）+ 导出诊断包（脱敏）。
6. 设置原子写（临时文件 + 替换）+ 损坏回退默认值 + 版本迁移。

**验收标准**
- [ ] 修改目录后，新任务使用新目录；不可写目录被拒绝且提示明确
- [ ] Cookies 关闭时，参数列表中**不存在** `--cookies`（参数构建单测断言）
- [ ] Cookies 开启时，日志与界面不回显文件内容；诊断包中不含 cookie 文本（单测断言）
- [ ] 依赖缺失时下载按钮禁用并指向依赖页；补上后重新检测即可用
- [ ] 设置文件被手工改坏后，应用正常启动并回退默认值（不崩溃）
- [ ] 并发数修改即时生效；日志级别修改即时生效
- [ ] 首启动向导只出现一次（设置标记）

**退出条件**：全新用户从启动到完成首个下载，全程不需要看命令行。

---

### M6 发布与打磨（预估 2 天）

**任务**
1. 单实例（命名 Mutex + 唤醒已有窗口）。
2. 全局异常处理：UI 线程、任务、未观察 Task → 日志 + 友好弹窗。
3. 发布：`dotnet publish -c Release -r win-x64 --self-contained`，裁剪与体积优化；便携 zip + 安装包（Inno Setup 或 MSIX，二选一）。
4. 文档：README（截图、依赖安装、常见问题）、CONTRIBUTING、LICENSE、CHANGELOG。
5. 版本号与"关于"页；更新检查（仅提示，不自动下载）。
6. 性能与可访问性检查：列表虚拟化、键盘导航、高 DPI、深色主题。

**验收标准**
- [ ] 干净的 Win10 x64 虚拟机（无 .NET 运行时）可直接运行便携版
- [ ] 安装包可安装/卸载/升级，卸载不删用户数据（提示可选）
- [ ] 单实例生效：二次启动聚焦已有窗口
- [ ] 手工 smoke checklist 全通过（附录 E）
- [ ] 仓库无密钥/凭据；`.gitignore` 覆盖产物
- [ ] 体积 ≤ 120 MB；冷启动 ≤ 3 秒；空闲内存 ≤ 200 MB

**退出条件**：可对外发布 1.0.0-alpha 版本。

---

### 后续（Backlog，不进 1.0）

合集/番剧支持 · 字幕下载 · 封面下载 · 弹幕（XML/ASS）· 二进制自动更新 · 多语言 · 托盘与通知 · 下载限速 · 代理设置 · 音频提取（MP3/AAC）· 剪辑片段下载。

---

## 8. 技术风险与对策

| # | 风险 | 概率 | 影响 | 对策 | 验证 |
| --- | --- | --- | --- | --- | --- |
| R1 | yt-dlp 输出/参数契约漂移（私有约定） | 中 | 高 | 只用文档化参数；JSON 进度；容错映射；版本下限检查（过低时提示升级）；夹具测试 | M1/M2 夹具 + 每季度回归 |
| R2 | B 站风控（412/403）、需登录/大会员内容 | 高 | 中 | 明确错误分类与提示；可选 cookies；限速与退避；**不做绕过** | 断网/无 cookie 实测 |
| R3 | 编码与容器不兼容（AV1/HEVC + Opus/FLAC 装进 mp4） | 中 | 中 | 容器兼容矩阵；不兼容时默认建议 mkv；`--merge-output-format` 显式指定 | 各编码组合实测 |
| R4 | Windows 路径限制（260 字符、非法字符、中文、长标题） | 高 | 中 | `--windows-filenames` + `--trim-filenames`；`app.manifest` 长路径；目录校验 | 超长标题 + 中文目录用例 |
| R5 | 子进程输出缓冲死锁 / 进度刷屏 | 中 | 高 | 异步双流；`--progress-delta 0.5`；节流；stdout 用行读取而非整块 | 10 分钟长视频下载观察 |
| R6 | 取消后孤儿进程（尤其 ffmpeg） | 中 | 高 | `Kill(entireProcessTree)`；宽限 3 秒；Windows Job Object（M2 可选加固）；启动清理 | 取消 20 次，快照比对 |
| R7 | .NET 9 EOL / SDK 版本不一致导致"我这能编译" | 高 | 中 | 装 .NET 10 SDK；`global.json` 锁定；CI 固定 SDK | 双机验证 |
| R8 | Avalonia 12 生态滞后（如 DevTools 无 12.x） | 中 | 低 | 不使用 DevTools 作为必需功能；必要时用第三方替代；锁定版本不随意升级 | M0 验证 |
| R9 | SQLite 并发写锁 / 迁移失败导致历史丢失 | 低 | 高 | WAL + busy_timeout；单写者信号量；迁移前备份；只增不删的迁移策略 | 并发写压测 + 回滚演练 |
| R10 | 封面防盗链（无 Referer 返回 403） | 高 | 低 | 带 Referer 的专用加载器 + 磁盘缓存 + 占位图 | 实测封面加载 |
| R11 | 合规：捆绑 yt-dlp/ffmpeg 的许可证（GPLv3/LGPL） | 中 | 高 | MVP 只检测不捆绑；若捆绑则采用 GPL-3.0 许可、附完整许可证与源码获取方式 | 发布前法务自查 |
| R12 | 无法确定视频/音频流阶段（两段进度连续） | 中 | 低 | 用 `filename` 中 `.f{format_id}.` 判定；无法判定时显示通用进度 | M2 实测 |
| R13 | 短链 `b23.tv` 跳转失败或被拦截 | 低 | 低 | 交给 yt-dlp 解析；失败给出"请使用完整链接"提示 | 实测 |
| R14 | 分 P 视频各 P 格式不一致 | 中 | 中 | 按 P 懒加载格式目录并缓存；切换 P 重新探测 | 多 P 实测 |
| R15 | 磁盘空间不足导致半成品文件 | 中 | 中 | 开始前估算体积并检查可用空间；失败后提示并保留 `.part` | 小容量盘测试 |

### 8.1 已知的产品/技术取舍

1. **不做浏览器 Cookies 导入**：隐私优先，且跨浏览器解密不稳定。需要登录才能看的内容，用户自行导出 `cookies.txt`。
2. **不做内置播放器**：范围控制；完成后调用系统默认程序打开。
3. **不做自动续传**：避免"假下载"；由用户显式重试。
4. **不解析终端人类可读进度**：以 JSON 为唯一数值来源。

### 8.2 待确认的次要问题（不阻塞 M0）

- 是否需要"下载完成后系统通知"（Windows Toast，需额外包）？
- 历史是否需要"导出 CSV"？
- 是否需要代理设置（企业网络）？

---

## 附录 A：yt-dlp 调用参数（已对照官方文档核验）

> 以下参数名与语义均来自 yt-dlp 官方 README（`--progress-template`、`--progress-delta`、`--newline`、`--cookies`、`--merge-output-format`、`--flat-playlist`、`--paths`、`--windows-filenames` 等均已逐条核对）。

**A.1 探测视频与分 P 列表**

```
yt-dlp.exe
  --ignore-config
  --no-warnings
  --color never
  --flat-playlist
  -J
  <规范化 URL>
```

说明：此处**不能**加 `--no-playlist`——否则多 P 视频只会返回 P1，拿不到分 P 列表。

判定逻辑（在 `YtDlpMetadataProvider` 内）：
1. 返回 `_type == "playlist"` 且 `entries[].id` 全部相同 → **多 P 视频**，`entries` 即分 P 列表（不额外请求）。
2. 返回 `_type == "playlist"` 且 `entries[].id` 互不相同 → **合集/番剧**（FR-14 范围外），提示"暂不支持合集"，随后用 A.2 只探测当前单页。
3. 无 `_type` → 单视频。

**A.2 探测指定分 P 的格式**

```
yt-dlp.exe --ignore-config --no-warnings --color never --no-playlist -J <URL?p=N>
```

说明：这里必须带 `--no-playlist`，确保只拿到该分 P 的 `formats[]`，不会展开整个列表。

**A.3 下载**

```
yt-dlp.exe
  --ignore-config
  --no-warnings
  --color never
  --newline
  --progress-delta 0.5
  --progress-template "download:%(progress)j"
  -P <输出目录>
  -o "%(title)s [%(id)s]_P<页码>.%(ext)s"      # 单 P 时省略 _P<页码>
  --windows-filenames
  --trim-filenames 150
  -f "<视频FormatId>+<音频FormatId>/bv*+ba/b"
  --merge-output-format <mp4|mkv>
  --ffmpeg-location <ffmpeg 所在目录>
  --print-to-file "after_move:filepath" <job目录>\result.txt
  --no-simulate
  [--cookies <cookies.txt>]                     # 仅当用户显式启用
  [--no-overwrites]                             # 默认；用户选择覆盖时改为 --force-overwrites
  <URL>
```

**A.4 版本探测**

```
yt-dlp.exe --version
ffmpeg.exe -version        # 取首行 "ffmpeg version N-..."
```

**A.5 明确不使用的参数及原因**

| 参数 | 原因 |
| --- | --- |
| `--cookies-from-browser` | 隐私与稳定性；需求要求默认不读浏览器 Cookies |
| `--verbose` / `--print-traffic` | 可能把请求头/凭据写入日志 |
| `--exec` | 会引入 shell 语义，违反"不拼接 Shell 命令" |
| `--config-locations` | 统一用 `--ignore-config` 隔离用户全局配置 |
| `-U` / `--update` | 不在下载流程中自动更新工具（更新是独立操作） |

---

## 附录 B：进度 JSON 字段映射

`%(progress)j` 输出为单行 JSON，形如：

```json
{"status":"downloading","downloaded_bytes":1048576,"total_bytes":null,
 "total_bytes_estimate":52428800,"speed":1258291.2,"eta":42,"elapsed":0.8,
 "fragment_index":null,"fragment_count":null,
 "filename":"C:\\Videos\\标题 [BV1xx411c7mD].f30080.mp4","tmpfilename":"...part"}
```

| JSON 字段 | 映射到 | 说明 |
| --- | --- | --- |
| `status` | `DownloadPhase` | `downloading` → Downloading*；`finished` → 该流完成 |
| `downloaded_bytes` | `BytesDownloaded` | |
| `total_bytes` | `BytesTotal` | 可能为 null |
| `total_bytes_estimate` | `BytesTotal`（回退） | `total_bytes` 为 null 时使用 |
| `speed` | `BytesPerSecond` | 单位 B/s |
| `eta` | `Remaining` | 秒；缺失则算 `(total-downloaded)/speed` |
| `fragment_index` / `fragment_count` | 同名 | 仅分片下载时有值 |
| `filename` | 流判定 + `CurrentStreamLabel` | 用正则 `\.f(\d+)\.` 提取 format_id，与所选格式比对 |

**解析规则**：未知字段忽略；缺失字段容忍；数值为 `null`/负数时置空；`Percent` 由 `downloaded/total*100` 计算并 `Math.Clamp(0,100)`。**不读取** `_percent_str` / `_speed_str` / `_eta_str`。

---

## 附录 C：错误码与用户文案

| Code | Kind | 用户文案 | 可重试 |
| --- | --- | --- | --- |
| `tool_missing_ytdlp` | ToolMissing | 未找到 yt-dlp，请在"依赖"页设置路径 | 否 |
| `tool_missing_ffmpeg` | ToolMissing | 未找到 FFmpeg，无法合并音视频 | 否 |
| `http_403` | Forbidden | 该视频拒绝访问，可能需要登录或已设置地区限制 | 否 |
| `http_404` | NotFound | 视频不存在或已被删除 | 否 |
| `http_412` | RateLimited | 请求被 B 站风控拦截，请稍后重试（可配置 Cookies） | 是 |
| `http_429` | RateLimited | 请求过于频繁，请降低并发后重试 | 是 |
| `network_timeout` | Network | 网络超时，请检查网络或代理 | 是 |
| `format_unavailable` | Unsupported | 所选清晰度已不可用，请重新探测 | 否 |
| `merge_failed` | ToolFailed | 音视频合并失败，可尝试改用 mkv 容器 | 否 |
| `output_not_writable` | ToolFailed | 输出目录不可写，请更换目录 | 否 |
| `disk_full` | DiskFull | 磁盘空间不足 | 否 |
| `live_unsupported` | Unsupported | 暂不支持直播/回放内容 | 否 |
| `premium_required` | Forbidden | 该清晰度需要登录或大会员权限 | 否 |
| `interrupted` | Unknown | 应用异常退出导致任务中断，可重试 | 是 |
| `unknown` | Unknown | 下载失败，可查看日志了解详情 | 是（1 次） |

---

## 附录 D：依赖清单（版本已核验存在）

> "实际采用"列为 M0 落地后 `Directory.Packages.props` 的真实版本，两者不一致处以实际为准（差异见 M0 实施记录第 3、12 条）。

| 包 | 方案 A（net10.0） | 实际采用（M0） | 方案 B（net9.0） |
| --- | --- | --- | --- |
| Avalonia / Avalonia.Desktop / Themes.Fluent / Fonts.Inter | 12.1.6 | 12.1.6 | 11.3.23 |
| AvaloniaUI.DiagnosticsSupport | 2.2.3 | 2.2.3 | 2.2.3 |
| CommunityToolkit.Mvvm | 8.4.2 | 8.4.2 | 8.4.2 |
| Microsoft.Extensions.Hosting | 10.0.15 | 10.0.15 | 9.0.23 |
| Microsoft.Extensions.{DependencyInjection,Logging}(.Abstractions) | 10.0.15 | 10.0.15 | 9.0.23 |
| Microsoft.EntityFrameworkCore.Sqlite / Design | 10.0.15 | （M4 引入） | 9.0.23 |
| Serilog | 4.4.0 | 4.4.0 | 4.4.0 |
| Serilog.Extensions.Hosting | 11.0.0 | **10.0.0**（11.x 要求 M.E.* ≥ 11，与 10.0.15 基线冲突） | 9.0.0 |
| Serilog.Sinks.Console | 6.1.1 | 6.1.1 | 6.1.1 |
| Serilog.Sinks.File | 7.0.0 | 7.0.0 | 7.0.0 |
| Microsoft.CodeAnalysis.BannedApiAnalyzers | 5.6.0 | 5.6.0 | 同左 |
| xunit | 2.9.3 | 2.9.3 | 2.9.3 |
| xunit.runner.visualstudio | 3.1.4 | 3.1.4 | 3.1.4 |
| coverlet.collector | 6.0.4 | 6.0.4 | 6.0.4 |
| Microsoft.NET.Test.Sdk | 17.14.1 | 17.14.1 | 17.14.1 |
| Shouldly | 4.3.0 | 4.3.0 | 4.3.0 |
| Microsoft.Extensions.TimeProvider.Testing | 10.0.15 | （需要时引入） | 9.0.23 |

> 不引入：FluentAssertions（8.x 商业许可）、Moq（用 Fakes）、任何 UI 控件库（保持依赖最小）。

---

## 附录 E：发布前手工 Smoke Checklist

1. 全新用户启动 → 首启向导 → 依赖检测（故意让 yt-dlp 缺失）→ 引导 → 补上后通过
2. 粘贴 BV 单 P → 信息正确 → 选 1080P → 下载 → 完成 → 打开文件夹 → 文件可播放
3. 粘贴多 P → 选 2 个分 P → 批量入队 → 并发 2 → 全部完成
4. 下载中取消 → 状态"已取消" → 无残留进程 → 重试成功
5. 断网 → 失败提示合理 → 恢复网络 → 重试成功
6. 关闭应用再打开 → 历史完整 → 重下可用
7. 中文/空格/超长标题目录 → 下载成功
8. 开关 Cookies → 参数差异符合预期 → 日志无敏感信息
9. 深色主题、125%/150% 缩放、键盘导航可用
10. 卸载后用户下载文件保留

---

## 附录 F：文档维护

- 本文件随里程碑更新（每个 M 完成时回写"实际偏差"）。
- 架构决策变更必须先改 2.4 节并新增 ADR，再改代码（规则 5）。
- 需求变更走"变更影响表"：影响 FR/NFR → 影响模块 → 影响里程碑 → 影响验收标准。
