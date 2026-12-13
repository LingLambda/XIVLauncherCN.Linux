using XIVLauncher.Application.Diagnostics;
using XIVLauncher.Core;
using XIVLauncher.Dalamud;

namespace XIVLauncher.Cli;

internal sealed class CliDalamudGameVersionProvider : IDalamudGameVersionProvider
{
    public string GetVersion(DirectoryInfo gamePath, bool isBck = false) =>
        Repository.Ffxiv.GetVer(gamePath, isBck);
}

internal sealed class CliDalamudTroubleshootingProvider(IDiagnosticsService diagnosticsService) : IDalamudTroubleshootingProvider
{
    public string GetTroubleshootingJSON(DirectoryInfo? gamePath) =>
        diagnosticsService.GetTroubleshootingJSONSnapshot(gamePath);
}
