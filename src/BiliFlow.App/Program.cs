using System;
using System.Threading.Tasks;
using Avalonia;
using BiliFlow.App.ViewModels;
using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using BiliFlow.Infrastructure;
using BiliFlow.Infrastructure.Logging;
using BiliFlow.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;

namespace BiliFlow.App;

/// <summary>
/// 组合根：唯一允许引用 BiliFlow.Infrastructure 的类型（连同 App 的服务注册）。
/// </summary>
internal static class Program
{
    /// <summary>应用入口。</summary>
    [STAThread]
    public static int Main(string[] args)
    {
        if (OperatingSystem.IsWindows() && args is ["--wait-for-update"])
        {
            for (var i = 0; i < 300 && EventWaitHandle.TryOpenExisting(@"Local\BiliFlow.Activate", out var previous); i++)
            {
                previous.Dispose();
                Thread.Sleep(100);
            }

            args = [];
        }

        using var activation = OperatingSystem.IsWindows()
            ? OpenInstance(@"Local\BiliFlow.Activate")
            : null;
        if (OperatingSystem.IsWindows() && activation is null)
        {
            return 0;
        }

        App.Activation = activation;
        var levelSwitch = new LoggingLevelSwitch(SerilogSetup.ToEventLevel(LogLevelMinimum.Information));
        var paths = new AppPaths();
        paths.EnsureDirectories();
        App.ShowWelcome = !File.Exists(paths.SettingsFile);

        Log.Logger = SerilogSetup.CreateLogger(paths, levelSwitch);

        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
            Log.Fatal(eventArgs.ExceptionObject as Exception, "未处理的应用域异常");

        TaskScheduler.UnobservedTaskException += (_, eventArgs) =>
        {
            Log.Error(eventArgs.Exception, "未观察的任务异常");
            eventArgs.SetObserved();
        };

        try
        {
            using var host = CreateHost(args, paths, levelSwitch);
            host.Start();

            // 设置必须在 UI 启动前加载完成：SettingsViewModel 依赖 Current 的同步读取。
            var settingsService = host.Services.GetRequiredService<IAppSettingsService>();
            var settings = settingsService.LoadAsync().GetAwaiter().GetResult();
            levelSwitch.MinimumLevel = SerilogSetup.ToEventLevel(settings.LogLevel);

            // 历史库必须在 UI 之前就绪：历史页构造时即读取，僵尸任务修复也在这里完成。
            var history = host.Services.GetRequiredService<IDownloadHistoryRepository>();
            history.InitializeAsync().GetAwaiter().GetResult();

            Log.Information(
                "BiliFlow 启动。数据目录：{DataDirectory}，下载目录：{DownloadDirectory}",
                paths.DataDirectory,
                settings.DownloadDirectory);

            App.Services = host.Services;
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "应用启动失败");
            return 1;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    /// <summary>Avalonia 配置入口（设计器也会调用，勿删）。</summary>
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();

    // A signal sent during startup stays pending until the window subscribes.
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static EventWaitHandle? OpenInstance(string name)
    {
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, name, out var created);
        if (created)
        {
            return signal;
        }

        signal.Set();
        signal.Dispose();
        return null;
    }

    private static IHost CreateHost(string[] args, AppPaths paths, LoggingLevelSwitch levelSwitch)
    {
        var builder = Host.CreateApplicationBuilder(args);

        builder.Logging.ClearProviders();
        builder.Services.AddSerilog(Log.Logger, dispose: false);

        builder.Services.AddInfrastructure();
        builder.Services.AddSingleton(paths);
        builder.Services.AddSingleton(levelSwitch);

        builder.Services.AddSingleton<MainWindowViewModel>();
        builder.Services.AddTransient<DownloadViewModel>();
        builder.Services.AddTransient<ProbeViewModel>();
        builder.Services.AddTransient<QueueViewModel>();
        builder.Services.AddTransient<HistoryViewModel>();
        builder.Services.AddTransient<SettingsViewModel>();

        return builder.Build();
    }
}
