using System.Text.Json;
using System.Text.Json.Serialization;
using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using Microsoft.Extensions.Logging;

namespace BiliFlow.Infrastructure.Queue;

/// <summary>每个未结束的任务一份原子写入的记录。进度不落盘，续传由 yt-dlp 管理。</summary>
public sealed class QueueStore(IAppPaths paths, ILogger<QueueStore> logger)
{
    private readonly string _directory = Path.Combine(paths.DataDirectory, "queue");
    private static readonly JsonSerializerOptions Options = new()
    {
        IgnoreReadOnlyProperties = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new VideoIdConverter() },
    };

    internal void Save(Guid id, DownloadSpec spec, DateTimeOffset queuedAt)
    {
        Directory.CreateDirectory(_directory);
        var file = FileName(id);
        var temp = file + ".tmp";
        var safe = spec with { CookiesFilePath = null, ThumbnailUrl = null, OverwriteExisting = false };
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new Entry(id, safe, queuedAt), Options));
        File.Move(temp, file, true);
    }

    internal void Remove(Guid id)
    {
        try
        {
            File.Delete(FileName(id));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "无法移除队列记录 {Id}", id);
        }
    }

    internal IEnumerable<Entry> Load()
    {
        if (!Directory.Exists(_directory))
        {
            return [];
        }

        var entries = new List<Entry>();
        string[] files;
        try
        {
            files = Directory.GetFiles(_directory, "*.json");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "无法读取队列目录");
            return [];
        }

        foreach (var file in files)
        {
            try
            {
                var item = JsonSerializer.Deserialize<Entry>(File.ReadAllBytes(file), Options);
                if (item?.Spec?.Reference?.VideoId is null || item.Spec.Quality is null
                    || !string.Equals(FileName(item.Id), file, StringComparison.OrdinalIgnoreCase)
                    || string.IsNullOrWhiteSpace(item.Spec.Quality.Selector)
                    || string.IsNullOrWhiteSpace(item.Spec.Title)
                    || string.IsNullOrWhiteSpace(item.Spec.OutputDirectory)
                    || !Path.IsPathFullyQualified(item.Spec.OutputDirectory)
                    || !Enum.IsDefined(item.Spec.Container))
                {
                    throw new JsonException("队列记录无效。");
                }

                entries.Add(item);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                logger.LogWarning(ex, "跳过无法读取的队列记录 {File}", file);
            }
        }

        return entries.OrderBy(x => x.QueuedAt);
    }

    private string FileName(Guid id) => Path.Combine(_directory, $"{id:N}.json");

    internal sealed record Entry(Guid Id, DownloadSpec Spec, DateTimeOffset QueuedAt);

    private sealed class VideoIdConverter : JsonConverter<BiliVideoId>
    {
        public override BiliVideoId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => BiliVideoId.TryParse(reader.GetString(), out var id) ? id! : throw new JsonException("视频号无效。");

        public override void Write(Utf8JsonWriter writer, BiliVideoId value, JsonSerializerOptions options)
            => writer.WriteStringValue(value.Value);
    }
}
