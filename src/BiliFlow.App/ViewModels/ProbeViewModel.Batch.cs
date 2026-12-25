using System.Collections.ObjectModel;
using BiliFlow.Core;
using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BiliFlow.App.ViewModels;

public sealed partial class BatchChoice(string title, VideoMetadata metadata, VideoPart? part) : ObservableObject
{
    public string Title { get; } = title;
    public VideoMetadata Metadata { get; } = metadata;
    public VideoPart? Part { get; } = part;
    public VideoReference? CollectionReference { get; init; }

    [ObservableProperty]
    public partial bool Selected { get; set; } = true;
}

public partial class ProbeViewModel
{
    public ObservableCollection<BatchChoice> Batch { get; } = [];

    public bool HasChoices => HasBatch || HasParts;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChoices))]
    public partial bool HasBatch { get; set; }

    [RelayCommand]
    private void ToggleSelection()
    {
        var select = Batch.Any(x => !x.Selected);
        foreach (var choice in Batch)
        {
            choice.Selected = select;
        }
    }

    private int AddCollection(VideoMetadata metadata, HashSet<string> resolved)
    {
        var duplicates = 0;
        var index = 0;
        foreach (var video in metadata.Collection)
        {
            index++;
            if (resolved.Add(video.Reference.CanonicalUrl))
            {
                Batch.Add(new BatchChoice($"{index:D2} · {video.Title}", metadata, null)
                {
                    CollectionReference = video.Reference,
                    Selected = false,
                });
            }
            else
            {
                duplicates++;
            }
        }

        return duplicates;
    }

    private async Task AnalyzeBatchAsync(string[] lines, CancellationToken token)
    {
        IsBusy = true;
        HasStatus = true;
        Download.DirectoryPath = _settings.Current.DownloadDirectory ?? _paths.DefaultDownloadDirectory;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var resolved = new HashSet<string>(StringComparer.Ordinal);
        var duplicates = 0;
        var errors = new List<int>();
        try
        {
            for (var i = 0; i < lines.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                StatusMessage = $"正在解析 {i + 1} / {lines.Length}";
                var parsed = BilibiliUrlParser.TryParse(lines[i]);
                var url = parsed.TargetUrl;
                if (url is null)
                {
                    errors.Add(i + 1);
                    continue;
                }

                if (!seen.Add(url))
                {
                    duplicates++;
                    continue;
                }

                try
                {
                    var metadata = await _metadataProvider.ProbeUrlAsync(url, token).ConfigureAwait(true);
                    if (metadata.Collection.Count > 0)
                    {
                        duplicates += AddCollection(metadata, resolved);
                    }
                    else if (resolved.Add(metadata.Reference.CanonicalUrl))
                    {
                        var part = metadata.Parts.FirstOrDefault(p => p.Page == (metadata.Reference.Page ?? 1));
                        Batch.Add(new BatchChoice(metadata.Title + (part is null ? "" : " · " + part.DisplayText), metadata, part));
                    }
                    else
                    {
                        duplicates++;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "无法解析第 {Index} 行", i + 1);
                    errors.Add(i + 1);
                }
            }
        }
        catch (OperationCanceledException)
        {
            SetWarning("已停止解析，保留已解析的项目。");
        }
        finally
        {
            HasBatch = Batch.Count > 0;
            StatusMessage = $"已解析 {Batch.Count} 项 · 跳过重复 {duplicates} 项"
                + (errors.Count == 0 ? "" : $" · 失败行号 {string.Join(", ", errors)}");
            IsBusy = false;
        }
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task EnqueueAllPartsAsync(CancellationToken token)
    {
        var choices = Batch.Where(x => x.Selected).ToArray();
        if (Batch.Count == 0 || IsBusy)
        {
            return;
        }

        if (choices.Length == 0)
        {
            StatusMessage = "请先勾选要下载的项目。";
            HasStatus = true;
            return;
        }

        var settings = _settings.Current;
        var container = SelectedContainer?.Value ?? settings.DefaultContainer;
        var directory = Download.DirectoryPath.Trim();
        var preferred = SelectedQuality;
        var extras = Extras;
        var accepted = 0;
        var duplicates = 0;
        var failures = new List<string>();
        var canceled = false;
        HasStatus = true;
        IsBusy = true;
        try
        {
            foreach (var choice in choices)
            {
                token.ThrowIfCancellationRequested();
                StatusMessage = $"正在准备 {choice.Title}";
                try
                {
                    var metadata = choice.CollectionReference is { } video
                        ? await _metadataProvider.ProbeAsync(video, token).ConfigureAwait(true)
                        : choice.Metadata;
                    var page = choice.Part?.Page ?? metadata.Reference.Page;
                    var reference = metadata.Reference with { Page = page };
                    if (page != metadata.Reference.Page)
                    {
                        metadata = await _metadataProvider.ProbeAsync(reference, token).ConfigureAwait(true);
                    }

                    var options = FormatCatalogBuilder.Build(metadata.Formats, container).Options;
                    var quality = QualityPicker.Choose(options, settings.Preset, preferred);
                    if (quality is null)
                    {
                        failures.Add(choice.Title + "（无匹配画质）");
                        continue;
                    }

                    var part = metadata.Parts.FirstOrDefault(x => x.Page == page) ?? choice.Part;
                    var spec = new DownloadSpec(reference, metadata.Title, page, part?.Title, quality,
                        container, directory, metadata.IsMultiPart || choice.Metadata.IsMultiPart,
                        settings.CookiesEnabled ? settings.CookiesFilePath : null,
                        quality.EstimatedSizeBytes, metadata.Duration ?? part?.Duration)
                    {
                        Extras = extras,
                        UploaderName = metadata.UploaderName,
                        ThumbnailUrl = metadata.CoverUrl?.ToString(),
                    };
                    token.ThrowIfCancellationRequested();
                    var result = _queue.TryEnqueue(spec);
                    if (result.Id.HasValue)
                    {
                        accepted++;
                        choice.Selected = false;
                    }
                    else if (result.Duplicate)
                    {
                        duplicates++;
                    }
                    else
                    {
                        failures.Add(choice.Title + "（" + result.Error + "）");
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "分集解析失败");
                    failures.Add(choice.Title + (ex is BiliFlowException error ? "（" + error.Error.UserMessage + "）" : ""));
                }
            }
        }
        catch (OperationCanceledException)
        {
            canceled = true;
        }
        finally
        {
            IsBusy = false;
            StatusMessage = (canceled ? "已停止添加 · " : "")
                + $"已加入队列 {accepted} 项 · 重复 {duplicates} 项 · 失败 {failures.Count} 项 "
                + string.Join("、", failures.Take(3));
        }
    }
}
