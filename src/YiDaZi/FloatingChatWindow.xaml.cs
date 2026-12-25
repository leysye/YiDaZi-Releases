using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using YiDaZi.Models;
using YiDaZi.Services;

namespace YiDaZi;

public partial class FloatingChatWindow : Window
{
    private readonly AppServices _services;
    private readonly ChatConversation _conversation;
    private readonly string _initialQuestion;
    private readonly bool _chatAvailable;
    private bool _started;
    private CancellationTokenSource? _sendCancellation;

    public FloatingChatWindow(
        AppServices services,
        string selectedText,
        string? initialQuestion = null)
    {
        InitializeComponent();
        _services = services;
        _initialQuestion = initialQuestion?.Trim() ?? string.Empty;
        _conversation = services.ChatService.CreateConversation(contextText: selectedText);
        ContextPreviewText.Text = selectedText;
        var route = UnifiedModelRouteResolver.ResolveById(
            services.Settings,
            _conversation.ModelProfileId,
            TextProcessingMode.Chat,
            _conversation.PromptPresetId);
        _chatAvailable = route is not null;
        ModelText.Text = route is null
            ? "聊天模型未配置"
            : $"聊天 · {route.Model.DisplayName}";
        SendButton.IsEnabled = _chatAvailable;
        QuestionTextBox.IsEnabled = _chatAvailable;
        QuestionTextBox.ToolTip = _chatAvailable
            ? string.Empty
            : "请先在“模型与任务”中配置可用的聊天模型";
        QuestionTextBox.Text = "继续提问…";
        QuestionTextBox.Foreground = (Brush)FindResource("TextSecondaryBrush");
        QuestionTextBox.GotFocus += (_, _) => ClearPlaceholder();
        QuestionTextBox.LostFocus += (_, _) => RestorePlaceholder();
        Closed += (_, _) =>
        {
            _sendCancellation?.Cancel();
            _sendCancellation?.Dispose();
            _sendCancellation = null;
        };
        Loaded += (_, _) =>
        {
            PositionNearCursor();
            if (!string.IsNullOrWhiteSpace(_initialQuestion) && _chatAvailable)
            {
                QuestionTextBox.Text = _initialQuestion;
                QuestionTextBox.Foreground = (Brush)FindResource("TextPrimaryBrush");
                _ = SendAsync();
            }
            else
            {
                QuestionTextBox.Focus();
            }
        };
    }

    public string ContextText => _conversation.ContextText;

    private void ClearPlaceholder()
    {
        if (!string.Equals(
                QuestionTextBox.Text,
                "继续提问…",
                StringComparison.Ordinal))
        {
            return;
        }

        QuestionTextBox.Text = string.Empty;
        QuestionTextBox.Foreground = (Brush)FindResource("TextPrimaryBrush");
    }

    private void RestorePlaceholder()
    {
        if (!string.IsNullOrWhiteSpace(QuestionTextBox.Text))
        {
            return;
        }

        QuestionTextBox.Text = "继续提问…";
        QuestionTextBox.Foreground = (Brush)FindResource("TextSecondaryBrush");
    }

    private async void Send_Click(object sender, RoutedEventArgs e)
    {
        if (_sendCancellation is not null)
        {
            _sendCancellation.Cancel();
            return;
        }
        await SendAsync();
    }

