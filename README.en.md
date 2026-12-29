# BiliFlow

[简体中文](README.md) · English

BiliFlow is a Windows desktop download manager for Bilibili. It uses [yt-dlp](https://github.com/yt-dlp/yt-dlp) to discover available formats and download media, and [FFmpeg](https://ffmpeg.org/) to merge streams or extract audio.

Only download content you have permission to save. BiliFlow does not bypass DRM.

## Quick start

1. Choose **one** Windows x64 file from [Releases](https://github.com/YoungLeeYoung/BiliFlow/releases). **-Setup.exe** (recommended) installs a Start menu shortcut. **-Portable.zip** requires no installation. Extract the entire ZIP and run **BiliFlow.App.exe**. Both include .NET and share per-user settings and history. Windows 10 1809+ or Windows 11 is required.
2. Stay online at first launch. BiliFlow automatically fetches missing [yt-dlp](https://github.com/yt-dlp/yt-dlp/releases/tag/2026.10.26) and [FFmpeg with ffprobe](https://github.com/GyanD/codexffmpeg/releases/tag/9.0.2) from GitHub and verifies SHA-256 before installation. Wait for **组件正常** (Ready).
3. If interrupted, open **设置** (Settings) and click **修复缺失组件** (Repair missing tools). Existing files are preserved. If using a custom FFmpeg path, keep ffprobe.exe alongside ffmpeg.exe.
4. Open **新建下载** (New download), paste a video link, BV ID, av ID or b23.tv short link, and click **解析** (Analyze). Choose a format and destination, then click **开始下载** (Start download).

### Updates (M10 and later)

At startup, BiliFlow downloads the matching app package and updates managed tools from GitHub. Stable builds skip prereleases. Select **退出并更新软件** in Settings when downloads are idle. Setup builds open the installer. Portable builds extract and launch the new version next to the previous folder. Use the new executable afterwards. Older builds require one manual upgrade.

Custom tools are left untouched. You can disable either startup check and save your preferences, or select **检查并更新全部** to retry both. Downloads require a matching SHA-256 digest.

The interface is in Chinese. Cookies are optional and disabled by default. Use only your own Netscape-format cookies file. Exported preferences omit cookie and executable paths.

## Media options

- Paste one link per line to preview a batch. Select individual parts or all parts of a multi-part video. Available resolutions and codecs may vary between parts.
- Creator collections and series use URLs such as `https://space.bilibili.com/123/lists/456?type=season` or the same URL with `type=series`. Select entries before downloading. Each entry uses the linked part or the first part. Open a video separately to select additional parts.
- Choose MP4 or MKV for video, MP3 or M4A for audio. If there is no separate audio stream, BiliFlow extracts audio from a combined stream.
- Optionally save subtitles in their original format, cover images and XML danmaku comments alongside the media when available.
- Customize filenames with `{uploader} - {title} - P{page} - {partTitle}`. You can also include `{quality}`. BiliFlow appends the video ID, part identifier when applicable, and extension. Templates cannot create subdirectories.

## Manage downloads

Open **下载管理** (Downloads) to pause, resume, retry, cancel or prioritize jobs. **下一个下载** moves a waiting job to the front without interrupting active downloads. Configure 1–8 concurrent jobs and a per-job speed limit in MiB/s. Zero means unlimited. Speed changes apply when a job starts or resumes.

Unfinished jobs return paused after a restart. Select **继续** (Resume) or **全部继续** (Resume all). Pause preserves partial files. Resume support depends on the source. Restored jobs retain media options and use current cookie settings. Downloads started again from history retain the format. Choose New download to customize filenames and extras again.

Minimize to the tray to keep downloading. Click the icon to restore the window or right-click to pause or resume all jobs. The history tab supports search, filters, opening folders and removing records. Deleting an associated file requires confirmation.

## Local files

| Item | Location |
| --- | --- |
| Settings | `%APPDATA%\BiliFlow\settings.json` |
| History | `%LOCALAPPDATA%\BiliFlow\data\biliflow.db` |
| Unfinished jobs | `%LOCALAPPDATA%\BiliFlow\data\queue` |
| Daily logs | `%LOCALAPPDATA%\BiliFlow\logs` (14 files retained) |
| Tools | `%LOCALAPPDATA%\BiliFlow\tools` |
| Downloads | BiliFlow folder in the Windows Videos library |

## Build and test

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) specified in [global.json](global.json). Run from the repository root in PowerShell.

```powershell
# Optional development tools
powershell -ExecutionPolicy Bypass -File build\fetch-yt-dlp.ps1
powershell -ExecutionPolicy Bypass -File build\fetch-ffmpeg.ps1

# Build, test and verify formatting
powershell -ExecutionPolicy Bypass -File build\build.ps1 -Task all

# Run a debug build
powershell -ExecutionPolicy Bypass -File build\build.ps1 -Task run -Configuration Debug

# Offline tests only
dotnet test BiliFlow.slnx --filter "FullyQualifiedName!~.Integration."
```

Live integration tests use the network. They look for BILIFLOW_YTDLP or local tools under the repository and skip when required tools are unavailable. Download tests may temporarily use around 200 MB.

## Releases

Use **Actions → Release → Run workflow** to preview a build without publishing. For local packaging in PowerShell 7.4+, run `./build/package.ps1 -Tag v0.1.0-beta.3`. Output goes to `artifacts/release/`.

After CI passes, push a new tag on the intended commit. The release workflow publishes a Windows x64 ZIP and installer, each with a SHA-256 checksum. Use a stable tag such as `v1.0.0` or a prerelease suffix such as `-alpha.1`, `-beta.1` or `-rc.1`.

## Architecture and contributions

- **BiliFlow.App** contains Avalonia views and view models. Only Program.cs references Infrastructure.
- **BiliFlow.Core** contains domain models, interfaces and business rules.
- **BiliFlow.Infrastructure** manages processes, settings, scheduling and SQLite history. Retryable failures wait 2, 4 and 8 seconds without occupying download slots.
- **BiliFlow.Tests** covers application behavior, architecture boundaries and integration scenarios.

See the [project plan](docs/PROJECT_PLAN.md), [process cancellation and progress](docs/adr/0002-process-cancel-and-progress.md) and [output file handling](docs/adr/0003-download-artifact-and-partial-files.md). Run the full build before contributing. Warnings are treated as errors. Follow .editorconfig and use Chinese for UI text and comments and English for identifiers.

## License

The license is pending. No LICENSE file has been added. All rights reserved.
