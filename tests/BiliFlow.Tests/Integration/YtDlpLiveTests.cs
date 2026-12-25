using System.Diagnostics;
using BiliFlow.App.ViewModels;
using BiliFlow.Core;
using BiliFlow.Core.Models;
using BiliFlow.Infrastructure.Metadata;
using BiliFlow.Infrastructure.Processes;
using BiliFlow.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit.Abstractions;

namespace BiliFlow.Tests.Integration;

/// <summary>
/// 真实环境验证：调用真正的 yt-dlp 探测真实 B 站视频（需要网络）。
/// 为了让 CI 与无网环境仍然可以通过，找不到 yt-dlp 时测试会直接返回并输出原因。
/// 手动运行方式：
/// <code>
///   $env:BILIFLOW_YTDLP = "D:\Github\BiliFlow\tools\yt-dlp.exe"
///   dotnet test --filter "FullyQualifiedName~YtDlpLiveTests"
/// </code>
/// </summary>
[Collection(LiveIntegrationGroup.Name)]
public sealed class YtDlpLiveTests(ITestOutputHelper output)
{
    [Fact]
    public async Task LiveProbe_Collection_ReadsEntriesWithoutDownloading()
    {
        if (!TryCreateProvider(out var provider))
        {
            return;
        }

        var metadata = await provider.ProbeUrlAsync("https://space.bilibili.com/2142762/lists/3662502?type=season");
        metadata.Collection.Count.ShouldBeGreaterThan(1);
        metadata.Collection.ShouldAllBe(x => !string.IsNullOrWhiteSpace(x.Title));
        metadata.Parts.ShouldBeEmpty();
    }

    [Fact]
    public async Task LiveProbe_SingleVideo_ReturnsMetadataAndRealFormats()
    {
        if (!TryCreateProvider(out var provider))
        {
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        var metadata = await provider.ProbeUrlAsync("https://www.bilibili.com/video/BV1GJ411x7h7");
        stopwatch.Stop();

        output.WriteLine($"单 P 探测耗时：{stopwatch.ElapsedMilliseconds} ms");
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(30));

        metadata.Reference.VideoId.Value.ShouldBe("BV1GJ411x7h7");
        metadata.Title.ShouldContain("Never Gonna Give You Up");
        metadata.UploaderName.ShouldNotBeNullOrWhiteSpace();
        metadata.Duration.ShouldNotBeNull();
        metadata.Duration!.Value.TotalSeconds.ShouldBeInRange(200, 230);
        metadata.CoverUrl.ShouldNotBeNull();
        metadata.CoverUrl!.ToString().ShouldStartWith("http");
        metadata.Parts.ShouldBeEmpty();

        metadata.Formats.Count.ShouldBeGreaterThan(5);
        metadata.Formats.ShouldContain(format => format.IsVideoOnly);
        metadata.Formats.ShouldContain(format => format.IsAudioOnly);

        var catalog = BiliFlow.Core.Services.FormatCatalogBuilder.Build(metadata.Formats, OutputContainer.Mp4);
        catalog.HasOptions.ShouldBeTrue();
        output.WriteLine($"派生档位：{string.Join(" | ", catalog.Options.Select(option => option.Label))}");
        output.WriteLine($"提示：{catalog.Warning}");

        catalog.Options.Select(option => option.Height ?? 0).ShouldBe(
            catalog.Options.Select(option => option.Height ?? 0).OrderByDescending(height => height));
    }

    [Fact]
    public async Task LiveProbe_MultiPart_EnumeratesAllPartsAndFillsSelectedTitle()
    {
        if (!TryCreateProvider(out var provider))
        {
            return;
        }

        var metadata = await provider.ProbeUrlAsync("https://www.bilibili.com/video/BV17x411w7KC?p=2");

        metadata.Reference.VideoId.Value.ShouldBe("BV17x411w7KC");
        metadata.Reference.Page.ShouldBe(2);
        metadata.IsMultiPart.ShouldBeTrue();
        metadata.Parts.Count.ShouldBeGreaterThan(1);
        metadata.Parts.Select(part => part.Page).ShouldBe(metadata.Parts.Select(part => part.Page).OrderBy(page => page));

        var selected = metadata.Parts.Single(part => part.Page == 2);
        output.WriteLine($"P2 标题：{selected.Title}");
        selected.Title.ShouldNotBe("P2", customMessage: "选中分 P 后应回填真实标题");

        metadata.Formats.ShouldNotBeEmpty();
        metadata.Duration.ShouldNotBeNull();
    }

