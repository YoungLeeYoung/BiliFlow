# ADR 0002：进程取消语义与机器可读进度

- 状态：已接受（M1 落地，进度部分为 M2 的输入）
- 日期：2026-11-19
- 相关：`IProcessRunner`、`ProcessRunner`、`YtDlpMetadataProvider`、`docs/PROJECT_PLAN.md` §2.5 / 附录 A / 附录 B

## 背景

yt-dlp 是控制台程序，BiliFlow 以独立子进程方式调用它（计划 §2.4 的 D1 / D9）。两个问题必须在写下载功能之前定下来：

1. **取消**：用户点"取消"时，如何让 yt-dlp 干净退出，且不留下子进程（ffmpeg、分片下载等）。
2. **进度**：如何在不解析终端花屏文本的前提下拿到百分比、速度、剩余时间。

## 决策 1：取消 = 终止整棵进程树，然后有界等待

Windows 上给子进程发"优雅退出信号"没有通用手段：

- `Ctrl+C` 需要与子进程共享控制台（`CREATE_NEW_PROCESS_GROUP` + `GenerateConsoleCtrlEvent`），而 GUI 进程默认没有可供子进程附着的控制台，强行共享会带来信号串扰；
- yt-dlp 没有"收到某文件/某命名事件就退出"的机制；
- `WM_CLOSE` / `CloseMainWindow` 对无窗口进程无效。

因此实现为：

1. `CancellationToken` 触发 → `Process.Kill(entireProcessTree: true)`（终止 yt-dlp 及其 ffmpeg 等子进程）；
2. 等待进程退出，上限 **3 秒**（`ProcessRunner.KillGrace`），超时则记录警告并放弃等待；
3. 向上层抛 `ProcessException(ProcessFailureKind.Canceled)`；元数据层把它翻译成标准 `OperationCanceledException`，界面据此**静默**处理（取消不是错误）。

**代价与接受理由**：yt-dlp 不支持断点续传的"暂停"，所以取消后已下载的 `.part` 文件保留、任务状态回到"未开始"。这与计划中"MVP 不做暂停/续传"的取舍一致（M3 的重试从零开始）。

**验证**：
- `ProcessRunnerTests.RunAsync_Cancellation_KillsWholeProcessTreeQuickly`：通过 `cmd /c ping` 断言"孙进程"也被清理；
- `YtDlpLiveTests.LiveProbe_Cancellation_KillsYtDlpAndLeavesNoProcess`：真实 yt-dlp 探测中取消，断言 5 秒内返回且 `yt-dlp` 进程列表无新增残留。

## 决策 2：进度用 `--progress-template` + JSON，且必须自带字面量前缀

实测（yt-dlp 2026.10.26）：

```text
yt-dlp --newline --progress-delta 1.0 --progress-template "download:biliflow-progress:%(progress)j" ...
biliflow-progress:{"status": "downloading", "downloaded_bytes": 1024, "total_bytes": 1167163, "eta": 1, "speed": 903442.8, ...}
```

要点：

1. `--progress-template` 的 `TEMPLATE` 允许 `TYPES:` 前缀（`download:` / `postprocess:`）。**第一个** `download:` 会被当作类型前缀吃掉，不会输出。所以模板必须是 `download:<字面量>%(progress)j`，否则行首没有任何标记，无法与日志行区分。
2. `%(progress)j` 输出单行 JSON；配合 `--newline` 保证一进度一行、`--progress-delta` 限制刷新频率（计划要求 UI 每秒不超过 4 次更新）。
3. 字段观测：`status`（`downloading`/`finished`）、`downloaded_bytes`、`total_bytes`（可能缺失，仅 `total_bytes_estimate`）、`speed`（**早期为 null**）、`eta`、`elapsed`、`_percent`（**0–1 的小数**，不是百分数）、`filename`、`tmpfilename`。
4. 解析器必须容忍：字段缺失、`null`、`total_bytes` 与 `total_bytes_estimate` 二选一、`status` 非 `downloading`（例如合并阶段）。

**因此 M2 的解析规则**：只处理以 `biliflow-progress:` 开头的行；剥离前缀后按 JSON 解析；解析失败只记 debug 日志，绝不因为一行脏数据让下载失败。`format_id`、文件名等仍以 `--print`/约定输出为准，不从进度行推断。

## 影响

- `ProcessRunner` 的取消/超时语义成为全项目唯一的进程终止实现，UI 与 ViewModel 不直接接触 `Process`（架构测试守住）。
- 进度模型（M2）与终端文本彻底解耦，`ProgressSnapshot` 只依赖 JSON 字段。
- 取消是"终止 + 有界等待"，因此**取消后不再尝试复用该次调用的任何输出**；已写出的 `.part` 由后续实现决定保留或清理。
