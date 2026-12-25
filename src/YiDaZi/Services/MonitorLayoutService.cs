using System.Runtime.InteropServices;

namespace YiDaZi.Services;

public sealed record MonitorLayout(
    int Left,
    int Top,
    int Width,
    int Height,
    double DpiScaleX,
    double DpiScaleY)
{
    public int Right => Left + Width;

    public int Bottom => Top + Height;
}

public static class MonitorLayoutService
{
    private const uint MonitorDefaultToNearest = 2;

    public static MonitorLayout GetForPoint(int screenX, int screenY)
    {
        var monitor = MonitorFromPoint(
            new NativePoint { X = screenX, Y = screenY },
            MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
        {
            var left = GetSystemMetrics(SystemMetricVirtualLeft);
            var top = GetSystemMetrics(SystemMetricVirtualTop);
            var width = Math.Max(1, GetSystemMetrics(SystemMetricVirtualWidth));
            var height = Math.Max(1, GetSystemMetrics(SystemMetricVirtualHeight));
            return new MonitorLayout(
                left,
                top,
                width,
                height,
                1d,
                1d);
        }

        var dpiX = 96u;
        var dpiY = 96u;
        if (GetDpiForMonitor(monitor, 0, out var monitorDpiX, out var monitorDpiY) != 0)
        {
            monitorDpiX = GetDpiForSystem();
            monitorDpiY = monitorDpiX;
        }
        if (monitorDpiX > 0)
        {
            dpiX = monitorDpiX;
        }
        if (monitorDpiY > 0)
        {
            dpiY = monitorDpiY;
        }

        return new MonitorLayout(
            info.Monitor.Left,
            info.Monitor.Top,
            Math.Max(1, info.Monitor.Right - info.Monitor.Left),
            Math.Max(1, info.Monitor.Bottom - info.Monitor.Top),
            Math.Max(1d, dpiX / 96d),
            Math.Max(1d, dpiY / 96d));
    }

    private const int SystemMetricVirtualLeft = 76;
    private const int SystemMetricVirtualTop = 77;
    private const int SystemMetricVirtualWidth = 78;
    private const int SystemMetricVirtualHeight = 79;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect WorkArea;
        public int Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(
        NativePoint point,
        uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(
        IntPtr monitor,
        ref MonitorInfo monitorInfo);

    [DllImport("Shcore.dll")]
    private static extern int GetDpiForMonitor(
        IntPtr monitor,
        int dpiType,
        out uint dpiX,
        out uint dpiY);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
