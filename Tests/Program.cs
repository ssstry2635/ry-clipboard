using RYClipboard;
using System.IO;
using System.Security.Cryptography;

int passed = 0;
Console.WriteLine("Test modes: " + string.Join(" | ", args));
void Check(bool condition, string name)
{
    if (!condition) throw new Exception("FAIL: " + name);
    Console.WriteLine("PASS: " + name); passed++;
}
var settings = new Settings { HistoryLimit = 50, RetentionDays = 7 };
var history = new History(settings);
var now = DateTimeOffset.Now;
Check(!history.Add("  \n", "Test"), "Ignore whitespace");
Check(!history.Add(new string('x', History.MaxTextLength + 1), "Test"), "Reject oversized clips");
history.Add("  中文\r\nExact whitespace  ", "First", now);
history.Items[0].Pinned = true;
history.Add("  中文\r\nExact whitespace  ", "Second", now.AddMinutes(1));
Check(history.Items.Count == 1 && history.Items[0].Pinned && history.Items[0].Source == "Second", "Deduplicate and preserve pin");
Check(history.Items[0].Text == "  中文\r\nExact whitespace  ", "Preserve Unicode and whitespace");
history.Add("CASE insensitive", "Editor", now);
Check(history.Search("case", false).Count() == 1, "Case-insensitive text search");
Check(history.Search("editor", false).Count() == 1, "Search application name");
Check(history.Search("", true).Count() == 1, "Pinned filter");
history.Add("Old expired", "Test", now.AddDays(-10));
history.Trim(now);
Check(!history.Items.Any(i => i.Text == "Old expired"), "Expire old unpinned text");
history.Items[0].CopiedAt = now.AddDays(-100);
history.Trim(now);
Check(history.Items.Any(i => i.Pinned), "Pins survive time retention");
for (int i = 0; i < 100; i++) history.Add($"Item {i}", "Test", now.AddSeconds(i));
Check(history.Items.Count == 50 && history.Items.Any(i => i.Pinned), "Enforce count limit while retaining pins");
var capacity = new History(new Settings { HistoryLimit = 1000, RetentionDays = 0 });
for (int i = 0; i < 35; i++) capacity.Add(new string((char)('A' + i), 200_000), "Test");
Check(capacity.Items.Sum(i => i.Text.Length) <= History.MaxTotalCharacters && capacity.Items.Count == 25, "Bound total memory for text");
var normalized = new Settings { HistoryLimit = -1, RetentionDays = -1, OpenHotkey = new Hotkey(8, 0), ExcludedApps = null! };
normalized.Normalize();
Check(normalized.HistoryLimit == 50 && normalized.RetentionDays == 30 && normalized.OpenHotkey.IsValid && normalized.ExcludedApps == "", "Normalize malformed settings");
Check(!new Hotkey(0, 0x56).IsValid && !new Hotkey(8, 0x56).IsValid && new Hotkey(6, 0x78).IsValid, "Validate shortcut modifiers");
Check(new Hotkey(3, 0x56).ToString() == "Ctrl + Alt + V", "Shortcut presentation");
var secret = System.Text.Encoding.UTF8.GetBytes("RY Clipboard encryption roundtrip 😀");
var encrypted = UserEncryption.Protect(secret);
Check(!encrypted.SequenceEqual(secret) && UserEncryption.Unprotect(encrypted).SequenceEqual(secret), "Windows current-user encryption roundtrip");
encrypted[^1] ^= 0x4f;
bool tamperRejected = false;
try { UserEncryption.Unprotect(encrypted); } catch (CryptographicException) { tamperRejected = true; }
Check(tamperRejected, "Reject tampered encrypted data");
var root = Path.Combine(Path.GetTempPath(), "RYClipboard-tests-" + Guid.NewGuid().ToString("N"));
try
{
    var store = new EncryptedStore(root);
    await store.SaveAsync(history);
    var state = store.Load();
    Check(state.Items.Count == 50 && state.Items.Any(i => i.Pinned), "Encrypted history roundtrip");
    Check(!System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(store.FilePath)).Contains("Item 99"), "No plaintext history on disk");
    var first = store.SaveAsync(history);
    history.Add("Newest", "Test", now.AddMinutes(3));
    var second = store.SaveAsync(history);
    await Task.WhenAll(first, second);
    Check(store.Load().Items.Any(i => i.Text == "Newest"), "Serialized saves retain newest snapshot");
    settings.SaveHistory = false;
    await store.SaveAsync(history);
    Check(store.Load().Items.Count == 0 && !store.Load().Settings.SaveHistory, "Session-only mode removes persisted history");
    Check(!File.Exists(store.FilePath + ".tmp"), "Atomic write removes temporary file");
    File.WriteAllBytes(store.FilePath, new byte[] { 1, 2, 3, 4 });
    var recovery = new EncryptedStore(root);
    Check(recovery.Load().Items.Count == 0 && recovery.Warning != null && File.Exists(Path.Combine(root, "history.unreadable.dat")), "Corruption recovers with retained encrypted original");
}
finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
Console.WriteLine($"\n{passed} checks passed.");
if (args.Contains("--render")) WpfChecks.Run();
if (args.Contains("--desktop")) DesktopChecks.Run();
