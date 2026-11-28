using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace RYClipboard;

public partial class SettingsWindow : Window
{
    private readonly Settings settings;
    private readonly MainWindow main;
    private Hotkey open;
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    // Preserve the stored preference; saving it updates the executable path to the renamed build.
    private const string AutostartValueName = "QingTie";
    public SettingsWindow(Settings settings, MainWindow main)
    {
        InitializeComponent();
        this.settings = settings; this.main = main; open = settings.OpenHotkey;
        OpenKeyBox.Text = open.ToString();
        SelectTag(LimitBox, settings.HistoryLimit); SelectTag(DaysBox, settings.RetentionDays);
        SaveHistoryBox.IsChecked = settings.SaveHistory; ExcludedBox.Text = settings.ExcludedApps;
        try { using var key = Registry.CurrentUser.OpenSubKey(RunKey); AutostartBox.IsChecked = key?.GetValue(AutostartValueName) is string; }
        catch (System.Security.SecurityException) { AutostartBox.IsEnabled = false; }
    }
    private static void SelectTag(ComboBox box, int value)
    {
        foreach (ComboBoxItem item in box.Items) if (int.Parse((string)item.Tag) == value) { box.SelectedItem = item; return; }
        box.SelectedIndex = 1;
    }
    private void CaptureHotkey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Tab || key == Key.Escape) return;
        e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift) return;
        uint modifiers = 0;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) modifiers |= 2;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) modifiers |= 1;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) modifiers |= 4;
        var hotkey = new Hotkey(modifiers, (uint)KeyInterop.VirtualKeyFromKey(key));
        if (!hotkey.IsValid || Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) { ErrorLabel.Text = "请选择包含 Ctrl 或 Alt 的有效组合。"; return; }
        if (sender == OpenKeyBox) { open = hotkey; OpenKeyBox.Text = open.ToString(); }
        ErrorLabel.Text = "";
    }
    internal void CaptureRegisteredHotkey(Hotkey hotkey)
    {
        if (OpenKeyBox.IsKeyboardFocusWithin) { open = hotkey; OpenKeyBox.Text = open.ToString(); }
    }
    private void SaveSettings(object sender, RoutedEventArgs e)
    {
        var oldOpen = settings.OpenHotkey;
        if (!main.ChangeHotkey(open)) { ErrorLabel.Text = "快捷键被占用，请换一个组合。"; return; }
        try
        {
            if (AutostartBox.IsEnabled)
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKey);
                if (AutostartBox.IsChecked == true)
                {
                    var executable = Environment.ProcessPath ?? throw new IOException("Executable unavailable");
                    key.SetValue(AutostartValueName, $"\"{executable}\" --background");
                }
                else key.DeleteValue(AutostartValueName, false);
            }
        }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            main.ChangeHotkey(oldOpen);
            ErrorLabel.Text = "无法更新开机启动设置。请检查当前账户权限，或关闭开机启动后重试。"; return;
        }
        settings.HistoryLimit = int.Parse((string)((ComboBoxItem)LimitBox.SelectedItem).Tag);
        settings.RetentionDays = int.Parse((string)((ComboBoxItem)DaysBox.SelectedItem).Tag);
        settings.SaveHistory = SaveHistoryBox.IsChecked == true;
        settings.ExcludedApps = ExcludedBox.Text;
        DialogResult = true;
    }
}
