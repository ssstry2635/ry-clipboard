using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using RYClipboard;

// These tests launch a dedicated fixture editor. Assertions inspect what the editor actually received,
// not just clipboard contents or a successful SendInput return value.
internal static class DesktopChecks
{
    public static void Run()
    {
        Exception? failure = null;
        bool completed = false;
        var thread = new Thread(() =>
        {
            // MainWindow owns its black/white resources; a plain dispatcher avoids production mutex/startup logic.
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var window = new MainWindow(Path.GetFullPath("artifacts/integration-test-data")); app.MainWindow = window;
            window.History.Items.Clear(); window.InitializeServices();
            var controller = new Window { Title = "RY Clipboard回归测试", Width = 280, Height = 100, WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new TextBlock { Text = "仅使用专用输入框验证粘贴…", Margin = new Thickness(12) } };
            controller.Show();
            app.Dispatcher.BeginInvoke(async () =>
            {
                try { await Verify(window); completed = true; }
                catch (Exception e) { failure = e; }
                finally { controller.Close(); window.Dispose(); app.Shutdown(); }
            }, DispatcherPriority.ApplicationIdle);
            app.Run();
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(45))) throw new TimeoutException("Desktop fixture checks timed out");
        if (failure != null) throw new Exception("Desktop check failed", failure);
        if (!completed) throw new Exception("Desktop checks did not run to completion");
    }
    private static async Task Verify(MainWindow picker)
    {
        var pipeName = "RYClipboard-test-" + Guid.NewGuid().ToString("N");
        var executable = Path.GetFullPath("Tests/Target/bin/Release/net10.0-windows/RYClipboard.Target.exe");
        using var process = Process.Start(new ProcessStartInfo(executable) { ArgumentList = { "--pipe", pipeName, "--generic" } })!;
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(7000);
        using var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, true);
        using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, true) { AutoFlush = true };
        async Task<string> Command(string text)
        {
            await writer.WriteLineAsync(text);
            return await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(4)) ?? throw new IOException("Fixture closed");
        }
        int passed = 0;
        void Check(bool value, string name) { if (!value) throw new Exception(name); Console.WriteLine("PASS DESKTOP: " + name); passed++; }
        async Task Wait(Func<bool> condition, int timeout = 3000)
        {
            var timer = Stopwatch.StartNew();
            while (!condition()) { if (timer.ElapsedMilliseconds > timeout) throw new Exception("Timed out waiting for clipboard or input"); await Task.Delay(20); }
        }
        async Task<string> Text() => Encoding.UTF8.GetString(Convert.FromBase64String(await Command("read")));
        async Task ExpectText(string expected)
        {
            var timer = Stopwatch.StartNew();
            string actual;
            while ((actual = await Text()) != expected)
            {
                if (timer.ElapsedMilliseconds > 3500) throw new Exception($"Fixture text mismatch. Expected {Convert.ToBase64String(Encoding.UTF8.GetBytes(expected))}, actual {Convert.ToBase64String(Encoding.UTF8.GetBytes(actual))}");
                await Task.Delay(30);
            }
        }
        var info = (await Command("info")).Split('|');
        var target = new IntPtr(long.Parse(info[0]));
        async Task Focus()
        {
            Native.AllowSetForegroundWindow((uint)process.Id);
            await Command("focus"); Native.SetForegroundWindow(target);
            await Command("focus");
            Native.GetWindowRect(target, out var debugRect);
            Console.WriteLine($"Desktop fixture focus: target={target} foreground={Native.GetForegroundWindow()} class={Native.WindowClass(target)} rect={debugRect.Left},{debugRect.Top},{debugRect.Right},{debugRect.Bottom}");
            await Wait(() => Native.GetForegroundWindow() == target, 22000);
        }
        async Task Open()
        {
            await Focus(); await Command("allow:" + Environment.ProcessId);
            TestInput.Shortcut(picker.History.Settings.OpenHotkey);
            await Wait(() => picker.IsVisible && Native.GetForegroundWindow() == picker.Handle);
        }
        try
        {
            await Focus();
            Check(!Native.IsStandardEdit(new IntPtr(long.Parse(info[1]))), "Fixture exercises generic Ctrl+V injection rather than native WM_PASTE");
            var samples = new[] { "较早复制的 A：你好", "中间复制的 B：独立选择", "最后复制的 C\r\n保留换行 😀" };
            for (int i = 0; i < samples.Length; i++)
            {
                await Command("copy:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(samples[i])));
                int count = i + 1; await Wait(() => picker.History.Items.Count == count);
            }
            Check(picker.History.Items.Count == 3, "Three separate copies captured");
            var caret = CaretLocator.NativeAnchor(target);
            Check(caret.HasCaret, "Actual input caret located");
            await Open();
            Check(true, "Global shortcut opens the compact picker");
            Native.GetWindowRect(picker.Handle, out var popup);
            var work = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(caret.X, caret.Y)).WorkingArea;
            Check(caret.X - work.Left < popup.Right - popup.Left + 8 || popup.Right <= caret.X, "Popup appears left of fixture caret when room permits");
            TestInput.Key(0x28); await Task.Delay(70); TestInput.Key(0x28); await Task.Delay(70);
            var list = (ListBox)picker.FindName("ClipList");
            Check((list.SelectedItem as ClipItem)?.Text == samples[0], "Arrow keys select an older item");
            TestInput.Key(0x0D);
            await ExpectText(samples[0]);
            Check(true, "Enter pastes OLDEST selection, not latest clipboard text");
            await Task.Delay(150); await Open();
            Check(((ClipItem)list.Items[0]).Text == samples[2], "Pasting an older entry does not reorder recorded copies");
            list.UpdateLayout();
            var row = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(1);
            var point = row.PointToScreen(new Point(35, 15));
            TestInput.Click((int)point.X, (int)point.Y);
            await ExpectText(samples[0] + samples[1]);
            Check(true, "Single mouse click pastes MIDDLE selection");
            await Task.Delay(160);
            await Command("middle"); await Open();
            list.SelectedIndex = 0; TestInput.Key(0x0D);
            await ExpectText("左" + samples[2] + "右");
            Check(true, "Multiline Unicode inserted at original caret position");
            await Task.Delay(160); await Command("private"); await Task.Delay(180);
            Check(picker.History.Items.Count == 3, "Self-pastes and private-marked copies do not pollute history");
            await Open();
            Native.GetWindowRect(picker.Handle, out var beforeDrag);
            await TestInput.Drag(beforeDrag.Left + 80, beforeDrag.Top + 12, 48, 28);
            await Task.Delay(100);
            Native.GetWindowRect(picker.Handle, out var afterDrag);
            Check(Math.Abs(afterDrag.Left - beforeDrag.Left - 48) <= 3 && Math.Abs(afterDrag.Top - beforeDrag.Top - 28) <= 3, "Header drag moves the popup");
            Console.WriteLine($"{passed} desktop checks passed.");
        }
        finally
        {
            picker.Hide();
            try { await writer.WriteLineAsync("close"); } catch (IOException) { }
            if (!process.HasExited && !process.WaitForExit(1500)) process.Kill();
        }
    }
    private static class TestInput
    {
        [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint Type; public DATA Data; }
        [StructLayout(LayoutKind.Explicit)] private struct DATA { [FieldOffset(0)] public KEY Key; [FieldOffset(0)] public MOUSE Mouse; }
        [StructLayout(LayoutKind.Sequential)] private struct KEY { public ushort Virtual, Scan; public uint Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] private struct MOUSE { public int X, Y; public uint Data, Flags, Time; public UIntPtr Extra; }
        [DllImport("user32.dll")] private static extern uint SendInput(uint count, INPUT[] input, int size);
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        private static INPUT KeyEvent(ushort key, bool up = false) => new() { Type = 1, Data = new DATA { Key = new KEY { Virtual = key, Flags = up ? 2u : 0 } } };
        public static void Shortcut(Hotkey hotkey)
        {
            var keys = new List<ushort>();
            if ((hotkey.Modifiers & 2) != 0) keys.Add(0x11);
            if ((hotkey.Modifiers & 1) != 0) keys.Add(0x12);
            if ((hotkey.Modifiers & 4) != 0) keys.Add(0x10);
            keys.Add((ushort)hotkey.Key);
            var inputs = keys.Select(k => KeyEvent(k)).Concat(keys.AsEnumerable().Reverse().Select(k => KeyEvent(k, true))).ToArray();
            if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>()) != inputs.Length) throw new Exception("Test shortcut injection failed");
        }
        public static Task Drag(int x, int y, int dx, int dy) => Task.Run(async () =>
        {
            SetCursorPos(x, y);
            SendInput(1, new[] { new INPUT { Data = new DATA { Mouse = new MOUSE { Flags = 2 } } } }, Marshal.SizeOf<INPUT>());
            await Task.Delay(100); SetCursorPos(x + dx, y + dy); await Task.Delay(100);
            SendInput(1, new[] { new INPUT { Data = new DATA { Mouse = new MOUSE { Flags = 4 } } } }, Marshal.SizeOf<INPUT>());
        });
        public static void Key(ushort key)
        {
            var inputs = new[] { new INPUT { Type = 1, Data = new DATA { Key = new KEY { Virtual = key } } }, new INPUT { Type = 1, Data = new DATA { Key = new KEY { Virtual = key, Flags = 2 } } } };
            if (SendInput(2, inputs, Marshal.SizeOf<INPUT>()) != 2) throw new Exception("Test keyboard injection failed");
        }
        public static void Click(int x, int y)
        {
            SetCursorPos(x, y);
            var inputs = new[] { new INPUT { Data = new DATA { Mouse = new MOUSE { Flags = 2 } } }, new INPUT { Data = new DATA { Mouse = new MOUSE { Flags = 4 } } } };
            if (SendInput(2, inputs, Marshal.SizeOf<INPUT>()) != 2) throw new Exception("Test mouse injection failed");
        }
    }
}
