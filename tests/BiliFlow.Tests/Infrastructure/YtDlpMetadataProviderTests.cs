using BiliFlow.Core;
using BiliFlow.Core.Models;
using BiliFlow.Core.Processes;
using BiliFlow.Infrastructure.Metadata;
using BiliFlow.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace BiliFlow.Tests.Infrastructure;

public sealed class YtDlpMetadataProviderTests
{
    private const string SingleUrl = "https://www.bilibili.com/video/BV1xx411c7mD";

    [Fact]
    public async Task ProbeUrlAsync_SingleVideo_MapsMetadataAndFormats()
    {
        var runner = SingleReply(Fixtures.Read("ytdlp-single.json"));

        var metadata = await CreateProvider(runner).ProbeUrlAsync(SingleUrl);

        metadata.Reference.VideoId.Value.ShouldBe("BV1xx411c7mD");
        metadata.Reference.Page.ShouldBeNull();
        metadata.Title.ShouldBe("【测试】示例视频标题");
        metadata.UploaderName.ShouldBe("示例UP主");
        metadata.Duration.ShouldBe(TimeSpan.FromSeconds(245));
        metadata.CoverUrl.ShouldNotBeNull();
        metadata.Parts.ShouldBeEmpty();

        metadata.Formats.Count.ShouldBe(7);
        var videoOnly = metadata.Formats.Single(format => format.FormatId == "137");
        videoOnly.IsVideoOnly.ShouldBeTrue();
        videoOnly.Height.ShouldBe(1080);
        videoOnly.FileSizeBytes.ShouldBe(60_000_000);

        var audio = metadata.Formats.Single(format => format.FormatId == "30280");
        audio.IsAudioOnly.ShouldBeTrue();
        audio.AudioBitrateKbps.ShouldBe(192);

        // 单 P 只需要一次探测：--flat-playlist 也能拿到完整 formats。
        runner.Requests.Count.ShouldBe(1);
        runner.Requests[0].Arguments.ShouldContain("--flat-playlist");
        runner.Requests[0].Arguments.ShouldContain("--ignore-config");
        runner.Requests[0].Arguments.ShouldNotContain("--no-playlist");
    }

    [Fact]
    public async Task ProbeUrlAsync_MultiPartWithPage_ListsAllPartsAndProbesSelectedPage()
    {
        var runner = TwoStepProbe(
            Fixtures.Read("ytdlp-multipart-list.json"),
            Fixtures.Read("ytdlp-multipart-page2.json"));

        var metadata = await CreateProvider(runner)
            .ProbeUrlAsync("https://www.bilibili.com/video/BV1Ab411c7Xy?p=2");

        metadata.IsMultiPart.ShouldBeTrue();
        metadata.Parts.Count.ShouldBe(3);
        metadata.Parts.Select(part => part.Page).ShouldBe([1, 2, 3]);
        metadata.Parts[1].Title.ShouldBe("第二集 展开");
        metadata.Parts[1].Duration.ShouldBe(TimeSpan.FromSeconds(420));

        metadata.Reference.Page.ShouldBe(2);
        metadata.Title.ShouldBe("第二集 展开");
        metadata.Formats.ShouldNotBeEmpty();

        runner.Requests.Count.ShouldBe(2);

        // 关键行为：分 P 列表必须用"不带 ?p= 的地址"探测，否则 yt-dlp 只返回该 P 的视频对象。
        runner.Requests[0].Arguments.ShouldContain("--flat-playlist");
        runner.Requests[0].Arguments.ShouldContain("https://www.bilibili.com/video/BV1Ab411c7Xy");
        runner.Requests[0].Arguments.ShouldNotContain("https://www.bilibili.com/video/BV1Ab411c7Xy?p=2");

        runner.Requests[1].Arguments.ShouldContain("--no-playlist");
        runner.Requests[1].Arguments.ShouldContain("https://www.bilibili.com/video/BV1Ab411c7Xy?p=2");
    }

    [Fact]
    public async Task ProbeUrlAsync_MultiPartWithoutPage_DefaultsToFirstPart()
    {
        var runner = TwoStepProbe(
            Fixtures.Read("ytdlp-multipart-list.json"),
            Fixtures.Read("ytdlp-multipart-page1.json"));

        var metadata = await CreateProvider(runner).ProbeUrlAsync("https://www.bilibili.com/video/BV1Ab411c7Xy");

        metadata.Reference.Page.ShouldBe(1);
        runner.Requests[1].Arguments.ShouldContain("--no-playlist");

        // 第 1 P 就是规范地址本身，不额外附加 ?p=1（等价且更短）。
        runner.Requests[1].Arguments.ShouldContain("https://www.bilibili.com/video/BV1Ab411c7Xy");
    }

