using BiliFlow.Core;
using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using Shouldly;

namespace BiliFlow.Tests.Core;

public sealed class FormatSelectionPolicyTests
{
    [Fact]
    public void Evaluate_MergeWithoutFfmpeg_BlocksWithActionableError()
    {
        var check = FormatSelectionPolicy.Evaluate(MergeQuality("AVC"), OutputContainer.Mp4, ffmpegAvailable: false);

        check.CanProceed.ShouldBeFalse();
        check.RequiresFfmpeg.ShouldBeTrue();
        check.Error.ShouldBe(AppError.ToolMissingFfmpeg);
        check.Error!.UserMessage.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Evaluate_MergeWithFfmpeg_AllowsDownload()
    {
        var check = FormatSelectionPolicy.Evaluate(MergeQuality("AVC"), OutputContainer.Mp4, ffmpegAvailable: true);

        check.CanProceed.ShouldBeTrue();
        check.RequiresFfmpeg.ShouldBeTrue();
        check.Warning.ShouldBeNull("AVC + MP4 是兼容组合");
        check.Error.ShouldBeNull();
    }

    [Theory]
    [InlineData("AV1")]
    [InlineData("VP9")]
    [InlineData("HEVC")]
    public void Evaluate_NewCodecInMp4_WarnsButDoesNotBlock(string codec)
    {
        var check = FormatSelectionPolicy.Evaluate(MergeQuality(codec), OutputContainer.Mp4, ffmpegAvailable: true);

        check.CanProceed.ShouldBeTrue();
        check.Warning.ShouldNotBeNullOrWhiteSpace();
        check.Warning!.ShouldContain("MKV");
    }

    [Theory]
    [InlineData("AV1")]
    [InlineData("VP9")]
    [InlineData("HEVC")]
    public void Evaluate_NewCodecInMkv_HasNoWarning(string codec)
    {
        var check = FormatSelectionPolicy.Evaluate(MergeQuality(codec), OutputContainer.Mkv, ffmpegAvailable: true);

        check.CanProceed.ShouldBeTrue();
        check.Warning.ShouldBeNull();
    }

    [Fact]
    public void Evaluate_AudioOnly_DoesNotRequireFfmpegButWarns()
    {
        var quality = new QualityOption
        {
            Label = "仅音频",
            Selector = "30280",
            IsAudioOnly = true,
            AudioFormatId = "30280",
        };

        var check = FormatSelectionPolicy.Evaluate(quality, OutputContainer.Mp4, ffmpegAvailable: false);

        check.CanProceed.ShouldBeTrue();
        check.RequiresFfmpeg.ShouldBeFalse();
        check.Warning.ShouldNotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("AVC", OutputContainer.Mp4, null)]
    [InlineData(null, OutputContainer.Mp4, null)]
    [InlineData("AV1", OutputContainer.Mkv, null)]
    [InlineData("AV1", OutputContainer.Mp4, "AV1")]
    [InlineData("VP9", OutputContainer.Mp4, "VP9")]
    [InlineData("HEVC", OutputContainer.Mp4, "HEVC")]
    public void ContainerCompatibilityWarning_ReportsOnlyRealMismatches(
        string? codec,
        OutputContainer container,
        string? expectedFragment)
    {
        var warning = FormatSelectionPolicy.ContainerCompatibilityWarning(codec, container);

        if (expectedFragment is null)
        {
            warning.ShouldBeNull();
        }
        else
        {
            warning.ShouldNotBeNullOrWhiteSpace();
            warning!.ShouldContain(expectedFragment);
        }
    }

    [Theory]
    [InlineData("AV1", OutputContainer.Mkv)]
    [InlineData("VP9", OutputContainer.Mkv)]
    [InlineData("HEVC", OutputContainer.Mkv)]
    [InlineData("AVC", OutputContainer.Mp4)]
    [InlineData(null, OutputContainer.Mp4)]
    public void RecommendContainer_FollowsCodecFamily(string? codec, OutputContainer expected)
        => FormatSelectionPolicy.RecommendContainer(codec).ShouldBe(expected);

    private static QualityOption MergeQuality(string codec) => new()
    {
        Label = "1080P · " + codec,
        Selector = "137+30280",
        Height = 1080,
        Codec = codec,
        RequiresMerge = true,
        VideoFormatId = "137",
        AudioFormatId = "30280",
    };
}
