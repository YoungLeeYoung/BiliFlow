using Avalonia.Controls;
using Avalonia.Controls.Notifications;
using Avalonia.Interactivity;
using BiliFlow.App.ViewModels;
using BiliFlow.Core.Models;

namespace BiliFlow.App.Views;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "Avalonia owns the window lifetime. OnClosed disposes the tray icon created in OnOpened.")]
public partial class MainWindow : Window
{
    private TrayIcon? _tray;
    private WindowNotificationManager? _notifications;

    public MainWindow()
    {
        InitializeComponent();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (DataContext is not MainWindowViewModel vm || _tray is not null)
        {
            return;
        }

        _notifications = new WindowNotificationManager(this) { MaxItems = 2, Position = NotificationPosition.BottomRight };
        var open = new NativeMenuItem("打开 BiliFlow");
        open.Click += (_, _) => RestoreWindow();
        var exit = new NativeMenuItem("退出并保留未完成任务");
        exit.Click += (_, _) => Close();
        _tray = new TrayIcon
        {
            Icon = Icon,
            ToolTipText = "BiliFlow",
            Menu = new NativeMenu
            {
                Items =
                {
                    open,
                    new NativeMenuItem("全部暂停") { Command = vm.Queue.PauseAllCommand },
                    new NativeMenuItem("全部继续") { Command = vm.Queue.ResumeAllCommand },
                    new NativeMenuItemSeparator(),
                    exit,
                },
            },
            IsVisible = true,
        };
        _tray.Clicked += (_, _) => RestoreWindow();
        vm.Queue.JobEnded += OnJobEnded;
    }

    private void MinimizeToTray(object? sender, RoutedEventArgs e)
    {
        if (_tray is not null)
        {
            WindowState = WindowState.Minimized;
            ShowInTaskbar = false;
        }
    }

    internal void RestoreWindow()
    {
        ShowInTaskbar = true;
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        if (_tray is not null)
        {
            _tray.ToolTipText = "BiliFlow";
        }
    }

    private void OnJobEnded(object? sender, DownloadJobSnapshot job)
    {
        var success = job.State == DownloadJobState.Completed;
        var title = success ? "下载完成" : "下载失败";
        if (WindowState == WindowState.Minimized && _tray is not null)
        {
            _tray.ToolTipText = $"BiliFlow · {title}，点击查看";
        }
        else
        {
            _notifications?.Show(new Notification(title, job.Title, success ? NotificationType.Success : NotificationType.Error));
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.Queue.JobEnded -= OnJobEnded;
        }

        _tray?.Dispose();
        _tray = null;
        base.OnClosed(e);
    }
}
