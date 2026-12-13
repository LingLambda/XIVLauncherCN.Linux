using XIVLauncher.Linux.Wine;

namespace XIVLauncher.Linux;

/// <summary>
///     进程级 Linux 平台状态. 上游以静态方式调用 NativeACLFix.LaunchGame 与 new DalamudInjector(), 没有依赖注入入口, 因此替换实现从这里取 wine 环境.
/// </summary>
public static class LinuxPlatform
{
    private static CompatibilityTools? compatibility;
    private static DirectoryInfo?      dalamudRuntimeDirectory;

    public static CompatibilityTools Compatibility =>
        compatibility ?? throw new InvalidOperationException("LinuxPlatform 尚未初始化");

    public static DirectoryInfo DalamudRuntimeDirectory =>
        dalamudRuntimeDirectory ?? throw new InvalidOperationException("LinuxPlatform 尚未初始化");

    public static void Initialize(CompatibilityTools compatibilityTools, DirectoryInfo dalamudRuntime)
    {
        if (compatibility != null)
            throw new InvalidOperationException("LinuxPlatform 已初始化");

        compatibility           = compatibilityTools;
        dalamudRuntimeDirectory = dalamudRuntime;
    }
}
