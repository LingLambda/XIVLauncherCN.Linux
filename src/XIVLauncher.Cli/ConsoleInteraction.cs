using System.Diagnostics;
using System.Text;
using Serilog;

namespace XIVLauncher.Cli;

/// <summary>
///     终端交互: 所有提示与输出写到 stderr, 进度行用 \r 原地刷新.
/// </summary>
public sealed class ConsoleInteraction
{
    private readonly Lock sync = new();
    private          bool progressLineActive;

    public bool AssumeYes { get; init; }

    public bool IsInteractive { get; } = !Console.IsInputRedirected;

    public bool IsStderrTerminal { get; } = !Console.IsErrorRedirected;

    public void Info(string message)  => WriteLine($"[信息] {message}");
    public void Warn(string message)  => WriteLine($"[警告] {message}");
    public void Error(string message) => WriteLine($"[错误] {message}");

    public void WriteLine(string text)
    {
        lock (sync)
        {
            EndProgressLineCore();
            Console.Error.WriteLine(text);
        }
    }

    /// <summary>
    ///     原地改写当前进度行 (仅终端).
    /// </summary>
    public void WriteProgress(string text)
    {
        lock (sync)
        {
            var width = Math.Max(20, SafeWindowWidth() - 1);
            if (text.Length > width)
                text = text[..width];

            Console.Error.Write("\r\u001b[2K" + text);
            progressLineActive = true;
        }
    }

    public void EndProgressLine()
    {
        lock (sync)
            EndProgressLineCore();
    }

    public bool Confirm(string prompt, bool defaultValue)
    {
        if (AssumeYes)
            return true;

        if (!IsInteractive)
            return defaultValue;

        while (true)
        {
            var answer = ReadLine($"{prompt} [{(defaultValue ? "Y/n" : "y/N")}] ");

            switch (answer?.Trim().ToLowerInvariant())
            {
                case null or "":
                    return defaultValue;
                case "y" or "yes":
                    return true;
                case "n" or "no":
                    return false;
            }
        }
    }

    public int Choose(string prompt, IReadOnlyList<string> options, int defaultIndex)
    {
        if (AssumeYes || !IsInteractive)
            return defaultIndex;

        while (true)
        {
            var builder = new StringBuilder(prompt).AppendLine();
            for (var i = 0; i < options.Count; i++)
                builder.AppendLine($"  {i + 1}) {options[i]}{(i == defaultIndex ? " (默认)" : "")}");

            WriteLine(builder.ToString().TrimEnd());

            var answer = ReadLine($"请选择 [1-{options.Count}]: ")?.Trim();
            if (string.IsNullOrEmpty(answer))
                return defaultIndex;

            if (int.TryParse(answer, out var choice) && choice >= 1 && choice <= options.Count)
                return choice - 1;
        }
    }

    public string? ReadLine(string prompt)
    {
        lock (sync)
        {
            EndProgressLineCore();
            Console.Error.Write(prompt);
        }

        return Console.ReadLine();
    }

    public string? ReadSecret(string prompt)
    {
        if (!IsInteractive)
            return ReadLine(prompt);

        lock (sync)
        {
            EndProgressLineCore();
            Console.Error.Write(prompt);
        }

        var buffer = new StringBuilder();

        while (true)
        {
            var key = Console.ReadKey(intercept: true);

            switch (key.Key)
            {
                case ConsoleKey.Enter:
                    Console.Error.WriteLine();
                    return buffer.ToString();
                case ConsoleKey.Backspace:
                    if (buffer.Length > 0)
                        buffer.Length--;
                    break;
                default:
                    if (!char.IsControl(key.KeyChar))
                        buffer.Append(key.KeyChar);
                    break;
            }
        }
    }

    /// <summary>
    ///     将图片保存到运行时目录, 有图形会话时用 xdg-open 打开, 返回文件路径.
    /// </summary>
    public string SaveImage(byte[] bytes, string baseName)
    {
        var runtimeDir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        if (string.IsNullOrEmpty(runtimeDir))
            runtimeDir = "/tmp";

        // flatpak 沙盒内的 $XDG_RUNTIME_DIR 是私有的, 只有 app/<应用 ID> 子目录与宿主共享且路径相同
        var flatpakId = Environment.GetEnvironmentVariable("FLATPAK_ID");
        if (!string.IsNullOrEmpty(flatpakId))
            runtimeDir = Path.Combine(runtimeDir, "app", flatpakId);

        var directory = Path.Combine(runtimeDir, "xlcn");
        Directory.CreateDirectory(directory);

        var extension = bytes switch
        {
            [0x89, 0x50, 0x4E, 0x47, ..] => "png",
            [0xFF, 0xD8, ..]             => "jpg",
            [0x47, 0x49, 0x46, ..]       => "gif",
            _                            => "bin"
        };

        var path = Path.Combine(directory, $"{baseName}.{extension}");
        File.WriteAllBytes(path, bytes);

        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")) ||
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
        {
            try
            {
                var psi = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
                psi.ArgumentList.Add(path);
                Process.Start(psi)?.Dispose();
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "无法通过 xdg-open 打开 {Path}", path);
            }
        }

        return path;
    }

    private void EndProgressLineCore()
    {
        if (!progressLineActive)
            return;

        Console.Error.WriteLine();
        progressLineActive = false;
    }

    private static int SafeWindowWidth()
    {
        try
        {
            return Console.WindowWidth > 0 ? Console.WindowWidth : 120;
        }
        catch (IOException)
        {
            return 120;
        }
    }
}
