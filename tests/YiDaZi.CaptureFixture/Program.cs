using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

ApplicationConfiguration.Initialize();

var clipboardSelectionMode = args.Contains(
    "--clipboard-selection",
    StringComparer.OrdinalIgnoreCase);
var slowMiddleDragMode = args.Contains(
    "--middle-slow",
    StringComparer.OrdinalIgnoreCase);
var repeatMiddleDowns = args.Contains(
    "--middle-repeat-downs",
    StringComparer.OrdinalIgnoreCase);
var returnMiddleToStart = args.Contains(
    "--middle-return",
    StringComparer.OrdinalIgnoreCase);
var middleLongPressCapture = args.Contains(
    "--middle-long-press-capture",
    StringComparer.OrdinalIgnoreCase);
using var form = new Form
{
    Text = clipboardSelectionMode
        ? "Clipboard Capture Fixture"
        : "OCR Capture Fixture",
    Width = clipboardSelectionMode ? 250 : 820,
    Height = clipboardSelectionMode ? 220 : 330,
    StartPosition = FormStartPosition.Manual,
    Left = 80,
    Top = 80,
    TopMost = true
};
var textBox = new TextBox
{
    Multiline = true,
    Dock = DockStyle.Fill,
    Font = new Font("Segoe UI", clipboardSelectionMode ? 12 : 18),
    Text = clipboardSelectionMode
        ? "Clipboard selection capture probe 2026"
        : "Please translate this screenshot text into Chinese. " +
          "This verifies middle-button drag capture, OCR, and local translation."
};
form.Controls.Add(textBox);
form.Shown += async (_, _) =>
{
    if (middleLongPressCapture)
    {
        textBox.Focus();
        await Task.Delay(500);
        var longPressStart = form.PointToScreen(new Point(30, 80));
        var longPressEnd = form.PointToScreen(new Point(form.ClientSize.Width - 30, 180));
        NativeMouse.SetCursorPos(longPressStart.X, longPressStart.Y);
        NativeMouse.MouseEvent(NativeMouse.MiddleDown, 0, 0, 0, UIntPtr.Zero);
        await Task.Delay(650);
        NativeMouse.MouseEvent(NativeMouse.MiddleUp, 0, 0, 0, UIntPtr.Zero);
        await Task.Delay(800);
        NativeMouse.SetCursorPos(longPressStart.X, longPressStart.Y);
        NativeMouse.MouseEvent(NativeMouse.LeftDown, 0, 0, 0, UIntPtr.Zero);
        for (var step = 1; step <= 8; step++)
        {
            var x = longPressStart.X +
                    (longPressEnd.X - longPressStart.X) * step / 8;
            var y = longPressStart.Y +
                    (longPressEnd.Y - longPressStart.Y) * step / 8;
            NativeMouse.SetCursorPos(x, y);
            NativeMouse.MouseEvent(NativeMouse.Move, 1, 0, 0, UIntPtr.Zero);
            await Task.Delay(80);
        }
        NativeMouse.MouseEvent(NativeMouse.LeftUp, 0, 0, 0, UIntPtr.Zero);
        File.WriteAllText(
            Path.Combine(Path.GetTempPath(), "YiDaZiMiddleLongPress.last"),
            $"Start={longPressStart.X},{longPressStart.Y}; " +
            $"End={longPressEnd.X},{longPressEnd.Y}");
        return;
    }

    if (clipboardSelectionMode)
    {
        var screen = Screen.FromControl(form);
        form.Left = screen.WorkingArea.Right - form.Width - 20;
        form.Top = screen.WorkingArea.Top + 80;
        form.Activate();
        textBox.Focus();
        textBox.Select(0, 0);
        await Task.Delay(800);
        var selectionStart = form.PointToScreen(new Point(18, 58));
        var selectionEnd = form.PointToScreen(new Point(form.ClientSize.Width - 20, 58));
        NativeMouse.SetCursorPos(selectionStart.X, selectionStart.Y);
        NativeMouse.MouseEvent(NativeMouse.LeftDown, 0, 0, 0, UIntPtr.Zero);
        for (var step = 1; step <= 6; step++)
        {
            var x = selectionStart.X +
                    (selectionEnd.X - selectionStart.X) * step / 6;
            NativeMouse.SetCursorPos(x, selectionStart.Y);
            NativeMouse.MouseEvent(NativeMouse.Move, 1, 0, 0, UIntPtr.Zero);
            await Task.Delay(70);
        }
        NativeMouse.MouseEvent(NativeMouse.LeftUp, 0, 0, 0, UIntPtr.Zero);
        File.WriteAllText(
            Path.Combine(Path.GetTempPath(), "YiDaZiClipboardFixture.last"),
            $"Start={selectionStart.X},{selectionStart.Y}; " +
            $"End={selectionEnd.X},{selectionEnd.Y}");
        return;
    }

    textBox.Focus();
    textBox.Select(0, 0);
    await Task.Delay(1200);
    var start = form.PointToScreen(new Point(12, 44));
    var end = form.PointToScreen(new Point(790, 180));
    var moved = NativeMouse.SetCursorPos(start.X, start.Y);
    NativeMouse.MouseEvent(NativeMouse.MiddleDown, 0, 0, 0, UIntPtr.Zero);
    var dragSteps = slowMiddleDragMode ? 10 : 6;
    var dragDelay = slowMiddleDragMode ? 250 : 80;
    for (var step = 1; step <= dragSteps; step++)
    {
        var x = start.X + (end.X - start.X) * step / dragSteps;
        var y = start.Y + (end.Y - start.Y) * step / dragSteps;
        NativeMouse.SetCursorPos(x, y);
        if (repeatMiddleDowns)
        {
            NativeMouse.MouseEvent(NativeMouse.MiddleDown, 0, 0, 0, UIntPtr.Zero);
        }
        NativeMouse.MouseEvent(NativeMouse.Move, 1, 0, 0, UIntPtr.Zero);
        await Task.Delay(dragDelay);
    }
    if (returnMiddleToStart)
    {
        for (var step = dragSteps - 1; step >= 0; step--)
        {
            var x = start.X + (end.X - start.X) * step / dragSteps;
            var y = start.Y + (end.Y - start.Y) * step / dragSteps;
            NativeMouse.SetCursorPos(x, y);
            NativeMouse.MouseEvent(NativeMouse.Move, 1, 0, 0, UIntPtr.Zero);
            await Task.Delay(dragDelay);
        }
    }
    NativeMouse.MouseEvent(NativeMouse.MiddleUp, 0, 0, 0, UIntPtr.Zero);
    File.WriteAllText(
        Path.Combine(Path.GetTempPath(), "YiDaZiCaptureFixture.last"),
        $"SetCursorPos={moved}; Start={start.X},{start.Y}; End={end.X},{end.Y}");
};
Application.Run(form);

internal static class NativeMouse
{
    public const uint Move = 0x0001;
    public const uint LeftDown = 0x0002;
    public const uint LeftUp = 0x0004;
    public const uint MiddleDown = 0x0020;
    public const uint MiddleUp = 0x0040;

    [DllImport("user32.dll")]
    public static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll", EntryPoint = "mouse_event")]
    public static extern void MouseEvent(
        uint flags,
        uint dx,
        uint dy,
        uint data,
        UIntPtr extraInfo);
}
