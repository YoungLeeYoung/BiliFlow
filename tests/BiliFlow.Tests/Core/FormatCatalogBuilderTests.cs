using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using Shouldly;

namespace BiliFlow.Tests.Core;

public sealed class FormatCatalogBuilderTests
{
    [Fact]
    public void Build_DerivesOptionsFromActualFormatsSortedByResolution()
    {
        var formats = new[]
        {
            Audio("140", abr: 128, ext: "m4a", size: 3_000_000),
            Audio("30280", abr: 192, ext: "m4a", size: 4_500_000),
            Video("137", height: 1080, fps: 30, codec: "avc1.640028", tbr: 4200, ext: "mp4", size: 60_000_000, note: "1080P 高码率"),
            Video("136", height: 720, fps: 30, codec: "avc1.4d401f", tbr: 2000, ext: "mp4", size: 30_000_000),
            Muxed("18", height: 360, fps: 30, codec: "avc1.42001e", audio: "mp4a.40.2", tbr: 500, ext: "mp4", size: 8_000_000),
        };

        var catalog = FormatCatalogBuilder.Build(formats, OutputContainer.Mp4);

        catalog.HasOptions.ShouldBeTrue();
        catalog.Options.Select(option => option.Height).ShouldBe([1080, 720, 360]);
        catalog.Options[0].Selector.ShouldBe("137+30280", "1080P 是纯视频流，应配最佳音轨（192k）");
        catalog.Options[0].RequiresMerge.ShouldBeTrue();
        catalog.Options[0].EstimatedSizeBytes.ShouldBe(64_500_000);
        catalog.Options[2].RequiresMerge.ShouldBeFalse("360P 是混合流，不需要合并");
        catalog.Options[2].Selector.ShouldBe("18");
        catalog.Options[1].RequiresMerge.ShouldBeTrue();
        catalog.Warning.ShouldBeNull("存在混合流、且编码为 AVC，无需额外提示");
    }

    [Fact]
    public void Build_OnlyMuxedStreams_ProducesSingleOptionsWithoutMerge()
    {
        var formats = new[]
        {
            Muxed("18", height: 360, fps: 30, codec: "avc1.42001e", audio: "mp4a.40.2", tbr: 500, ext: "mp4", size: 8_000_000),
            Muxed("22", height: 720, fps: 30, codec: "avc1.64001f", audio: "mp4a.40.2", tbr: 1500, ext: "mp4", size: 20_000_000),
        };

        var catalog = FormatCatalogBuilder.Build(formats, OutputContainer.Mp4);

        catalog.Options.Count.ShouldBe(2);
        catalog.Options.ShouldAllBe(option => !option.RequiresMerge);
        catalog.Options[0].Selector.ShouldBe("22");
        catalog.Warning.ShouldBeNull();
    }

    [Fact]
    public void Build_HdrAndDolbyLabelsAndCodecFamiliesAreDistinct()
    {
        var formats = new[]
        {
            Audio("30280", abr: 192, ext: "m4a", size: 4_500_000),
            VideoWithNote("399", height: 1080, fps: 60, codec: "av01.0.08M.08", tbr: 5000, ext: "mp4", size: 70_000_000, dynamicRange: "HDR", note: "1080P60 HDR"),
            Video("137", height: 1080, fps: 30, codec: "avc1.640028", tbr: 4200, ext: "mp4", size: 60_000_000),
            Video("100027", height: 1080, fps: 30, codec: "hev1.1.6.L120.90", tbr: 4500, ext: "mp4", size: 65_000_000),
        };

        var catalog = FormatCatalogBuilder.Build(formats, OutputContainer.Mp4);

        catalog.Options.Count.ShouldBe(3, "同一分辨率下不同编码应各自保留一档");
        catalog.Options.ShouldContain(option => option.Label.Contains("HDR", StringComparison.Ordinal));
        catalog.Options.ShouldContain(option => option.Label.Contains("AV1", StringComparison.Ordinal));
        catalog.Options.ShouldContain(option => option.Label.Contains("HEVC", StringComparison.Ordinal));
        catalog.Options.ShouldContain(option => option.Label.Contains("AVC", StringComparison.Ordinal));

        var hdr = catalog.Options.Single(option => option.Label.Contains("HDR", StringComparison.Ordinal));
        hdr.Fps.ShouldBe(60);
        hdr.Label.ShouldContain("60fps");
        catalog.Warning.ShouldNotBeNull();
        catalog.Warning.ShouldContain("mkv", customMessage: "mp4 + HEVC/AV1 应提示改用 mkv");
    }

    [Fact]
    public void Build_DeduplicatesSameQualityKeepingBestBitrate()
    {
        var formats = new[]
        {
            Audio("30280", abr: 192, ext: "m4a", size: 4_500_000),
            Muxed("137m", height: 1080, fps: 30, codec: "avc1.640028", audio: "mp4a.40.2", tbr: 2000, ext: "mp4", size: 40_000_000),
            Video("137", height: 1080, fps: 30, codec: "avc1.640028", tbr: 4200, ext: "mp4", size: 60_000_000),
        };

        var catalog = FormatCatalogBuilder.Build(formats, OutputContainer.Mp4);

        catalog.Options.Count.ShouldBe(1);
        catalog.Options[0].Selector.ShouldBe("137+30280");
        catalog.Options[0].RequiresMerge.ShouldBeTrue();
    }

