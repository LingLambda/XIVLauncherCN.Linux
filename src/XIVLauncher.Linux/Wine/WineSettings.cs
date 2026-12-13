namespace XIVLauncher.Linux.Wine;

public enum WineStartupType
{
    Managed,
    Custom
}

public class WineSettings
{
    public WineStartupType StartupType   { get; }
    public string          CustomBinPath { get; }

    public string EsyncOn { get; }
    public string FsyncOn { get; }

    public string   DebugVars { get; }
    public string   Env       { get; }
    public FileInfo LogFile   { get; }

    public DirectoryInfo Prefix { get; }

    public WineSettings
    (
        WineStartupType? startupType,
        string           customBinPath,
        string           debugVars,
        FileInfo         logFile,
        DirectoryInfo    prefix,
        bool?            esyncOn,
        bool?            fsyncOn,
        string?          env
    )
    {
        StartupType   = startupType ?? WineStartupType.Custom;
        CustomBinPath = customBinPath;
        EsyncOn       = esyncOn ?? false ? "1" : "0";
        FsyncOn       = fsyncOn ?? false ? "1" : "0";
        DebugVars     = debugVars;
        Env           = env ?? "";
        LogFile       = logFile;
        Prefix        = prefix;
    }
}
