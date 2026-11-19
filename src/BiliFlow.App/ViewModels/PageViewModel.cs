namespace BiliFlow.App.ViewModels;

/// <summary>
/// 带固定标题与说明文字的页面基类。
/// 这些属性是真实状态（不是常量表达式），因此可在 XAML 中直接绑定。
/// </summary>
public abstract class PageViewModel : ViewModelBase
{
    /// <summary>创建页面。</summary>
    protected PageViewModel(string title, string description)
    {
        Title = title;
        Description = description;
    }

    /// <summary>页面标题。</summary>
    public string Title { get; }

    /// <summary>页面说明（当前阶段能力）。</summary>
    public string Description { get; }
}
