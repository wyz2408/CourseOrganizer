using System.Text.Json;
namespace CourseOrganizer.Core;
public static class JsonStore
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    public static T Read<T>(string path, Func<T> fallback)
    {
        if (!File.Exists(path))
            return fallback();
        PathGuard.NoLinks(path);
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ??
                   throw new IOException("配置为空。");
        }
        catch (JsonException e)
        {
            throw new IOException("元数据损坏，请保留原文件并从备份恢复：" + path, e);
        }
    }
    public static void Write<T>(string path, T value)
    {
        PathGuard.NoLinks(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, value, Options);
                stream.Flush(true);
            }
            File.Move(tmp, path, true);
        }
        finally
        {
            if (File.Exists(tmp))
                File.Delete(tmp);
        }
    }
}
