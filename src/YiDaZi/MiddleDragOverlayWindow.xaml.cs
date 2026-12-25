using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using YiDaZi.Services;

namespace YiDaZi;

public partial class MiddleDragOverlayWindow : Window
{
    private const int VirtualKeyEscape = 0x1B;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private static readonly IntPtr HwndTopmost = new(-1);

    private readonly int _startX;
    private readonly int _startY;
    private readonly MonitorLayout _monitorLayout;
    private readonly DispatcherTimer _escapeTimer;
    private int _latestX;
    private int _latestY;
    private int _maximumX;
    private int _maximumY;
    private long _maximumArea;
    private bool _cancelled;

    public MiddleDragOverlayWindow(int startX, int startY)
    {
        InitializeComponent();
        _startX = startX;
        _startY = startY;
        _latestX = startX;
        _latestY = startY;
        _maximumX = startX;
        _maximumY = startY;
        _monitorLayout = MonitorLayoutService.GetForPoint(startX, startY);
        SourceInitialized += (_, _) => PositionAcrossVirtualDesktop();
        Loaded += (_, _) => UpdateSelection(_latestX, _latestY);
        DpiChanged += (_, _) => Cancel();
        _escapeTimer = new DispatcherTimer(
            TimeSpan.FromMilliseconds(40),
            DispatcherPriority.Input,
            (_, _) =>
            {
                if ((GetAsyncKeyState(VirtualKeyEscape) & 0x8000) != 0)
                {
                    Cancel();
                }
            },
            Dispatcher);
        _escapeTimer.Start();
    }

    public event EventHandler? Cancelled;

    public bool IsCancelled => _cancelled;

    public void UpdateSelection(int currentX, int currentY)
    {
        _latestX = currentX;
        _latestY = currentY;
        if (_cancelled || !IsLoaded)
        {
            return;
        }

        var widthPixels = Math.Abs(currentX - _startX);
        var heightPixels = Math.Abs(currentY - _startY);
        var area = (long)widthPixels * heightPixels;
        if (area > _maximumArea)
        {
            _maximumArea = area;
            _maximumX = currentX;
            _maximumY = currentY;
        }

        var threshold = ScreenSelectionGeometry.ScaleThresholdForDpi(
            8,
            _monitorLayout.DpiScaleX);
        var useMaximum =
            Math.Abs(currentX - _startX) <= threshold &&
            Math.Abs(currentY - _startY) <= threshold &&
            _maximumArea > (long)threshold * threshold;
        var effectiveX = useMaximum ? _maximumX : currentX;
        var effectiveY = useMaximum ? _maximumY : currentY;

        var start = ToLocalDip(_startX, _startY);
        var current = ToLocalDip(effectiveX, effectiveY);
        var width = Math.Max(
            1d,
            _monitorLayout.Width / _monitorLayout.DpiScaleX);
        var height = Math.Max(
            1d,
            _monitorLayout.Height / _monitorLayout.DpiScaleY);
        var left = Math.Clamp(Math.Min(start.X, current.X), 0, width);
        var top = Math.Clamp(Math.Min(start.Y, current.Y), 0, height);
        var right = Math.Clamp(Math.Max(start.X, current.X), 0, width);
        var bottom = Math.Clamp(Math.Max(start.Y, current.Y), 0, height);
        StartupTrace.Write(
            $"Middle overlay local start={start.X:F1},{start.Y:F1} " +
            $"current={current.X:F1},{current.Y:F1} " +
            $"rect={right - left:F1}x{bottom - top:F1} " +
            $"monitor={_monitorLayout.Left},{_monitorLayout.Top}," +
            $"{_monitorLayout.Width},{_monitorLayout.Height} " +
            $"scale={_monitorLayout.DpiScaleX:F3},{_monitorLayout.DpiScaleY:F3}");

        SetRectangle(ShadeTop, 0, 0, width, top);
        SetRectangle(ShadeBottom, 0, bottom, width, Math.Max(0, height - bottom));
        SetRectangle(ShadeLeft, 0, top, left, Math.Max(0, bottom - top));
        SetRectangle(ShadeRight, right, top, Math.Max(0, width - right), Math.Max(0, bottom - top));
        SetRectangle(SelectionBorder, left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
        SelectionBorder.Visibility = right - left >= 1 && bottom - top >= 1
            ? Visibility.Visible
            : Visibility.Collapsed;
        HintPanel.Visibility = right - left >= 8 || bottom - top >= 8
            ? Visibility.Collapsed
            : Visibility.Visible;
        Canvas.SetLeft(HintPanel, Math.Max(12, (width - HintPanel.ActualWidth) / 2));
        Canvas.SetTop(HintPanel, 24);
    }

    public void Cancel()
    {
        if (_cancelled)
        {
            return;
        }

        _cancelled = true;
        Cancelled?.Invoke(this, EventArgs.Empty);
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _escapeTimer.Stop();
        base.OnClosed(e);
    }

    private void PositionAcrossVirtualDesktop()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        SetWindowPos(
            handle,
            HwndTopmost,
            _monitorLayout.Left,
            _monitorLayout.Top,
            _monitorLayout.Width,
            _monitorLayout.Height,
            SwpShowWindow | SwpNoActivate);
    }

    private Point ToLocalDip(int screenX, int screenY)
    {
        return new Point(
            (screenX - _monitorLayout.Left) / _monitorLayout.DpiScaleX,
            (screenY - _monitorLayout.Top) / _monitorLayout.DpiScaleY);
    }

    private static void SetRectangle(
        FrameworkElement rectangle,
        double left,
        double top,
        double width,
        double height)
    {
        Canvas.SetLeft(rectangle, left);
        Canvas.SetTop(rectangle, top);
        rectangle.Width = Math.Max(0, width);
        rectangle.Height = Math.Max(0, height);
        rectangle.Visibility = width > 0 && height > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr window,
        IntPtr insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);
}
