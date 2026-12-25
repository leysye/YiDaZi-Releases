using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using YiDaZi.Models;

namespace YiDaZi.Services;

public enum HotkeyAction
{
    SelectionTranslation,
    ScreenshotTranslation,
    QuickInput
}

public sealed class GlobalHotkeyService : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;

    private readonly Dictionary<int, HotkeyAction> _registeredIds = [];
    private HwndSource? _source;
    private IntPtr _windowHandle;
    private bool _disposed;

    public event EventHandler<HotkeyAction>? HotkeyPressed;

    public IReadOnlyList<string> Register(
        Window window,
        HotkeySettings settings)
    {
        Unregister();

        _windowHandle = new WindowInteropHelper(window).Handle;
        if (_windowHandle == IntPtr.Zero)
        {
            throw new InvalidOperationException("主窗口尚未初始化，无法注册全局快捷键。");
        }

        _source = HwndSource.FromHwnd(_windowHandle);
        _source.AddHook(WindowProc);

        var failures = new List<string>();
        var usedGestures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        RegisterOne(
            HotkeyAction.SelectionTranslation,
            0x5101,
            "划词翻译",
            settings.SelectionTranslation,
            usedGestures,
            failures);
        RegisterOne(
            HotkeyAction.ScreenshotTranslation,
            0x5102,
            "截图翻译",
            settings.ScreenshotTranslation,
            usedGestures,
            failures);
        RegisterOne(
            HotkeyAction.QuickInput,
            0x5103,
            "输入翻译",
            settings.QuickInput,
            usedGestures,
            failures);

        return failures;
    }

    public void Unregister()
    {
        if (_windowHandle != IntPtr.Zero)
        {
            foreach (var id in _registeredIds.Keys)
            {
                UnregisterHotKey(_windowHandle, id);
            }

            _registeredIds.Clear();
        }

        if (_source is not null)
        {
            _source.RemoveHook(WindowProc);
            _source = null;
        }

        _windowHandle = IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Unregister();
        _disposed = true;
    }

    private void RegisterOne(
        HotkeyAction action,
        int id,
        string friendlyName,
        string shortcut,
        HashSet<string> usedGestures,
        List<string> failures)
    {
        if (!HotkeyGesture.TryParse(shortcut, out var gesture) || gesture is null)
        {
            failures.Add($"{friendlyName}快捷键格式无效：{shortcut}");
            return;
        }

        if (!usedGestures.Add(gesture.DisplayText))
        {
            failures.Add($"{friendlyName}快捷键与其他功能重复：{gesture.DisplayText}");
            return;
        }

        if (!RegisterHotKey(
                _windowHandle,
                id,
                gesture.Modifiers | ModNoRepeat,
                gesture.VirtualKey))
        {
            var error = new Win32Exception(Marshal.GetLastWin32Error());
            failures.Add($"{friendlyName}快捷键 {gesture.DisplayText} 注册失败，可能已被其他程序占用。{error.Message}");
            return;
        }

        _registeredIds[id] = action;
    }

    private IntPtr WindowProc(
        IntPtr hwnd,
        int message,
        IntPtr wParam,
        IntPtr lParam,
        ref bool handled)
    {
        if (message == WmHotkey &&
            _registeredIds.TryGetValue(wParam.ToInt32(), out var action))
        {
            handled = true;
            HotkeyPressed?.Invoke(this, action);
        }

        return IntPtr.Zero;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(
        IntPtr windowHandle,
        int id,
        uint modifiers,
        uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr windowHandle, int id);
}

