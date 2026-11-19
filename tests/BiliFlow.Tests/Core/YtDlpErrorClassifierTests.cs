using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using Shouldly;

namespace BiliFlow.Tests.Core;

public sealed class YtDlpErrorClassifierTests
{
    [Theory]
    [InlineData(1, "ERROR: [BiliBili] 1xx: Unable to download JSON metadata: HTTP Error 412: Precondition Failed", "http_412")]
    [InlineData(1, "ERROR: HTTP Error 429: Too Many Requests", "http_429")]
    [InlineData(1, "ERROR: HTTP Error 403: Forbidden", "http_403")]
    [InlineData(1, "ERROR: [BiliBili] 1xx: Video unavailable", "http_404")]
    [InlineData(1, "ERROR: Requested format is not available", "format_unavailable")]
    [InlineData(1, "ERROR: This video is only available for registered users", "premium_required")]
    [InlineData(1, "ERROR: This live event will begin in 3 hours", "live_unsupported")]
    [InlineData(1, "ERROR: Unable to download webpage: <urlopen error [Errno 11001] getaddrinfo failed>", "network_timeout")]
    [InlineData(1, "ERROR: ffmpeg not found. Please install or provide the path", "tool_missing_ffmpeg")]
    [InlineData(1, "ERROR: Unsupported URL: https://example.com/x", "unsupported")]
    public void Classify_MapsCommonFailures(int exitCode, string stderr, string expectedCode)
    {
        var actual = YtDlpErrorClassifier.Classify(exitCode, stderr, string.Empty);

        actual.Code.ShouldBe(expectedCode);
        actual.UserMessage.ShouldNotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("network_timeout", ErrorKind.Network, true)]
    [InlineData("http_412", ErrorKind.RateLimited, true)]
    [InlineData("http_404", ErrorKind.NotFound, false)]
    [InlineData("premium_required", ErrorKind.Forbidden, false)]
    [InlineData("tool_missing_ffmpeg", ErrorKind.ToolMissing, false)]
    public void ErrorCatalog_DeclaresKindAndRetryability(string code, ErrorKind kind, bool retryable)
    {
        var error = AllErrors().Single(candidate => candidate.Code == code);

        error.Kind.ShouldBe(kind);
        error.IsRetryable.ShouldBe(retryable);
    }

    [Fact]
    public void Classify_UnrecognizedOutput_FallsBackToUnknownButRetryable()
    {
        var actual = YtDlpErrorClassifier.Classify(1, "ERROR: 某些没见过的输出", string.Empty);

        actual.Code.ShouldBe("unknown");
        actual.IsRetryable.ShouldBeTrue();
    }

    [Fact]
    public void Classify_SuccessExitCode_ReturnsUnknownAndNeverThrows()
    {
        var actual = YtDlpErrorClassifier.Classify(0, string.Empty, string.Empty);

        actual.ShouldBe(AppError.Unknown);
    }

    [Fact]
    public void Classify_ChecksStandardOutputWhenStandardErrorIsEmpty()
    {
        var actual = YtDlpErrorClassifier.Classify(1, string.Empty, "ERROR: HTTP Error 404: Not Found");

        actual.Code.ShouldBe(AppError.Http404.Code);
    }

    [Fact]
    public void AppErrorCatalog_HasUniqueCodes()
    {
        var codes = AllErrors().Select(error => error.Code).ToList();

        codes.ShouldNotBeEmpty();
        codes.ShouldBeUnique();
        codes.ShouldAllBe(code => code.Equals(code.ToLowerInvariant(), StringComparison.Ordinal) && !code.Contains(' '));
    }

    private static List<AppError> AllErrors() =>
        typeof(AppError)
            .GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(property => property.PropertyType == typeof(AppError))
            .Select(property => (AppError)property.GetValue(null)!)
            .ToList();
}
