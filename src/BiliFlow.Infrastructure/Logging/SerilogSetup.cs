using System.Globalization;
using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace BiliFlow.Infrastructure.Logging;

/// <summary>
/// Serilog 配置。日志写入 <c>%LOCALAPPDATA%\BiliFlow\logs</c>，按天滚动、单文件 10MB、保留 14 天。
/// 敏感信息（Cookies 内容、请求头）不写入日志，由调用方与 LogRedactor 共同保证。
/// </summary>
public static class SerilogSetup
{
    private const string FileTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

    private const string ConsoleTemplate =
        "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

    /// <summary>创建带级别开关的日志器；开关可在设置加载后调整，无需重启应用。</summary>
    public static Logger CreateLogger(IAppPaths paths, LoggingLevelSwitch levelSwitch)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(levelSwitch);

        Directory.CreateDirectory(paths.LogsDirectory);

        return new LoggerConfiguration()
            .MinimumLevel.ControlledBy(levelSwitch)
            // EF Core 把每条 SQL 都按 Information 打出来，会把日志冲成 SQL 流水；只在 Warning 起记录。
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.Console(outputTemplate: ConsoleTemplate, formatProvider: CultureInfo.InvariantCulture)
            .WriteTo.File(
                Path.Combine(paths.LogsDirectory, "biliflow-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                fileSizeLimitBytes: 10 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                shared: false,
                // 崩溃/杀进程时也能留下最近的日志，代价是每秒一次落盘。
                flushToDiskInterval: TimeSpan.FromSeconds(1),
                outputTemplate: FileTemplate,
                formatProvider: CultureInfo.InvariantCulture)
            .CreateLogger();
    }

    /// <summary>把领域日志级别映射为 Serilog 级别。</summary>
    public static LogEventLevel ToEventLevel(LogLevelMinimum level) => level switch
    {
        LogLevelMinimum.Debug => LogEventLevel.Debug,
        LogLevelMinimum.Information => LogEventLevel.Information,
        LogLevelMinimum.Warning => LogEventLevel.Warning,
        LogLevelMinimum.Error => LogEventLevel.Error,
        _ => LogEventLevel.Information,
    };
}
