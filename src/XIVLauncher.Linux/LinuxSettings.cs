using XIVLauncher.Linux.Wine;

namespace XIVLauncher.Linux;

public sealed class LinuxSettings
{
    public WineStartupType WineStartupType { get; set; } = WineStartupType.Managed;
    public string          WineBinPath     { get; set; } = "";

    public bool EsyncOn    { get; set; } = true;
    public bool FsyncOn    { get; set; }
    public bool GameModeOn { get; set; }

    public bool             DxvkAsyncOn    { get; set; } = true;
    public Dxvk.DxvkHudType DxvkHud        { get; set; } = Dxvk.DxvkHudType.None;
    public int              DxvkFrameLimit { get; set; }

    public string WineDebug { get; set; } = "-all";
    public string ExtraEnv  { get; set; } = "";
    public bool   SetWin7   { get; set; } = true;
}
