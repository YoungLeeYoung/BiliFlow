using BiliFlow.Core.Models;
using BiliFlow.Infrastructure.Download;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace BiliFlow.Tests.Infrastructure;

/// <summary>
/// 目录校验会真的读写磁盘（可写性用探测文件验证），因此全部在临时目录里运行。
/// </summary>
public sealed class OutputDirectoryValidatorTests : IDisposable
{
    private static readonly byte[] EmptyFile = [];

    private readonly string _root;
    private readonly OutputDirectoryValidator _validator = new(NullLogger<OutputDirectoryValidator>.Instance);

    public OutputDirectoryValidatorTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "biliflow-validator-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public void Validate_ExistingWritableDirectory_Passes()
    {
        var check = _validator.Validate(_root, requiredBytes: 1024);

        check.IsValid.ShouldBeTrue();
        check.Message.ShouldBeNull();
        check.Error.ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_BlankDirectory_Fails(string directory)
    {
        var check = _validator.Validate(directory, requiredBytes: null);

        check.IsValid.ShouldBeFalse();
        check.Error!.Code.ShouldBe(AppError.OutputNotWritable.Code);
        check.Message.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Validate_RelativePath_Fails()
    {
        var check = _validator.Validate(@"downloads\videos", requiredBytes: null);

        check.IsValid.ShouldBeFalse();
        check.Error!.Code.ShouldBe(AppError.OutputNotWritable.Code);
        check.Message!.ShouldContain("绝对路径");
    }

    [Fact]
    public void Validate_NotYetExistingSubdirectory_PassesWhenAncestorIsWritable()
    {
        var directory = Path.Combine(_root, "a", "b", "c");

        var check = _validator.Validate(directory, requiredBytes: 1024);

        check.IsValid.ShouldBeTrue();
        Directory.Exists(directory).ShouldBeFalse("校验过程不应真的创建目录");
    }

    [Fact]
    public void Validate_RequiredSpaceLargerThanDisk_FailsWithDiskFull()
    {
        var check = _validator.Validate(_root, requiredBytes: long.MaxValue);

        check.IsValid.ShouldBeFalse();
        check.Error!.Code.ShouldBe(AppError.DiskFull.Code);
        check.Message!.ShouldContain("磁盘空间不足");
    }

    [Fact]
    public void Validate_UnknownRequiredSpace_SkipsSpaceCheck()
    {
        _validator.Validate(_root, requiredBytes: null).IsValid.ShouldBeTrue();
        _validator.Validate(_root, requiredBytes: 0).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Validate_LeavesNoProbeFileBehind()
    {
        _validator.Validate(_root, requiredBytes: null).IsValid.ShouldBeTrue();

        Directory.EnumerateFiles(_root, "*.tmp").ShouldBeEmpty();
        File.WriteAllBytes(Path.Combine(_root, "keep.bin"), EmptyFile);
        _validator.Validate(_root, requiredBytes: null).IsValid.ShouldBeTrue();
        Directory.EnumerateFiles(_root).Select(Path.GetFileName).ShouldBe(["keep.bin"]);
    }

    [Fact]
    public void Validate_PathWithIllegalCharacters_FailsWithoutThrowing()
    {
        var check = _validator.Validate("C:\\bad\0path", requiredBytes: null);

        check.IsValid.ShouldBeFalse();
        check.Error!.Code.ShouldBe(AppError.OutputNotWritable.Code);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
            // 清理失败不影响测试结论。
        }
    }
}
