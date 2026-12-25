using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace YiDaZi.Services;

public sealed record SelectionCaptureResult(bool Success, string? Text, string? ErrorMessage);

public sealed class ClipboardCaptureService
{
    private const string CaptureMarkerFormat = "YiDaZi.ClipboardCaptureToken.v1";
    private const string LegacyMarkerPrefix = "\uE000YiDaZi-";
    private const char LegacyMarkerSuffix = '\uE001';
    private const uint ClipboardFormatUnicodeText = 13;
    private const uint InputKeyboard = 1;
    private const uint KeyEventKeyUp = 0x0002;
    private const ushort VirtualKeyControl = 0x11;
    private const ushort VirtualKeyMenu = 0x12;
    private const ushort VirtualKeyShift = 0x10;
    private const ushort VirtualKeyLeftWindows = 0x5B;
    private const ushort VirtualKeyRightWindows = 0x5C;
    private const ushort VirtualKeyC = 0x43;

    public async Task<SelectionCaptureResult> CaptureSelectedTextAsync(
        CancellationToken cancellationToken = default)
    {
        TryClearStaleTextMarker();
        var snapshot = TryCreateClipboardSnapshot();
        var captureToken = Guid.NewGuid();
        var markerWasSet = false;

        try
        {
            await WaitForHotkeyModifiersToBeReleasedAsync(cancellationToken);

            if (!TrySetClipboardMarker(captureToken))
            {
                return new SelectionCaptureResult(
                    false,
                    null,
                    "剪贴板暂时被其他程序占用，请稍后重试。");
            }
            markerWasSet = true;

            var baseline = GetClipboardSequenceNumber();
            SendCopyShortcut();

            var deadline = DateTime.UtcNow.AddMilliseconds(1400);
            while (DateTime.UtcNow < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Delay(50, cancellationToken);

                if (GetClipboardSequenceNumber() == baseline)
                {
                    continue;
                }

                var copiedText = TryGetClipboardText();
                if (!string.IsNullOrWhiteSpace(copiedText) &&
                    !IsLegacyTextMarker(copiedText))
                {
                    return new SelectionCaptureResult(true, copiedText.Trim(), null);
                }
            }

            return new SelectionCaptureResult(
                false,
                null,
                "没有读取到选中的文字。请确认选区可复制，或使用输入翻译。");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is ExternalException or InvalidOperationException or COMException)
        {
            return new SelectionCaptureResult(
                false,
                null,
                $"读取划词内容失败：{exception.Message}");
        }
        finally
        {
            RestoreClipboard(snapshot, markerWasSet);
        }
    }

    public static bool TryClearStaleTextMarker()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            if (!OpenClipboard(IntPtr.Zero))
            {
                Thread.Sleep(30);
                continue;
            }

            try
            {
                var handle = GetClipboardData(ClipboardFormatUnicodeText);
                if (handle == IntPtr.Zero)
                {
                    return true;
                }

                var pointer = GlobalLock(handle);
                if (pointer == IntPtr.Zero)
                {
                    return true;
                }

                string? text;
                try
                {
                    text = Marshal.PtrToStringUni(pointer);
                }
                finally
                {
                    GlobalUnlock(handle);
                }

                if (!IsLegacyTextMarker(text))
                {
                    return true;
                }

                if (!EmptyClipboard())
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }

