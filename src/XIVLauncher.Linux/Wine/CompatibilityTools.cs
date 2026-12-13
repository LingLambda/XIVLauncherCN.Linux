using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using Serilog;
using XIVLauncher.Core.Utilities;

namespace XIVLauncher.Linux.Wine;

public class CompatibilityTools : IDisposable
{
    private const string S3_ADDRESS            = "https://s3.ffxiv.wang";
    private const string WINE_XIV_RELEASE_URL  = S3_ADDRESS + "/xlcore/deps/wine/ubuntu/wine-xiv-staging-fsync-git-ubuntu-10.8.r0.g47f77594.tar.xz";
    private const string WINE_XIV_RELEASE_NAME = "wine-xiv-staging-fsync-git-10.8.r0.g47f77594";

    private readonly DirectoryInfo toolDirectory;
    private readonly DirectoryInfo dxvkDirectory;

    private readonly TextWriter logWriter;

    public bool IsToolReady { get; private set; }

    public WineSettings Settings { get; }

    private string WineBinPath =>
        Settings.StartupType == WineStartupType.Managed ?
            Path.Combine(toolDirectory.FullName, WINE_XIV_RELEASE_NAME, "bin") :
            Settings.CustomBinPath;

    private string Wine64Path     => Path.Combine(WineBinPath, "wine64");
    private string WineServerPath => Path.Combine(WineBinPath, "wineserver");

    public bool IsToolDownloaded => File.Exists(Wine64Path) && Settings.Prefix.Exists;

    private readonly Dxvk.DxvkHudType hudType;
    private readonly bool             gamemodeOn;
    private readonly string           dxvkAsyncOn;
    private readonly int              dxvkFrameLimit;

    public CompatibilityTools
    (
        WineSettings     wineSettings,
        Dxvk.DxvkHudType hudType,
        bool?            gamemodeOn,
        bool?            dxvkAsyncOn,
        int              dxvkFrameLimit,
        DirectoryInfo    toolsFolder
    )
    {
        Settings            = wineSettings;
        this.hudType        = hudType;
        this.gamemodeOn     = gamemodeOn ?? false;
        this.dxvkAsyncOn    = dxvkAsyncOn ?? false ? "1" : "0";
        this.dxvkFrameLimit = dxvkFrameLimit;

        toolDirectory = new DirectoryInfo(Path.Combine(toolsFolder.FullName, "beta"));
        dxvkDirectory = new DirectoryInfo(Path.Combine(toolsFolder.FullName, "dxvk"));

        logWriter = TextWriter.Synchronized(new StreamWriter(wineSettings.LogFile.FullName) { AutoFlush = true });

        if (wineSettings.StartupType == WineStartupType.Managed)
        {
            if (!toolDirectory.Exists)
                toolDirectory.Create();

            if (!dxvkDirectory.Exists)
                dxvkDirectory.Create();
        }

        if (!wineSettings.Prefix.Exists)
            wineSettings.Prefix.Create();
    }

    public async Task EnsureTool(DirectoryInfo tempPath)
    {
        if (!File.Exists(Wine64Path))
        {
            Log.Information("Compatibility tool does not exist, downloading");
            await DownloadTool(tempPath).ConfigureAwait(false);
            Log.Information("Download compatibility tool finished.");
        }

        EnsurePrefix();
        await Dxvk.InstallDxvk(Settings.Prefix, dxvkDirectory).ConfigureAwait(false);

        IsToolReady = true;
    }

    private async Task DownloadTool(DirectoryInfo tempPath)
    {
        using var client = new HttpClient();
        client.DefaultRequestHeaders.Add("User-Agent", PlatformHelpers.GetVersion());

        tempPath.Create();
        var tempFilePath = Path.Combine(tempPath.FullName, $"{Guid.NewGuid()}");

        var fileBytes = await client.GetByteArrayAsync(WINE_XIV_RELEASE_URL).ConfigureAwait(false);

        Log.Information("Downloaded wine from {Path}", WINE_XIV_RELEASE_URL);

        await File.WriteAllBytesAsync(tempFilePath, fileBytes).ConfigureAwait(false);

        Log.Information("Wine saved to {Path}", tempFilePath);

        Dxvk.Untar(tempFilePath, toolDirectory.FullName);

        Log.Information("Compatibility tool successfully extracted to {Path}", toolDirectory.FullName);

        File.Delete(tempFilePath);
    }

