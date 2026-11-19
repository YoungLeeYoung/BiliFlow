namespace BiliFlow.Core.Models;

/// <summary>错误分类，决定界面提示样式与"是否可重试"。</summary>
public enum ErrorKind
{
    /// <summary>缺少外部工具。</summary>
    ToolMissing,

    /// <summary>权限/地区/登录限制。</summary>
    Forbidden,

    /// <summary>资源不存在。</summary>
    NotFound,

    /// <summary>被限流或风控。</summary>
    RateLimited,

    /// <summary>网络问题。</summary>
    Network,

    /// <summary>不支持的内容（直播、合集等）。</summary>
    Unsupported,

    /// <summary>外部工具执行失败。</summary>
    ToolFailed,

    /// <summary>磁盘问题。</summary>
    DiskFull,

    /// <summary>未分类。</summary>
    Unknown,
}

/// <summary>
/// 领域错误：错误码（写入历史库与日志，便于检索）+ 面向用户的中文文案 + 是否可重试。
/// 错误码与文案见 <c>docs/PROJECT_PLAN.md</c> 附录 C。
/// </summary>
/// <param name="Code">稳定的机器可读错误码。</param>
/// <param name="Kind">错误分类。</param>
/// <param name="UserMessage">直接展示给用户的文案。</param>
/// <param name="IsRetryable">是否值得重试。</param>
public sealed record AppError(string Code, ErrorKind Kind, string UserMessage, bool IsRetryable)
{
    /// <summary>未找到 yt-dlp。</summary>
    public static AppError ToolMissingYtDlp { get; } =
        new("tool_missing_ytdlp", ErrorKind.ToolMissing, "未找到 yt-dlp，请在“依赖”页设置路径", false);

    /// <summary>未找到 FFmpeg。</summary>
    public static AppError ToolMissingFfmpeg { get; } =
        new("tool_missing_ffmpeg", ErrorKind.ToolMissing, "未找到 FFmpeg，无法合并音视频", false);

    /// <summary>403。</summary>
    public static AppError Http403 { get; } =
        new("http_403", ErrorKind.Forbidden, "该视频拒绝访问，可能需要登录或存在地区限制", false);

    /// <summary>404。</summary>
    public static AppError Http404 { get; } =
        new("http_404", ErrorKind.NotFound, "视频不存在或已被删除", false);

    /// <summary>412（B 站风控）。</summary>
    public static AppError Http412 { get; } =
        new("http_412", ErrorKind.RateLimited, "请求被 B 站风控拦截，请稍后重试（可在设置中配置 Cookies）", true);

    /// <summary>429。</summary>
    public static AppError Http429 { get; } =
        new("http_429", ErrorKind.RateLimited, "请求过于频繁，请降低并发后重试", true);

    /// <summary>网络超时。</summary>
    public static AppError NetworkTimeout { get; } =
        new("network_timeout", ErrorKind.Network, "网络超时，请检查网络或代理", true);

    /// <summary>所选清晰度已不可用。</summary>
    public static AppError FormatUnavailable { get; } =
        new("format_unavailable", ErrorKind.Unsupported, "所选清晰度已不可用，请重新探测", false);

    /// <summary>合并失败。</summary>
    public static AppError MergeFailed { get; } =
        new("merge_failed", ErrorKind.ToolFailed, "音视频合并失败，可尝试改用 mkv 容器", false);

    /// <summary>输出目录不可写。</summary>
    public static AppError OutputNotWritable { get; } =
        new("output_not_writable", ErrorKind.ToolFailed, "输出目录不可写，请更换目录", false);

    /// <summary>磁盘空间不足。</summary>
    public static AppError DiskFull { get; } =
        new("disk_full", ErrorKind.DiskFull, "磁盘空间不足", false);

    /// <summary>不支持直播/回放。</summary>
    public static AppError LiveUnsupported { get; } =
        new("live_unsupported", ErrorKind.Unsupported, "暂不支持直播或回放内容", false);

    /// <summary>不支持的内容类型（例如非 B 站视频、合集页）。</summary>
    public static AppError Unsupported { get; } =
        new("unsupported", ErrorKind.Unsupported, "暂不支持该链接的内容类型", false);

    /// <summary>需要登录或大会员。</summary>
    public static AppError PremiumRequired { get; } =
        new("premium_required", ErrorKind.Forbidden, "该清晰度需要登录或大会员权限", false);

    /// <summary>任务因应用中断而失败。</summary>
    public static AppError Interrupted { get; } =
        new("interrupted", ErrorKind.Unknown, "上次运行被中断，可重试", true);

    /// <summary>未分类错误。</summary>
    public static AppError Unknown { get; } =
        new("unknown", ErrorKind.Unknown, "操作失败，可查看日志了解详情", true);
}
