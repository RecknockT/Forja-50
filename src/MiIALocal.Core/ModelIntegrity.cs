using System.Runtime.InteropServices;
using System.Text.Json;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace MiIALocal.Core;

public static class ModelIntegrity
{
    private sealed record Stamp(string File, string Asset, string Digest, long Bytes, ulong Volume,
        ulong Low, ulong High, long Created, long Written, long Changed, long? Revision, string Sample);

    [StructLayout(LayoutKind.Sequential)]
    private struct FileId { public ulong Volume, Low, High; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BasicInfo { public long Created, Accessed, Written, Changed; public uint Attributes; }

    [DllImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx")]
    private static extern bool GetId(SafeFileHandle file, int kind, out FileId id, int size);
    [DllImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx")]
    private static extern bool GetBasic(SafeFileHandle file, int kind, out BasicInfo basic, int size);

    [DllImport("kernel32.dll")]
    private static extern bool DeviceIoControl(SafeFileHandle file, uint code, IntPtr request, int requestSize,
        [Out] byte[] response, int capacity, out int length, IntPtr overlapped);

    private static long? Revision(SafeFileHandle handle)
    {
        // FSCTL_READ_FILE_USN_DATA returns a USN_RECORD_V2 on NTFS volumes with journaling.
        var data = new byte[4096];
        return DeviceIoControl(handle, 0x900eb, IntPtr.Zero, 0, data, data.Length, out var length, IntPtr.Zero)
            && length >= 32 && BitConverter.ToUInt16(data, 4) == 2 ? BitConverter.ToInt64(data, 24) : null;
    }

    private static Stamp? Snapshot(FileStream input, DownloadAsset asset)
    {
        // FileIdInfo and FileBasicInfo come from the same handle used to hash the bytes.
        if (!OperatingSystem.IsWindows() || input.Name.StartsWith(@"\\") ||
            !GetId(input.SafeFileHandle, 18, out var id, Marshal.SizeOf<FileId>()) ||
            (id.Low == 0 && id.High == 0) ||
            !GetBasic(input.SafeFileHandle, 0, out var info, Marshal.SizeOf<BasicInfo>()) ||
            info.Changed <= 0 || info.Written <= 0) return null;
        // Also catch rapid rewrites on filesystems with coarse timestamps.
        var block = new byte[(int)Math.Min(input.Length, 65536)];
        using var sample = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var end = input.Length - block.Length;
        foreach (var offset in new[] { 0L, end / 2, end }.Distinct())
        {
            if (RandomAccess.Read(input.SafeFileHandle, block, offset) != block.Length) return null;
            sample.AppendData(block);
        }
        return new(input.Name, asset.Id, asset.Sha256, input.Length, id.Volume, id.Low, id.High,
            info.Created, info.Written, info.Changed, Revision(input.SafeFileHandle), Convert.ToHexString(sample.GetHashAndReset()));
    }

    public static async Task<bool> VerifyAsync(AppPaths paths, string file, DownloadAsset asset,
        CancellationToken ct, bool force = false, Action<long, long>? progress = null)
    {
        ct.ThrowIfCancellationRequested();
        if (!File.Exists(file)) return false;
        await using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read,
            4096, FileOptions.SequentialScan);
        if (asset.Bytes is long expected && input.Length != expected) return false;
        var stamp = Snapshot(input, asset);
        var cache = Path.Combine(paths.Root, "preferences", "integrity", Path.GetFileName(asset.Sha256) + ".json");
        if (stamp != null)
        {
            try
            {
                if (!force && File.Exists(cache) && new FileInfo(cache).Length < 16384 &&
                    JsonSerializer.Deserialize<Stamp>(File.ReadAllText(cache)) == stamp) return true;
                File.Delete(cache);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        }
        if (!await VerifiedDownloader.MatchesAsync(input, asset, ct, progress)) return false;
        ct.ThrowIfCancellationRequested();
        if (stamp != null && Snapshot(input, asset) == stamp)
        {
            try { AppPaths.AtomicWrite(cache, JsonSerializer.Serialize(stamp)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return true;
    }
}
