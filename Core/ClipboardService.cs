using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using System.Text;

namespace RYClipboard;

internal sealed class ClipboardService : IDisposable
{
    private readonly DispatcherTimer timer;
    private readonly Settings settings;
    private readonly IntPtr window;
    private readonly uint excluded = Native.RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    private readonly uint historyFlag = Native.RegisterClipboardFormat("CanIncludeInClipboardHistory");
    private readonly uint passwordFlag = Native.RegisterClipboardFormat("Clipboard Viewer Ignore");
    private uint ownSequence;
    private int attempts;
    private bool paused, writing;
    public bool Paused
    {
        get => paused;
        set { paused = value; timer.Stop(); ownSequence = Native.GetClipboardSequenceNumber(); }
    }
    public bool Listening { get; }
    public event Action<string, string>? Captured;
    public ClipboardService(IntPtr window, Settings settings)
    {
        this.window = window; this.settings = settings;
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        timer.Tick += Read;
        Listening = Native.AddClipboardFormatListener(window);
    }
    public void ScheduleRead()
    {
        attempts = 0; timer.Stop();
        if (!Paused && !writing) Read(null, EventArgs.Empty);
    }
    private void Read(object? sender, EventArgs e)
    {
        timer.Stop();
        if (Paused || Native.GetClipboardSequenceNumber() == ownSequence || Native.GetClipboardOwner() == window) return;
        if (!Native.OpenClipboard(window)) { if (++attempts < 8) timer.Start(); return; }
        string? text = null; string source = "";
        var sequence = Native.GetClipboardSequenceNumber();
        try
        {
            if (!Native.IsClipboardFormatAvailable(13) || Native.IsClipboardFormatAvailable(15) ||
                Native.IsClipboardFormatAvailable(excluded) || Native.IsClipboardFormatAvailable(passwordFlag)) return;
            if (Native.IsClipboardFormatAvailable(historyFlag))
            {
                var flag = Native.GetClipboardData(historyFlag);
                if (flag != IntPtr.Zero && Native.GlobalSize(flag).ToUInt64() >= 4)
                {
                    var value = Native.GlobalLock(flag);
                    if (value != IntPtr.Zero) { try { if (Marshal.ReadInt32(value) == 0) return; } finally { Native.GlobalUnlock(flag); } }
                }
            }
            Native.GetWindowThreadProcessId(Native.GetClipboardOwner(), out var pid);
            try { if (pid != 0) { using var process = Process.GetProcessById((int)pid); source = process.ProcessName; } }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            if (settings.ExcludedApps.Split(new[] { ';', ',', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(app => string.Equals(app.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? app[..^4] : app, source, StringComparison.OrdinalIgnoreCase))) return;
            var handle = Native.GetClipboardData(13);
            if (handle == IntPtr.Zero) return;
            var bytes = Native.GlobalSize(handle).ToUInt64();
            if (bytes < 2 || bytes > (History.MaxTextLength + 1UL) * 2) return;
            var pointer = Native.GlobalLock(handle);
            if (pointer == IntPtr.Zero) return;
            try
            {
                var chars = (int)(bytes / 2);
                var raw = Marshal.PtrToStringUni(pointer, chars) ?? "";
                var end = raw.IndexOf('\0'); text = end >= 0 ? raw[..end] : raw;
            }
            finally { Native.GlobalUnlock(handle); }
        }
        finally { Native.CloseClipboard(); }
        if (text != null && sequence == Native.GetClipboardSequenceNumber()) Captured?.Invoke(text, source);
    }
    public async Task<bool> WriteAsync(string text)
    {
        writing = true; timer.Stop();
        try
        {
            var bytes = Encoding.Unicode.GetBytes(text + '\0');
            for (int i = 0; i < 8; i++)
            {
                // Publish actual CF_UNICODETEXT memory, not an OLE object with deferred rendering.
                var memory = Native.GlobalAlloc(0x42, (UIntPtr)bytes.Length);
                if (memory == IntPtr.Zero) return false;
                try
                {
                    var pointer = Native.GlobalLock(memory);
                    if (pointer == IntPtr.Zero) return false;
                    try { Marshal.Copy(bytes, 0, pointer, bytes.Length); } finally { Native.GlobalUnlock(memory); }
                    if (Native.OpenClipboard(window))
                    {
                        try
                        {
                            if (Native.EmptyClipboard() && Native.SetClipboardData(13, memory) != IntPtr.Zero)
                            {
                                memory = IntPtr.Zero; // Windows owns the allocation now.
                                ownSequence = Native.GetClipboardSequenceNumber();
                                return ReadOpenText() == text;
                            }
                        }
                        finally
                        {
                            Native.CloseClipboard();
                            // Windows can finalize the sequence while closing the clipboard.
                            ownSequence = Native.GetClipboardSequenceNumber();
                        }
                    }
                }
                finally { if (memory != IntPtr.Zero) Native.GlobalFree(memory); }
                await Task.Delay(30 + i * 20);
            }
            return false;
        }
        finally { writing = false; }
    }
    internal bool ContainsExact(string text)
    {
        if (!Native.OpenClipboard(window)) return false;
        try { return ReadOpenText() == text; } finally { Native.CloseClipboard(); }
    }
    private static string? ReadOpenText()
    {
        var memory = Native.GetClipboardData(13);
        if (memory == IntPtr.Zero) return null;
        var size = Native.GlobalSize(memory).ToUInt64();
        if (size < 2 || size > (History.MaxTextLength + 1UL) * 2) return null;
        var pointer = Native.GlobalLock(memory);
        if (pointer == IntPtr.Zero) return null;
        try
        {
            var text = Marshal.PtrToStringUni(pointer, (int)(size / 2));
            if (text == null) return null;
            var zero = text.IndexOf('\0'); return zero >= 0 ? text[..zero] : text;
        }
        finally { Native.GlobalUnlock(memory); }
    }
    public void Dispose() { timer.Stop(); if (Listening) Native.RemoveClipboardFormatListener(window); }
}
