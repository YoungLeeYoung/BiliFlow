using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using Shouldly;

namespace BiliFlow.Tests.Core;

/// <summary>
/// 下载参数属于"契约"：这里用金标准列表整体比对，
/// 任何无意改动（少一个 <c>--no-playlist</c>、顺序错位）都会立刻失败。
/// </summary>
public sealed class YtDlpDownloadArgumentsTests
{
    private const string OutputDirectory = @"D:\Videos\BiliFlow";
    private const string ResultFile = @"C:\Temp\jobs\1\result.txt";
    private const string FfmpegDirectory = @"D:\Github\BiliFlow\tools\ffmpeg";

    [Theory]
    [InlineData(OutputContainer.Mp3, "mp3")]
    [InlineData(OutputContainer.M4a, "m4a")]
    public void AudioExtractionSelectsFfmpegWithoutVideoMerge(OutputContainer container, string format)
    {
        var spec = CreateSpec(AudioQuality(), container);
        var args = YtDlpDownloadArguments.Build(spec, FfmpegDirectory, ResultFile).ToList();
        args.ShouldContain("--extract-audio");
        args.ShouldContain("--ffmpeg-location");
        args.ShouldNotContain("--merge-output-format");
        args[args.IndexOf("--audio-format") + 1].ShouldBe(format);
        FormatSelectionPolicy.Evaluate(spec.Quality, container, false).CanProceed.ShouldBeFalse();
    }

    [Theory]
    [InlineData(true, false, "all,-danmaku")]
    [InlineData(false, true, "danmaku")]
    [InlineData(true, true, "all")]
    public void SubtitleAndDanmakuSelectionsAreIndependent(bool subtitles, bool danmaku, string languages)
    {
        var spec = CreateSpec(MergeQuality(), OutputContainer.Mp4) with
        {
            Extras = new MediaExtras(subtitles, true, danmaku),
        };
        var args = YtDlpDownloadArguments.Build(spec, FfmpegDirectory, ResultFile).ToList();
        args.ShouldContain("--write-thumbnail");
        args.ShouldContain("--write-subs");
        args[args.IndexOf("--sub-langs") + 1].ShouldBe(languages);
    }

    [Fact]
    public void DifferentAudioExportsUseIndependentIntermediateFiles()
    {
        var spec = CreateSpec(AudioQuality(), OutputContainer.Mp3);
        MediaFileName.Stem(spec).ShouldNotBe(MediaFileName.Stem(spec with { Container = OutputContainer.M4a }));
    }

    [Fact]
    public void CustomNamingEscapesPathsAndTemplatesAndKeepsPageIdentity()
    {
        var spec = CreateSpec(MergeQuality(), OutputContainer.Mp4, 3) with
        {
            UploaderName = "../name/%(title)s",
            Extras = new MediaExtras(NameTemplate: "{uploader} / {title} - P{page} - {partTitle}"),
        };
        var name = MediaFileName.Stem(spec).ShouldNotBeNull();
        name.ShouldNotContain("/");
        name.ShouldNotContain("%");
        name.ShouldContain("示例标题 - P003 - 第二个分P");
        name.ShouldEndWith("[BV1xx411c7mD_p003]");
    }

    [Fact]
    public void RateLimitUsesBytesPerSecond()
    {
        var spec = CreateSpec(MergeQuality(), OutputContainer.Mp4, page: 3);
        var arguments = YtDlpDownloadArguments.Build(spec, FfmpegDirectory, ResultFile, 2).ToList();
        arguments.ShouldContain("--limit-rate");
        arguments[arguments.IndexOf("--limit-rate") + 1].ShouldBe("2097152");
    }

    [Fact]
    public void Build_MergeQuality_IncludesMergeAndFfmpegLocation()
    {
        var spec = CreateSpec(MergeQuality(), OutputContainer.Mp4, page: 3);

        var arguments = YtDlpDownloadArguments.Build(spec, FfmpegDirectory, ResultFile);

        arguments.ShouldBe(
        [
            "--ignore-config",
            "--no-warnings",
            "--color", "never",
            "--newline",
            "--progress-delta", "0.5",
            "--progress-template", "download:biliflow-progress:%(progress)j",
            "--no-simulate",
            "--no-playlist",
            "--continue",
            "--windows-filenames",
            "--trim-filenames", "150",
            "--retries", "3",
            "--paths", OutputDirectory,
            "--output", "%(title)s [%(id)s].%(ext)s",
            "--print-to-file", "after_move:filepath", ResultFile,
            "--format", "137+30280/bv*+ba/b",
            "--merge-output-format", "mp4",
            "--ffmpeg-location", FfmpegDirectory,
            "--no-overwrites",
            "https://www.bilibili.com/video/BV1xx411c7mD?p=3",
        ]);

        arguments[^1].ShouldBe(spec.CanonicalUrl);
    }

