using CommunityToolkit.Mvvm.ComponentModel;

namespace BiliFlow.App.ViewModels;

/// <summary>可观察对象基类；页面与主窗口 ViewModel 均派生自它，供 ViewLocator 识别。</summary>
public abstract class ViewModelBase : ObservableObject
{
}
