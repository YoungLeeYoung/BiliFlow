using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using Shouldly;

namespace BiliFlow.Tests.Core;

public sealed class BilibiliUrlParserTests
{
    [Theory]
    [InlineData("BV1xx411c7mD", "BV1xx411c7mD", BiliIdKind.Bv, null)]
    [InlineData("  BV1xx411c7mD  ", "BV1xx411c7mD", BiliIdKind.Bv, null)]
    [InlineData("av170001", "av170001", BiliIdKind.Av, null)]
    [InlineData("AV170001", "av170001", BiliIdKind.Av, null)]
    [InlineData("https://www.bilibili.com/video/BV1xx411c7mD", "BV1xx411c7mD", BiliIdKind.Bv, null)]
    [InlineData("https://www.bilibili.com/video/BV1xx411c7mD/", "BV1xx411c7mD", BiliIdKind.Bv, null)]
    [InlineData("https://www.bilibili.com/video/BV1xx411c7mD/?p=3", "BV1xx411c7mD", BiliIdKind.Bv, 3)]
    [InlineData("https://m.bilibili.com/video/av170001?p=2", "av170001", BiliIdKind.Av, 2)]
    [InlineData("https://www.bilibili.com/video/BV1xx411c7mD?spm_id_from=333.999&p=4", "BV1xx411c7mD", BiliIdKind.Bv, 4)]
    [InlineData("看这个 https://www.bilibili.com/video/BV1xx411c7mD 很不错", "BV1xx411c7mD", BiliIdKind.Bv, null)]
    [InlineData("（https://www.bilibili.com/video/BV1xx411c7mD?p=2）", "BV1xx411c7mD", BiliIdKind.Bv, 2)]
    [InlineData("www.bilibili.com/video/BV1xx411c7mD", "BV1xx411c7mD", BiliIdKind.Bv, null)]
    [InlineData("https://www.bilibili.com/video/BV1xx411c7mD?p=0", "BV1xx411c7mD", BiliIdKind.Bv, null)]
    [InlineData("https://www.bilibili.com/video/BV1xx411c7mD?p=abc", "BV1xx411c7mD", BiliIdKind.Bv, null)]
    public void TryParse_ValidInput_ReturnsNormalizedReference(
        string input,
        string expectedId,
        BiliIdKind expectedKind,
        int? expectedPage)
    {
        var result = BilibiliUrlParser.TryParse(input);

        result.Succeeded.ShouldBeTrue();
        result.Error.ShouldBeNull();
        result.Reference.ShouldNotBeNull();
        result.Reference.VideoId.Value.ShouldBe(expectedId);
        result.Reference.VideoId.Kind.ShouldBe(expectedKind);
        result.Reference.Page.ShouldBe(expectedPage);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("这不是链接")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://space.bilibili.com/123456")]
    [InlineData("https://www.bilibili.com/video/xx123")]
    [InlineData("https://www.bilibili.com/bangumi/play/ep123456")]
    public void TryParse_InvalidInput_ReturnsUserFacingError(string? input)
    {
        var result = BilibiliUrlParser.TryParse(input);

        result.Succeeded.ShouldBeFalse();
        result.Reference.ShouldBeNull();
        result.Error.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void TryParse_ShortLink_IsRejectedExplicitly()
    {
        var result = BilibiliUrlParser.TryParse("https://b23.tv/abcdefg");

        result.Succeeded.ShouldBeFalse();
        result.Error.ShouldNotBeNull();
        result.Error.ShouldContain("b23.tv");
    }
}