    [Fact]
    public void Build_AudioOnlyContent_ProducesAudioOptionsWithWarning()
    {
        var formats = new[]
        {
            Audio("30280", abr: 192, ext: "m4a", size: 4_500_000),
            Audio("30216", abr: 64, ext: "m4a", size: 1_500_000),
        };

        var catalog = FormatCatalogBuilder.Build(formats, OutputContainer.Mp4);

        catalog.Options.Count.ShouldBe(2);
        catalog.Options.ShouldAllBe(option => option.IsAudioOnly && !option.RequiresMerge);
        catalog.Options[0].Label.ShouldContain("仅音频");
        catalog.Options[0].Label.ShouldContain("192");
        catalog.Warning.ShouldNotBeNull();
        catalog.Warning.ShouldContain("音频");
    }

    [Fact]
    public void Build_EmptyFormats_ReturnsEmptyCatalogWithWarning()
    {
        var catalog = FormatCatalogBuilder.Build([], OutputContainer.Mp4);

        catalog.HasOptions.ShouldBeFalse();
        catalog.Default.ShouldBeNull();
        catalog.Warning.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Build_VideoWithoutAudioTrack_ReturnsActionableWarning()
    {
        var formats = new[]
        {
            Video("137", height: 1080, fps: 30, codec: "avc1.640028", tbr: 4200, ext: "mp4", size: 60_000_000),
        };

        var catalog = FormatCatalogBuilder.Build(formats, OutputContainer.Mp4);

        catalog.HasOptions.ShouldBeFalse();
        catalog.Warning.ShouldNotBeNull();
        catalog.Warning.ShouldContain("音轨");
    }

    [Fact]
    public void Build_ResolutionMissing_StillProducesSelectableOption()
    {
        var formats = new[]
        {
            Audio("30280", abr: 192, ext: "m4a", size: 4_500_000),
            Video("999", height: null, fps: null, codec: "avc1.640028", tbr: 900, ext: "mp4", size: 10_000_000),
        };

        var catalog = FormatCatalogBuilder.Build(formats, OutputContainer.Mp4);

        catalog.HasOptions.ShouldBeTrue();
        catalog.Options[0].Label.ShouldContain("未知分辨率");
        catalog.Options[0].Height.ShouldBeNull();
    }

    [Fact]
    public void Build_RealWorldVideoWithThreeCodecsAndNoSizes_ProducesOneOptionPerCodec()
    {
        // 取自真实探测（yt-dlp 2026.10.26，BV17x411w7KC?p=2）：
        // 1080P25 SDR 提供 AVC/HEVC/AV1 三种纯视频流，音频只有 filesize_approx。
        var formats = new[]
        {
            Audio("30280", abr: 192.5, ext: "m4a", size: 4_950_000),
            RealVideo("30080", codec: "avc1.640032", tbr: 2100),
            RealVideo("100113", codec: "hev1.1.6.L150.90", tbr: 1800),
            RealVideo("100026", codec: "av01.0.08M.08.0.110.01.01.01.0", tbr: 1700),
        };

        var catalog = FormatCatalogBuilder.Build(formats, OutputContainer.Mp4);

        catalog.Options.Count.ShouldBe(3);
        catalog.Options.ShouldAllBe(option => option.RequiresMerge);
        catalog.Options.Select(option => option.Label).ShouldBe(["1080P · AVC · 需合并", "1080P · HEVC · 需合并", "1080P · AV1 · 需合并"]);
        catalog.Options.Select(option => option.Selector).ShouldBe(["30080+30280", "100113+30280", "100026+30280"]);

        // 视频流没有大小、音频只有近似大小：估算值就是音频的近似大小，不能显示为 0。
        catalog.Options[0].EstimatedSizeBytes.ShouldBe(4_950_000);
        catalog.Options[0].SizeText.ShouldBe("4.7 MB");

        catalog.Warning.ShouldNotBeNull();
        catalog.Warning.ShouldContain("需要 FFmpeg 合并");
        catalog.Warning.ShouldContain("mkv");
    }

    private static VideoFormat RealVideo(string id, string codec, double tbr) => new()
    {
        FormatId = id,
        Extension = "mp4",
        VideoCodec = codec,
        AudioCodec = "none",
        Width = 1920,
        Height = 1080,
        Fps = 25.0,
        TotalBitrateKbps = tbr,
        FileSizeBytes = null,
        DynamicRange = "SDR",
    };

    private static VideoFormat Audio(string id, double abr, string ext, long? size) => new()
    {
        FormatId = id,
        Extension = ext,
        AudioCodec = "mp4a.40.2",
        AudioBitrateKbps = abr,
        FileSizeBytes = size,
        VideoCodec = "none",
    };

    private static VideoFormat Video(
        string id,
        int? height,
        double? fps,
        string codec,
        double tbr,
        string ext,
        long? size,
        string? note = null) => new()
        {
            FormatId = id,
            Extension = ext,
            VideoCodec = codec,
            AudioCodec = "none",
            Height = height,
            Fps = fps,
            TotalBitrateKbps = tbr,
            FileSizeBytes = size,
            FormatNote = note,
        };

    private static VideoFormat VideoWithNote(
        string id,
        int? height,
        double? fps,
        string codec,
        double tbr,
        string ext,
        long? size,
        string? dynamicRange,
        string? note) => new()
        {
            FormatId = id,
            Extension = ext,
            VideoCodec = codec,
            AudioCodec = "none",
            Height = height,
            Fps = fps,
            TotalBitrateKbps = tbr,
            FileSizeBytes = size,
            FormatNote = note,
            DynamicRange = dynamicRange,
        };

    private static VideoFormat Muxed(
        string id,
        int? height,
        double? fps,
        string codec,
        string audio,
        double tbr,
        string ext,
        long? size) => new()
        {
            FormatId = id,
            Extension = ext,
            VideoCodec = codec,
            AudioCodec = audio,
            Height = height,
            Fps = fps,
            TotalBitrateKbps = tbr,
            FileSizeBytes = size,
        };
}