    [Fact]
    public async Task LiveProbe_AvUrl_ConvertsToBvAndFindsParts()
    {
        if (!TryCreateProvider(out var provider))
        {
            return;
        }

        var metadata = await provider.ProbeUrlAsync("https://www.bilibili.com/video/av170001");

        metadata.Reference.VideoId.Kind.ShouldBe(BiliIdKind.Bv, customMessage: "yt-dlp 会把 av 号解析成 BV 号");
        metadata.Reference.VideoId.Value.ShouldBe("BV17x411w7KC");
        metadata.IsMultiPart.ShouldBeTrue();
    }

    [Fact]
    public async Task LiveProbe_ShortLink_ResolvesToSameVideo()
    {
        if (!TryCreateProvider(out var provider))
        {
            return;
        }

        var metadata = await provider.ProbeUrlAsync("https://b23.tv/BV1GJ411x7h7");

        metadata.Reference.VideoId.Value.ShouldBe("BV1GJ411x7h7");
        metadata.Title.ShouldContain("Never Gonna Give You Up");
    }

    [Fact]
    public async Task LiveProbe_UnknownVideo_ThrowsClassifiedError()
    {
        if (!TryCreateProvider(out var provider))
        {
            return;
        }

        var exception = await Should.ThrowAsync<BiliFlowException>(
            () => provider.ProbeUrlAsync("https://www.bilibili.com/video/BV1zz411c7zz"));

        output.WriteLine($"错误码：{exception.Error.Code}，文案：{exception.Error.UserMessage}");
        output.WriteLine($"技术细节：{exception.TechnicalDetail}");

        exception.Error.UserMessage.ShouldNotBeNullOrWhiteSpace();
        exception.Error.Code.ShouldNotBe("unknown", customMessage: "错误分类不应落到兜底分支");
    }

    [Fact]
    public async Task LiveProbe_Cancellation_KillsYtDlpAndLeavesNoProcess()
    {
        if (!TryCreateProvider(out var provider))
        {
            return;
        }

        var existing = YtDlpProcessIds();
        using var cts = new CancellationTokenSource();
        var stopwatch = Stopwatch.StartNew();

        var probe = provider.ProbeUrlAsync("https://www.bilibili.com/video/BV17x411w7KC?p=2", cts.Token);
        await Task.Delay(600);
        await cts.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => probe);
        stopwatch.Stop();

