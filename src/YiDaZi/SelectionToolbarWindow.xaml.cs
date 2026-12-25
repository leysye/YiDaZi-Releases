using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using YiDaZi.Models;
using YiDaZi.Services;

namespace YiDaZi;

public partial class SelectionToolbarWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;

    private readonly DispatcherTimer _autoHideTimer;
    private readonly string _selectedText;
    private readonly string _processName;

    public SelectionToolbarWindow(
        string selectedText,
        string? processName = null,
        IEnumerable<string>? actions = null)
    {
        InitializeComponent();
        _selectedText = selectedText;
        _processName = processName ?? string.Empty;
        BuildActions(SelectionActionCatalog.Normalize(actions));
        _autoHideTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(8)
        };
        _autoHideTimer.Tick += (_, _) => Close();
        SourceInitialized += (_, _) => SetNoActivateStyle();
        MouseEnter += (_, _) => _autoHideTimer.Stop();
        MouseLeave += (_, _) => RestartAutoHideTimer();
    }

    public event EventHandler? TranslateRequested;

    public event EventHandler? ChatRequested;

    public event EventHandler? SpeakRequested;

    public event EventHandler<string>? TaskRequested;

    public event EventHandler<string>? ExcludeApplicationRequested;

    public void ShowAt(int screenX, int screenY)
    {
        Show();
        UpdateLayout();
        PositionNear(screenX, screenY);
        RestartAutoHideTimer();
    }

    public void SetStatus(string? message)
    {
        ToolTip = message;
    }

    private void BuildActions(IReadOnlyList<string> actionCodes)
    {
        foreach (var code in actionCodes)
        {
            if (code == SelectionActionCodes.ExcludeApplication &&
                string.IsNullOrWhiteSpace(_processName))
            {
                continue;
            }

            var action = SelectionActionCatalog.All.FirstOrDefault(item =>
                string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase));
            if (action is null)
            {
                continue;
            }

            var button = new Button
            {
                Content = action.DisplayName,
                Tag = action.Code,
                Margin = new Thickness(ActionButtonsPanel.Children.Count == 0 ? 0 : 3, 0, 0, 0),
                Padding = code == SelectionActionCodes.Translate
                    ? new Thickness(14, 7, 14, 7)
                    : new Thickness(10, 7, 10, 7),
                Style = (Style)FindResource("ToolbarButtonStyle"),
                ToolTip = action.Description
            };
            if (code == SelectionActionCodes.Translate)
            {
                button.Background = (Brush)FindResource("AccentBrush");
                button.Foreground = Brushes.White;
            }
            else if (code == SelectionActionCodes.ExcludeApplication)
            {
                button.FontSize = 11;
                button.Foreground = new SolidColorBrush(Color.FromRgb(123, 132, 148));
            }
            button.Click += Action_Click;
            ActionButtonsPanel.Children.Add(button);
        }
    }

    private void Action_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string code })
        {
            return;
        }

        switch (code)
        {
            case SelectionActionCodes.Translate:
                TranslateRequested?.Invoke(this, EventArgs.Empty);
                Close();
                break;
            case SelectionActionCodes.Chat:
                ChatRequested?.Invoke(this, EventArgs.Empty);
                Close();
                break;
            case SelectionActionCodes.Speak:
                SpeakRequested?.Invoke(this, EventArgs.Empty);
                SetStatus("正在播放");
                RestartAutoHideTimer();
                break;
            case SelectionActionCodes.Copy:
                System.Windows.Clipboard.SetText(_selectedText);
                SetStatus("已复制");
                RestartAutoHideTimer();
                break;
            case SelectionActionCodes.ExcludeApplication:
                if (!string.IsNullOrWhiteSpace(_processName))
                {
                    ExcludeApplicationRequested?.Invoke(this, _processName);
                }
                Close();
                break;
            default:
                TaskRequested?.Invoke(this, code);
                Close();
                break;
        }
    }

    private void PositionNear(int screenX, int screenY)
    {
        var screen = System.Windows.Forms.Screen.FromPoint(
            new System.Drawing.Point(screenX, screenY));
        var dpi = VisualTreeHelper.GetDpi(this);
        var scaleX = dpi.DpiScaleX;
        var scaleY = dpi.DpiScaleY;
        var workLeft = screen.WorkingArea.Left / scaleX;
        var workTop = screen.WorkingArea.Top / scaleY;
        var workRight = screen.WorkingArea.Right / scaleX;
        var workBottom = screen.WorkingArea.Bottom / scaleY;
        var pointerX = screenX / scaleX;
        var pointerY = screenY / scaleY;

        var left = pointerX + 12;
        var top = pointerY + 16;
        if (left + ActualWidth > workRight)
        {
            left = pointerX - ActualWidth - 12;
        }

        if (top + ActualHeight > workBottom)
        {
            top = pointerY - ActualHeight - 12;
        }

        Left = Math.Clamp(left, workLeft, Math.Max(workLeft, workRight - ActualWidth));
        Top = Math.Clamp(top, workTop, Math.Max(workTop, workBottom - ActualHeight));
    }

    private void RestartAutoHideTimer()
    {
        _autoHideTimer.Stop();
        _autoHideTimer.Start();
    }

    private void Dismiss_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void SetNoActivateStyle()
    {
        var handle = new WindowInteropHelper(this).Handle;
        var style = GetWindowLongPtr(handle, GwlExStyle).ToInt64();
        SetWindowLongPtr(
            handle,
            GwlExStyle,
            new IntPtr(style | WsExNoActivate | WsExToolWindow));
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
    private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
    private static extern IntPtr SetWindowLongPtr(
        IntPtr window,
        int index,
        IntPtr newLong);
}
