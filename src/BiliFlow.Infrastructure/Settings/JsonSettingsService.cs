using System.Text.Json;
using System.Text.Json.Serialization;
using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using Microsoft.Extensions.Logging;

namespace BiliFlow.Infrastructure.Settings;

/// <summary>
/// 版本化 JSON 设置服务。
/// 设计要点：
/// 1. 读取失败（损坏/无权限）时隔离坏文件并回退默认值，绝不让应用因设置文件而无法启动；
/// 2. 写入先落临时文件再替换，避免断电留下半截 JSON；
/// 3. 枚举以 camelCase 字符串写出，便于用户手工编辑。
/// </summary>
public sealed class JsonSettingsService : IAppSettingsService, IDisposable
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly IAppPaths _paths;
    private readonly ILogger<JsonSettingsService> _logger;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private AppSettings _current;
    private bool _disposed;

    /// <summary>创建设置服务；初始值为规范化后的默认设置。</summary>
    public JsonSettingsService(IAppPaths paths, ILogger<JsonSettingsService> logger)
    {
        _paths = paths;
        _logger = logger;
        _current = new AppSettings().Normalized(paths.DefaultDownloadDirectory);
    }

    /// <inheritdoc />
    public AppSettings Current => Volatile.Read(ref _current);

    /// <inheritdoc />
    public event EventHandler<AppSettings>? Changed;

    /// <inheritdoc />
    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        var file = _paths.SettingsFile;

        if (!File.Exists(file))
        {
            // CA1873：file 是已求值的局部路径字符串，不存在额外计算开销。
#pragma warning disable CA1873
            _logger.LogInformation("设置文件不存在，使用默认设置。路径：{Path}", file);
#pragma warning restore CA1873
            return Publish(new AppSettings().Normalized(_paths.DefaultDownloadDirectory));
        }

        try
        {
            await using var stream = new FileStream(
                file,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 4096,
                FileOptions.Asynchronous | FileOptions.SequentialScan);

            var loaded = await JsonSerializer
                .DeserializeAsync<AppSettings>(stream, SerializerOptions, cancellationToken)
                .ConfigureAwait(false);

            return Publish((loaded ?? new AppSettings()).Normalized(_paths.DefaultDownloadDirectory));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            var quarantine = Quarantine(file);
            _logger.LogWarning(
                ex,
                "设置文件无法读取，已回退默认设置。损坏文件已隔离为 {Quarantine}",
                quarantine);

            return Publish(new AppSettings().Normalized(_paths.DefaultDownloadDirectory));
        }
    }

    /// <inheritdoc />
    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var normalized = settings.Normalized(_paths.DefaultDownloadDirectory);

        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var file = _paths.SettingsFile;
            var directory = Path.GetDirectoryName(file);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var temporary = file + ".tmp";
            await using (var stream = new FileStream(
                temporary,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                FileOptions.Asynchronous))
            {
                await JsonSerializer
                    .SerializeAsync(stream, normalized, SerializerOptions, cancellationToken)
                    .ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(temporary, file, overwrite: true);
            // CA1873：同 LoadAsync，file 已是求值后的局部字符串。
#pragma warning disable CA1873
            _logger.LogInformation("设置已保存：{Path}", file);
#pragma warning restore CA1873
            Publish(normalized);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>释放写入信号量。作为单例注册，由容器在应用退出时调用。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _writeGate.Dispose();
    }

    private AppSettings Publish(AppSettings settings)
    {
        Volatile.Write(ref _current, settings);
        Changed?.Invoke(this, settings);
        return settings;
    }

    private string Quarantine(string file)
    {
        var target = string.Concat(
            file,
            ".bad.",
            DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture),
            ".json");

        try
        {
            File.Move(file, target, overwrite: true);
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "隔离损坏的设置文件失败，将继续使用默认设置。");
            return file;
        }
    }
}
