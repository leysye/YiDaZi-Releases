using System.Runtime.InteropServices;
using System.Windows.Threading;
using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed record MouseSelectionGesture(int ScreenX, int ScreenY, uint ProcessId);

public sealed record MiddleDragGesture(
    int StartX,
    int StartY,
    int CurrentX,
    int CurrentY,
    uint ProcessId,
    int MaximumX = 0,
    int MaximumY = 0);

public sealed class GlobalMouseHookService : IDisposable
{
    private const int WhMouseLl = 14;
    private const int WmMouseMove = 0x0200;
    private const int WmLeftButtonDown = 0x0201;
    private const int WmLeftButtonUp = 0x0202;
    private const int WmMiddleButtonDown = 0x0207;
    private const int WmMiddleButtonUp = 0x0208;
    private const int DragThresholdX = 68;
    private const int DragThresholdY = 69;
    private const int DoubleClickSlop = 5;
    private static readonly TimeSpan MiddleLongPressDuration =
        TimeSpan.FromMilliseconds(450);
    private const uint LlMouseInjected = 0x00000001;
    private const uint MouseEventMiddleDown = 0x0020;
    private const uint MouseEventMiddleUp = 0x0040;
    private static readonly IntPtr ReplayMarker = new(0x59445A4D);

    private readonly Dispatcher _dispatcher;
    private readonly LowLevelMouseProc _callback;
    private readonly DispatcherTimer _middleLongPressTimer;
    private IntPtr _hookHandle;
    private NativePoint _downPoint;
    private uint _leftDownProcessId;
    private NativePoint _lastClickPoint;
    private DateTime _lastClickTime;
    private DateTime _lastTriggerTime;
    private bool _isMouseDown;
    private bool _isDragging;
    private bool _isMiddleDown;
    private bool _isMiddleDragging;
    private bool _suppressMiddleClick;
    private bool _middleLongPressTriggered;
    private NativePoint _middleDownPoint;
    private NativePoint _middleMaximumPoint;
    private long _middleMaximumArea;
    private uint _middleProcessId;
    private bool _disposed;

    public GlobalMouseHookService(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _callback = HookCallback;
        _middleLongPressTimer = new DispatcherTimer(
            MiddleLongPressDuration,
            DispatcherPriority.Input,
            (_, _) => TriggerMiddleLongPress(),
            dispatcher);
        _middleLongPressTimer.Stop();
    }

    public event EventHandler<MouseSelectionGesture>? SelectionGestureCompleted;

    public event EventHandler<MouseSelectionGesture>? PointerPressed;

    public event EventHandler<MiddleDragGesture>? MiddleDragStarted;

    public event EventHandler<MiddleDragGesture>? MiddleDragMoved;

    public event EventHandler<MiddleDragGesture>? MiddleDragCompleted;

    public event EventHandler? MiddleClickCaptureRequested;

    public int MiddleDragThresholdPixels { get; set; } = 8;

    public bool MiddleButtonCaptureEnabled { get; set; } = true;

    public string MiddleButtonTriggerMode { get; set; } =
        MiddleCaptureModes.LongPressToCapture;

    public bool IsRunning => _hookHandle != IntPtr.Zero;

    public void Start()
    {
        if (IsRunning)
        {
            return;
        }

        _hookHandle = SetWindowsHookEx(
            WhMouseLl,
            _callback,
            GetModuleHandle(null),
            0);

        if (_hookHandle == IntPtr.Zero)
        {
            throw new InvalidOperationException(
                $"无法启动鼠标选区监听：{Marshal.GetLastWin32Error()}");
        }
    }

    public void Stop()
    {
        if (_hookHandle == IntPtr.Zero)
        {
            return;
        }

        UnhookWindowsHookEx(_hookHandle);
        _hookHandle = IntPtr.Zero;
        _isMouseDown = false;
        _isDragging = false;
        _isMiddleDown = false;
        _isMiddleDragging = false;
        _suppressMiddleClick = false;
        _middleLongPressTriggered = false;
        _middleLongPressTimer.Stop();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Stop();
        _disposed = true;
    }

