using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace RYClipboard;

public sealed class ClipItem : INotifyPropertyChanged
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Text { get; set; } = "";
    public string Source { get; set; } = "";
    public DateTimeOffset CopiedAt { get; set; } = DateTimeOffset.Now;
    public bool Pinned { get; set; }
    private bool selected;
    [JsonIgnore] public bool Selected { get => selected; set { selected = value; Changed(); } }
    [JsonIgnore] public string Preview => Text.Length <= 320 ? Text : Text[..320] + "…";
    [JsonIgnore] public string CompactPreview => Preview.Replace("\r\n", "  ").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
    [JsonIgnore] public string Summary => $"{(Pinned ? "已固定  ·  " : "")}{(string.IsNullOrEmpty(Source) ? "文本" : Source)}  ·  {CopiedAt.ToLocalTime():MM-dd HH:mm}  ·  {Text.Length:N0} 字";
    [JsonIgnore] public string PinLabel => Pinned ? "取消固定" : "固定";
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Refresh() { Changed(nameof(Summary)); Changed(nameof(PinLabel)); }
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed record Hotkey(uint Modifiers, uint Key)
{
    public override string ToString() => string.Join(" + ", new[] {
        (Modifiers & 2) != 0 ? "Ctrl" : null, (Modifiers & 1) != 0 ? "Alt" : null,
        (Modifiers & 4) != 0 ? "Shift" : null,
        Key >= 0x70 && Key <= 0x87 ? $"F{Key - 0x6F}" : Key == 0x20 ? "Space" : ((char)Key).ToString()
    }.Where(s => s != null));
    public bool IsValid => (Modifiers & ~7u) == 0 && (Modifiers & 3) != 0 &&
        (Key is >= 0x41 and <= 0x5A or >= 0x30 and <= 0x39 or >= 0x70 and <= 0x87 or 0x20);
}

public sealed class Settings
{
    public Hotkey OpenHotkey { get; set; } = new(3, 0x56);
    public Hotkey QueueHotkey { get; set; } = new(3, 0x42);
    public int HistoryLimit { get; set; } = 300;
    public int RetentionDays { get; set; } = 30;
    public bool SaveHistory { get; set; } = true;
    public string ExcludedApps { get; set; } = "KeePass;KeePassXC;1Password;Bitwarden";
    public void Normalize()
    {
        HistoryLimit = Math.Clamp(HistoryLimit, 50, 1000);
        RetentionDays = RetentionDays is 0 or 7 or 30 or 90 ? RetentionDays : 30;
        if (OpenHotkey is null || !OpenHotkey.IsValid) OpenHotkey = new(3, 0x56);
        if (QueueHotkey is null || !QueueHotkey.IsValid) QueueHotkey = new(3, 0x42);
        ExcludedApps = (ExcludedApps ?? "")[..Math.Min((ExcludedApps ?? "").Length, 4000)];
    }
}

public sealed class History
{
    public const int MaxTextLength = 200_000;
    public const int MaxTotalCharacters = 5_000_000;
    public List<ClipItem> Items { get; } = new();
    public Settings Settings { get; }
    public History(Settings settings) => Settings = settings;

    public bool Add(string text, string source, DateTimeOffset? now = null)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxTextLength) return false;
        var existing = Items.FirstOrDefault(i => string.Equals(i.Text, text, StringComparison.Ordinal));
        if (existing != null) { existing.CopiedAt = now ?? DateTimeOffset.Now; existing.Source = source; existing.Refresh(); }
        else Items.Add(new ClipItem { Text = text, Source = source, CopiedAt = now ?? DateTimeOffset.Now });
        Trim(now);
        return true;
    }

    public void Trim(DateTimeOffset? now = null)
    {
        var instant = now ?? DateTimeOffset.Now;
        Items.RemoveAll(i => i is null || string.IsNullOrWhiteSpace(i.Text) || i.Text.Length > MaxTextLength ||
            (!i.Pinned && Settings.RetentionDays > 0 && i.CopiedAt < instant.AddDays(-Settings.RetentionDays)));
        var ordered = Items.OrderByDescending(i => i.Pinned).ThenByDescending(i => i.CopiedAt).ToList();
        Items.Clear();
        var total = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in ordered)
        {
            if (!seen.Add(item.Text) || Items.Count >= Settings.HistoryLimit || total + item.Text.Length > MaxTotalCharacters) continue;
            item.Source ??= "";
            Items.Add(item); total += item.Text.Length;
        }
    }

    public IEnumerable<ClipItem> Search(string query, bool pinnedOnly) => Items
        .Where(i => (!pinnedOnly || i.Pinned) && (string.IsNullOrWhiteSpace(query) ||
            i.Text.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase) || i.Source.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)))
        .OrderByDescending(i => i.Pinned).ThenByDescending(i => i.CopiedAt);
}
