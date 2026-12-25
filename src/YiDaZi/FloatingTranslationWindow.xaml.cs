using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;
using YiDaZi.Models;
using YiDaZi.Services;

namespace YiDaZi;

public partial class FloatingTranslationWindow : Window
{
    private readonly AppServices _services;
    private readonly string _originalText;
    private TextProcessingMode _mode;
    private CancellationTokenSource? _translationCancellation;
    private CancellationTokenSource? _lookupCancellation;
    private string? _translation;
    private string _currentTargetLanguage = LanguageCatalog.Auto;
    private bool _closeWhenTranslationEnds;
    private bool _controlsReady;
    private bool _quickChatPlaceholderActive;
    private TokenBudgetReservation? _tokenBudgetReservation;

    public FloatingTranslationWindow(
        AppServices services,
        string originalText,
        string? targetLanguage = null,
        TextProcessingMode initialMode = TextProcessingMode.Translate,
        TokenBudgetReservation? tokenBudgetReservation = null)
    {
        InitializeComponent();
        _services = services;
        _originalText = originalText;
        _mode = initialMode;
        _tokenBudgetReservation = tokenBudgetReservation;
        _services.TranslationService.WebRetrievalStatusChanged +=
            TranslationService_WebRetrievalStatusChanged;

        RenderInteractiveText(
            OriginalTextBox,
            originalText,
            LanguageCatalog.ContainsCjk(originalText) ? "zh-Hans" : "en");
        TargetLanguageComboBox.ItemsSource = LanguageCatalog.TargetOptions;
        TargetLanguageComboBox.ToolTip =
            "翻译：中英互译；解释、总结和问答：跟随输入语言。";
        var route = UnifiedModelRouteResolver.Resolve(
            services.Settings,
            initialMode);
        var routeTarget = route?.Route?.OutputLanguage;
        var initialTarget = targetLanguage;
        if ((string.IsNullOrWhiteSpace(initialTarget) ||
             string.Equals(
                 initialTarget,
                 LanguageCatalog.Auto,
                 StringComparison.OrdinalIgnoreCase)) &&
            !string.IsNullOrWhiteSpace(routeTarget) &&
            !string.Equals(
                routeTarget,
                LanguageCatalog.Auto,
                StringComparison.OrdinalIgnoreCase))
        {
            initialTarget = routeTarget;
        }
        initialTarget ??= services.Settings.DefaultTargetLanguage;
        TargetLanguageComboBox.SelectedItem = LanguageCatalog.TargetOptions.First(option =>
            string.Equals(option.Code, initialTarget, StringComparison.OrdinalIgnoreCase));
        ToneComboBox.ItemsSource = TextTaskCatalog.Tones;
        var initialTone = string.IsNullOrWhiteSpace(route?.Route?.Tone)
            ? services.Settings.DefaultTone
            : route.Route.Tone;
        ToneComboBox.SelectedItem = TextTaskCatalog.Tones.FirstOrDefault(option =>
            string.Equals(
                option.Code,
                initialTone,
                StringComparison.OrdinalIgnoreCase))
            ?? TextTaskCatalog.Tones[0];
        UpdateAutoTargetHint();
        UpdateModeUi();
        UpdateQuickChatPlaceholder();

        Loaded += FloatingTranslationWindow_Loaded;
        Closed += (_, _) =>
        {
            _translationCancellation?.Cancel();
            _translationCancellation?.Dispose();
            _lookupCancellation?.Cancel();
            _lookupCancellation?.Dispose();
            _services.TokenUsageStore.Refund(_tokenBudgetReservation);
            _tokenBudgetReservation = null;
            _services.TranslationService.WebRetrievalStatusChanged -=
                TranslationService_WebRetrievalStatusChanged;
            WordLookupPopup.IsOpen = false;
        };

    }

    public event EventHandler? OpenSettingsRequested;

    public event EventHandler? TokenUsageRecorded;

