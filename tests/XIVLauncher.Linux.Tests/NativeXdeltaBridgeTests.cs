using System.Runtime.InteropServices;
using System.Security.Cryptography;
using XIVLauncher.GamePatch;
using Xunit;

namespace XIVLauncher.Linux.Tests;

/// <summary>
///     通过上游 NativeXdeltaBridge 调用 POSIX 版差分模块, 覆盖复制合并、原地合并与源文件缺失.
/// </summary>
public sealed class NativeXdeltaBridgeTests : IDisposable
{
    private static readonly string LibraryPath = Path.Combine(AppContext.BaseDirectory, "xivlauncher_xdelta_shim.dll");

    private readonly string directory = Directory.CreateTempSubdirectory("xlcn-xdelta-").FullName;
    private readonly string sourcePath;
    private readonly byte[] source;
    private readonly byte[] target;
    private readonly byte[] delta;

    public NativeXdeltaBridgeTests()
    {
        var random = new Random(1234);

        source = new byte[3 * 1024 * 1024];
        random.NextBytes(source);

        target = new byte[source.Length + 100 * 1024];
        source.CopyTo(target, 0);
        foreach (var offset in new[] { 0x10000, 0x150000, 0x2F0000 })
            random.NextBytes(target.AsSpan(offset, 4096));
        random.NextBytes(target.AsSpan(source.Length));

        sourcePath = Path.Combine(directory, "source.bin");
        var targetPath = Path.Combine(directory, "target.bin");
        var deltaPath  = Path.Combine(directory, "delta.vcdiff");
        File.WriteAllBytes(sourcePath, source);
        File.WriteAllBytes(targetPath, target);

        Assert.Equal(0, Encode(sourcePath, targetPath, deltaPath));
        delta = File.ReadAllBytes(deltaPath);
    }

    public void Dispose() => Directory.Delete(directory, true);

    [Fact]
    public void ApplyCopyProducesTargetAndDigest()
    {
        var outputPath = Path.Combine(directory, "out.bin");

        using var bridge = new NativeXdeltaBridge(LibraryPath);
        var result = bridge.Apply(sourcePath, delta, outputPath, target.Length, false, true, null, CancellationToken.None);

        Assert.Equal(target, File.ReadAllBytes(outputPath));
        Assert.Equal(MD5.HashData(target), result.Digest);
        Assert.False(result.UsedInPlace);
    }

    [Fact]
    public void ApplyInPlaceProducesTarget()
    {
        var workPath = Path.Combine(directory, "work.bin");
        File.Copy(sourcePath, workPath);

        using var bridge = new NativeXdeltaBridge(LibraryPath);
        bridge.Apply(workPath, delta, workPath, target.Length, true, false, null, CancellationToken.None);

        Assert.Equal(target, File.ReadAllBytes(workPath));
    }

    [Fact]
    public void ApplyWithMissingSourceThrowsIOException()
    {
        using var bridge = new NativeXdeltaBridge(LibraryPath);

        var ex = Assert.Throws<IOException>
        (() => bridge.Apply(Path.Combine(directory, "missing"), delta, Path.Combine(directory, "out.bin"), target.Length, false, false, null, CancellationToken.None)
        );

        Assert.StartsWith("V3 差分合并失败", ex.Message);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int EncodeDelegate
    (
        [MarshalAs(UnmanagedType.LPUTF8Str)] string source,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string target,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string delta
    );

    private static int Encode(string source, string target, string delta)
    {
        var handle = NativeLibrary.Load(LibraryPath);

        try
        {
            var encode = Marshal.GetDelegateForFunctionPointer<EncodeDelegate>(NativeLibrary.GetExport(handle, "xlcn_xdelta_encode_file_utf8"));
            return encode(source, target, delta);
        }
        finally
        {
            NativeLibrary.Free(handle);
        }
    }
}
