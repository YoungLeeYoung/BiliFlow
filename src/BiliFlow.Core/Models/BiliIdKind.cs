namespace BiliFlow.Core.Models;

/// <summary>B 站视频标识的类型。</summary>
public enum BiliIdKind
{
    /// <summary>BV 号，形如 <c>BV1xx411c7mD</c>（共 12 个字符）。</summary>
    Bv,

    /// <summary>av 号，形如 <c>av170001</c>。</summary>
    Av,
}
