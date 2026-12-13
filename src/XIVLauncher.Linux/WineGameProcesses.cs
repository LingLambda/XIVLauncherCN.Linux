namespace XIVLauncher.Linux;

public static class WineGameProcesses
{
    private const string GAME_PROCESS_NAME = "ffxiv_dx11.exe";

    /// <summary>
    ///     通过 /proc/&lt;pid&gt;/comm 查找 wine 下运行的游戏进程.
    /// </summary>
    public static IReadOnlyList<int> FindGameProcessIds()
    {
        var result = new List<int>();

        foreach (var dir in Directory.EnumerateDirectories("/proc"))
        {
            var name = Path.GetFileName(dir);
            if (name.Length == 0 || !name.All(char.IsAsciiDigit))
                continue;

            try
            {
                if (File.ReadAllText(Path.Combine(dir, "comm")).Trim() == GAME_PROCESS_NAME)
                    result.Add(int.Parse(name));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 进程已退出
            }
        }

        return result;
    }
}