    public void EnsurePrefix() =>
        RunInPrefix("cmd /c dir %userprofile%/Documents > nul").WaitForExit();

    public Process RunInPrefix
    (
        string                       command,
        string                       workingDirectory = "",
        IDictionary<string, string>? environment      = null,
        bool                         redirectOutput   = false,
        bool                         writeLog         = false,
        bool                         wineD3D          = false
    )
    {
        var psi = new ProcessStartInfo(Wine64Path) { Arguments = command };

        Log.Verbose("Running in prefix: {FileName} {Arguments}", psi.FileName, command);
        return RunInPrefix(psi, workingDirectory, environment, redirectOutput, writeLog, wineD3D);
    }

    public Process RunInPrefix
    (
        string[]                     args,
        string                       workingDirectory = "",
        IDictionary<string, string>? environment      = null,
        bool                         redirectOutput   = false,
        bool                         writeLog         = false,
        bool                         wineD3D          = false
    )
    {
        var psi = new ProcessStartInfo(Wine64Path);
        foreach (var arg in args)
            psi.ArgumentList.Add(arg);

        Log.Verbose("Running in prefix: {FileName} {Arguments}", psi.FileName, string.Join(' ', psi.ArgumentList));
        return RunInPrefix(psi, workingDirectory, environment, redirectOutput, writeLog, wineD3D);
    }

    private static void MergeDictionaries(StringDictionary a, IDictionary<string, string>? b)
    {
        if (b is null)
            return;

        foreach (var keyValuePair in b)
            a[keyValuePair.Key] = keyValuePair.Value;
    }

    private Process RunInPrefix
    (
        ProcessStartInfo             psi,
        string                       workingDirectory,
        IDictionary<string, string>? environment,
        bool                         redirectOutput,
        bool                         writeLog,
        bool                         wineD3D
    )
    {
        psi.RedirectStandardOutput = redirectOutput;
        psi.RedirectStandardError  = writeLog;
        psi.UseShellExecute        = false;
        psi.WorkingDirectory       = workingDirectory;

        var wineEnvironmentVariables = new Dictionary<string, string>
        {
            ["WINEPREFIX"]       = Settings.Prefix.FullName,
            ["WINEDLLOVERRIDES"] = $"msquic=,mscoree=n,b;d3d9,d3d11,d3d10core,dxgi={(wineD3D ? "b" : "n")}"
        };

        if (!string.IsNullOrEmpty(Settings.DebugVars))
            wineEnvironmentVariables["WINEDEBUG"] = Settings.DebugVars;

        if (!string.IsNullOrEmpty(Settings.Env))
        {
            foreach (var env in Settings.Env.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var kv = env.Split('=', 2);
                if (kv.Length != 2)
                    throw new FormatException($"无效的额外环境变量 '{env}', 应为 KEY=VALUE");

                wineEnvironmentVariables[kv[0]] = kv[1];
            }
        }

        wineEnvironmentVariables["XL_WINEONLINUX"] = "true";

        var ldPreload = Environment.GetEnvironmentVariable("LD_PRELOAD") ?? "";

        var dxvkHud = hudType switch
        {
            Dxvk.DxvkHudType.None => "0",
            Dxvk.DxvkHudType.Fps  => "fps",
            Dxvk.DxvkHudType.Full => "full",
            _                     => throw new ArgumentOutOfRangeException(nameof(hudType), hudType, null)
        };

        if (gamemodeOn && !ldPreload.Contains("libgamemodeauto.so.0"))
            ldPreload = ldPreload == "" ? "libgamemodeauto.so.0" : ldPreload + ":libgamemodeauto.so.0";

        wineEnvironmentVariables["DXVK_HUD"]              = dxvkHud;
        wineEnvironmentVariables["DXVK_ASYNC"]            = dxvkAsyncOn;
        wineEnvironmentVariables["DXVK_STATE_CACHE_PATH"] = "C:\\";
        wineEnvironmentVariables["DXVK_LOG_PATH"]         = "C:\\";
        wineEnvironmentVariables["DXVK_CONFIG_FILE"]      = "C:\\ffxiv_dx11.conf";
        wineEnvironmentVariables["WINEESYNC"]             = Settings.EsyncOn;
        wineEnvironmentVariables["WINEFSYNC"]             = Settings.FsyncOn;

        if (dxvkFrameLimit != 0)
            wineEnvironmentVariables["DXVK_FRAME_RATE"] = dxvkFrameLimit.ToString(CultureInfo.InvariantCulture);

        wineEnvironmentVariables["LD_PRELOAD"] = ldPreload;

        MergeDictionaries(psi.EnvironmentVariables, wineEnvironmentVariables);
        MergeDictionaries(psi.EnvironmentVariables, environment);

        var helperProcess = new Process { StartInfo = psi };
        helperProcess.ErrorDataReceived += (_, errLine) =>
        {
            if (string.IsNullOrEmpty(errLine.Data))
                return;

            try
            {
                logWriter.WriteLine(errLine.Data);
            }
            catch (Exception ex) when (ex is ArgumentOutOfRangeException or OverflowException or IndexOutOfRangeException)
            {
                // very long wine log lines get chopped off after a (seemingly) arbitrary limit resulting in strings that are not null terminated
            }
        };

        helperProcess.Start();
        if (writeLog)
            helperProcess.BeginErrorReadLine();

        return helperProcess;
    }

