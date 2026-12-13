using XIVLauncher.Core;
using XIVLauncher.Linux;
using XIVLauncher.Linux.Wine;
using XIVLauncher.Settings;

namespace XIVLauncher.Cli;

/// <summary>
///     命令执行所需的宿主状态.
/// </summary>
public sealed record CliContext
(
    IServiceProvider   Services,
    string             DataRoot,
    AppPaths           AppPaths,
    ISettingsStore     SettingsStore,
    LinuxSettingsStore LinuxSettingsStore,
    LinuxSettings      LinuxSettings,
    CompatibilityTools Tools,
    ConsoleInteraction Console
)
{
    public DirectoryInfo TempDirectory => new(Path.Combine(DataRoot, "temp"));
}
