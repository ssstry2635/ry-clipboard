using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RYClipboard;

internal static class WpfChecks
{
    public static void Run()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = new App(); app.InitializeComponent();
                using var window = new MainWindow();
                window.History.Items.Clear();
                window.History.Add("第一段复制的文字", "Test", DateTimeOffset.Now.AddMinutes(-3));
                window.History.Add("第二段复制的文字", "Test", DateTimeOffset.Now.AddMinutes(-2));
                window.History.Add("第三段：保留所有换行\r\n第二行", "Test", DateTimeOffset.Now.AddMinutes(-1));
                window.Refresh();
                void Check(bool value, string name) { if (!value) throw new Exception(name); Console.WriteLine("PASS UI: " + name); }
                var list = (ListBox)window.FindName("ClipList");
                Check(window.Width == 300 && window.Height <= 260, "Small popup dimensions");
                Check(window.Background is SolidColorBrush brush && brush.Color.R < 25, "Black background");
                Check(list.Items.Count == 3 && ((ClipItem)list.Items[0]).Text.StartsWith("第三段"), "Newest-first chronological history");
                Check(list.SelectedIndex == 0, "First row selected on open");
                Check(((ClipItem)list.Items[0]).CompactPreview.Contains("第二行") && !((ClipItem)list.Items[0]).CompactPreview.Contains('\n'), "Compact preview retains full item separately");
                var work = new Native.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
                var placement = CaretLocator.PlaceLeft(800, 350, 300, 155, work);
                Check(placement == (492, 350), "Popup placed left of caret");
                var edge = CaretLocator.PlaceLeft(15, 1070, 300, 155, work);
                Check(edge.X >= 0 && edge.Y + 155 <= 1080, "Screen-edge clamping");
                list.SelectedIndex = 1;
                var view = (FrameworkElement)window.Content;
                view.Measure(new Size(300, 155)); view.Arrange(new Rect(0, 0, 300, 155)); view.UpdateLayout();
                var bitmap = new RenderTargetBitmap(600, 310, 192, 192, PixelFormats.Pbgra32); bitmap.Render(view);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                var path = Path.GetFullPath("artifacts/RYClipboard-preview.png"); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using (var output = File.Create(path)) encoder.Save(output);
                Console.WriteLine("UI preview: " + path);
                app.Shutdown(); Console.WriteLine("7 UI checks passed.");
            }
            catch (Exception e) { failure = e; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure != null) throw new Exception("WPF check failed", failure);
    }
}
