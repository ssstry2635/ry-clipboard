using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows;
using System.Windows.Automation.Text;

namespace RYClipboard;

internal readonly record struct InputAnchor(IntPtr Window, IntPtr Focus, int X, int Y, bool HasCaret);

internal static class CaretLocator
{
    private static Task<Point?>? pending;
    internal static InputAnchor NativeAnchor(IntPtr window)
    {
        var thread = Native.GetWindowThreadProcessId(window, out _);
        var info = Native.GUITHREADINFO.Create();
        Native.GetCursorPos(out var mouse);
        if (!Native.GetGUIThreadInfo(thread, ref info)) return new(window, IntPtr.Zero, mouse.X, mouse.Y, false);
        if (info.Caret != IntPtr.Zero && info.CaretRect.Bottom > info.CaretRect.Top)
        {
            var point = new Native.POINT { X = info.CaretRect.Left, Y = info.CaretRect.Top };
            if (Native.ClientToScreen(info.Caret, ref point)) return new(window, info.Focus, point.X, point.Y, true);
        }
        return new(window, info.Focus, mouse.X, mouse.Y, false);
    }
    internal static async Task<InputAnchor> LocateAsync(IntPtr window)
    {
        var anchor = NativeAnchor(window);
        if (anchor.HasCaret) return anchor;
        // Bound accessibility work: an unresponsive provider must not stall the popup or leak worker threads.
        if (pending is { IsCompleted: false }) return anchor;
        pending = Task.Run(() => AccessibilityCaret(anchor.Focus));
        var request = pending;
        if (await Task.WhenAny(request, Task.Delay(140)) != request) return anchor;
        var point = await request;
        return point is Point p ? anchor with { X = (int)p.X, Y = (int)p.Y, HasCaret = true } : anchor;
    }
    private static Point? AccessibilityCaret(IntPtr focus)
    {
        try
        {
            var element = focus != IntPtr.Zero ? AutomationElement.FromHandle(focus) : AutomationElement.FocusedElement;
            return TextCaret(AutomationElement.FocusedElement) ?? TextCaret(element);
        }
        catch (Exception e) when (e is ElementNotAvailableException or ElementNotEnabledException or InvalidOperationException or COMException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }
    private static Point? TextCaret(AutomationElement? element)
    {
        if (element == null) return null;
        if (element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern))
        {
            var selections = ((TextPattern)pattern).GetSelection();
            if (selections.Length > 0)
            {
                var caret = selections[0].Clone();
                caret.MoveEndpointByRange(TextPatternRangeEndpoint.Start, caret, TextPatternRangeEndpoint.End);
                var character = caret.Clone(); character.ExpandToEnclosingUnit(TextUnit.Character);
                var rectangles = character.GetBoundingRectangles();
                if (rectangles.Length > 0 && !rectangles[0].IsEmpty)
                    return caret.CompareEndpoints(TextPatternRangeEndpoint.Start, character, TextPatternRangeEndpoint.End) == 0
                        ? rectangles[^1].TopRight : rectangles[0].TopLeft;
            }
        }
        return null;
    }
    internal static (int X, int Y) PlaceLeft(int x, int y, int width, int height, Native.RECT work)
    {
        int left = x - width - 8;
        if (left < work.Left) left = x + 8;
        return (Math.Clamp(left, work.Left, Math.Max(work.Left, work.Right - width)),
            Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - height)));
    }
}
