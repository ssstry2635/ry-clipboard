using System.IO;

internal static class DesktopEntry
{
    [STAThread] private static void Main()
    {
        // Resolve the repository root independently of the desktop launcher's working directory.
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        Directory.SetCurrentDirectory(root);
        using var output = new StringWriter(); Console.SetOut(output);
        var path = Path.Combine(root, "artifacts", "desktop-verification.txt");
        try { DesktopChecks.Run(); output.WriteLine("RESULT: PASS"); }
        catch (Exception e) { output.WriteLine("RESULT: FAIL\n" + e); }
        finally { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, output.ToString()); }
    }
}
