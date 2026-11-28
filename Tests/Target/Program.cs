using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.IO.Pipes;
using System.Text;
using System.Threading.Tasks;
using System.Runtime.InteropServices;

internal static class Program
{
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(uint process);
    [STAThread] private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var form = new Form { Text = "RY Clipboard · 粘贴验证靶场", Size = new Size(660, 460), StartPosition = FormStartPosition.CenterScreen };
        var stack = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 100, Padding = new Padding(12), WrapContents = true };
        foreach (var pair in new[] { ("复制 A", "RY Clipboard测试 A：你好，Windows！"), ("复制 B", "RY Clipboard测试 B：多项重复粘贴。"), ("复制多行", "第一行\r\n第二行\r\n  保留空格 😀") })
        {
            var button = new Button { Text = pair.Item1, AutoSize = true, Height = 36 };
            button.Click += (_, _) => Clipboard.SetText(pair.Item2);
            stack.Controls.Add(button);
        }
        var secret = new Button { Text = "复制排除标记", AutoSize = true, Height = 36 };
        secret.Click += (_, _) => { var data = new DataObject(); data.SetText("不应出现的排除标记测试"); data.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4])); Clipboard.SetDataObject(data, true); };
        stack.Controls.Add(secret);
        var bottom = new Label { Text = "在下面输入框呼出RY Clipboard，并验证普通粘贴 / 合并 / 队列。", Dock = DockStyle.Bottom, Height = 35 };
        TextBoxBase input = Array.IndexOf(args, "--generic") >= 0 ? new RichTextBox() : new TextBox { AcceptsReturn = true, ScrollBars = ScrollBars.Vertical };
        input.Multiline = true; input.Dock = DockStyle.Fill; input.AcceptsTab = true;
        input.AccessibleName = "粘贴结果输入框"; input.Font = new Font("Microsoft YaHei UI", 14);
        form.Controls.Add(input); form.Controls.Add(stack); form.Controls.Add(bottom);
        var pipeIndex = Array.IndexOf(args, "--pipe");
        if (pipeIndex >= 0 && pipeIndex + 1 < args.Length)
        {
            form.TopMost = true;
            var pipeName = args[pipeIndex + 1];
            form.Shown += (_, _) => _ = Task.Run(async () =>
            {
                using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync();
                using var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, true);
                using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, true) { AutoFlush = true };
                while (await reader.ReadLineAsync() is string command)
                {
                    if (command == "close") { form.BeginInvoke(() => form.Close()); break; }
                    var answer = (string)form.Invoke(() =>
                    {
                        if (command == "info") return $"{form.Handle.ToInt64()}|{input.Handle.ToInt64()}";
                        if (command == "focus") { form.Activate(); input.Focus(); return "ok"; }
                        if (command.StartsWith("allow:")) { AllowSetForegroundWindow(uint.Parse(command[6..])); return "ok"; }
                        if (command == "read") return Convert.ToBase64String(Encoding.UTF8.GetBytes(input.Text.Replace("\r\n", "\n").Replace("\n", "\r\n")));
                        if (command == "reset") { input.Clear(); input.Focus(); return "ok"; }
                        if (command.StartsWith("copy:")) { Clipboard.SetText(Encoding.UTF8.GetString(Convert.FromBase64String(command[5..]))); return "ok"; }
                        if (command == "private")
                        {
                            var data = new DataObject(); data.SetText("PRIVATE-FIXTURE");
                            data.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4])); Clipboard.SetDataObject(data, true); return "ok";
                        }
                        if (command == "middle") { input.Text = "左右"; input.SelectionStart = 1; input.SelectionLength = 0; input.Focus(); return "ok"; }
                        return "unknown";
                    });
                    await writer.WriteLineAsync(answer);
                }
            });
        }
        Application.Run(form);
    }
}
