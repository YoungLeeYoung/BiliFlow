using System;
using System.Globalization;
using System.IO;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

namespace BiliFlow.App.Converters;

/// <summary>
/// 把封面字节解码为位图。解码失败返回 <c>null</c>（封面只是装饰，不能影响探测结果）。
/// 放在 View 层是为了让 ViewModel 不依赖 Avalonia，从而可以单元测试。
/// </summary>
public sealed class ByteArrayToBitmapConverter : IValueConverter
{
    /// <summary>共享实例（无状态）。</summary>
    public static readonly ByteArrayToBitmapConverter Instance = new();

    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not byte[] { Length: > 0 } bytes)
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            return new Bitmap(stream);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException or IOException)
        {
            // 不是受支持的图片格式：显示占位即可。
            return null;
        }
    }

    /// <inheritdoc />
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException("封面字节不支持回写。");
}