    private IntPtr HookCallback(int code, IntPtr message, IntPtr dataPointer)
    {
        if (code >= 0)
        {
            var data = Marshal.PtrToStructure<MouseHookData>(dataPointer);
            var messageId = message.ToInt32();
            if ((data.Flags & LlMouseInjected) != 0 &&
                data.ExtraInfo == ReplayMarker)
            {
                return CallNextHookEx(_hookHandle, code, message, dataPointer);
            }

            if (messageId == WmLeftButtonDown)
            {
                _isMouseDown = true;
                _isDragging = false;
                _downPoint = data.Point;
                _leftDownProcessId = GetProcessIdAtPoint(data.Point);
                var pointer = new MouseSelectionGesture(
                    data.Point.X,
                    data.Point.Y,
                    _leftDownProcessId);
                _dispatcher.BeginInvoke(
                    DispatcherPriority.Input,
                    new Action(() => PointerPressed?.Invoke(this, pointer)));
            }
            else if (messageId == WmMouseMove && _isMouseDown)
            {
                var deltaX = Math.Abs(data.Point.X - _downPoint.X);
                var deltaY = Math.Abs(data.Point.Y - _downPoint.Y);
                if (deltaX >= GetSystemMetrics(DragThresholdX) ||
                    deltaY >= GetSystemMetrics(DragThresholdY))
                {
                    _isDragging = true;
                }
            }
            else if (messageId == WmLeftButtonUp)
            {
                var wasDragging = _isDragging;
                var now = DateTime.UtcNow;
                var isDoubleClick =
                    !wasDragging &&
                    (now - _lastClickTime).TotalMilliseconds <= GetDoubleClickTime() &&
                    Math.Abs(data.Point.X - _lastClickPoint.X) <= DoubleClickSlop &&
                    Math.Abs(data.Point.Y - _lastClickPoint.Y) <= DoubleClickSlop;

                _isMouseDown = false;
                _isDragging = false;
                _lastClickPoint = data.Point;
                _lastClickTime = now;

                if ((wasDragging || isDoubleClick) &&
                    (now - _lastTriggerTime).TotalMilliseconds >= 350 &&
                    !PointBelongsToCurrentProcess(data.Point))
                {
                    _lastTriggerTime = now;
                    var gesture = new MouseSelectionGesture(
                        data.Point.X,
                        data.Point.Y,
                        _leftDownProcessId != 0
                            ? _leftDownProcessId
                            : GetProcessIdAtPoint(data.Point));
                    _dispatcher.BeginInvoke(
                        DispatcherPriority.Background,
                        new Action(() => SelectionGestureCompleted?.Invoke(this, gesture)));
                }
            }
            else if (messageId == WmMiddleButtonDown)
            {
                if (!MiddleButtonCaptureEnabled)
                {
                    _isMiddleDown = false;
                    _isMiddleDragging = false;
                    _suppressMiddleClick = false;
                    return CallNextHookEx(_hookHandle, code, message, dataPointer);
                }

                if (_isMiddleDown)
                {
                    StartupTrace.Write(
                        $"Middle duplicate down ignored at {data.Point.X},{data.Point.Y}");
                    return new IntPtr(1);
                }

                _middleDownPoint = data.Point;
                _middleMaximumPoint = data.Point;
                _middleMaximumArea = 0;
                _middleProcessId = GetProcessIdAtPoint(data.Point);
                _suppressMiddleClick = _middleProcessId != (uint)Environment.ProcessId;
                _isMiddleDown = true;
                _isMiddleDragging = false;
                _middleLongPressTriggered = false;
                var triggerMode = MiddleCaptureModes.Normalize(
                    MiddleButtonTriggerMode);
                StartupTrace.Write(
                    $"Middle down at {data.Point.X},{data.Point.Y} " +
                    $"process={_middleProcessId} suppress={_suppressMiddleClick} " +
                    $"mode={triggerMode}");
                if (_suppressMiddleClick &&
                    string.Equals(
                        triggerMode,
                        MiddleCaptureModes.LongPressToCapture,
                        StringComparison.Ordinal))
                {
                    _middleLongPressTimer.Stop();
                    _middleLongPressTimer.Interval = MiddleLongPressDuration;
                    _middleLongPressTimer.Start();
                }
                if (_suppressMiddleClick)
                {
                    return new IntPtr(1);
                }
            }
            else if (messageId == WmMouseMove &&
                     _isMiddleDown &&
                     _suppressMiddleClick)
            {
                if (!string.Equals(
                        MiddleCaptureModes.Normalize(MiddleButtonTriggerMode),
                        MiddleCaptureModes.Drag,
                        StringComparison.Ordinal))
                {
                    return new IntPtr(1);
                }

                var exceeded = ScreenSelectionGeometry.ExceedsDragThreshold(
                    _middleDownPoint.X,
                    _middleDownPoint.Y,
                    data.Point.X,
                    data.Point.Y,
                    GetMiddleDragThreshold(
                        _middleDownPoint.X,
                        _middleDownPoint.Y));
                var gesture = new MiddleDragGesture(
                    _middleDownPoint.X,
                    _middleDownPoint.Y,
                    data.Point.X,
                    data.Point.Y,
                    _middleProcessId,
                    _middleMaximumPoint.X,
                    _middleMaximumPoint.Y);
                var width = Math.Abs(data.Point.X - _middleDownPoint.X);
                var height = Math.Abs(data.Point.Y - _middleDownPoint.Y);
                var area = (long)width * height;
                if (_isMiddleDragging && area > _middleMaximumArea)
                {
                    _middleMaximumArea = area;
                    _middleMaximumPoint = data.Point;
                }
                gesture = gesture with
                {
                    MaximumX = _middleMaximumPoint.X,
                    MaximumY = _middleMaximumPoint.Y
                };
                if (!_isMiddleDragging && exceeded)
                {
                    _isMiddleDragging = true;
                    if (area > _middleMaximumArea)
                    {
                        _middleMaximumArea = area;
                        _middleMaximumPoint = data.Point;
                        gesture = gesture with
                        {
                            MaximumX = data.Point.X,
                            MaximumY = data.Point.Y
                        };
                    }
                    _dispatcher.BeginInvoke(
                        DispatcherPriority.Input,
                        new Action(() => MiddleDragStarted?.Invoke(this, gesture)));
                }
                else if (_isMiddleDragging)
                {
                    _dispatcher.BeginInvoke(
                        DispatcherPriority.Input,
                        new Action(() => MiddleDragMoved?.Invoke(this, gesture)));
                }

                return new IntPtr(1);
            }
            else if (messageId == WmMiddleButtonUp)
            {
                var suppress = _suppressMiddleClick;
                var wasDragging = _isMiddleDragging;
                _middleLongPressTimer.Stop();
                var longPressTriggered = _middleLongPressTriggered;
                var triggerMode = MiddleCaptureModes.Normalize(
                    MiddleButtonTriggerMode);
                var start = _middleDownPoint;
                var processId = _middleProcessId;
                StartupTrace.Write(
                    $"Middle up at {data.Point.X},{data.Point.Y} " +
                    $"wasDragging={wasDragging} suppress={suppress}");
                _isMiddleDown = false;
                _isMiddleDragging = false;
                _suppressMiddleClick = false;
                _middleLongPressTriggered = false;

                if (!suppress)
                {
                    return CallNextHookEx(_hookHandle, code, message, dataPointer);
                }

                if (string.Equals(
                        triggerMode,
                        MiddleCaptureModes.LongPressToCapture,
                        StringComparison.Ordinal) &&
                    longPressTriggered)
                {
                    return new IntPtr(1);
                }

                if (wasDragging)
                {
                    var gesture = new MiddleDragGesture(
                        start.X,
                        start.Y,
                        data.Point.X,
                        data.Point.Y,
                        processId,
                        _middleMaximumPoint.X,
                        _middleMaximumPoint.Y);
                    _dispatcher.BeginInvoke(
                        DispatcherPriority.Background,
                        new Action(() => MiddleDragCompleted?.Invoke(this, gesture)));
                }
                else
                {
                    ReplayMiddleClick();
                }

                return new IntPtr(1);
            }
        }

        return CallNextHookEx(_hookHandle, code, message, dataPointer);
    }

