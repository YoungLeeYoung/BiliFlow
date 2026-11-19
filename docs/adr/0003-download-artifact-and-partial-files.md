# ADR 0003：下载产物定位、覆盖与半成品保留

- 状态：已接受（M2 落地）
- 日期：2026-11-20
- 相关：`YtDlpVideoDownloader`、`YtDlpDownloadArguments`、`IVideoDownloader`、`docs/PROJECT_PLAN.md` §7 M2 / 附录 A.3

## 背景

下载比探测多三件必须提前定下来的事：

1. **产物路径**：yt-dlp 的输出文件名由模板决定，但**扩展名可能被后处理改写**（例如选中 webm 流合并后按 `--merge-output-format mp4` 输出 `.mp4`，纯音频档位输出 `.m4a`）。上层在进程结束后必须拿到真实路径（M4 的历史库、UI 的"打开所在文件夹"都依赖它）。
2. **覆盖语义**：目标文件已存在时，默认应该跳过而不是重新下载。
3. **取消后的半成品**：取消必然留下 `.part` / `.fNNN.ext` 中间文件，保留还是删除需要明确且可配置。

## 决策 1：主路径用 `--print-to-file after_move:filepath`，回退到目录扫描

参数里加：

```text
--print-to-file after_move:filepath <临时任务目录>\result.txt
```

- `after_move` 阶段打印的是**最终**路径（合并、改扩展名、移动都已完成之后），正好避开"扩展名会被改写"的问题；
- 每个任务一个独立临时目录（`%TEMP%\BiliFlow\jobs\<guid>\result.txt`），进程结束后删除，不污染用户下载目录；
- 读取时容忍 BOM/引号/空白，并把相对路径按输出目录解析；
- **回退**：`result.txt` 缺失、为空或指向不存在的文件时，在输出目录里按"文件名含该视频号 + 媒体扩展名 + 非空 + 最近写入优先"扫描，并**记 warning**（这样回退不会静默发生）。

**被否掉的方案**：

- 解析 stdout 的 `[download] Destination:` / `[Merger] Merging formats into "..."`：文本随 yt-dlp 版本与语言变化，属于"解析终端文本"，与 ADR 0002 的立场冲突；单个任务的 `[Merger]` 行还可能因为 `--print` 与进度行交织而乱序。
- `--print after_move:filepath` 直接打到 stdout：虽然进度行有自有前缀，但结果行会混进同一路流，一旦输出超过上限被截断就会丢结果；写文件更稳。

## 决策 2：默认不覆盖，续传默认开启

- `--output "%(title)s [%(id)s].%(ext)s"` + `--paths <输出目录>`；
- `--windows-filenames` + `--trim-filenames 150`：标题可能很长，且含 `:` `?` 等 Windows 非法字符，裁剪到 150 个字符给路径长度留余量；
- 默认 `--no-overwrites`（`DownloadSpec.OverwriteExisting = true` 时换成 `--force-overwrites`）；
- 默认 `--continue`：`.part` 存在时直接续传，这是"取消后重新下载"能变快的原因。

## 决策 3：半成品按设置保留，默认保留

- `AppSettings.KeepPartialFiles` 默认 `true` → 取消或超时后**不动**任何中间文件，下次 `--continue` 直接续传；
- 关闭时，只清理"文件名含该视频号"且满足下列之一的内容：`*.part`、`*.ytdl`、以及匹配 `\.f<id>\.<ext>` 的中间流文件。已完成文件（如 `标题 [BV1xx].mp4`）不会命中这些规则。

## 决策 4：失败用返回值，取消用异常

- 取消：`IProcessRunner` 抛 `ProcessException(Canceled)` → 下载器清理（按上面的策略）后抛标准 `OperationCanceledException`，界面显示"已取消"而**不是**错误；
- 其它失败：下载器返回 `DownloadResult.Failed(AppError)`，错误分类交给 `YtDlpErrorClassifier`（M2 补充了 `Postprocessing:` / `ffmpeg exited with code` / `Conversion failed` / `Error opening output file` → `merge_failed`）；
- 这样 UI 层不需要用 `try/catch` 区分"业务失败"与"用户取消"。

## 后果

- 上层（M3 队列、M4 历史）拿到的一定是**已存在**的最终路径或明确的错误，不需要自己猜扩展名；
- 目录扫描回退存在"命中旧文件"的理论风险（例如上次的残留同名文件），缓解手段是"最近写入优先 + warning 日志"，且正常路径下 `result.txt` 都存在；
- 临时任务目录在异常退出时可能残留（进程被强杀），由 M6 的启动清理统一处理（与日志/缓存目录同一策略）。
