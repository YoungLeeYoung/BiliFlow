# BiliFlow

简体中文 · [English](README.en.md)

BiliFlow 是一个开源的 Windows 桌面 B 站视频下载管理器：粘贴 BV/AV 链接 → 读取真实可用的清晰度与编码 → 选择后自动调用 [yt-dlp](https://github.com/yt-dlp/yt-dlp) 下载、FFmpeg 合流 → 队列 / 实时进度 / 历史记录全流程可视。

本项目使用 [yt-dlp 原仓库](https://github.com/yt-dlp/yt-dlp) 提供的视频解析与下载工具。可从 [yt-dlp 官方发布页](https://github.com/yt-dlp/yt-dlp/releases) 下载最新版本。

> 仅用于下载你**有权保存**的内容（自己的作品、已获授权或平台允许离线保存的内容）。项目不包含任何 DRM 绕过能力。

## 当前状态

| 里程碑 | 内容 | 状态 |
| --- | --- | --- |
| M0 | 解决方案骨架、分层约束、设置持久化、日志、CI | ✅ 已完成 |
| M1 | 链接解析（含 b23 短链）、yt-dlp 元数据探测、清晰度/编码枚举 | ✅ 已完成 |
| M2 | 下载、合流、进度/速度/ETA、取消与续传 | ✅ 已完成 |
| M3 | 下载队列与并发控制 | ✅ 已完成 |
| M4 | 下载历史（SQLite 持久化、搜索/筛选/删除/重下） | ✅ 已完成 |
| M4.5 | 单项与批量统一入队、活动任务去重、分 P 格式匹配 | ✅ 已实现 |
| M5 | 设置、Cookies、组件检测与本地修复、偏好备份 | ✅ 已实现 |
| M6 | 三页导航、多行链接预览、分 P 多选、画质预设 | ✅ 已实现 |
| M7 | 队列恢复、暂停继续、优先执行、单任务限速、托盘与应用内通知 | ✅已实现 |
| M8 | MP3 / M4A、字幕、封面、弹幕 XML、文件名模板、合集和系列 | ✅已实现 |
| M9 | 首次使用引导、自动补齐下载组件、Windows 单实例唤回、安装包构建 | 已实现 |
| M10 | 区分发布包、软件与组件更新 | 已实现 |

## 下载哪个版本？

前往 [Releases](https://github.com/YoungLeeYoung/BiliFlow/releases)，只选一个 Windows x64 文件。

| 适合谁 | 文件名结尾 | 使用方式 |
| --- | --- | --- |
| 日常使用（推荐） | `-Setup.exe` | 双击安装，从开始菜单启动 |
| 不想安装 | `-Portable.zip` | 解压全部文件，运行 `BiliFlow.App.exe` |

两版都包含 .NET，共用当前用户的设置和历史。首次启动需联网自动获取组件。旧版没有 Portable 标记的 Windows ZIP 也是免安装版。无需下载 .sha256 或 Source code。

### 自动更新（M10 起）

- 安装版和免安装版启动时自动检查 GitHub 并下载对应更新。稳定版仅跟踪稳定版，测试版也会接收更新的预发布版。请在设置中点击“退出并更新软件”。安装版进入安装向导，免安装版在原目录旁解压并启动新版，保留旧目录，请改用新版入口。
- 自动更新仅管理程序下载的 yt-dlp、FFmpeg 和 ffprobe。自定义路径、外部文件及已被手动替换的组件会跳过。队列忙时请暂停任务或等任务结束后再试。
- 可在设置中分别关闭两项启动更新并保存。“检查并更新全部”会立即检查软件和更新组件。网络中断、GitHub 限流或缺少 SHA-256 时可稍后重试。旧版本请手动升级一次。

### 媒体下载

在“新建下载”选择 MP3 或 M4A 可保存音频。优先使用独立音轨，只有混合流时会先下载视频再提取音频。请将 ffprobe.exe 与 ffmpeg.exe 放在同一目录。切换格式不需要重新联网解析。

- 字幕、封面和弹幕 XML 可分别勾选，按视频源实际提供的内容保存在媒体文件旁。字幕保留源格式，不自动翻译或嵌入。
- 展开“自定义文件名”，例如输入 `{uploader} - {title} - P{page} - {partTitle}`。还支持 `{quality}`。分 P 序号至少三位，程序自动附加视频号、分 P 标识与扩展名。模板只控制文件名，不创建子目录。
- 支持 UP 主空间中的 `https://space.bilibili.com/用户号/lists/列表号?type=season` 和 `type=series`。合集初始不勾选。列表未返回标题时显示序号和 BV 号，添加时才逐项解析。合集内的多 P 视频默认取链接所指分集或首集，下载其余分集请单独解析该视频。
- 未完成任务会保留上述选择。历史记录重新下载会沿用输出格式，文件名模板和附属文件需在新建下载页重新选择。

### 下载管理与偏好

- **新建下载**支持视频链接、BV / av 号或每行一个链接。多行解析后可以勾选再下载，每行只处理指定分集。单个多 P 视频可预览分集，也可勾选多集一起添加。批量按各集实际格式匹配，无法精确匹配时可能改用其他清晰度或编码。停止添加不会取消已入队的任务。
- **下载管理**包含当前任务和历史记录。所有下载共用 FIFO 调度与并发上限。同一视频、分集和目录的活动任务互斥，避免并发写入同一文件。未完成的任务单独保存在 `%LOCALAPPDATA%\BiliFlow\data\queue\`。重新启动后进入下载管理，恢复的任务处于暂停状态。点击“继续”或“全部继续”才会联网。恢复使用当前 Cookies 设置，不保存 Cookies 路径。暂停保留分片，具体能否续传取决于视频源。为避免误删其他分集的文件，多 P 任务取消后也保留分片。
- **下一个下载**将等待中的任务移到队首，当前下载照常进行。单任务限速以 MiB/s 为单位，0 为不限速，启动或继续任务时生效。收起到托盘后仍会下载，单击托盘图标恢复窗口，右键可暂停或继续。窗口可见时应用内显示完成和失败通知，最小化时更新托盘提示。
- **设置**可调整目录、并发、默认画质和格式、续传、主题及工具路径。Cookies 默认关闭，仅支持自备的 Netscape 格式文件。偏好导入后需保存，备份不含实际 Cookies 路径和组件路径。

下载区域显示实时进度（百分比 / 速度 / 剩余时间 / 已下载与总量 / 当前阶段），可取消，完成后可"打开所在文件夹"。取消会终止 yt-dlp 与 FFmpeg 的整棵进程树，默认保留 `.part` 以便下次续传（可在设置里关闭）。产物路径由 `--print-to-file after_move:filepath` 精确取得，取不到时回退目录扫描并记日志。

**历史记录**标签是持久化的：每次下载尝试（首次 + 重试）都会落一行 `DownloadAttempts`，记录标题、UP 主、清晰度、容器、体积、耗时、产物路径、结果与失败原因。关闭应用再打开，历史仍在；支持按标题 / UP 主 / 路径 / BV 号搜索、按结果筛选、分页（每页 20/50/100）、打开所在文件夹、删除记录、删除记录并删文件（需二次确认）、以及按记录重新下载。库在 `%LOCALAPPDATA%\BiliFlow\data\biliflow.db`，建库时开启 WAL 与 5 秒 busy timeout，写操作遇到 `SQLITE_BUSY` 会退避重试；`user_version` 升级前自动备份成 `biliflow.db.v{n}.{时间戳}.bak`。上次被强杀留下的"运行中"记录，启动时会自动修成"已中断"。

批量准备会逐个解析分集。下载失败时，可重试的错误按 2 / 4 / 8 秒退避，等待期间不占并发槽位。历史按尝试逐条展示。

启动时自动检测组件，缺失时优先使用本地 tools 副本，否则从 GitHub 下载 [yt-dlp 2026.10.26](https://github.com/yt-dlp/yt-dlp/releases/tag/2026.10.26) 和 [FFmpeg 9.0.2 essentials（含 ffprobe）](https://github.com/GyanD/codexffmpeg/releases/tag/9.0.2)。校验 SHA-256 后放入用户目录，不覆盖已有文件。网络中断后可在设置中点击“修复缺失组件”。使用自定义 FFmpeg 时请将 ffprobe 放在同一目录。

完整的架构、数据模型、接口与里程碑验收标准见 [docs/PROJECT_PLAN.md](docs/PROJECT_PLAN.md)。

## 环境要求

- Windows 10 1809+ / Windows 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)（仓库通过 `global.json` 固定为 `10.0.404`，允许补丁级向上滚动）
- **yt-dlp**：元数据探测与下载都依赖它，不随程序分发。开发机可运行 `powershell -ExecutionPolicy Bypass -File build\fetch-yt-dlp.ps1` 自动下载到 `tools\`（支持断点续传，并用官方 `SHA2-256SUMS` 校验 SHA-256；已下载且校验通过时不会重复下载）
- **FFmpeg**：合并音视频时必需，同样不随程序分发。开发机可运行 `powershell -ExecutionPolicy Bypass -File build\fetch-ffmpeg.ps1` 下载到 `tools\ffmpeg\`（gyan.dev essentials 构建，断点续传）；程序也会自动检测并在"设置"页给出手动指定路径的指引

程序查找工具的顺序：设置里手动指定的路径 → `%LOCALAPPDATA%\BiliFlow\tools` → `PATH` → winget / scoop / Chocolatey 的 shim 目录。

## GitHub 自动发布

在 GitHub Actions 的 Release 页面选择 Run workflow 可预演打包。手动运行只生成保留 14 天的工作流产物，不创建 Release。Windows 本地可用 PowerShell 7.4+ 执行 `./build/package.ps1 -Tag v0.1.0-beta.1`，输出在 `artifacts/release/`。

正式发布前确认 main 已推送、CI 通过。在目标提交创建并推送一个新标签，例如：

```powershell
git tag -a v0.1.0-beta.2 -m "BiliFlow v0.1.0-beta.2"
git push origin refs/tags/v0.1.0-beta.2
```

新建标签会触发构建、测试和格式检查，然后发布 Windows x64 自包含 ZIP、安装包和 SHA-256 校验文件。标签形如 `v1.2.3` 表示正式版，后缀 `-alpha.1`、`-beta.1`、`-rc.1` 表示预发布。版本号各段不带前导零。使用仓库内置的 GITHUB_TOKEN，无需另设个人令牌。失败时查看 Actions → Release，修复代码后使用新版本号，避免移动已发布的标签。

## 构建与运行

```powershell
# 构建 + 测试 + 格式校验（与 CI 一致，提交前请跑）
powershell -ExecutionPolicy Bypass -File build\build.ps1 -Task all

# 仅构建
powershell -ExecutionPolicy Bypass -File build\build.ps1 -Task build -Configuration Debug

# 以开发模式启动应用
powershell -ExecutionPolicy Bypass -File build\build.ps1 -Task run -Configuration Debug
```

脚本会自动定位 .NET SDK（依次尝试 `DOTNET_ROOT`、`%LOCALAPPDATA%\Microsoft\dotnet`、`PATH`），并设置 `DOTNET_ROOT`。

> **注意**：直接双击 `src\BiliFlow.App\bin\Debug\net10.0\BiliFlow.App.exe` 时，apphost 需要能从 `DOTNET_ROOT` 或系统安装位置找到 .NET 运行时。若 SDK 装在用户目录（无需管理员权限的安装方式），请用上面的 `-Task run`，或自行设置 `DOTNET_ROOT`。

也可以直接用 SDK 命令：

```powershell
dotnet build BiliFlow.slnx -c Release
dotnet test BiliFlow.slnx -c Release
dotnet format BiliFlow.slnx --verify-no-changes
```

### 真实环境测试

`tests/BiliFlow.Tests/Integration/` 下的测试会调用**真实** `yt-dlp` / `FFmpeg` 与真实网络：

- `YtDlpLiveTests.cs`：链接解析、元数据探测、分 P、取消（不下载视频文件）。
- `YtDlpDownloadLiveTests.cs`：3 个不同清晰度的真实下载与合并、`.part` 续传、取消（<5 秒且无残留进程）、`-f` 回退链、错误分类。

它们按顺序查找 `BILIFLOW_YTDLP` 环境变量、再从测试输出目录向上查找 `tools\yt-dlp.exe` 与 `tools\ffmpeg\ffmpeg.exe`；找不到时直接跳过（输出原因），因此无网环境与 CI 不会失败。真实下载用例会临时占用磁盘（约 200 MB，结束后自动清理）。

```powershell
$env:BILIFLOW_YTDLP = "D:\Github\BiliFlow\tools\yt-dlp.exe"
dotnet test BiliFlow.slnx -c Debug --filter "FullyQualifiedName~YtDlpLiveTests"
dotnet test BiliFlow.slnx -c Debug --filter "FullyQualifiedName~YtDlpDownloadLiveTests"
```

## 目录结构

```
BiliFlow.slnx
├─ src/
│  ├─ BiliFlow.App/            Avalonia UI（View + ViewModel，不允许出现 Process / yt-dlp 细节）
│  ├─ BiliFlow.Core/           领域模型、抽象接口、纯逻辑（只依赖 BCL）
│  └─ BiliFlow.Infrastructure/  yt-dlp 进程调用、设置与数据库、日志实现
├─ tests/BiliFlow.Tests/       xUnit 单元测试 + 分层架构测试
├─ build/build.ps1             本地构建入口
├─ build/fetch-yt-dlp.ps1      下载官方 yt-dlp 到 tools/（含 SHA-256 校验）
├─ build/fetch-ffmpeg.ps1      下载 FFmpeg essentials 到 tools/ffmpeg/（断点续传）
├─ docs/PROJECT_PLAN.md        需求、架构、数据模型、里程碑与风险
└─ docs/adr/                   关键取舍的决策记录
```

## 架构约束（由测试强制执行）

- 依赖方向固定：`App → Core ← Infrastructure`；`Core` 不引用 Avalonia / EF Core / Serilog / DI 容器。
- UI 层不得直接使用 `System.Diagnostics.Process`、不得拼接命令行字符串；进程调用只能经 `Infrastructure` 的 `IProcessRunner`（`ProcessStartInfo.ArgumentList`）。
- `App` 中只有组合根 `Program.cs` 可以引用 `BiliFlow.Infrastructure`。
- 不硬编码 B 站清晰度档位：可选清晰度/编码全部来自 yt-dlp 的 format 列表，代码中不存在会员等级分支。
- 进程取消 = 终止整棵进程树 + 有界等待；进度只解析 yt-dlp 的机器可读 JSON 模板，不解析终端文本。详见 [docs/adr/0002-process-cancel-and-progress.md](docs/adr/0002-process-cancel-and-progress.md)。
- 下载产物路径以 `--print-to-file after_move:filepath` 为准，回退到目录扫描；默认不覆盖、默认续传、取消默认保留 `.part`。详见 [docs/adr/0003-download-artifact-and-partial-files.md](docs/adr/0003-download-artifact-and-partial-files.md)。
- 队列：有界 Channel + 信号量调度，并发上限热更新（提高立即放行、降低等当前任务结束）；失败按 2s/4s/8s 退避且**重试等待期间释放槽位**；状态以不可变 `DownloadJobSnapshot` 经 `JobChanged` 广播，界面只读快照。
- 历史：SQLite（EF Core 10.0.15）+ **手写 DDL 迁移器**（`PRAGMA user_version`，升级前备份库文件，不依赖 `dotnet-ef`/Design 包）；时间列以 Unix 毫秒存储（SQLite 无法对 `DateTimeOffset` 排序）；写入串行化 + WAL + busy 退避重试；历史写入失败只记日志，绝不影响下载。

`tests/BiliFlow.Tests/Architecture/ArchitectureTests.cs` 会扫描源码文本校验以上约定，违反即构建失败。

## 数据与日志位置

| 内容 | 路径 |
| --- | --- |
| 设置 | `%APPDATA%\BiliFlow\settings.json`（原子写入；损坏时隔离为 `settings.json.bad.<时间戳>.json`） |
| 数据（历史库） | `%LOCALAPPDATA%\BiliFlow\data\` |
| 日志 | `%LOCALAPPDATA%\BiliFlow\logs\biliflow-<日期>.log`（按天滚动，保留 14 份） |
| 默认下载目录 | 系统"视频"库下的 `BiliFlow` |
| 工具目录 | `%LOCALAPPDATA%\BiliFlow\tools`（以及仓库内 `tools\`，已加入 `.gitignore`） |

日志不会记录 Cookies 或任何凭据。

## 贡献约定

- 提交前运行 `build\build.ps1 -Task all`；`TreatWarningsAsErrors` 已开启，警告即失败。
- 一个阶段一个提交，禁止空实现 / `TODO` 占位 / 假返回值。
- 私有实例字段用 `_camelCase`，常量与静态只读字段用 `PascalCase`（`const`/`static` 由 `.editorconfig` 强制）。
- 注释与界面文案使用中文；标识符、日志模板字段名使用英文。
- 源码、XAML 与脚本统一 **UTF-8 BOM**（Windows PowerShell 5.1 会把无 BOM 的 UTF-8 当 ANSI 读，导致中文乱码甚至脚本语法错误）。若所用编辑器不保留 BOM，提交前跑一次 `dotnet format BiliFlow.slnx` 即可修复 C# 文件；`.editorconfig` 与 `.ps1` 需手动确认。

## 许可证

待定（M6 决定）。若最终随安装包附带 yt-dlp 二进制，项目将采用 **GPL-3.0** 以与其许可兼容；当前仓库尚未添加 `LICENSE` 文件，因此默认保留所有权利。
