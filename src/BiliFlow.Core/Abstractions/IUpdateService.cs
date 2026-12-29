namespace BiliFlow.Core.Abstractions;

public interface IUpdateService
{
    string Edition { get; }
    string? ReadyVersion { get; }
    Task<string> CheckAsync(bool software, bool components, CancellationToken token);
    Task LaunchAsync(CancellationToken token);
}
