# BiliFlow

BiliFlow 是一个开源的 Windows 桌面 B 站视频下载管理器：粘贴 BV/AV 链接 → 读取真实可用的清晰度与编码 → 选择后自动调用 yt-dlp 下载、FFmpeg 合流 → 队列 / 实时进度 / 历史记录全流程可视。

> 仅用于下载你**有权保存**的内容（自己的作品、已获授权或平台允许离线保存的内容）。项目不包含任何 DRM 绕过能力。

## 当前状态

| 里程碑 | 内容 | 状态 |
| --- | --- | --- |
| M0 | 解决方案骨架、分层约束、设置持久化、日志、CI | ✅ 已完成 |
| M1 | 链接解析（含 b23 短链）、yt-dlp 元数据探测、清晰度/编码枚举 | ⏳ 未开始 |
| M2 | 下载、合流、进度/速度/ETA、取消与重试 | ⏳ 未开始 |
| M3 | 下载队列与并发控制 | ⏳ 未开始 |
| M4 | 下载历史（SQLite） | ⏳ 未开始 |
| M5 | 设置页完善、Cookies（默认关闭）、依赖检测 | ⏳ 未开始 |
| M6 | 打包发布、许可证与文档收尾 | ⏳ 未开始 |

M0 之后的应用界面可以启动，有 5 个可切换页面：**视频探测**页目前只做本地链接解析（不发网络请求、不下载），其余页面明示"尚未接入"，不含任何假实现。

完整的架构、数据模型、接口与里程碑验收标准见 [docs/PROJECT_PLAN.md](docs/PROJECT_PLAN.md)。

## 环境要求

- Windows 10 1809+ / Windows 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)（仓库通过 `global.json` 固定为 `10.0.404`，允许补丁级向上滚动）
- 下载功能所需的 `yt-dlp` 与 `ffmpeg` 将在 M1/M2 接入（**不随程序分发**，由用户自行安装，程序负责检测并给出指引）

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

## 目录结构

```
BiliFlow.slnx
├─ src/
│  ├─ BiliFlow.App/            Avalonia UI（View + ViewModel，不允许出现 Process / yt-dlp 细节）
│  ├─ BiliFlow.Core/           领域模型、抽象接口、纯逻辑（只依赖 BCL）
│  └─ BiliFlow.Infrastructure/  yt-dlp 进程调用、设置与数据库、日志实现
├─ tests/BiliFlow.Tests/       xUnit 单元测试 + 分层架构测试
├─ build/build.ps1             本地构建入口
└─ docs/PROJECT_PLAN.md        需求、架构、数据模型、里程碑与风险
```

## 架构约束（由测试强制执行）

- 依赖方向固定：`App → Core ← Infrastructure`；`Core` 不引用 Avalonia / EF Core / Serilog / DI 容器。
- UI 层不得直接使用 `System.Diagnostics.Process`、不得拼接命令行字符串；进程调用只能经 `Infrastructure` 的 `IProcessRunner`（`ProcessStartInfo.ArgumentList`）。
- `App` 中只有组合根 `Program.cs` 可以引用 `BiliFlow.Infrastructure`。
- 不硬编码 B 站清晰度档位：可选清晰度/编码全部来自 yt-dlp 的 format 列表。

`tests/BiliFlow.Tests/Architecture/ArchitectureTests.cs` 会扫描源码文本校验以上约定，违反即构建失败。

## 数据与日志位置

| 内容 | 路径 |
| --- | --- |
| 设置 | `%APPDATA%\BiliFlow\settings.json`（原子写入；损坏时隔离为 `settings.json.bad.<时间戳>.json`） |
| 数据（历史库） | `%LOCALAPPDATA%\BiliFlow\data\` |
| 日志 | `%LOCALAPPDATA%\BiliFlow\logs\biliflow-<日期>.log`（按天滚动，保留 14 份） |
| 默认下载目录 | 系统"视频"库下的 `BiliFlow` |

日志不会记录 Cookies 或任何凭据。

## 贡献约定

- 提交前运行 `build\build.ps1 -Task all`；`TreatWarningsAsErrors` 已开启，警告即失败。
- 一个阶段一个提交，禁止空实现 / `TODO` 占位 / 假返回值。
- 私有实例字段用 `_camelCase`，常量与静态只读字段用 `PascalCase`（`const`/`static` 由 `.editorconfig` 强制）。
- 注释与界面文案使用中文；标识符、日志模板字段名使用英文。

## 许可证

待定（M6 决定）。若最终随安装包附带 yt-dlp 二进制，项目将采用 **GPL-3.0** 以与其许可兼容；当前仓库尚未添加 `LICENSE` 文件，因此默认保留所有权利。