    private void TranslationService_WebRetrievalStatusChanged(
        WebRetrievalStatus status)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(
                new Action(() =>
                    TranslationService_WebRetrievalStatusChanged(status)));
            return;
        }
        if (!IsLoaded)
        {
            return;
        }

        StatusText.Text = status.Message;
    }

    public bool IsPinned { get; private set; }

    private async void FloatingTranslationWindow_Loaded(object sender, RoutedEventArgs e)
    {
        PositionNearCursor();
        _controlsReady = true;
        await TranslateAsync();
    }

    public async Task TranslateAsync(bool bypassCache = false)
    {
        _translationCancellation?.Cancel();
        _translationCancellation?.Dispose();
        _translationCancellation = new CancellationTokenSource();
        var cancellationToken = _translationCancellation.Token;

        SetLoading(true);
        ErrorPanel.Visibility = Visibility.Collapsed;
        StatusText.Text = string.Empty;

        try
        {
            var selectedTarget = (TargetLanguageComboBox.SelectedItem as LanguageOption)?.Code
                                 ?? LanguageCatalog.Auto;
            var request = new TranslationRequest(
                _originalText,
                LanguageCatalog.Auto,
                selectedTarget,
                UseAi: false,
                Mode: _mode,
                Tone: (ToneComboBox.SelectedItem as ToneOption)?.Code ?? "neutral",
                BypassCache: bypassCache,
                UserQuestion: _mode == TextProcessingMode.Answer
                    ? AnswerTaskPolicy.BuildQuestion(_originalText)
                    : null);

            var result = await ((App)System.Windows.Application.Current)
                .TranslateAndRecordAsync(request, cancellationToken);

            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            _translation = result.Text;
            _currentTargetLanguage = result.TargetLanguage;
            RenderInteractiveText(TranslatedTextBox, result.Text, result.TargetLanguage);
            ProviderText.Text = result.Provider;
            StatusText.Text = $"{result.Text.Length} 字符";
            UpdateAutoTargetHint();
            UpdateModeUi(result.Provider);
            RecordTokenUsage(result);
        }
        catch (OperationCanceledException)
        {
            // A newer translation request replaced this one.
        }
        catch (Exception exception)
        {
            _services.TokenUsageStore.Refund(_tokenBudgetReservation);
            _tokenBudgetReservation = null;
            ErrorText.Text = exception.Message;
            ErrorPanel.Visibility = Visibility.Visible;
            TranslatedTextBox.Document.Blocks.Clear();
            ProviderText.Text = string.Empty;
        }
        finally
        {
            SetLoading(false);
            if (_closeWhenTranslationEnds)
            {
                Close();
            }
        }
    }

    private void RecordTokenUsage(TranslationResult result)
    {
        var reservation = _tokenBudgetReservation;
        if (reservation is null)
        {
            return;
        }

        _tokenBudgetReservation = null;
        if (result.FromCache)
        {
            _services.TokenUsageStore.Refund(reservation);
            return;
        }

        _services.TokenUsageStore.Complete(
            reservation,
            DailyTokenUsageStore.EstimateCompletedTokens(_originalText, result.Text) +
            result.WebContextTokens);
        TokenUsageRecorded?.Invoke(this, EventArgs.Empty);
    }

    public void CloseSoon()
    {
        _closeWhenTranslationEnds = true;
        _translationCancellation?.Cancel();
        Close();
    }

    private void SetLoading(bool isLoading)
    {
        LoadingProgress.Visibility = isLoading ? Visibility.Visible : Visibility.Collapsed;
        CopyTranslationButtonState(!isLoading);
    }

    private void CopyTranslationButtonState(bool enabled)
    {
        // Buttons are found by visual tree to keep the XAML free of one-off style bindings.
        foreach (var button in FindVisualChildren<Button>(this))
        {
            if (button.Content is string label &&
                (label is "复制译文" or "复制双语" or "重译" or
                    "复制结果" or "复制原文和结果" or "重新生成"))
            {
                button.IsEnabled = enabled;
            }
        }
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is T typedChild)
            {
                yield return typedChild;
            }

            foreach (var descendant in FindVisualChildren<T>(child))
            {
                yield return descendant;
            }
        }
    }

    private void PositionNearCursor()
    {
        var cursor = System.Windows.Forms.Cursor.Position;
        var screen = System.Windows.Forms.Screen.FromPoint(cursor);
        var dpi = VisualTreeHelper.GetDpi(this);
        var desiredLeft = cursor.X / dpi.DpiScaleX + 18;
        var desiredTop = cursor.Y / dpi.DpiScaleY + 18;
        var workLeft = screen.WorkingArea.Left / dpi.DpiScaleX;
        var workTop = screen.WorkingArea.Top / dpi.DpiScaleY;
        var workRight = screen.WorkingArea.Right / dpi.DpiScaleX;
        var workBottom = screen.WorkingArea.Bottom / dpi.DpiScaleY;

        Left = Math.Clamp(desiredLeft, workLeft, Math.Max(workLeft, workRight - ActualWidth));
        Top = Math.Clamp(desiredTop, workTop, Math.Max(workTop, workBottom - ActualHeight));
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero)
            {
                ReleaseCapture();
                SendMessage(handle, 0x00A1, new IntPtr(0x0002), IntPtr.Zero);
                e.Handled = true;
            }
        }
    }

    private void RenderInteractiveText(
        RichTextBox target,
        string text,
        string languageCode)
    {
        var document = new FlowDocument
        {
            PagePadding = new Thickness(0),
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 14,
            Foreground = (Brush)FindResource("TextPrimaryBrush")
        };
        var paragraph = new Paragraph
        {
            Margin = new Thickness(0),
            LineHeight = 22
        };
        var spans = WordSegmentationService.GetWordSpans(text, languageCode);
        var position = 0;
        foreach (var span in spans)
        {
            if (span.Start < position ||
                span.Start >= text.Length ||
                span.Start + span.Length > text.Length)
            {
                continue;
            }

            AppendPlainText(paragraph, text[position..span.Start]);
            var link = new Hyperlink(new Run(span.Word))
            {
                Tag = span.Word,
                Cursor = Cursors.Hand,
                Foreground = (Brush)FindResource("TextPrimaryBrush"),
                TextDecorations = null,
                ToolTip = $"查询“{span.Word}”"
            };
            link.Click += WordLink_Click;
            link.MouseEnter += (_, _) => link.TextDecorations = TextDecorations.Underline;
            link.MouseLeave += (_, _) => link.TextDecorations = null;
            paragraph.Inlines.Add(link);
            position = span.Start + span.Length;
        }

        AppendPlainText(paragraph, text[position..]);
        document.Blocks.Add(paragraph);
        target.Document = document;
    }

    private async void WordLink_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Hyperlink { Tag: string word } &&
            !string.IsNullOrWhiteSpace(word))
        {
            await LookupWordAsync(word);
        }
    }

    private async Task LookupWordAsync(string word)
    {
        _lookupCancellation?.Cancel();
        _lookupCancellation?.Dispose();
        _lookupCancellation = new CancellationTokenSource();
        var cancellationToken = _lookupCancellation.Token;

        LookupWordText.Text = word;
        LookupResultText.Text = "正在查询…";
        LookupProviderText.Text = string.Empty;
        LookupProgress.Visibility = Visibility.Visible;
        WordLookupPopup.IsOpen = true;

        try
        {
            var result = await ((App)System.Windows.Application.Current)
                .LookupWordAsync(word, cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            LookupResultText.Text = result.Text;
            LookupProviderText.Text = result.Provider;
        }
        catch (OperationCanceledException)
        {
            // A newer word lookup replaced this request.
        }
        catch (Exception exception)
        {
            LookupResultText.Text = exception.Message;
            LookupProviderText.Text = string.Empty;
        }
        finally
        {
            LookupProgress.Visibility = Visibility.Collapsed;
        }
    }

    private static void AppendPlainText(Paragraph paragraph, string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var lines = text
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            if (lines[index].Length > 0)
            {
                paragraph.Inlines.Add(new Run(lines[index]));
            }

            if (index < lines.Length - 1)
            {
                paragraph.Inlines.Add(new LineBreak());
            }
        }
    }

    private void CopyTranslation_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_translation))
        {
            return;
        }

        System.Windows.Clipboard.SetText(_translation);
        StatusText.Text = "结果已复制";
    }

    private void CopyBilingual_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_translation))
        {
            return;
        }

        System.Windows.Clipboard.SetText($"{_originalText}{Environment.NewLine}{Environment.NewLine}{_translation}");
        StatusText.Text = "原文与结果已复制";
    }

    private async void Retry_Click(object sender, RoutedEventArgs e)
    {
        await TranslateAsync(bypassCache: true);
    }

    private async void Explain_Click(object sender, RoutedEventArgs e)
    {
        var wasReady = _controlsReady;
        _controlsReady = false;
        if ((TargetLanguageComboBox.SelectedItem as LanguageOption)?.Code ==
            LanguageCatalog.Auto)
        {
            TargetLanguageComboBox.SelectedItem = LanguageCatalog.TargetOptions
                .First(option => option.Code == LanguageCatalog.ResolveForTask(
                    LanguageCatalog.Auto,
                    TextProcessingMode.Explain,
                    _originalText));
        }
        _mode = TextProcessingMode.Explain;
        _controlsReady = wasReady;
        UpdateModeUi();
        await TranslateAsync(bypassCache: true);
    }

    private void QuickChatSend_Click(object sender, RoutedEventArgs e)
    {
        OpenQuickChat();
    }

    private void QuickChatInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            OpenQuickChat();
        }
    }

    private void QuickChatInput_GotFocus(object sender, RoutedEventArgs e)
    {
        if (!_quickChatPlaceholderActive)
        {
            return;
        }
        _quickChatPlaceholderActive = false;
        QuickChatInputTextBox.Text = string.Empty;
        QuickChatInputTextBox.Foreground =
            (Brush)FindResource("TextPrimaryBrush");
    }

    private void QuickChatInput_LostFocus(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(QuickChatInputTextBox.Text))
        {
            UpdateQuickChatPlaceholder();
        }
    }

    private void UpdateQuickChatPlaceholder()
    {
        _quickChatPlaceholderActive = true;
        QuickChatInputTextBox.Text = "继续提问，发送后打开聊天…";
        QuickChatInputTextBox.Foreground =
            (Brush)FindResource("TextSecondaryBrush");
    }

    private void OpenQuickChat()
    {
        if (_quickChatPlaceholderActive ||
            string.IsNullOrWhiteSpace(QuickChatInputTextBox.Text))
        {
            QuickChatInputTextBox.Focus();
            return;
        }

        var question = QuickChatInputTextBox.Text.Trim();
        var context = _originalText;
        if (!string.IsNullOrWhiteSpace(_translation))
        {
            context +=
                Environment.NewLine + Environment.NewLine +
                "CURRENT_RESULT:" + Environment.NewLine +
                _translation;
        }
        new FloatingChatWindow(_services, context, question).Show();
        Close();
    }

    private async void TargetLanguage_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        UpdateAutoTargetHint();
        if (_controlsReady && IsLoaded)
        {
            await TranslateAsync(bypassCache: true);
        }
    }

    private async void Tone_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_controlsReady || ToneComboBox.SelectedItem is not ToneOption tone)
        {
            return;
        }

        _services.Settings.DefaultTone = tone.Code;
        foreach (var route in _services.Settings.ApiConfiguration.TaskRoutes)
        {
            route.Tone = tone.Code;
        }
        _services.SaveSettings();
        if (IsLoaded)
        {
            await TranslateAsync(bypassCache: true);
        }
    }

    private void UpdateAutoTargetHint()
    {
        var targetCode = (TargetLanguageComboBox.SelectedItem as LanguageOption)?.Code
                         ?? LanguageCatalog.Auto;
        AutoTargetHintText.Text = string.Equals(
            targetCode,
            LanguageCatalog.Auto,
            StringComparison.OrdinalIgnoreCase)
            ? LanguageCatalog.GetAutoDirectionDescription(
                _originalText,
                LanguageCatalog.ResolveForTask(
                    LanguageCatalog.Auto,
                    _mode,
                    _originalText))
            : string.Empty;
    }

    private void UpdateModeUi(string? provider = null)
    {
        if (CopyTranslationButton is null)
        {
            return;
        }

        var isTranslation = _mode == TextProcessingMode.Translate;
        CopyTranslationButton.Content = isTranslation ? "复制译文" : "复制结果";
        CopyBilingualButton.Content = isTranslation ? "复制双语" : "复制原文和结果";
        RetryButton.Content = isTranslation ? "重译" : "重新生成";
        ExplainButton.Visibility = isTranslation
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (!string.IsNullOrWhiteSpace(provider))
        {
            ProviderText.Text = provider;
        }
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        IsPinned = !IsPinned;
        PinButton.Content = IsPinned ? "已钉住" : "钉住";
        PinButton.Background = IsPinned
            ? (Brush)FindResource("AccentBrush")
            : Brushes.Transparent;
        PinButton.Foreground = IsPinned
            ? Brushes.White
            : (Brush)FindResource("TextSecondaryBrush");
        Topmost = true;
        StatusText.Text = IsPinned ? "已钉住" : string.Empty;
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