    private static bool PointBelongsToCurrentProcess(NativePoint point)
    {
        return GetProcessIdAtPoint(point) == (uint)Environment.ProcessId;
    }

    private int GetMiddleDragThreshold(int screenX, int screenY)
    {
        var layout = MonitorLayoutService.GetForPoint(screenX, screenY);
        return ScreenSelectionGeometry.ScaleThresholdForDpi(
            MiddleDragThresholdPixels,
            layout.DpiScaleX);
    }

    private void TriggerMiddleLongPress()
    {
        _middleLongPressTimer.Stop();
        if (!_isMiddleDown ||
            !_suppressMiddleClick ||
            _middleLongPressTriggered ||
            !string.Equals(
                MiddleCaptureModes.Normalize(MiddleButtonTriggerMode),
                MiddleCaptureModes.LongPressToCapture,
                StringComparison.Ordinal))
        {
            return;
        }

        _middleLongPressTriggered = true;
        StartupTrace.Write("Middle long press triggered capture mode");
        MiddleClickCaptureRequested?.Invoke(this, EventArgs.Empty);
    }

    private static uint GetProcessIdAtPoint(NativePoint point)
    {
        var window = WindowFromPoint(point);
        if (window == IntPtr.Zero)
        {
            return 0;
        }

        GetWindowThreadProcessId(window, out var processId);
        return processId;
    }

    private void ReplayMiddleClick()
    {
        StartupTrace.Write("Middle short click replayed to original application");
        var inputs = new[]
        {
            new Input
            {
                Type = InputMouse,
                Data = new InputUnion
                {
                    Mouse = new MouseInput
                    {
                        Flags = MouseEventMiddleDown,
                        ExtraInfo = ReplayMarker
                    }
                }
            },
            new Input
            {
                Type = InputMouse,
                Data = new InputUnion
                {
                    Mouse = new MouseInput
                    {
                        Flags = MouseEventMiddleUp,
                        ExtraInfo = ReplayMarker
                    }
                }
            }
        };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
    }

    public static IntPtr GetRootOwnerWindowAtPoint(int screenX, int screenY)
    {
        var point = new NativePoint { X = screenX, Y = screenY };
        var window = WindowFromPoint(point);
        return window == IntPtr.Zero
            ? IntPtr.Zero
            : GetAncestor(window, 3);
    }

    public static IntPtr GetRootOwnerWindow(IntPtr window)
    {
        return window == IntPtr.Zero ? IntPtr.Zero : GetAncestor(window, 3);
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr LowLevelMouseProc(int code, IntPtr message, IntPtr dataPointer);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseHookData
    {
        public NativePoint Point;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    private const uint InputMouse = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputUnion Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)]
        public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(
        int hookType,
        LowLevelMouseProc callback,
        IntPtr moduleHandle,
        uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hookHandle);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(
        IntPtr hookHandle,
        int code,
        IntPtr message,
        IntPtr dataPointer);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? moduleName);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(NativePoint point);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr window, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(
        uint inputCount,
        Input[] inputs,
        int inputSize);
}

