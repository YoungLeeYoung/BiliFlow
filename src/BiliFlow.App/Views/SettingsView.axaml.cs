using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using BiliFlow.App.ViewModels;

namespace BiliFlow.App.Views;

/// <summary>设置页。</summary>
public partial class SettingsView : UserControl
{
    /// <summary>初始化视图。</summary>
    public SettingsView() => InitializeComponent();

    private async void BrowseDirectory(object? sender, RoutedEventArgs e) => await PickAsync("folder").ConfigureAwait(true);

    private async void Import(object? sender, RoutedEventArgs e) => await PickAsync("import").ConfigureAwait(true);

    private async void Export(object? sender, RoutedEventArgs e) => await PickAsync("export").ConfigureAwait(true);

    private async Task PickAsync(string action)
    {
        if (DataContext is not SettingsViewModel vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
        {
            return;
        }

        try
        {
            if (action == "folder")
            {
                var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "下载目录" }).ConfigureAwait(true);
                if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
                {
                    vm.DownloadDirectory = path;
                }
            }
            else if (action == "import")
            {
                var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "导入下载偏好" }).ConfigureAwait(true);
                if (files.Count > 0)
                {
                    await using var input = await files[0].OpenReadAsync().ConfigureAwait(true);
                    await vm.ImportAsync(input).ConfigureAwait(true);
                }
            }
            else
            {
                var target = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    SuggestedFileName = "BiliFlow-preferences.json",
                    DefaultExtension = "json",
                }).ConfigureAwait(true);
                if (target is not null)
                {
                    await using var output = await target.OpenWriteAsync().ConfigureAwait(true);
                    output.SetLength(0);
                    await vm.ExportAsync(output).ConfigureAwait(true);
                }
            }
        }
        catch (Exception ex)
        {
            vm.Notify("文件操作失败：" + ex.Message);
        }
    }
}
