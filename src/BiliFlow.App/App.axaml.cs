using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using BiliFlow.App.ViewModels;
using BiliFlow.App.Views;
using Microsoft.Extensions.DependencyInjection;

namespace BiliFlow.App;

/// <summary>Avalonia 应用对象；只负责装载 XAML 与创建主窗口。</summary>
public partial class App : Application
{
    /// <summary>由 <see cref="Program"/> 在启动时注入的组合根容器。</summary>
    internal static IServiceProvider Services { get; set; } = null!;

    /// <inheritdoc />
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var viewModel = Services.GetRequiredService<MainWindowViewModel>();
            desktop.MainWindow = new MainWindow { DataContext = viewModel };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
