using System.Windows.Input;

namespace YiDaZi.Services;

public sealed record HotkeyGesture(uint Modifiers, uint VirtualKey, string DisplayText)
{
    public static bool TryParse(string? value, out HotkeyGesture? gesture)
    {
        gesture = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        uint modifiers = 0;
        Key? key = null;
        var parts = value
            .Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length < 2)
        {
            return false;
        }

        foreach (var part in parts)
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl":
                case "control":
                    modifiers |= 0x0002;
                    break;
                case "alt":
                    modifiers |= 0x0001;
                    break;
                case "shift":
                    modifiers |= 0x0004;
                    break;
                case "win":
                case "windows":
                    modifiers |= 0x0008;
                    break;
                default:
                    if (key is not null ||
                        !Enum.TryParse<Key>(part, ignoreCase: true, out var parsedKey) ||
                        parsedKey is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt
                            or Key.RightAlt or Key.LeftShift or Key.RightShift
                            or Key.LWin or Key.RWin)
                    {
                        return false;
                    }

                    key = parsedKey;
                    break;
            }
        }

        if (key is null || modifiers == 0)
        {
            return false;
        }

        var virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key.Value);
        if (virtualKey == 0)
        {
            return false;
        }

        gesture = new HotkeyGesture(
            modifiers,
            virtualKey,
            BuildDisplayText(modifiers, key.Value));
        return true;
    }

    public static string FromKeyboardEvent(KeyEventArgs eventArgs)
    {
        var key = eventArgs.Key == Key.System ? eventArgs.SystemKey : eventArgs.Key;
        var modifiers = Keyboard.Modifiers;

        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Control))
        {
            parts.Add("Ctrl");
        }

        if (modifiers.HasFlag(ModifierKeys.Alt))
        {
            parts.Add("Alt");
        }

        if (modifiers.HasFlag(ModifierKeys.Shift))
        {
            parts.Add("Shift");
        }

        if (modifiers.HasFlag(ModifierKeys.Windows))
        {
            parts.Add("Win");
        }

        parts.Add(key.ToString());
        return string.Join("+", parts);
    }

    private static string BuildDisplayText(uint modifiers, Key key)
    {
        var parts = new List<string>();
        if ((modifiers & 0x0002) != 0)
        {
            parts.Add("Ctrl");
        }

        if ((modifiers & 0x0001) != 0)
        {
            parts.Add("Alt");
        }

        if ((modifiers & 0x0004) != 0)
        {
            parts.Add("Shift");
        }

        if ((modifiers & 0x0008) != 0)
        {
            parts.Add("Win");
        }

        parts.Add(key.ToString());
        return string.Join("+", parts);
    }
}

