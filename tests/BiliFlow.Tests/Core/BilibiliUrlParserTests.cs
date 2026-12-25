using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using Shouldly;

namespace BiliFlow.Tests.Core;

public sealed class BilibiliUrlParserTests
{
    [Theory]
    [InlineData("season")]
    [InlineData("series")]
    public void SpaceListIsNormalizedAndRestrictedToBilibili(string type)
    {
        var result = BilibiliUrlParser.TryParse($"https://space.bilibili.com/123/lists/456?ref=x&type={type}");
        result.TargetUrl.ShouldBe($"https://space.bilibili.com/123/lists/456?type={type}");
        BilibiliUrlParser.TryParse("https://space.bilibili.com.example.org/1/lists/2").Failed.ShouldBeTrue();
    }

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
    public void TryParse_ShortLink_IsReportedAsNeedingResolution()
    {
        var result = BilibiliUrlParser.TryParse("https://b23.tv/abcdefg");

        result.Succeeded.ShouldBeFalse();
        result.Failed.ShouldBeFalse("短链不是错误，只是还需要跟随跳转");
        result.RequiresShortLinkResolution.ShouldBeTrue();
        result.ShortLink.ShouldNotBeNull();
        result.ShortLink!.Host.ShouldBe("b23.tv");
    }

    [Fact]
    public void TryParse_ShortLinkWithChinesePunctuation_TrimsTail()
    {
        var result = BilibiliUrlParser.TryParse("看这个 https://b23.tv/abcdefg。");

        result.RequiresShortLinkResolution.ShouldBeTrue();
        result.ShortLink!.AbsolutePath.ShouldBe("/abcdefg");
    }
}
