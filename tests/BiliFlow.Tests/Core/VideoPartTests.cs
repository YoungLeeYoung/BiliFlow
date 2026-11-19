using BiliFlow.Core.Models;
using Shouldly;

namespace BiliFlow.Tests.Core;

public sealed class VideoPartTests
{
    [Theory]
    [InlineData(1, "开场", "P1 开场")]
    [InlineData(3, "第三集", "P3 第三集")]
    public void DisplayText_PrefixesPageNumber(int page, string title, string expected)
        => new VideoPart(page, title, null).DisplayText.ShouldBe(expected);

    [Theory]
    [InlineData("P2")]
    [InlineData("p2")]
    [InlineData("2")]
    [InlineData("")]
    [InlineData("   ")]
    public void DisplayText_WhenTitleIsMissingOrPlaceholder_UsesPageLabelOnly(string title)
    {
        // 真实场景：yt-dlp 的列表条目没有标题，先用 Pn 占位，不能再拼一次序号（否则出现 "P2 P2"）。
        new VideoPart(2, title, null).DisplayText.ShouldBe("P2");
    }

    [Fact]
    public void DurationText_FormatsMinutesAndHours()
    {
        new VideoPart(1, "标题", null).DurationText.ShouldBe("--:--");
        new VideoPart(1, "标题", TimeSpan.FromSeconds(65)).DurationText.ShouldBe("1:05");
        new VideoPart(1, "标题", TimeSpan.FromSeconds(3725)).DurationText.ShouldBe("1:02:05");
    }
}
