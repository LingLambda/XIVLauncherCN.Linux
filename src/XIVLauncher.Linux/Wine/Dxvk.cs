using System.Diagnostics;
using Serilog;
using XIVLauncher.Core.Utilities;

namespace XIVLauncher.Linux.Wine;

public static class Dxvk
{
    private const string S3_ADDRESS    = "https://s3.ffxiv.wang";
    private const string DXVK_DOWNLOAD = S3_ADDRESS + "/xlcore/deps/dxvk/linux/dxvk-gplasync-v2.6.1-1.tar.gz";
    private const string DXVK_NAME     = "dxvk-gplasync-v2.6.1-1";

    public static async Task InstallDxvk(DirectoryInfo prefix, DirectoryInfo installDirectory)
    {
        var dxvkPath = Path.Combine(installDirectory.FullName, DXVK_NAME, "x64");

        if (!Directory.Exists(dxvkPath))
        {
            Log.Information("DXVK does not exist, downloading");
            await DownloadDxvk(installDirectory).ConfigureAwait(false);
        }

        var system32 = Path.Combine(prefix.FullName, "drive_c", "windows", "system32");
        var files    = Directory.GetFiles(dxvkPath);

        Log.Information("Extracting DXVK files");
        foreach (var fileName in files)
            File.Copy(fileName, Path.Combine(system32, Path.GetFileName(fileName)), true);
    }

    private static async Task DownloadDxvk(DirectoryInfo installDirectory)
    {
        using var client = new HttpClient();
        client.DefaultRequestHeaders.Add("User-Agent", PlatformHelpers.GetVersion());
        var tempPath = PlatformHelpers.GetTempFileName();

        await File.WriteAllBytesAsync(tempPath, await client.GetByteArrayAsync(DXVK_DOWNLOAD).ConfigureAwait(false)).ConfigureAwait(false);
        Untar(tempPath, installDirectory.FullName);

        File.Delete(tempPath);
    }

    internal static void Untar(string archive, string outputDir)
    {
        var psi = new ProcessStartInfo("tar") { UseShellExecute = false };
        psi.ArgumentList.Add("-xf");
        psi.ArgumentList.Add(archive);
        psi.ArgumentList.Add("-C");
        psi.ArgumentList.Add(outputDir);

        using var process = Process.Start(psi) ?? throw new InvalidOperationException($"无法启动 tar: {archive}");
        process.WaitForExit();

        if (process.ExitCode != 0)
            throw new InvalidOperationException($"tar 解压失败 (退出码 {process.ExitCode}): {archive}");
    }

    public enum DxvkHudType
    {
        None,
        Fps,
        Full
    }
}