    [Fact]
    public void Build_AudioOnlyQuality_OmitsMergeArguments()
    {
        var spec = CreateSpec(AudioQuality(), OutputContainer.Mp4);

        var arguments = YtDlpDownloadArguments.Build(spec, FfmpegDirectory, ResultFile);

        arguments.ShouldBe(
        [
            "--ignore-config",
            "--no-warnings",
            "--color", "never",
            "--newline",
            "--progress-delta", "0.5",
            "--progress-template", "download:biliflow-progress:%(progress)j",
            "--no-simulate",
            "--no-playlist",
            "--continue",
            "--windows-filenames",
            "--trim-filenames", "150",
            "--retries", "3",
            "--paths", OutputDirectory,
            "--output", "%(title)s [%(id)s].%(ext)s",
            "--print-to-file", "after_move:filepath", ResultFile,
            "--format", "30280/ba/b",
            "--no-overwrites",
            "https://www.bilibili.com/video/BV1xx411c7mD",
        ]);

        arguments.ShouldNotContain("--merge-output-format");
        arguments.ShouldNotContain("--ffmpeg-location");
    }

    [Fact]
    public void Build_MkvWithCookiesAndOverwrite_ProducesExpectedTail()
    {
        var spec = CreateSpec(MergeQuality(), OutputContainer.Mkv) with
        {
            CookiesFilePath = @"C:\Temp\cookies.txt",
            OverwriteExisting = true,
        };

        var arguments = YtDlpDownloadArguments.Build(spec, ffmpegDirectory: null, ResultFile);

        arguments.ShouldContain("--merge-output-format");
        arguments[arguments.Count - 6].ShouldBe("--merge-output-format");
        arguments[arguments.Count - 5].ShouldBe("mkv");
        arguments[arguments.Count - 4].ShouldBe("--cookies");
        arguments[arguments.Count - 3].ShouldBe(@"C:\Temp\cookies.txt");
        arguments[arguments.Count - 2].ShouldBe("--force-overwrites");
        arguments[^1].ShouldBe(spec.CanonicalUrl);

        arguments.ShouldNotContain("--ffmpeg-location");
    }

    [Fact]
    public void Build_MuxedQuality_DoesNotEmitMergeArguments()
    {
        var muxed = new QualityOption { Label = "360P", Selector = "18", Height = 360 };
        var spec = CreateSpec(muxed, OutputContainer.Mp4);

        var arguments = YtDlpDownloadArguments.Build(spec, FfmpegDirectory, ResultFile);

        arguments.ShouldNotContain("--merge-output-format");
        arguments[arguments.ToList().IndexOf("--format") + 1].ShouldBe("18/bv*+ba/b");
    }

    [Theory]
    [InlineData("137+30280", false, "137+30280/bv*+ba/b")]
    [InlineData("bv*+ba/b", false, "bv*+ba/b")]
    [InlineData("", false, "bv*+ba/b")]
    [InlineData("  ", false, "bv*+ba/b")]
    [InlineData("30280", true, "30280/ba/b")]
    [InlineData("ba/b", true, "ba/b")]
    public void BuildFormatSelector_AppendsFallbackChainExactlyOnce(string selector, bool audioOnly, string expected)
    {
        var quality = new QualityOption
        {
            Label = "test",
            Selector = selector,
            IsAudioOnly = audioOnly,
        };

        YtDlpDownloadArguments.BuildFormatSelector(quality).ShouldBe(expected);
    }

    [Fact]
    public void ContainerArgument_MapsOnlyMkvToMkv()
    {
        YtDlpDownloadArguments.ContainerArgument(OutputContainer.Mp4).ShouldBe("mp4");
        YtDlpDownloadArguments.ContainerArgument(OutputContainer.Mkv).ShouldBe("mkv");
    }

    [Fact]
    public void Build_WithoutOutputDirectory_Throws()
    {
        var spec = CreateSpec(MergeQuality(), OutputContainer.Mp4) with { OutputDirectory = "  " };

        Should.Throw<ArgumentException>(() => YtDlpDownloadArguments.Build(spec, null, ResultFile));
    }

    private static DownloadSpec CreateSpec(QualityOption quality, OutputContainer container, int? page = null)
        => new(
            Reference: new VideoReference(ParseId("BV1xx411c7mD"), page),
            Title: "示例标题",
            PageIndex: page,
            PartTitle: page is null ? null : "第二个分P",
            Quality: quality,
            Container: container,
            OutputDirectory: OutputDirectory,
            IsMultiPart: page is not null,
            ExpectedSizeBytes: quality.EstimatedSizeBytes,
            ExpectedDuration: TimeSpan.FromSeconds(245));

    private static QualityOption MergeQuality() => new()
    {
        Label = "1080P · AVC · 需合并",
        Selector = "137+30280",
        Height = 1080,
        Fps = 30,
        Codec = "AVC",
        EstimatedSizeBytes = 64_500_000,
        RequiresMerge = true,
        VideoFormatId = "137",
        AudioFormatId = "30280",
    };

    private static QualityOption AudioQuality() => new()
    {
        Label = "仅音频 192K",
        Selector = "30280",
        IsAudioOnly = true,
        AudioFormatId = "30280",
        EstimatedSizeBytes = 4_500_000,
    };

    private static BiliVideoId ParseId(string value)
    {
        BiliVideoId.TryParse(value, out var id).ShouldBeTrue();
        return id!;
    }
}