        output.WriteLine($"从发起到取消返回：{stopwatch.ElapsedMilliseconds} ms");
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));

        await Task.Delay(700);
        YtDlpProcessIds().Except(existing).ShouldBeEmpty("取消后不应残留 yt-dlp 进程");
    }

    [Fact]
    public async Task LiveProbe_ViewModelChain_ShowsInfoAndQualitiesForRealVideo()
    {
        if (!TryCreateProvider(out var provider))
        {
            return;
        }

        var viewModel = CreateViewModel(provider);
        viewModel.InputText = "https://www.bilibili.com/video/BV1GJ411x7h7";
        await viewModel.AnalyzeCommand.ExecuteAsync(null);

        viewModel.HasError.ShouldBeFalse(viewModel.ErrorMessage);
        viewModel.HasResult.ShouldBeTrue();
        viewModel.VideoTitle.ShouldNotBeNullOrWhiteSpace();
        viewModel.UploaderText.ShouldNotBeNullOrWhiteSpace();
        viewModel.DurationText.ShouldNotBeNullOrWhiteSpace();
        viewModel.Qualities.ShouldNotBeEmpty();
        viewModel.SelectedQuality.ShouldNotBeNull();
        viewModel.HasParts.ShouldBeFalse();

        output.WriteLine($"界面标题：{viewModel.VideoTitle} / {viewModel.UploaderText} / {viewModel.DurationText}");
        output.WriteLine($"界面档位：{string.Join(" | ", viewModel.Qualities.Select(quality => quality.Label))}");
        output.WriteLine($"容器提示：{viewModel.WarningMessage}");
    }

    [Fact]
    public async Task LiveProbe_ViewModelChain_SelectingAnotherPartReprobes()
    {
        if (!TryCreateProvider(out var provider))
        {
            return;
        }

        var viewModel = CreateViewModel(provider);
        viewModel.InputText = "https://www.bilibili.com/video/BV17x411w7KC";
        await viewModel.AnalyzeCommand.ExecuteAsync(null);

        viewModel.HasError.ShouldBeFalse(viewModel.ErrorMessage);
        viewModel.HasParts.ShouldBeTrue();
        viewModel.Parts.Count.ShouldBeGreaterThan(1);

        var secondPage = viewModel.Parts[1];
        output.WriteLine($"切换到：{secondPage.DisplayText}");

        // 切换分 P 会触发一次"即发即忘"的重新探测，这里轮询等待它结束。
        viewModel.SelectedPart = secondPage;
        await WaitUntilAsync(() => !viewModel.IsBusy && viewModel.PageText?.Contains('2') == true, TimeSpan.FromSeconds(30));

        viewModel.HasError.ShouldBeFalse(viewModel.ErrorMessage);
        viewModel.PageText.ShouldNotBeNull();
        viewModel.PageText!.ShouldContain("2");
        viewModel.NormalizedUrl.ShouldNotBeNull();
        viewModel.NormalizedUrl!.ShouldContain("?p=2");
        viewModel.Qualities.ShouldNotBeEmpty();

        // 重新探测第 2 P 后，列表里该 P 的标题应从占位符回填为真实标题。
        var refreshed = viewModel.Parts.Single(part => part.Page == 2);
        output.WriteLine($"回填后的 P2：{refreshed.DisplayText}");
        refreshed.Title.ShouldBe("Imash li surce");
        refreshed.DisplayText.ShouldBe("P2 Imash li surce");
        viewModel.SelectedPart!.Page.ShouldBe(2);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline && !condition())
        {
            await Task.Delay(100);
        }
    }

    private static ProbeViewModel CreateViewModel(YtDlpMetadataProvider provider) => new(
        provider,
        new FakeCoverImageLoader(),
        new InMemorySettingsService(),
        new TestAppPaths(Path.Combine(Path.GetTempPath(), "biliflow-live")),
        new FakeDownloadQueue(),
        TestDownloads.CreateViewModel(),
        NullLogger<ProbeViewModel>.Instance);

    private static HashSet<int> YtDlpProcessIds()
    {
        var ids = new HashSet<int>();
        foreach (var process in Process.GetProcessesByName("yt-dlp"))
        {
            using (process)
            {
                ids.Add(process.Id);
            }
        }

        return ids;
    }

    private bool TryCreateProvider(out YtDlpMetadataProvider provider)
    {
        provider = null!;
        var executable = ResolveYtDlpExecutable();

        if (executable is null)
        {
            output.WriteLine("未找到 yt-dlp.exe，跳过真实环境测试（见 build/fetch-yt-dlp.ps1）。");
            return false;
        }

        output.WriteLine($"使用 yt-dlp：{executable}");
        provider = new YtDlpMetadataProvider(
            new ProcessRunner(NullLogger<ProcessRunner>.Instance),
            FakeToolchainService.Ready(executable),
            new InMemorySettingsService(),
            NullLogger<YtDlpMetadataProvider>.Instance);

        return true;
    }

    private static string? ResolveYtDlpExecutable()
    {
        var configured = Environment.GetEnvironmentVariable("BILIFLOW_YTDLP");
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
        {
            return configured;
        }

        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "tools", "yt-dlp.exe");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return null;
    }
}
