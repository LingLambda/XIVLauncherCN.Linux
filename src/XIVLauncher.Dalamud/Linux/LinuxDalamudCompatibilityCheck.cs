using System.Runtime.InteropServices;

namespace XIVLauncher.Dalamud;

/// <summary>
///     Linux 下只检查进程架构; VC 运行库由 wine 内置 msvcrt/vcruntime 提供, 不做注册表检查.
/// </summary>
public sealed class LinuxDalamudCompatibilityCheck : IDalamudCompatibilityCheck
{
    public void EnsureCompatibility()
    {
        var arch = RuntimeInformation.ProcessArchitecture;

        switch (arch)
        {
            case Architecture.X86:
                throw new IDalamudCompatibilityCheck.ArchitectureNotSupportedException("Dalamud is not supported on x86 architecture.");

            case Architecture.X64:
                break;

            case Architecture.Arm:
                throw new IDalamudCompatibilityCheck.ArchitectureNotSupportedException("Dalamud is not supported on ARM32.");

            case Architecture.Arm64:
                throw new IDalamudCompatibilityCheck.ArchitectureNotSupportedException
                    ("x64 emulation was not detected. Please make sure to run XIVLauncher with x64 emulation.");
        }
    }
}
