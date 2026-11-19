using BiliFlow.Core.Services;
using Shouldly;

namespace BiliFlow.Tests.Core;

public sealed class PartTitleNormalizerTests
{
    [Theory]
    // 实测 yt-dlp 输出：视频标题 + pNN + 分 P 标题
    [InlineData("【MV】保加利亚妖王AZIS视频合辑", "【MV】保加利亚妖王AZIS视频合辑 p02 Imash li surce", 2, "Imash li surce")]
    [InlineData("三集连载示例", "三集连载示例 p1 第一集 开场", 1, "第一集 开场")]
    [InlineData("示例标题", "示例标题 P10 - 第十集", 10, "第十集")]
    [InlineData("示例标题", "p3 只有分 P 前缀", 3, "只有分 P 前缀")]
    public void Normalize_StripsVideoTitleAndPartPrefix(string videoTitle, string partTitle, int page, string expected)
        => PartTitleNormalizer.Normalize(videoTitle, partTitle, page).ShouldBe(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("示例标题")]
    [InlineData("示例标题 p2")]
    public void Normalize_FallsBackToPagePlaceholder(string? partTitle)
        => PartTitleNormalizer.Normalize("示例标题", partTitle, 4).ShouldBe("P4");

    [Theory]
    [InlineData("BV17x411w7KC", "BV17x411w7KC", 1)]
    [InlineData("BV17x411w7KC_p2", "BV17x411w7KC", 2)]
    [InlineData("BV17x411w7KC_P10", "BV17x411w7KC", 10)]
    [InlineData("av170001_p3", "av170001", 3)]
    public void TryParsePartId_SplitsSuffixedId(string input, string expectedId, int expectedPage)
    {
        PartTitleNormalizer.TryParsePartId(input, out var videoId, out var page).ShouldBeTrue();

        videoId.ShouldBe(expectedId);
        page.ShouldBe(expectedPage);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("BV17x411w7KC_x2")]
    public void TryParsePartId_RejectsUnsupportedSuffix(string? input)
        => PartTitleNormalizer.TryParsePartId(input, out _, out _).ShouldBeFalse();
}
