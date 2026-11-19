namespace BiliFlow.Tests.Fakes;

/// <summary>读取 <c>Fixtures</c> 目录下的 yt-dlp JSON 样例。</summary>
internal static class Fixtures
{
    public static string Read(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"未找到测试夹具：{path}", path);
        }

        return File.ReadAllText(path);
    }
}