    private async void QuestionTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            await SendAsync();
        }
    }

    private async Task SendAsync()
    {
        var question = string.Equals(
            QuestionTextBox.Text,
            "继续提问…",
            StringComparison.Ordinal)
            ? string.Empty
            : QuestionTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(question) || !SendButton.IsEnabled || !_chatAvailable)
        {
            QuestionTextBox.Focus();
            return;
        }

        if (!_started)
        {
            _started = true;
            ConversationPanel.Visibility = Visibility.Visible;
            AppendBubble("assistant", "选区内容已作为上下文带入。你可以继续问背景、表达方式或具体用法。");
        }

        AppendBubble("user", question);
        var assistantBubble = AppendBubble("assistant", string.Empty);
        QuestionTextBox.Text = string.Empty;
        SendButton.IsEnabled = true;
        SendButton.Content = "■";
        QuestionTextBox.IsEnabled = false;
        _sendCancellation = new CancellationTokenSource();
        ChatProgress.Visibility = Visibility.Visible;
        try
        {
            await _services.ChatService.SendStreamingAsync(
                _conversation,
                question,
                chunk =>
                {
                    assistantBubble.Text += chunk;
                    Dispatcher.BeginInvoke(
                        new Action(() => MessagesScrollViewer.ScrollToEnd()),
                        System.Windows.Threading.DispatcherPriority.Background);
                },
                _sendCancellation.Token);
        }
        catch (OperationCanceledException)
        {
            if (string.IsNullOrWhiteSpace(assistantBubble.Text))
            {
                assistantBubble.Text = "已停止生成。";
            }
        }
        catch (Exception exception)
        {
            assistantBubble.Text = string.IsNullOrWhiteSpace(assistantBubble.Text)
                ? exception.Message
                : assistantBubble.Text +
                  Environment.NewLine +
                  Environment.NewLine +
                  $"[连接中断] {exception.Message}";
        }
        finally
        {
            _sendCancellation?.Dispose();
            _sendCancellation = null;
            ChatProgress.Visibility = Visibility.Collapsed;
            SendButton.IsEnabled = _chatAvailable;
            SendButton.Content = "➤";
            QuestionTextBox.IsEnabled = _chatAvailable;
            RestorePlaceholder();
            QuestionTextBox.Focus();
        }
    }

    private TextBlock AppendBubble(string role, string content)
    {
        var isUser = string.Equals(role, "user", StringComparison.OrdinalIgnoreCase);
        var bubble = new Border
        {
            MaxWidth = 340,
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 4, 0, 4),
            HorizontalAlignment = isUser
                ? HorizontalAlignment.Right
                : HorizontalAlignment.Left,
            Background = isUser
                ? (Brush)FindResource("AccentBrush")
                : new SolidColorBrush(Color.FromRgb(245, 247, 250)),
            BorderBrush = isUser
                ? (Brush)FindResource("AccentBrush")
                : new SolidColorBrush(Color.FromRgb(232, 237, 244)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9)
        };
        var textBlock = new TextBlock
        {
            Text = content,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            LineHeight = 20,
            Foreground = isUser
                ? Brushes.White
                : (Brush)FindResource("TextPrimaryBrush")
        };
        bubble.Child = textBlock;
        MessagesPanel.Children.Add(bubble);
        Dispatcher.BeginInvoke(
            new Action(() => MessagesScrollViewer.ScrollToEnd()),
            System.Windows.Threading.DispatcherPriority.Background);
        return textBlock;
    }

    private void PositionNearCursor()
    {
        var cursor = System.Windows.Forms.Cursor.Position;
        var screen = System.Windows.Forms.Screen.FromPoint(cursor);
        var dpi = VisualTreeHelper.GetDpi(this);
        var scaleX = dpi.DpiScaleX;
        var scaleY = dpi.DpiScaleY;
        var workLeft = screen.WorkingArea.Left / scaleX;
        var workTop = screen.WorkingArea.Top / scaleY;
        var workRight = screen.WorkingArea.Right / scaleX;
        var workBottom = screen.WorkingArea.Bottom / scaleY;
        var desiredLeft = cursor.X / scaleX + 16;
        var desiredTop = cursor.Y / scaleY + 18;
        Left = Math.Clamp(
            desiredLeft,
            workLeft,
            Math.Max(workLeft, workRight - ActualWidth));
        Top = Math.Clamp(
            desiredTop,
            workTop,
            Math.Max(workTop, workBottom - ActualHeight));
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        ReleaseCapture();
        SendMessage(handle, 0x00A1, new IntPtr(0x0002), IntPtr.Zero);
        e.Handled = true;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(
        IntPtr window,
        uint message,
        IntPtr wParam,
        IntPtr lParam);
}
