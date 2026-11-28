using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace RYClipboard;

public partial class MainWindow : Window, IDisposable
{
    private readonly EncryptedStore store;
    private readonly History history;
    private readonly DispatcherTimer saveTimer, retentionTimer;
    private readonly Forms.NotifyIcon tray;
    private ClipboardService? clipboard;
    private HwndSource? source;
    private IntPtr handle;
    private InputAnchor target;
    private bool busy, showing, dialogOpen, disposed, exiting;
    private Hotkey? registeredOpen;
    private SettingsWindow? activeSettings;
    private string? startupWarning;
    internal History History => history;
    internal IntPtr Handle => handle;

    public MainWindow() : this(App.DataDirectory) { }
    internal MainWindow(string dataDirectory)
    {
        InitializeComponent();
        store = new EncryptedStore(dataDirectory);
        var state = store.Load(); history = new History(state.Settings);
        if (state.Settings.SaveHistory) history.Items.AddRange(state.Items);
        history.Trim(); startupWarning = store.Warning;
        saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        saveTimer.Tick += async (_, _) => { saveTimer.Stop(); await SaveAsync(); };
        retentionTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
        retentionTimer.Tick += (_, _) => { history.Trim(); ScheduleSave(); };
        retentionTimer.Start();
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("打开历史", null, (_, _) => Dispatcher.Invoke(ShowPicker));
        menu.Items.Add("暂停 / 恢复记录", null, (_, _) => Dispatcher.Invoke(() =>
        {
            if (clipboard == null) return;
            clipboard.Paused = !clipboard.Paused; UpdateTray();
        }));
        menu.Items.Add("设置", null, (_, _) => Dispatcher.Invoke(OpenSettings));
        menu.Items.Add("清空历史", null, (_, _) => Dispatcher.Invoke(ClearHistory));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => Dispatcher.Invoke(ExitApplication));
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("RYClipboard.Assets.RYClipboard.ico");
        tray = new Forms.NotifyIcon { Text = "RY Clipboard", Icon = stream != null ? new System.Drawing.Icon(stream) : System.Drawing.SystemIcons.Application, ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowPicker);
        Refresh();
    }
    internal void InitializeServices()
    {
        handle = new WindowInteropHelper(this).EnsureHandle();
        source = HwndSource.FromHwnd(handle); source.AddHook(WindowMessage);
        int corners = 1; Native.DwmSetWindowAttribute(handle, 33, ref corners, sizeof(int));
        clipboard = new ClipboardService(handle, history.Settings);
        clipboard.Captured += (text, app) =>
        {
            if (history.Add(text, app)) ScheduleSave();
            // Do not reorder rows under the mouse while the picker is open.
        };
        if (!clipboard.Listening) startupWarning = "剪贴板监听失败，请重启。";
        var requested = history.Settings.OpenHotkey;
        registeredOpen = new[] { requested, new Hotkey(6, 0x78), new Hotkey(3, 0x78), new Hotkey(6, 0x79) }
            .Distinct().FirstOrDefault(key => Native.RegisterHotKey(handle, 1, key.Modifiers | 0x4000, key.Key));
        if (registeredOpen == null) startupWarning = "快捷键被占用，请从托盘更换。";
        else
        {
            if (registeredOpen != requested) startupWarning = $"呼出快捷键：{registeredOpen}";
            history.Settings.OpenHotkey = registeredOpen;
        }
        UpdateTray(); ScheduleSave();
    }
    private IntPtr WindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_CLIPBOARDUPDATE) clipboard?.ScheduleRead();
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == 1)
        {
            handled = true;
            if (dialogOpen) { if (registeredOpen != null) activeSettings?.CaptureRegisteredHotkey(registeredOpen); }
            else if (IsVisible) Hide();
            else ShowPicker();
        }
        return IntPtr.Zero;
    }
    internal bool ChangeHotkey(Hotkey key)
    {
        if (!key.IsValid) return false;
        if (registeredOpen == key) return true;
        // Register the replacement first, preserving the working key on failure.
        if (!Native.RegisterHotKey(handle, 101, key.Modifiers | 0x4000, key.Key)) return false;
        Native.UnregisterHotKey(handle, 1);
        Native.UnregisterHotKey(handle, 101);
        if (!Native.RegisterHotKey(handle, 1, key.Modifiers | 0x4000, key.Key))
        {
            if (registeredOpen != null && !Native.RegisterHotKey(handle, 1, registeredOpen.Modifiers | 0x4000, registeredOpen.Key)) registeredOpen = null;
            UpdateTray(); return false;
        }
        registeredOpen = key; history.Settings.OpenHotkey = key; UpdateTray(); return true;
    }
    private void UpdateTray() => tray.Text = $"RY Clipboard · {registeredOpen?.ToString() ?? "托盘打开"}{(clipboard?.Paused == true ? " · 已暂停" : "")}";

    public async void ShowPicker() => await ShowPickerAsync();
    internal async Task ShowPickerAsync()
    {
        if (disposed || busy || showing || dialogOpen) return;
        showing = true;
        try
        {
            var foreground = Native.GetForegroundWindow();
            if (foreground == handle) return;
            target = await CaretLocator.LocateAsync(foreground);
            if (Native.GetForegroundWindow() != foreground) return;
            history.Trim(); Refresh();
            StatusLabel.Text = startupWarning ?? "↑↓ 选择    回车粘贴    Esc 关闭";
            startupWarning = null;
            // Size to up to six one-line rows, keeping the picker small.
            Height = 49 + Math.Clamp(ClipList.Items.Count, 1, 6) * 33 + 6;
            Show(); PositionBesideCaret();
            Activate(); Native.SetForegroundWindow(handle);
            ClipList.Focus(); Keyboard.Focus(ClipList);
        }
        finally { showing = false; }
    }
    private void PositionBesideCaret()
    {
        var work = Forms.Screen.FromPoint(new System.Drawing.Point(target.X, target.Y)).WorkingArea;
        Native.SetWindowPos(handle, IntPtr.Zero, work.Left + 1, work.Top + 1, 0, 0, 0x15);
        Native.GetWindowRect(handle, out var rectangle);
        var width = Math.Min(rectangle.Right - rectangle.Left, work.Width);
        var height = Math.Min(rectangle.Bottom - rectangle.Top, work.Height);
        var position = CaretLocator.PlaceLeft(target.X, target.Y, width, height,
            new Native.RECT { Left = work.Left, Top = work.Top, Right = work.Right, Bottom = work.Bottom });
        Native.SetWindowPos(handle, IntPtr.Zero, position.X, position.Y, width, height, 0x14);
    }
    internal void Refresh()
    {
        ClipList.ItemsSource = history.Items.OrderByDescending(i => i.CopiedAt).ToList();
        ClipList.SelectedIndex = ClipList.Items.Count > 0 ? 0 : -1;
        EmptyHint.Visibility = ClipList.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        HeaderLabel.Text = $"剪贴板  {history.Items.Count} 条";
    }
    private void SetStatus(string text) { StatusLabel.Text = text; StatusLabel.ToolTip = text; }
    private void Notify(string text) { SetStatus(text); tray.ShowBalloonTip(3000, "RY Clipboard", text, Forms.ToolTipIcon.Info); }
    private void ScheduleSave() { saveTimer.Stop(); saveTimer.Start(); }
    private async Task<bool> SaveAsync()
    {
        try { await store.SaveAsync(history); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        { Notify("历史未能保存，请检查磁盘和权限。"); return false; }
    }
    internal async Task<bool> PasteSelectedAsync()
    {
        if (busy || clipboard == null || ClipList.SelectedItem is not ClipItem item) return false;
        // Freeze the chosen TEXT, not an index into a list which may have just received a new copy.
        var selectedText = item.Text;
        var destination = target;
        busy = true;
        try
        {
            var elapsed = Stopwatch.StartNew();
            while (!Native.ConfirmationReleased() && elapsed.ElapsedMilliseconds < 1800) await Task.Delay(12);
            if (!Native.ConfirmationReleased()) { SetStatus("请松开按键后重试。"); return false; }
            if (!await clipboard.WriteAsync(selectedText)) { Notify("无法写入剪贴板，请重试。"); return false; }
            if (destination.Window == IntPtr.Zero || !Native.IsWindow(destination.Window) || destination.Window == handle)
            { SetStatus("已复制，请回到输入框按 Ctrl+V。"); return false; }
            Hide();
            Native.SetForegroundWindow(destination.Window);
            for (int i = 0; i < 12 && Native.GetForegroundWindow() != destination.Window; i++) await Task.Delay(15);
            if (Native.GetForegroundWindow() != destination.Window) { Notify("已复制，但未能返回输入框。请按 Ctrl+V。"); return false; }
            await Task.Delay(40);
            var current = CaretLocator.NativeAnchor(destination.Window);
            if (destination.Focus != IntPtr.Zero && current.Focus != destination.Focus)
            { Notify("输入焦点已变化，已复制所选文字，请手动粘贴。"); return false; }
            // Recheck after focus restoration: clipboard synchronizers must not silently replace the selected item.
            if (!clipboard.ContainsExact(selectedText) && !await clipboard.WriteAsync(selectedText))
            { Notify("剪贴板被其他应用改写，请重试。"); return false; }
            if (Native.GetForegroundWindow() != destination.Window) { Notify("焦点已变化，请手动粘贴。"); return false; }
            bool sent;
            if (destination.Focus != IntPtr.Zero && Native.IsStandardEdit(destination.Focus))
                sent = Native.SendMessageTimeout(destination.Focus, 0x302, IntPtr.Zero, IntPtr.Zero, 0x22, 700, out _) != IntPtr.Zero;
            else sent = Native.SendPaste();
            if (!sent) { Notify("目标输入框未接受粘贴，请手动按 Ctrl+V。"); return false; }
            // Let asynchronous consumers read this item before another popup can replace the clipboard.
            await Task.Delay(120);
            return true;
        }
        finally { busy = false; }
    }
    private async void ItemClick(object sender, MouseButtonEventArgs e)
    {
        var container = ItemsControl.ContainerFromElement(ClipList, e.OriginalSource as DependencyObject) as ListBoxItem;
        if (container?.DataContext is not ClipItem item) return; // scrollbar or empty space
        e.Handled = true; ClipList.SelectedItem = item;
        await PasteSelectedAsync();
    }
    private async void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (busy) { e.Handled = true; return; }
        if (e.Key == Key.Escape) { e.Handled = true; Hide(); return; }
        if (e.Key is Key.Down or Key.Up or Key.Home or Key.End)
        {
            e.Handled = true; if (ClipList.Items.Count == 0) return;
            ClipList.SelectedIndex = e.Key == Key.Home ? 0 : e.Key == Key.End ? ClipList.Items.Count - 1 :
                Math.Clamp(ClipList.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, ClipList.Items.Count - 1);
            ClipList.ScrollIntoView(ClipList.SelectedItem);
        }
        else if (e.Key == Key.Enter) { e.Handled = true; await PasteSelectedAsync(); }
    }
    private void DragHeader(object sender, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) { e.Handled = true; DragMove(); } }
    private void OnDeactivated(object? sender, EventArgs e) { if (!busy && !showing && !dialogOpen && IsVisible) Hide(); }
    private void OnClosing(object? sender, CancelEventArgs e) { if (!exiting) { e.Cancel = true; Hide(); } }
    private void OpenSettings()
    {
        if (dialogOpen || busy) return; Hide(); dialogOpen = true;
        try
        {
            activeSettings = new SettingsWindow(history.Settings, this);
            if (activeSettings.ShowDialog() == true) { history.Trim(); ScheduleSave(); }
        }
        finally { activeSettings = null; dialogOpen = false; }
    }
    private async void ClearHistory()
    {
        if (dialogOpen || busy) return; Hide(); dialogOpen = true;
        try
        {
            if (MessageBox.Show("清空全部历史？系统当前剪贴板不会改变。", "RY Clipboard", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            history.Items.Clear(); Refresh(); saveTimer.Stop();
            if (await SaveAsync())
            {
                try { store.DeleteRecoveredBackup(); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Notify("历史已清空，但损坏备份无法删除。"); }
            }
        }
        finally { dialogOpen = false; }
    }
    private async void ExitApplication()
    {
        if (exiting) return; exiting = true; saveTimer.Stop(); retentionTimer.Stop();
        if (clipboard != null) clipboard.Paused = true;
        Hide(); await SaveAsync(); Application.Current.Shutdown();
    }
    internal void FlushForSessionEnd()
    {
        saveTimer.Stop();
        try { store.SaveAsync(history).Wait(TimeSpan.FromSeconds(2)); } catch (AggregateException) { }
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        saveTimer.Stop(); retentionTimer.Stop(); clipboard?.Dispose();
        if (handle != IntPtr.Zero) { Native.UnregisterHotKey(handle, 1); Native.UnregisterHotKey(handle, 101); }
        source?.RemoveHook(WindowMessage); tray.Visible = false; tray.Icon?.Dispose(); tray.ContextMenuStrip?.Dispose(); tray.Dispose();
    }
}
