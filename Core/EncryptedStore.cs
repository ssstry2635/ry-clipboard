using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace RYClipboard;

internal static class UserEncryption
{
    [StructLayout(LayoutKind.Sequential)] private struct Blob { public int Length; public IntPtr Data; }
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool CryptProtectData(ref Blob input, string description, IntPtr entropy, IntPtr reserved, IntPtr prompt, uint flags, out Blob output);
    [DllImport("crypt32.dll", SetLastError = true)] private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, uint flags, out Blob output);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr pointer);
    public static byte[] Protect(byte[] input) => Transform(input, true);
    public static byte[] Unprotect(byte[] input) => Transform(input, false);
    private static byte[] Transform(byte[] input, bool protect)
    {
        var blob = new Blob { Length = input.Length, Data = Marshal.AllocHGlobal(input.Length) };
        Blob output = default;
        try
        {
            Marshal.Copy(input, 0, blob.Data, input.Length);
            bool ok = protect ? CryptProtectData(ref blob, "RYClipboard", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output)
                : CryptUnprotectData(ref blob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output);
            if (!ok) throw new CryptographicException(Marshal.GetLastWin32Error());
            var result = new byte[output.Length];
            Marshal.Copy(output.Data, result, 0, result.Length);
            return result;
        }
        finally
        {
            for (int i = 0; i < input.Length; i++) Marshal.WriteByte(blob.Data, i, 0);
            Marshal.FreeHGlobal(blob.Data);
            if (output.Data != IntPtr.Zero) LocalFree(output.Data);
        }
    }
}

internal sealed class DiskState
{
    public Settings Settings { get; set; } = new();
    public System.Collections.Generic.List<ClipItem> Items { get; set; } = new();
}

internal sealed class EncryptedStore
{
    public string DirectoryPath { get; }
    public string FilePath => Path.Combine(DirectoryPath, "history.dat");
    public string? Warning { get; private set; }
    private Task pending = Task.CompletedTask;
    public EncryptedStore(string directory) => DirectoryPath = directory;
    public DiskState Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new();
            if (new FileInfo(FilePath).Length > 32_000_000) throw new InvalidDataException();
            var plain = UserEncryption.Unprotect(File.ReadAllBytes(FilePath));
            try
            {
                var state = JsonSerializer.Deserialize<DiskState>(plain) ?? throw new InvalidDataException();
                state.Settings ??= new(); state.Settings.Normalize(); state.Items ??= new();
                return state;
            }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException or ArgumentException)
        {
            Warning = "历史文件无法读取，已使用空历史。原文件会保留为 history.unreadable.dat。";
            try { File.Move(FilePath, Path.Combine(DirectoryPath, "history.unreadable.dat"), true); }
            catch (Exception moveError) when (moveError is IOException or UnauthorizedAccessException) { }
            return new();
        }
    }
    public Task SaveAsync(History history)
    {
        // Snapshot on the UI thread. Serialization and disk work never enumerate live UI state.
        var snapshot = JsonSerializer.SerializeToUtf8Bytes(new DiskState {
            Settings = history.Settings, Items = history.Settings.SaveHistory ? history.Items : new()
        });
        pending = SaveAfterAsync(pending, snapshot, !history.Settings.SaveHistory);
        return pending;
    }
    public void DeleteRecoveredBackup() => File.Delete(Path.Combine(DirectoryPath, "history.unreadable.dat"));
    private async Task SaveAfterAsync(Task previous, byte[] snapshot, bool removeBackup)
    {
        try { await previous.ConfigureAwait(false); } catch { /* A later save can recover from a transient disk error. */ }
        await Task.Run(() =>
        {
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                var encrypted = UserEncryption.Protect(snapshot);
                var temporary = FilePath + ".tmp";
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                { stream.Write(encrypted); stream.Flush(true); }
                File.Move(temporary, FilePath, true);
                if (removeBackup) DeleteRecoveredBackup();
            }
            finally { CryptographicOperations.ZeroMemory(snapshot); }
        }).ConfigureAwait(false);
    }
}
