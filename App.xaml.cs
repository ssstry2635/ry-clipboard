using System;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace RYClipboard;

public partial class App : Application
{
    private Mutex? mutex;
    private EventWaitHandle? signal;
    private RegisteredWaitHandle? signalWait;
    private bool ownsMutex;
    internal static void Trace(string message)
    {
        if (!Environment.GetCommandLineArgs().Contains("--diagnostics")) return;
        try { Directory.CreateDirectory(DataDirectory); File.AppendAllText(Path.Combine(DataDirectory, "diagnostics.log"), $"{DateTimeOffset.Now:O} {message}\n"); } catch { }
    }
    internal static string DataDirectory
    {
        get
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, "--data-dir");
            return index >= 0 && index + 1 < args.Length ? Path.GetFullPath(args[index + 1])
                // Preserve the existing encrypted store when upgrading from the former product name.
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QingTie");
        }
    }
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Trace("Startup");
        try
        {
            var identity = WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName;
            // Share the existing coordination name so old/new builds cannot record or paste concurrently.
            var name = @"Local\QingTie." + identity;
            mutex = new Mutex(false, name);
            try { ownsMutex = mutex.WaitOne(0); } catch (AbandonedMutexException) { ownsMutex = true; }
            signal = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Show");
            if (!ownsMutex) { signal.Set(); Shutdown(); return; }
            var window = new MainWindow();
            Trace("Constructed window");
            MainWindow = window;
            window.InitializeServices();
            Trace("Services initialized");
            signalWait = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => Dispatcher.BeginInvoke(window.ShowPicker), null, Timeout.Infinite, false);
            if (!e.Args.Contains("--background", StringComparer.OrdinalIgnoreCase)) window.ShowPicker();
            DispatcherUnhandledException += OnUiException;
        }
        catch (Exception error)
        {
            Trace("Startup error " + error);
            MessageBox.Show($"RY Clipboard启动失败（{error.GetType().Name}）。请确认程序目录完整、当前账户可写入本地应用数据目录。", "RY Clipboard", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }
    private void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Do not log clipboard contents or exception messages which may include user text.
        try
        {
            Directory.CreateDirectory(DataDirectory);
            var path = Path.Combine(DataDirectory, "error.log");
            if (File.Exists(path) && new FileInfo(path).Length > 100_000) File.Delete(path);
            File.AppendAllText(path, $"{DateTimeOffset.Now:O} {e.Exception.GetType().Name} 0x{e.Exception.HResult:X8}{Environment.NewLine}");
        }
        catch (Exception logError) when (logError is IOException or UnauthorizedAccessException) { }
        // Known transient UI/clipboard failures can be retried. Do not silently continue from an unknown application error.
        if (e.Exception is System.Runtime.InteropServices.ExternalException or IOException)
        {
            e.Handled = true;
            MessageBox.Show("操作暂未完成，请重试。若持续出现，请退出后重新打开RY Clipboard。", "RY Clipboard", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
    protected override void OnExit(ExitEventArgs e)
    {
        signalWait?.Unregister(null); signal?.Dispose();
        if (MainWindow is MainWindow window) window.Dispose();
        if (ownsMutex) mutex?.ReleaseMutex();
        mutex?.Dispose(); base.OnExit(e);
    }
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        if (MainWindow is MainWindow window) window.FlushForSessionEnd();
        base.OnSessionEnding(e);
    }
}