                return true;
            }
            catch (Exception)
            {
                Thread.Sleep(30);
            }
            finally
            {
                CloseClipboard();
            }
        }

        return false;
    }

    public static bool IsLegacyTextMarker(string? text)
    {
        return text is { Length: 41 } &&
               text.StartsWith(LegacyMarkerPrefix, StringComparison.Ordinal) &&
               text[^1] == LegacyMarkerSuffix &&
               Guid.TryParseExact(text.Substring(8, 32), "N", out _);
    }

    private static async Task WaitForHotkeyModifiersToBeReleasedAsync(
        CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(900);
        while (DateTime.UtcNow < deadline)
        {
            var modifierPressed =
                IsKeyDown(VirtualKeyControl) ||
                IsKeyDown(VirtualKeyMenu) ||
                IsKeyDown(VirtualKeyShift) ||
                IsKeyDown(VirtualKeyLeftWindows) ||
                IsKeyDown(VirtualKeyRightWindows);

            if (!modifierPressed)
            {
                return;
            }

            await Task.Delay(25, cancellationToken);
        }
    }

    private static bool IsKeyDown(int virtualKey)
    {
        return (GetAsyncKeyState(virtualKey) & 0x8000) != 0;
    }

    private static ClipboardSnapshot TryCreateClipboardSnapshot()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                var dataObject = System.Windows.Clipboard.GetDataObject();
                if (dataObject is null)
                {
                    return new ClipboardSnapshot(false, []);
                }

                var entries = new List<ClipboardEntry>();
                foreach (var format in dataObject.GetFormats(autoConvert: false))
                {
                    try
                    {
                        var data = dataObject.GetData(format, autoConvert: false);
                        if (data is not null)
                        {
                            entries.Add(new ClipboardEntry(format, CloneClipboardData(data)));
                        }
                    }
                    catch (ExternalException)
                    {
                        // Some delayed-rendering formats cannot be read outside their owner.
                    }
                }

                return new ClipboardSnapshot(true, entries);
            }
            catch (ExternalException)
            {
                Thread.Sleep(30);
            }
        }

        return new ClipboardSnapshot(false, []);
    }

    private static object CloneClipboardData(object data)
    {
        return data switch
        {
            BitmapSource bitmapSource => CloneBitmap(bitmapSource),
            byte[] bytes => bytes.ToArray(),
            string[] strings => strings.ToArray(),
            MemoryStream stream => new MemoryStream(stream.ToArray(), writable: false),
            _ => data
        };
    }

    private static BitmapSource CloneBitmap(BitmapSource source)
    {
        var clone = source.Clone();
        if (clone.CanFreeze)
        {
            clone.Freeze();
        }

        return clone;
    }

    private static bool TrySetClipboardMarker(Guid captureToken)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                var dataObject = new DataObject();
                dataObject.SetData(CaptureMarkerFormat, captureToken.ToString("N"));
                System.Windows.Clipboard.SetDataObject(dataObject, copy: true);
                return true;
            }
            catch (Exception)
            {
                Thread.Sleep(30);
            }
        }

        return false;
    }

    private static string? TryGetClipboardText()
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                return System.Windows.Clipboard.ContainsText()
                    ? System.Windows.Clipboard.GetText()
                    : null;
            }
            catch (ExternalException)
            {
                Thread.Sleep(25);
            }
        }

        return null;
    }

    private static void RestoreClipboard(ClipboardSnapshot snapshot, bool markerWasSet)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (!snapshot.HadData)
                {
                    System.Windows.Clipboard.Clear();
                    return;
                }

                var dataObject = new DataObject();
                foreach (var entry in snapshot.Entries)
                {
                    dataObject.SetData(entry.Format, entry.Data);
                }

                System.Windows.Clipboard.SetDataObject(dataObject, copy: true);
                return;
            }
            catch (Exception)
            {
                Thread.Sleep(30);
            }
        }

        if (!markerWasSet)
        {
            return;
        }

        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                System.Windows.Clipboard.Clear();
                return;
            }
            catch (Exception)
            {
                Thread.Sleep(30);
            }
        }
    }

    private static void SendCopyShortcut()
    {
        var inputs = new[]
        {
            CreateKeyboardInput(VirtualKeyControl, keyUp: false),
            CreateKeyboardInput(VirtualKeyC, keyUp: false),
            CreateKeyboardInput(VirtualKeyC, keyUp: true),
            CreateKeyboardInput(VirtualKeyControl, keyUp: true)
        };

        var sent = SendInput(
            (uint)inputs.Length,
            inputs,
            Marshal.SizeOf<Input>());

        if (sent == 0)
        {
            throw new ExternalException(
                $"无法发送复制快捷键：{Marshal.GetLastWin32Error()}");
        }
    }

    private static Input CreateKeyboardInput(ushort virtualKey, bool keyUp)
    {
        return new Input
        {
            Type = InputKeyboard,
            Data = new InputUnion
            {
                Keyboard = new KeyboardInput
                {
                    VirtualKey = virtualKey,
                    Flags = keyUp ? KeyEventKeyUp : 0
                }
            }
        };
    }

    private sealed record ClipboardSnapshot(bool HadData, List<ClipboardEntry> Entries);

    private sealed record ClipboardEntry(string Format, object Data);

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

        [FieldOffset(0)]
        public KeyboardInput Keyboard;

        [FieldOffset(0)]
        public HardwareInput Hardware;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X;
        public int Y;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HardwareInput
    {
        public uint Message;
        public ushort ParameterLow;
        public ushort ParameterHigh;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(IntPtr newOwner);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetClipboardData(uint format);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr memory);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(IntPtr memory);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(
        uint inputCount,
        [In] Input[] inputs,
        int inputSize);
}