    public int[] GetProcessIds(string executableName)
    {
        using var wineDbg       = RunInPrefix("winedbg --command \"info proc\"", redirectOutput: true);
        var       output        = wineDbg.StandardOutput.ReadToEnd();
        var       matchingLines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(l => l.Contains(executableName));
        return matchingLines.Select(l => int.Parse(l.Substring(1, 8), NumberStyles.HexNumber)).ToArray();
    }

    public int GetProcessId(string executableName) =>
        GetProcessIds(executableName).FirstOrDefault();

    public int GetUnixProcessId(int winePid)
    {
        using var wineDbg = RunInPrefix("winedbg --command \"info procmap\"", redirectOutput: true);
        var       output  = wineDbg.StandardOutput.ReadToEnd();
        if (output.Contains("syntax error\n"))
            return 0;

        var matchingLines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                                  .Skip(1)
                                  .Where(l => l.Length >= 18                                                                                              &&
                                              int.TryParse(l.AsSpan(1, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var pid) &&
                                              pid == winePid);
        var unixPids = matchingLines.Select(l => int.Parse(l.AsSpan(10, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        return unixPids.FirstOrDefault();
    }

    public string ToWinePath(string unixPath)
    {
        string[]  launchArguments = ["winepath", "--windows", unixPath];
        using var winePath        = RunInPrefix(launchArguments, redirectOutput: true);
        var       output          = winePath.StandardOutput.ReadToEnd();
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ??
               throw new InvalidOperationException($"无法转换为 wine 路径: {unixPath}");
    }

    public void AddRegistryKey(string key, string value, string data)
    {
        string[]  args        = ["reg", "add", key, "/v", value, "/d", data, "/f"];
        using var wineProcess = RunInPrefix(args);
        wineProcess.WaitForExit();
    }

    public void Kill()
    {
        var psi = new ProcessStartInfo(WineServerPath) { Arguments = "-k", UseShellExecute = false };
        psi.EnvironmentVariables["WINEPREFIX"] = Settings.Prefix.FullName;

        using var _ = Process.Start(psi);
    }

    public void Dispose()
    {
        logWriter.Dispose();
        GC.SuppressFinalize(this);
    }
}
