using BiliFlow.Core.Models;
using Shouldly;

namespace BiliFlow.Tests.Core;

public sealed class BiliVideoIdTests
{
    [Theory]
    [InlineData("BV1xx411c7mD", "BV1xx411c7mD", BiliIdKind.Bv)]
    [InlineData("bv1xx411c7mD", "BV1xx411c7mD", BiliIdKind.Bv)]
    [InlineData("  BV1xx411c7mD  ", "BV1xx411c7mD", BiliIdKind.Bv)]
    [InlineData("av170001", "av170001", BiliIdKind.Av)]
    [InlineData("AV170001", "av170001", BiliIdKind.Av)]
    [InlineData("Av00170001", "av00170001", BiliIdKind.Av)]
    public void TryParse_AcceptsSupportedForms(string input, string expectedValue, BiliIdKind expectedKind)
    {
        BiliVideoId.TryParse(input, out var id).ShouldBeTrue();

        id.ShouldNotBeNull();
        id.Value.ShouldBe(expectedValue);
        id.Kind.ShouldBe(expectedKind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("BV1xx411c7m")]
    [InlineData("BV1xx411c7mDx")]
    [InlineData("BV1xx411c7m!")]
    [InlineData("av")]
    [InlineData("av17000a")]
    [InlineData("170001")]
    public void TryParse_RejectsInvalidForms(string? input)
    {
        BiliVideoId.TryParse(input, out var id).ShouldBeFalse();
        id.ShouldBeNull();
    }

    [Fact]
    public void CanonicalUrl_OmitsPageForFirstPart()
    {
        BiliVideoId.TryParse("BV1xx411c7mD", out var id).ShouldBeTrue();

        id!.CanonicalUrl().ShouldBe("https://www.bilibili.com/video/BV1xx411c7mD");
        id.CanonicalUrl(1).ShouldBe("https://www.bilibili.com/video/BV1xx411c7mD");
        id.CanonicalUrl(2).ShouldBe("https://www.bilibili.com/video/BV1xx411c7mD?p=2");
    }

    [Fact]
    public void Equality_IsValueBased()
    {
        BiliVideoId.TryParse("av170001", out var first).ShouldBeTrue();
        BiliVideoId.TryParse("AV170001", out var second).ShouldBeTrue();

        first.ShouldBe(second);
        first!.GetHashCode().ShouldBe(second!.GetHashCode());
    }
}
