using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Services;
using BiliFlow.Infrastructure.Data;
using BiliFlow.Infrastructure.Download;
using BiliFlow.Infrastructure.Media;
using BiliFlow.Infrastructure.Metadata;
using BiliFlow.Infrastructure.Processes;
using BiliFlow.Infrastructure.Queue;
using BiliFlow.Infrastructure.Settings;
using BiliFlow.Infrastructure.Shell;
using BiliFlow.Infrastructure.Toolchain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BiliFlow.Infrastructure;

/// <summary>
/// Infrastructure 的依赖注入入口。App 只在组合根（Program.cs）调用一次。
/// </summary>
public static class DependencyInjection
{
    /// <summary>注册基础设施实现。</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // 让 AddInfrastructure 自身可解析：基础设施服务依赖 ILogger<T>，
        // 而日志提供程序（Serilog）由组合根另行配置。
        services.AddLogging();

        services.AddSingleton<AppPaths>();
        services.AddSingleton<IAppPaths>(provider => provider.GetRequiredService<AppPaths>());
        services.AddSingleton<IAppSettingsService, JsonSettingsService>();

        // 进程调用是 yt-dlp / FFmpeg 的唯一通道，全局单例即可（无状态，只做进程生命周期管理）。
        services.AddSingleton<IProcessRunner, ProcessRunner>();
        services.AddSingleton<IExecutableSearchPaths, SystemExecutableSearchPaths>();
        services.AddSingleton<IUpdateService, UpdateService>();
        services.AddSingleton<IToolRepair, ToolRepair>();
        services.AddSingleton<IToolchainService, ToolchainService>();

        // 元数据探测：每次探测都会启动一个短命进程，无共享状态。
        services.AddTransient<IVideoMetadataProvider, YtDlpMetadataProvider>();

        // 下载：一次调用对应一个 yt-dlp 进程（可能需要 FFmpeg 合并），无共享状态，按次创建。
        services.AddTransient<IVideoDownloader, YtDlpVideoDownloader>();
        services.AddSingleton<IOutputDirectoryValidator, OutputDirectoryValidator>();
        services.AddSingleton<IShellLauncher, ExplorerShellLauncher>();

        // 历史库：短生命周期 DbContext + 手写 DDL 迁移；仓储同时实现写入端口（IDownloadJournal）。
        services.AddSingleton(provider =>
        {
            var paths = provider.GetRequiredService<IAppPaths>();
            return new SqliteSchemaMigrator(
                Path.Combine(paths.DataDirectory, "biliflow.db"),
                provider.GetRequiredService<ILogger<SqliteSchemaMigrator>>());
        });
        services.AddDbContextFactory<BiliFlowDbContext>((provider, options) =>
        {
            var migrator = provider.GetRequiredService<SqliteSchemaMigrator>();
            options.UseSqlite($"Data Source={migrator.DatabasePath}");
        });
        services.AddSingleton<SqliteDownloadHistoryRepository>();
        services.AddSingleton<IDownloadHistoryRepository>(provider => provider.GetRequiredService<SqliteDownloadHistoryRepository>());
        services.AddSingleton<IDownloadJournal>(provider => provider.GetRequiredService<SqliteDownloadHistoryRepository>());

        // 队列：进程内唯一的调度器，构造即开始调度；重试策略可注入（测试用更短的退避）。
        services.AddSingleton<QueueStore>();
        services.AddSingleton(RetryPolicy.Default);
        services.AddSingleton<IDownloadQueue, DownloadQueue>();

        // 此客户端只用于封面图片：单例复用连接，带 UA 与 Referer（B 站图床有防盗链）。
        services.AddSingleton(_ =>
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) BiliFlow/0.1");
            client.DefaultRequestHeaders.Referrer = new Uri("https://www.bilibili.com/");
            return client;
        });
        services.AddSingleton<ICoverImageLoader, HttpCoverImageLoader>();

        return services;
    }
}
