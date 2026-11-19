using BiliFlow.Core.Models;

namespace BiliFlow.App.ViewModels;

/// <summary>容器格式下拉项：枚举值 + 面向用户的说明。</summary>
/// <param name="Value">容器枚举值。</param>
/// <param name="Label">展示文本。</param>
public sealed record ContainerChoice(OutputContainer Value, string Label)
{
    /// <inheritdoc />
    public override string ToString() => Label;
}
