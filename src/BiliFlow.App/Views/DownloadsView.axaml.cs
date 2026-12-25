using Avalonia.Controls;
using Avalonia.Interactivity;
using BiliFlow.App.ViewModels;

namespace BiliFlow.App.Views;

public partial class DownloadsView : UserControl
{
    public DownloadsView() => InitializeComponent();

    private void RefreshHistory(object? sender, RoutedEventArgs e)
    {
        if (DataContext is DownloadsViewModel vm && vm.History.SearchCommand.CanExecute(null))
        {
            vm.History.SearchCommand.Execute(null);
        }
    }
}
