using BiliFlow.Core.Models;

namespace BiliFlow.Core.Abstractions;

/// <summary>
/// 下载目录校验：存在性、可写性、剩余空间。实现方允许访问文件系统（属于基础设施职责）。
/// </summary>
public interface IOutputDirectoryValidator
{
    /// <summary>
    /// 校验目录是否可以承载本次下载。目录不存在但父目录可创建时视为通过（下载器会创建它）。
    /// </summary>
    /// <param name="directory">目标目录，必须是绝对路径。</param>
    /// <param name="requiredBytes">预计需要的空间；为空时只做可写性检查。</param>
    OutputDirectoryCheck Validate(string directory, long? requiredBytes);
}