    [Fact]
    public async Task ProbeUrlAsync_RealWorldFlatPlaylist_FillsPartTitleFromSelectedPage()
    {
        // 实测（yt-dlp 2026.10.26）：B 站 --flat-playlist 的条目只有 url，没有标题与时长。
        var runner = TwoStepProbe(
            Fixtures.Read("ytdlp-multipart-flat.json"),
            Fixtures.Read("ytdlp-multipart-flat-page2.json"));

        var metadata = await CreateProvider(runner)
            .ProbeUrlAsync("https://www.bilibili.com/video/BV17x411w7KC?p=2");

        metadata.Parts.Count.ShouldBe(3);
        metadata.Parts[0].Title.ShouldBe("P1", customMessage: "条目没有标题时用 Pn 占位");
        metadata.Parts[1].Title.ShouldBe("Imash li surce", customMessage: "选中分 P 后应回填该 P 的真实标题");
        metadata.Parts[1].Duration.ShouldBeNull(customMessage: "条目没有时长时不应编造");
        metadata.Parts[2].Title.ShouldBe("P3");

        metadata.Reference.VideoId.Value.ShouldBe("BV17x411w7KC");
        metadata.Reference.Page.ShouldBe(2);
        metadata.Title.ShouldBe("【MV】保加利亚妖王AZIS视频合辑 p02 Imash li surce");
        metadata.Duration.ShouldBe(TimeSpan.FromSeconds(205.728));
    }

    [Fact]
    public async Task ProbeUrlAsync_PlaylistIdWithPageSuffix_IsParsedCorrectly()
    {
        // 实测：带 ?p=2 时 yt-dlp 的 id 是 "BV17x411w7KC_p2"，不能当作普通 BV 号解析。
        var runner = SingleReply(Fixtures.Read("ytdlp-multipart-flat-page2.json"));

        var metadata = await CreateProvider(runner)
            .ProbeUrlAsync("https://www.bilibili.com/video/BV17x411w7KC?p=2");

        metadata.Reference.VideoId.Value.ShouldBe("BV17x411w7KC");
        metadata.Reference.Page.ShouldBe(2);
        metadata.Formats.Count.ShouldBe(4);
    }

    [Fact]
    public async Task ProbeUrlAsync_CollectionReturnsSelectableVideos()
    {
        var runner = SingleReply(Fixtures.Read("ytdlp-collection.json"));
        var metadata = await CreateProvider(runner).ProbeUrlAsync("https://space.bilibili.com/123/lists/456?type=season");
        metadata.Collection.Select(x => x.Reference.VideoId.Value).ShouldBe(["BV1aa411c7aa", "BV1bb411c7bb"]);
        metadata.Collection[1].Title.ShouldBe("合集里的第二个视频");
        metadata.Parts.ShouldBeEmpty();
    }

    [Fact]
    public async Task ProbeUrlAsync_LiveStream_ThrowsLiveUnsupported()
    {
        var runner = SingleReply(Fixtures.Read("ytdlp-live.json"));

        var exception = await Should.ThrowAsync<BiliFlowException>(
            () => CreateProvider(runner).ProbeUrlAsync("https://live.bilibili.com/123456"));

        exception.Error.Code.ShouldBe("live_unsupported");
    }

    [Fact]
    public async Task ProbeUrlAsync_WhenYtDlpMissing_ThrowsToolMissingWithoutStartingProcess()
    {
        var runner = SingleReply(Fixtures.Read("ytdlp-single.json"));

        var exception = await Should.ThrowAsync<BiliFlowException>(
            () => CreateProvider(runner, FakeToolchainService.MissingYtDlp()).ProbeUrlAsync(SingleUrl));

        exception.Error.Code.ShouldBe("tool_missing_ytdlp");
        runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task ProbeUrlAsync_WhenYtDlpFails_MapsErrorCodeFromStderr()
    {
        var runner = new FakeProcessRunner(_ => new ProcessResult(
            1,
            string.Empty,
            "ERROR: [BiliBili] 1xx: Unable to download JSON metadata: HTTP Error 412: Precondition Failed",
            false,
            TimeSpan.FromMilliseconds(200)));

        var exception = await Should.ThrowAsync<BiliFlowException>(() => CreateProvider(runner).ProbeUrlAsync(SingleUrl));

        exception.Error.Code.ShouldBe("http_412");
        exception.Error.IsRetryable.ShouldBeTrue();
        exception.TechnicalDetail.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task ProbeUrlAsync_WhenJsonIsBroken_ThrowsFriendlyError()
    {
        var runner = SingleReply("{ 这不是合法 JSON");

        var exception = await Should.ThrowAsync<BiliFlowException>(() => CreateProvider(runner).ProbeUrlAsync(SingleUrl));

        exception.Error.UserMessage.ShouldContain("无法解析");
    }

    [Fact]
    public async Task ProbeUrlAsync_ShortLink_DerivesReferenceFromProbeResult()
    {
        var runner = SingleReply(Fixtures.Read("ytdlp-single.json"));

        var metadata = await CreateProvider(runner).ProbeUrlAsync("https://b23.tv/abcdefg");

        metadata.Reference.VideoId.Value.ShouldBe("BV1xx411c7mD", customMessage: "短链的 BV 号应由探测结果反推");
        runner.Requests[0].Arguments.ShouldContain("https://b23.tv/abcdefg");
    }

    [Fact]
    public async Task ProbeUrlAsync_CookiesArgumentsOnlyWhenExplicitlyEnabled()
    {
        var cookiesFile = Path.Combine(Path.GetTempPath(), $"biliflow-cookies-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(cookiesFile, "# Netscape HTTP Cookie File\n");

        try
        {
            var enabled = new InMemorySettingsService(new AppSettings
            {
                CookiesEnabled = true,
                CookiesFilePath = cookiesFile,
            });
            var enabledRunner = SingleReply(Fixtures.Read("ytdlp-single.json"));
            await CreateProvider(enabledRunner, settings: enabled).ProbeUrlAsync(SingleUrl);
            enabledRunner.Requests[0].Arguments.ShouldContain("--cookies");
            enabledRunner.Requests[0].Arguments.ShouldNotContain("--cookies-from-browser");

            var disabledRunner = SingleReply(Fixtures.Read("ytdlp-single.json"));
            await CreateProvider(disabledRunner).ProbeUrlAsync(SingleUrl);
            disabledRunner.Requests[0].Arguments.ShouldNotContain("--cookies");
        }
        finally
        {
            File.Delete(cookiesFile);
        }
    }

    [Fact]
    public async Task ProbeUrlAsync_RejectsNonHttpUrl()
    {
        var exception = await Should.ThrowAsync<BiliFlowException>(
            () => CreateProvider(SingleReply(Fixtures.Read("ytdlp-single.json"))).ProbeUrlAsync("file:///C:/video.mp4"));

        exception.Error.UserMessage.ShouldContain("http");
    }

    [Fact]
    public async Task ProbeAsync_ReferenceOverload_ProbesBaseUrlForParts()
    {
        var runner = SingleReply(Fixtures.Read("ytdlp-single.json"));
        BiliVideoId.TryParse("av170001", out var id).ShouldBeTrue();

        await CreateProvider(runner).ProbeAsync(new VideoReference(id!, 3));

        // 视频号来自 av 输入，但分 P 列表探测必须用不带 ?p= 的地址。
        runner.Requests[0].Arguments.ShouldContain("https://www.bilibili.com/video/av170001");
        runner.Requests[0].Arguments.ShouldNotContain("av170001?p=3");
    }

    private static YtDlpMetadataProvider CreateProvider(
        FakeProcessRunner runner,
        FakeToolchainService? toolchain = null,
        InMemorySettingsService? settings = null)
        => new(
            runner,
            toolchain ?? FakeToolchainService.Ready(),
            settings ?? new InMemorySettingsService(),
            NullLogger<YtDlpMetadataProvider>.Instance);

    private static FakeProcessRunner SingleReply(string json)
        => new(_ => new ProcessResult(0, json, string.Empty, false, TimeSpan.FromMilliseconds(500)));

    /// <summary>两步探测的替身：--flat-playlist 返回列表夹具，--no-playlist 返回分 P 夹具。</summary>
    private static FakeProcessRunner TwoStepProbe(string listJson, string pageJson)
        => new(request => new ProcessResult(
            0,
            request.Arguments.Contains("--flat-playlist") ? listJson : pageJson,
            string.Empty,
            false,
            TimeSpan.FromMilliseconds(500)));
}
