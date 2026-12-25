using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using YiDaZi.Models;
using YiDaZi.Services;

namespace YiDaZi;

public partial class MainWindow : Window
{
    private readonly AppServices _services;
    private readonly Dictionary<string, Grid> _pages;
    private readonly Dictionary<string, Button> _navigationButtons;
    private readonly List<RoutingRowControls> _routingRows = [];
    private readonly List<string> _selectionActionOrder = [];
    private readonly HashSet<string> _selectionActionEnabledDraft =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CheckBox> _selectionActionChecks =
        new(StringComparer.OrdinalIgnoreCase);
    private bool _allowClose;
    private bool _updatingWorkspace;
    private bool _updatingChatSelectors;
    private bool _workspaceChatPlaceholderActive;
    private bool _workspaceTaskBusy;
    private bool _chatInputPlaceholderActive;
    private bool _expertModeDraft;
    private TextProcessingMode _workspaceMode = TextProcessingMode.Translate;
    private string? _lastWorkspaceProvider;
    private ChatConversation? _workspaceChatConversation;
    private ChatConversation? _activeChatConversation;
    private string _pendingChatWebAccessMode = WebAccessModes.Off;
    private string _pendingWorkspaceWebAccessMode = WebAccessModes.Off;
    private bool _hasPendingWorkspaceWebAccessSelection;
    private List<ChatConversation> _chatConversations = [];
    private CancellationTokenSource? _workspaceChatCancellation;
    private CancellationTokenSource? _chatCancellation;
    private PromptPreset? _editingPromptPreset;
    private TextProcessingMode _promptTask = TextProcessingMode.Explain;
    private UpdateCheckResult? _availableUpdate;
    private UpdateDownloadResult? _downloadedUpdate;

    public MainWindow(AppServices services)
    {
        InitializeComponent();
        _services = services;
        DependencyPropertyDescriptor
            .FromProperty(TextBlock.TextProperty, typeof(TextBlock))
            ?.AddValueChanged(
                GlobalStatusText,
                GlobalStatusText_TextChanged);
        _pages = new Dictionary<string, Grid>(StringComparer.Ordinal)
        {
            ["workspace"] = WorkspacePage,
            ["chat"] = ChatPage,
            ["api"] = ApiPage,
            ["routing"] = RoutingPage,
            ["prompts"] = PromptPage,
            ["selection"] = SelectionPage,
            ["startup"] = StartupPage,
            ["privacy"] = PrivacyPage,
            ["history"] = HistoryPage,
            ["dictionary"] = DictionaryPage,
            ["settings"] = SettingsPage
        };
        _navigationButtons = new Dictionary<string, Button>(StringComparer.Ordinal)
        {
            ["workspace"] = WorkspaceNavButton,
            ["chat"] = ChatNavButton,
            ["api"] = ApiNavButton,
            ["routing"] = RoutingNavButton,
            ["prompts"] = PromptNavButton,
            ["selection"] = SelectionNavButton,
            ["startup"] = StartupNavButton,
            ["privacy"] = PrivacyNavButton,
            ["history"] = HistoryNavButton,
            ["dictionary"] = DictionaryNavButton,
            ["settings"] = SettingsNavButton
        };

        WorkspaceTargetLanguageComboBox.ItemsSource = LanguageCatalog.TargetOptions;
        WorkspaceTargetLanguageComboBox.DisplayMemberPath = nameof(LanguageOption.DisplayName);
        WorkspaceTargetLanguageComboBox.ToolTip =
            "翻译：中英互译；解释、总结、问答和聊天：跟随输入语言。";
        WorkspaceTargetLanguageComboBox.SelectionChanged += WorkspaceTargetLanguage_SelectionChanged;
        WorkspaceToneComboBox.ItemsSource = TextTaskCatalog.Tones;
        WorkspaceReasoningComboBox.ItemsSource = CreateReasoningOptions();
        WorkspaceReasoningComboBox.DisplayMemberPath =
            nameof(ReasoningOption.DisplayName);
        ChatReasoningComboBox.ItemsSource = CreateReasoningOptions();
        ChatReasoningComboBox.DisplayMemberPath =
            nameof(ReasoningOption.DisplayName);
        var webAccessOptions = CreateWebAccessOptions();
        WorkspaceWebAccessModeComboBox.ItemsSource = webAccessOptions;
        WorkspaceWebAccessModeComboBox.DisplayMemberPath =
            nameof(WebAccessOption.DisplayName);
        ChatWebAccessModeComboBox.ItemsSource = webAccessOptions;
        ChatWebAccessModeComboBox.DisplayMemberPath =
            nameof(WebAccessOption.DisplayName);
        SelectionExplainWebAccessModeComboBox.ItemsSource = webAccessOptions;
        SelectionExplainWebAccessModeComboBox.DisplayMemberPath =
            nameof(WebAccessOption.DisplayName);
        var tokenLimitOptions = new[]
        {
            new LimitOption(5_000, "5,000 Token/天"),
            new LimitOption(20_000, "20,000 Token/天"),
            new LimitOption(50_000, "50,000 Token/天"),
            new LimitOption(100_000, "100,000 Token/天"),
            new LimitOption(200_000, "200,000 Token/天"),
            new LimitOption(0, "不限制")
        };
        AutoTranslateLimitComboBox.ItemsSource = tokenLimitOptions;
        AutoTranslateLimitComboBox.DisplayMemberPath = nameof(LimitOption.DisplayName);
        WorkspaceTokenLimitComboBox.ItemsSource = tokenLimitOptions;
        WorkspaceTokenLimitComboBox.DisplayMemberPath = nameof(LimitOption.DisplayName);
        CacheLimitComboBox.ItemsSource = new[]
        {
            new CacheLimitOption(100, "100 条"),
            new CacheLimitOption(200, "200 条"),
            new CacheLimitOption(500, "500 条"),
            new CacheLimitOption(1_000, "1,000 条"),
            new CacheLimitOption(0, "不限制")
        };
        CacheLimitComboBox.DisplayMemberPath = nameof(CacheLimitOption.DisplayName);
        CacheRetentionComboBox.ItemsSource = new[]
        {
            new RetentionOption(1, "保留 1 天"),
            new RetentionOption(7, "保留 7 天"),
            new RetentionOption(30, "保留 30 天"),
            new RetentionOption(90, "保留 90 天"),
            new RetentionOption(0, "永久保留")
        };
        CacheRetentionComboBox.DisplayMemberPath = nameof(RetentionOption.DisplayName);
        HistoryLimitComboBox.ItemsSource = new[]
        {
            new HistoryLimitOption(100, "100 条"),
            new HistoryLimitOption(500, "500 条"),
            new HistoryLimitOption(1_000, "1,000 条"),
            new HistoryLimitOption(0, "不限制")
        };
        HistoryLimitComboBox.DisplayMemberPath = nameof(HistoryLimitOption.DisplayName);
        HistoryRetentionComboBox.ItemsSource = new[]
        {
            new RetentionOption(7, "保留 7 天"),
            new RetentionOption(30, "保留 30 天"),
            new RetentionOption(90, "保留 90 天"),
            new RetentionOption(365, "保留 1 年"),
            new RetentionOption(0, "永久保留")
        };
        HistoryRetentionComboBox.DisplayMemberPath = nameof(RetentionOption.DisplayName);
        ChatHistoryLimitComboBox.ItemsSource = new[]
        {
            new HistoryLimitOption(50, "50 个会话"),
            new HistoryLimitOption(100, "100 个会话"),
            new HistoryLimitOption(500, "500 个会话"),
            new HistoryLimitOption(0, "不限制")
        };
        ChatHistoryLimitComboBox.DisplayMemberPath =
            nameof(HistoryLimitOption.DisplayName);
        ChatHistoryRetentionComboBox.ItemsSource = new[]
        {
            new RetentionOption(30, "保留 30 天"),
            new RetentionOption(90, "保留 90 天"),
            new RetentionOption(365, "保留 1 年"),
            new RetentionOption(0, "永久保留")
        };
        ChatHistoryRetentionComboBox.DisplayMemberPath =
            nameof(RetentionOption.DisplayName);
        OfflineRoutingModeComboBox.ItemsSource = new[]
        {
            new RoutingModeOption(OfflineRoutingModes.Auto, "自动：在线失败可转本地"),
            new RoutingModeOption(OfflineRoutingModes.OnlineFirst, "在线优先：不自动转本地"),
            new RoutingModeOption(OfflineRoutingModes.OfflineOnly, "仅离线：禁止云端请求")
        };
        OfflineRoutingModeComboBox.DisplayMemberPath =
            nameof(RoutingModeOption.DisplayName);
        MiddleCaptureModeComboBox.ItemsSource = new[]
        {
            new MiddleCaptureModeOption(
                MiddleCaptureModes.LongPressToCapture,
                "长按中键进入截图模式（推荐，单击保持原功能）"),
            new MiddleCaptureModeOption(
                MiddleCaptureModes.Drag,
                "按住中键直接拖动框选（兼容普通鼠标）")
        };
        MiddleCaptureModeComboBox.DisplayMemberPath =
            nameof(MiddleCaptureModeOption.DisplayName);
        ChatModelComboBox.ItemsSource = Array.Empty<ModelProfile>();
        ChatPromptComboBox.ItemsSource = Array.Empty<PromptPreset>();

        LoadSettingsIntoShell();
        LoadApiServicesPage();
        LoadRoutingPage();
        LoadPromptPage();
        LoadSelectionPage();
        LoadStartupPage();
        LoadChatWorkspace();
        LoadHistory();
        LoadDictionaryStatus();
        UpdateWorkspaceTaskButtons();
        UpdateWorkspacePromptOptions(TextProcessingMode.Translate);
        UpdateWorkspaceModelDisplay();
        SetupPlaceholders();
        ShowPage("workspace");

        _services.TranslationService.WebRetrievalStatusChanged +=
            TranslationService_WebRetrievalStatusChanged;
        Loaded += MainWindow_Loaded;
        Closed += (_, _) =>
        {
            _workspaceChatCancellation?.Cancel();
            _chatCancellation?.Cancel();
            _services.TranslationService.WebRetrievalStatusChanged -=
                TranslationService_WebRetrievalStatusChanged;
        };
    }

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

        GlobalStatusText.Text = status.Message;
        GlobalStatusText.Foreground = status.Stage is "empty" or "skipped"
            ? (Brush)FindResource("TextSecondaryBrush")
            : (Brush)FindResource("AccentBrush");
    }

    private void GlobalStatusText_TextChanged(object? sender, EventArgs e)
    {
        GlobalStatusText.Foreground =
            (Brush)FindResource("TextSecondaryBrush");
    }

    public void ShowAndActivate()
    {
        if (!IsVisible)
        {
            Show();
        }
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    public void ShowSettings()
    {
        ShowAndActivate();
        ShowPage("api");
    }

    public void PrepareForExit()
    {
        _allowClose = true;
    }

    public void RefreshAfterHotkeyRegistration(IReadOnlyList<string> failures)
    {
        var message = failures.Count == 0
            ? "全局快捷键已就绪。"
            : string.Join("  ", failures);
        GlobalStatusText.Text = message;
        GlobalStatusText.Foreground = failures.Count == 0
            ? (Brush)FindResource("TextSecondaryBrush")
            : (Brush)FindResource("DangerBrush");
        UpdateHotkeyText();
        PrivacyDataRootText.Text = _services.Paths.RootDirectory;
    }

    public void RefreshHistory()
    {
        LoadHistory();
    }

    public void RefreshDisplayLayout()
    {
        var handle = new WindowInteropHelper(this).Handle;
        var screen = handle == IntPtr.Zero
            ? System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position)
            : System.Windows.Forms.Screen.FromHandle(handle);
        var dpi = VisualTreeHelper.GetDpi(this);
        var workLeft = screen.WorkingArea.Left / dpi.DpiScaleX;
        var workTop = screen.WorkingArea.Top / dpi.DpiScaleY;
        var workWidth = screen.WorkingArea.Width / dpi.DpiScaleX;
        var workHeight = screen.WorkingArea.Height / dpi.DpiScaleY;

        Width = Math.Min(Math.Max(MinWidth, Width), Math.Max(MinWidth, workWidth));
        Height = Math.Min(Math.Max(MinHeight, Height), Math.Max(MinHeight, workHeight));
        if (WindowState == WindowState.Normal && IsVisible)
        {
            Left = Math.Clamp(
                Left,
                workLeft,
                Math.Max(workLeft, workLeft + workWidth - ActualWidth));
            Top = Math.Clamp(
                Top,
                workTop,
                Math.Max(workTop, workTop + workHeight - ActualHeight));
        }

        UpdateLayout();
    }

    public void RefreshTokenUsage()
    {
        UpdateAutoTranslationUsageHint();
        UpdateWorkspaceTokenUsageHint();
    }

    public void RefreshSelectionExclusions()
    {
        ExcludedProcessesTextBox.Text = string.Join(
            Environment.NewLine,
            (_services.Settings.SelectionToolbar.ExcludedProcesses ?? [])
            .OrderBy(item => item, StringComparer.OrdinalIgnoreCase));
        if (IsLoaded && SelectionPage.Visibility == Visibility.Visible)
        {
            SelectionStatusText.Text = "排除应用列表已更新并保存。";
        }
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (_services.Settings.Offline.HyMt2.PreloadWithApp ||
            _services.Settings.Offline.StartLocalModelWithApp)
        {
            try
            {
                StartupStatusText.Text = _services.Settings.Offline.HyMt2.PreloadWithApp
                    ? "正在启动并预加载 Hy-MT2…"
                    : "正在启动本地 Ollama…";
                if (System.Windows.Application.Current is App app)
                {
                    if (_services.Settings.Offline.HyMt2.PreloadWithApp)
                    {
                        await app.EnsureHyMt2PreloadedAsync();
                    }
                    else
                    {
                        await app.EnsureLocalModelServiceStartedAsync();
                    }
                }
            }
            catch (Exception exception)
            {
                StartupTrace.Write($"Startup model service failed: {exception.GetType().Name}");
                _services.RuntimeLog.Write("startup-model-service", exception);
            }
        }
        await RefreshServiceStatusAsync();
    }

    private async Task RefreshServiceStatusAsync()
    {
        try
        {
            var models = await _services.OllamaDiscovery.GetModelsAsync(
                OllamaRuntimeCatalog.ResolveBaseUrl(_services.Settings),
                CancellationToken.None);
            var configured = _services.Settings.ApiConfiguration.Services.Count(service =>
                service.IsEnabled && service.IsConfigured);
            TopServiceStatusText.Text = $"{configured} 个服务已配置 · Ollama {models.Count} 个模型";
            TopServiceStatusText.Foreground = (Brush)FindResource("SuccessBrush");
        }
        catch
        {
            var configured = _services.Settings.ApiConfiguration.Services.Count(service =>
                service.IsEnabled && service.IsConfigured);
            TopServiceStatusText.Text = $"{configured} 个服务已配置 · 本地模型未连接";
            TopServiceStatusText.Foreground = (Brush)FindResource("TextSecondaryBrush");
        }
    }

    private void SetupPlaceholders()
    {
        SetPlaceholder(
            WorkspaceChatInputTextBox,
            "点击这里，基于当前内容向模型提问…",
            "workspace");
        SetPlaceholder(
            ChatInputTextBox,
            "输入消息，Enter 发送，Shift+Enter 换行",
            "chat");
    }

    private void SetPlaceholder(TextBox textBox, string placeholder, string kind)
    {
        void Set()
        {
            if (!string.IsNullOrWhiteSpace(textBox.Text))
            {
                return;
            }
            textBox.Text = placeholder;
            textBox.Foreground = (Brush)FindResource("TextSecondaryBrush");
            if (kind == "workspace")
            {
                _workspaceChatPlaceholderActive = true;
            }
            else if (kind == "chat")
            {
                _chatInputPlaceholderActive = true;
            }
        }

        textBox.LostFocus += (_, _) => Set();
        textBox.GotFocus += (_, _) =>
        {
            if (!string.Equals(textBox.Text, placeholder, StringComparison.Ordinal))
            {
                return;
            }
            textBox.Text = string.Empty;
            textBox.Foreground = (Brush)FindResource("TextPrimaryBrush");
            if (kind == "workspace")
            {
                _workspaceChatPlaceholderActive = false;
            }
            else if (kind == "chat")
            {
                _chatInputPlaceholderActive = false;
            }
        };
        Set();
    }

    private void LoadSettingsIntoShell()
    {
        var settings = _services.Settings;
        SelectLanguage(settings.DefaultTargetLanguage);
        if (WorkspaceToneComboBox.ItemsSource is IEnumerable<ToneOption> tones)
        {
            WorkspaceToneComboBox.SelectedItem = tones.FirstOrDefault(tone =>
                                                string.Equals(
                                                    tone.Code,
                                                    settings.DefaultTone,
                                                    StringComparison.OrdinalIgnoreCase))
                                            ?? tones.FirstOrDefault();
        }
        SelectionHotkeyTextBox.Text = settings.Hotkeys.SelectionTranslation;
        ScreenshotHotkeyTextBox.Text = settings.Hotkeys.ScreenshotTranslation;
        QuickInputHotkeyTextBox.Text = settings.Hotkeys.QuickInput;
        SelectionAutoTranslateCheckBox.IsChecked = settings.SelectionToolbar.AutoTranslate;
        AutoTranslateLimitComboBox.SelectedItem = AutoTranslateLimitComboBox.Items
            .OfType<LimitOption>()
            .FirstOrDefault(option =>
                option.Tokens == settings.SelectionToolbar.AutoTranslateDailyTokenLimit)
            ?? AutoTranslateLimitComboBox.Items.OfType<LimitOption>().First();
        AutoTranslateIncludeLocalTokenCheckBox.IsChecked =
            settings.SelectionToolbar.AutoTranslateIncludeLocalModelsInTokenLimit;
        WorkspaceTokenLimitComboBox.SelectedItem = WorkspaceTokenLimitComboBox.Items
            .OfType<LimitOption>()
            .FirstOrDefault(option =>
                option.Tokens == settings.WorkspaceDailyTokenLimit)
            ?? WorkspaceTokenLimitComboBox.Items.OfType<LimitOption>().First();
        WorkspaceIncludeLocalTokenCheckBox.IsChecked =
            settings.WorkspaceIncludeLocalModelsInTokenLimit;
        HistoryEnabledCheckBox.IsChecked = settings.History.Enabled;
        CacheEnabledCheckBox.IsChecked = settings.Cache.Enabled;
        CacheRepeatHitCheckBox.IsChecked =
            settings.Cache.UseForRepeatedTranslations;
        CacheLimitComboBox.SelectedItem = CacheLimitComboBox.Items
            .OfType<CacheLimitOption>()
            .FirstOrDefault(option => option.MaximumEntries == settings.Cache.MaximumEntries)
            ?? CacheLimitComboBox.Items.OfType<CacheLimitOption>().First();
        CacheRetentionComboBox.SelectedItem = CacheRetentionComboBox.Items
            .OfType<RetentionOption>()
            .FirstOrDefault(option => option.Days == settings.Cache.RetentionDays)
            ?? CacheRetentionComboBox.Items.OfType<RetentionOption>().First();
        ChatHistoryEnabledCheckBox.IsChecked = settings.ChatHistory.Enabled;
        ChatHistoryLimitComboBox.SelectedItem = ChatHistoryLimitComboBox.Items
            .OfType<HistoryLimitOption>()
            .FirstOrDefault(option =>
                option.MaximumItems == settings.ChatHistory.MaximumConversations)
            ?? ChatHistoryLimitComboBox.Items.OfType<HistoryLimitOption>().First();
        ChatHistoryRetentionComboBox.SelectedItem = ChatHistoryRetentionComboBox.Items
            .OfType<RetentionOption>()
            .FirstOrDefault(option =>
                option.Days == settings.ChatHistory.RetentionDays)
            ?? ChatHistoryRetentionComboBox.Items.OfType<RetentionOption>().First();
        UpdateManifestUrlTextBox.Text = settings.Updates.ManifestUrl;
        UpdateCheckOnStartupCheckBox.IsChecked = settings.Updates.CheckOnStartup;
        UpdateCacheStatistics();
        UpdateChatHistoryStatistics();
        UpdateAutoTranslationUsageHint();
        UpdateWorkspaceTokenUsageHint();
        UpdateHotkeyText();
        PrivacyDataRootText.Text = _services.Paths.RootDirectory;
    }

    private void LoadApiServicesPage()
    {
        ApiCardsPanel.Children.Clear();
        var configuration = _services.Settings.ApiConfiguration;
        ApiSummaryText.Text =
            $"已保存 {configuration.Services.Count:N0} 个 API 服务、{configuration.Models.Count:N0} 个模型。"
            + " 密钥使用 Windows DPAPI 加密，服务状态会直接影响任务执行。";
        ApiConfiguredServicesValue.Text = configuration.Services.Count(service =>
            service.IsEnabled && service.IsConfigured).ToString("N0");
        ApiModelsValue.Text = configuration.Models.Count(model => model.IsEnabled).ToString("N0");
        var userFacingTasks = TextTaskCatalog.UserFacingTasks
            .Select(option => ModelCapabilities.FromMode(option.Mode))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        ApiRoutesValue.Text = configuration.TaskRoutes
            .Count(route => userFacingTasks.Contains(route.Task))
            .ToString("N0");
        ApiPendingServicesValue.Text = configuration.Services.Count(service =>
            !service.IsConfigured ||
            !string.Equals(
                service.LastTestMessage,
                "连接成功",
                StringComparison.Ordinal) &&
            !service.LastTestMessage.StartsWith("连接成功", StringComparison.Ordinal)).ToString("N0");
        foreach (var service in configuration.Services
                     .OrderBy(item => item.Name, StringComparer.CurrentCulture))
        {
            ApiCardsPanel.Children.Add(CreateApiServiceCard(service));
        }
        var addCard = new Button
        {
            Width = 500,
            Height = 185,
            Margin = new Thickness(0, 0, 12, 12),
            Content = "+  添加 API 服务",
            FontSize = 12,
            Cursor = Cursors.Hand,
            Style = (Style)FindResource("SecondaryButtonStyle")
        };
        addCard.Click += AddApiService_Click;
        ApiCardsPanel.Children.Add(addCard);
    }

    private Border CreateApiServiceCard(ApiServiceProfile service)
    {
        var models = _services.Settings.ApiConfiguration.Models
            .Where(model => string.Equals(model.ServiceId, service.Id, StringComparison.Ordinal))
            .ToList();
        var card = new Border
        {
            Width = 500,
            MinHeight = 185,
            Margin = new Thickness(0, 0, 12, 12),
            Padding = new Thickness(15),
            Style = (Style)FindResource("CardStyle")
        };
        var panel = new StackPanel();
        card.Child = panel;
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var logo = new Border
        {
            Width = 40,
            Height = 40,
            Margin = new Thickness(0, 0, 10, 0),
            Background = GetServiceBadgeBrush(service),
            CornerRadius = new CornerRadius(11),
            Child = new TextBlock
            {
                Text = GetServiceBadgeText(service),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Brushes.White,
                FontSize = 11,
                FontWeight = FontWeights.Bold
            }
        };
        header.Children.Add(logo);
        var names = new StackPanel();
        names.Children.Add(new TextBlock
        {
            Text = service.Name,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold
        });
        names.Children.Add(new TextBlock
        {
            Margin = new Thickness(0, 3, 0, 0),
            Style = (Style)FindResource("MutedTextStyle"),
            Text = $"{ServiceKindDisplay(service.Kind)} · {service.BaseUrl}"
        });
        Grid.SetColumn(names, 1);
        header.Children.Add(names);
        var status = new TextBlock
        {
            Text = service.IsConfigured
                ? service.IsEnabled ? "● 已配置" : "● 已停用"
                : "● 待配置",
            FontSize = 9,
            Foreground = service.IsConfigured
                ? (Brush)FindResource("SuccessBrush")
                : (Brush)FindResource("DangerBrush")
        };
        Grid.SetColumn(status, 2);
        header.Children.Add(status);
        panel.Children.Add(header);
        var tags = new WrapPanel { Margin = new Thickness(0, 12, 0, 6) };
        foreach (var model in models.Take(4))
        {
            tags.Children.Add(new Border
            {
                Padding = new Thickness(7, 3, 7, 3),
                Margin = new Thickness(0, 0, 5, 5),
                Background = (Brush)FindResource("AccentSoftBrush"),
                CornerRadius = new CornerRadius(5),
                Child = new TextBlock
                {
                    Text = model.DisplayName,
                    FontSize = 9,
                    Foreground = new SolidColorBrush(Color.FromRgb(41, 100, 218))
                }
            });
        }
        panel.Children.Add(tags);
        panel.Children.Add(new TextBlock
        {
            Margin = new Thickness(0, 2, 0, 9),
            Style = (Style)FindResource("MutedTextStyle"),
            Text = string.IsNullOrWhiteSpace(service.LastTestMessage)
                ? "尚未测试连接"
                : service.LastTestMessage
        });
        var actions = new WrapPanel();
        var test = CreateCardButton("测试");
        test.Click += async (_, _) => await TestApiServiceAsync(service);
        actions.Children.Add(test);
        var edit = CreateCardButton("编辑");
        edit.Tag = service.Id;
        edit.Click += EditApiService_Click;
        actions.Children.Add(edit);
        var delete = CreateCardButton("删除");
        delete.Foreground = (Brush)FindResource("DangerBrush");
        delete.Click += (_, _) => DeleteApiService(service);
        actions.Children.Add(delete);
        var enabled = new CheckBox
        {
            Margin = new Thickness(7, 4, 0, 0),
            Content = "启用",
            FontSize = 10,
            IsChecked = service.IsEnabled
        };
        enabled.Checked += (_, _) => SetServiceEnabled(service, true);
        enabled.Unchecked += (_, _) => SetServiceEnabled(service, false);
        actions.Children.Add(enabled);
        panel.Children.Add(actions);
        return card;
    }

    private static Button CreateCardButton(string text)
    {
        return new Button
        {
            Content = text,
            Margin = new Thickness(0, 0, 6, 0),
            Padding = new Thickness(9, 4, 9, 4),
            FontSize = 10,
            Cursor = Cursors.Hand,
            Background = Brushes.Transparent,
            BorderBrush = new SolidColorBrush(Color.FromRgb(217, 225, 236)),
            BorderThickness = new Thickness(1)
        };
    }

    private void LoadRoutingPage()
    {
        var configuration = _services.Settings.ApiConfiguration;
        _expertModeDraft = configuration.ExpertMode;
        var allModels = configuration.Models.ToList();
        var fallbackItems = new List<ModelProfile>
        {
            new() { Id = string.Empty, DisplayName = "无" }
        };
        fallbackItems.AddRange(allModels);
        PrimaryModelComboBox.ItemsSource = allModels;
        TranslationModelComboBox.ItemsSource = allModels;
        FallbackModelComboBox.ItemsSource = fallbackItems;
        var primaryRoute = UnifiedModelRouteResolver.Resolve(
            _services.Settings,
            TextProcessingMode.Explain);
        var translationRoute = UnifiedModelRouteResolver.Resolve(
            _services.Settings,
            TextProcessingMode.Translate);
        PrimaryModelComboBox.SelectedItem = allModels.FirstOrDefault(model =>
            string.Equals(
                model.Id,
                primaryRoute?.Model.Id ?? configuration.PrimaryModelId,
                StringComparison.Ordinal))
            ?? allModels.FirstOrDefault();
        TranslationModelComboBox.SelectedItem = allModels.FirstOrDefault(model =>
            string.Equals(
                model.Id,
                translationRoute?.Model.Id ?? configuration.TranslationModelId,
                StringComparison.Ordinal))
            ?? allModels.FirstOrDefault();
        FallbackModelComboBox.SelectedItem = fallbackItems.FirstOrDefault(model =>
            string.Equals(
                model.Id,
                configuration.FallbackModelId,
                StringComparison.Ordinal))
            ?? fallbackItems.FirstOrDefault();
        SimpleRoutingPanel.Visibility = _expertModeDraft
            ? Visibility.Collapsed
            : Visibility.Visible;
        ExpertRoutesCard.Visibility = _expertModeDraft
            ? Visibility.Visible
            : Visibility.Collapsed;
        UpdateRoutingModeButtons();
        ExpertRoutesPanel.Children.Clear();
        _routingRows.Clear();

        foreach (var option in TextTaskCatalog.UserFacingTasks)
        {
            var route = configuration.TaskRoutes.FirstOrDefault(item =>
                string.Equals(
                    item.Task,
                    ModelCapabilities.FromMode(option.Mode),
                    StringComparison.OrdinalIgnoreCase));
            var prompts = PromptPresetCatalog.GetPresets(
                _services.Settings,
                option.Mode);
            var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(95) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.75, GridUnitType.Star) });
            row.Children.Add(new TextBlock
            {
                Text = option.DisplayName,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold
            });
            var modelCombo = new ComboBox
            {
                DisplayMemberPath = nameof(ModelProfile.DisplayName),
                ItemsSource = allModels,
                SelectedItem = allModels.FirstOrDefault(model =>
                    string.Equals(model.Id, route?.PrimaryModelId, StringComparison.Ordinal))
            };
            Grid.SetColumn(modelCombo, 1);
            row.Children.Add(modelCombo);
            var promptCombo = new ComboBox
            {
                DisplayMemberPath = nameof(PromptPreset.Name),
                ItemsSource = prompts,
                SelectedItem = prompts.FirstOrDefault(prompt =>
                    string.Equals(prompt.Id, route?.PromptPresetId, StringComparison.Ordinal))
            };
            Grid.SetColumn(promptCombo, 3);
            row.Children.Add(promptCombo);
            var languageCombo = new ComboBox
            {
                DisplayMemberPath = nameof(LanguageOption.DisplayName),
                ItemsSource = LanguageCatalog.TargetOptions,
                SelectedItem = LanguageCatalog.TargetOptions.FirstOrDefault(language =>
                    string.Equals(
                        language.Code,
                        string.IsNullOrWhiteSpace(route?.OutputLanguage)
                            ? _services.Settings.DefaultTargetLanguage
                            : route.OutputLanguage,
                        StringComparison.OrdinalIgnoreCase))
            };
            Grid.SetColumn(languageCombo, 5);
            row.Children.Add(languageCombo);
            ExpertRoutesPanel.Children.Add(row);
            _routingRows.Add(new RoutingRowControls(
                option.Mode,
                modelCombo,
                promptCombo,
                languageCombo));
        }
        RoutingStatusText.Text = _expertModeDraft ? "专家模式" : "简单模式";
        _ = RefreshRoutingRuntimeStatusAsync();
    }

    private void LoadPromptPage()
    {
        var scopes = new List<AdditionalPromptScopeOption>
        {
            new(
                AdditionalPromptScopes.General,
                "统一追加到所有通用模型"),
            new(
                AdditionalPromptScopes.HyMt2,
                "Hy-MT2 专用翻译要求")
        };
        var enabledServiceIds = _services.Settings.ApiConfiguration.Services
            .Where(service => service.IsEnabled && service.IsConfigured)
            .Select(service => service.Id)
            .ToHashSet(StringComparer.Ordinal);
        scopes.AddRange(_services.Settings.ApiConfiguration.Models
            .Where(model =>
                model.IsEnabled &&
                enabledServiceIds.Contains(model.ServiceId) &&
                model.Supports(ModelCapabilities.Chat))
            .Select(model => new AdditionalPromptScopeOption(
                model.Id,
                $"单独追加：{model.DisplayName}")));
        AdditionalPromptScopeComboBox.ItemsSource = scopes;
        AdditionalPromptScopeComboBox.SelectedItem = scopes[0];
        LoadAdditionalPromptForScope();
        AdditionalPromptStatusText.Text =
            "通用统一要求和模型单独要求会同时追加；Hy-MT2 保持独立。";
        PromptTaskListBox.ItemsSource = TextTaskCatalog.UserFacingTasks;
        PromptTaskListBox.SelectedItem = TextTaskCatalog.UserFacingTasks.FirstOrDefault(option =>
            option.Mode == _promptTask) ?? TextTaskCatalog.UserFacingTasks[0];
        LoadPromptPresets(_promptTask, _editingPromptPreset?.Id);
    }

    private void LoadPromptPresets(TextProcessingMode mode, string? preferredId)
    {
        var presets = PromptPresetCatalog.GetPresets(_services.Settings, mode);
        PromptPresetListBox.ItemsSource = presets;
        var selected = presets.FirstOrDefault(preset =>
                           string.Equals(preset.Id, preferredId, StringComparison.Ordinal))
                       ?? presets.FirstOrDefault(preset => preset.IsDefault)
                       ?? presets.FirstOrDefault();
        PromptPresetListBox.SelectedItem = selected;
        ShowPromptPreset(selected);
    }

    private void LoadSelectionPage()
    {
        SelectionToolbarEnabledCheckBox.IsChecked =
            _services.Settings.SelectionToolbar.Enabled;
        MiddleButtonCaptureCheckBox.IsChecked =
            _services.Settings.Screenshots.MiddleButtonCaptureEnabled;
        MiddleCaptureModeComboBox.SelectedItem = MiddleCaptureModeComboBox.Items
            .OfType<MiddleCaptureModeOption>()
            .FirstOrDefault(option => string.Equals(
                option.Code,
                MiddleCaptureModes.Normalize(
                    _services.Settings.Screenshots.MiddleButtonTriggerMode),
                StringComparison.Ordinal))
            ?? MiddleCaptureModeComboBox.Items.OfType<MiddleCaptureModeOption>().First();
        var explainResolvedRoute = UnifiedModelRouteResolver.Resolve(
            _services.Settings,
            TextProcessingMode.Explain);
        var explainRoute = explainResolvedRoute?.Route;
        var explainWebMode = WebAccessModes.Normalize(explainRoute?.WebAccessMode);
        if (!WebAccessModes.IsEnabled(explainWebMode) &&
            explainRoute?.WebAccessEnabled == true)
        {
            explainWebMode = WebAccessModes.Always;
        }
        var selectionWebAllowed = explainResolvedRoute is not null;
        if (!selectionWebAllowed)
        {
            explainWebMode = WebAccessModes.Off;
        }
        SelectionExplainWebAccessModeComboBox.SelectedItem =
            SelectionExplainWebAccessModeComboBox.Items
                .OfType<WebAccessOption>()
                .FirstOrDefault(option =>
                    string.Equals(
                        option.Code,
                        explainWebMode,
                        StringComparison.Ordinal))
            ?? SelectionExplainWebAccessModeComboBox.Items
                .OfType<WebAccessOption>()
                .First();
        SelectionExplainWebAccessModeComboBox.IsEnabled = selectionWebAllowed;
        SelectionExplainWebAccessModeComboBox.ToolTip = selectionWebAllowed
            ? "网页参考与云端/本地模型路由相互独立；自动模式只对时效或查证型解释检索网页。"
            : "当前没有可用的解释模型；请先在“模型与任务”中配置解释模型。";
        RefreshSelectionExclusions();
        _selectionActionOrder.Clear();
        _selectionActionOrder.AddRange(SelectionActionCatalog.Normalize(
            _services.Settings.SelectionToolbar.Actions));
        foreach (var action in SelectionActionCatalog.All)
        {
            if (!_selectionActionOrder.Contains(action.Code, StringComparer.OrdinalIgnoreCase))
            {
                _selectionActionOrder.Add(action.Code);
            }
        }
        _selectionActionEnabledDraft.Clear();
        _selectionActionEnabledDraft.UnionWith(
            SelectionActionCatalog.Normalize(
                _services.Settings.SelectionToolbar.Actions));
        BuildSelectionRows();
        SelectionStatusText.Text =
            "网页参考与模型路由相互独立；勾选功能并保存快捷栏后生效。";
    }

    private void LoadStartupPage()
    {
        var settings = _services.Settings;
        StartupApplicationCheckBox.IsChecked = settings.ApplicationStartup.Enabled;
        StartupOllamaCheckBox.IsChecked = settings.Offline.StartLocalModelWithApp;
        StartupHyMt2PreloadCheckBox.IsChecked = settings.Offline.HyMt2.PreloadWithApp;
        var ollamaServiceIds = settings.ApiConfiguration.Services
            .Where(service =>
                service.IsEnabled &&
                service.Kind == ApiServiceKinds.Ollama)
            .Select(service => service.Id)
            .ToHashSet(StringComparer.Ordinal);
        var preloadOptions = new List<PreloadModelOption>
        {
            new(string.Empty, "跟随当前翻译模型")
        };
        preloadOptions.AddRange(settings.ApiConfiguration.Models
            .Where(model =>
                model.IsEnabled &&
                ollamaServiceIds.Contains(model.ServiceId))
            .Select(model => new PreloadModelOption(
                model.Id,
                model.DisplayName)));
        StartupPreloadModelComboBox.ItemsSource = preloadOptions;
        StartupPreloadModelComboBox.SelectedItem = preloadOptions.FirstOrDefault(option =>
                                                string.Equals(
                                                    option.Id,
                                                    settings.Offline.PreloadModelId,
                                                    StringComparison.Ordinal))
                                            ?? preloadOptions[0];
        OfflineRoutingModeComboBox.SelectedItem = OfflineRoutingModeComboBox.Items
            .OfType<RoutingModeOption>()
            .FirstOrDefault(option => string.Equals(
                option.Code,
                settings.Offline.RoutingMode,
                StringComparison.OrdinalIgnoreCase))
            ?? OfflineRoutingModeComboBox.Items.OfType<RoutingModeOption>().First();
        var hyMt2Profile = HyMt2RuntimeCatalog.Resolve(settings);
        StartupHyMt2SummaryText.Text =
            $"下次加载：{ModelDisplayCatalog.GetFriendlyModelName(hyMt2Profile.ModelId)} · "
            + $"上下文 {hyMt2Profile.ContextTokens} Token · 保留 {hyMt2Profile.KeepAliveMinutes} 分钟";
        StartupStatusText.Text = settings.Offline.HyMt2.PreloadWithApp
            ? $"下次启动会预加载：{ModelDisplayCatalog.GetFriendlyModelName(hyMt2Profile.ModelId)}。"
            : "当前不会预加载本地模型，首次使用时按需加载。";
    }

    private void StartupPreloadModel_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (StartupPreloadModelComboBox.SelectedItem is not PreloadModelOption option)
        {
            return;
        }

        var settings = _services.Settings;
        if (!string.IsNullOrWhiteSpace(option.Id))
        {
            var model = settings.ApiConfiguration.Models.FirstOrDefault(item =>
                string.Equals(item.Id, option.Id, StringComparison.Ordinal));
            if (model is not null)
            {
                var maximumContext =
                    HyMt2PromptBuilder.IsTencentHyMt2Model(model.ModelId)
                        ? 8_192
                        : 32_768;
                StartupHyMt2SummaryText.Text =
                    $"下次加载：{model.DisplayName} · " +
                    $"上下文 {Math.Clamp(model.ContextTokens, 1_024, maximumContext):N0} Token · " +
                    $"保留 {Math.Max(0, model.KeepAliveMinutes)} 分钟";
                return;
            }
        }

        var profile = HyMt2RuntimeCatalog.Resolve(settings);
        StartupHyMt2SummaryText.Text =
            $"下次加载：{ModelDisplayCatalog.GetFriendlyModelName(profile.ModelId)} · " +
            $"上下文 {profile.ContextTokens:N0} Token · " +
            $"保留 {profile.KeepAliveMinutes} 分钟";
    }

    private void LoadChatWorkspace()
    {
        _updatingChatSelectors = true;
        try
        {
            var chatModels = UnifiedModelRouteResolver.GetModelsForTask(
                _services.Settings,
                TextProcessingMode.Chat);
            ChatModelComboBox.ItemsSource = chatModels;
            var route = UnifiedModelRouteResolver.Resolve(
                _services.Settings,
                TextProcessingMode.Chat);
            ChatModelComboBox.SelectedItem = chatModels.FirstOrDefault(model =>
                                                string.Equals(
                                                    model.Id,
                                                    _activeChatConversation?.ModelProfileId,
                                                    StringComparison.Ordinal))
                                            ?? chatModels.FirstOrDefault(model =>
                                                string.Equals(
                                                    model.Id,
                                                    route?.Model.Id,
                                                    StringComparison.Ordinal))
                                            ?? chatModels.FirstOrDefault();
            var prompts = PromptPresetCatalog.GetPresets(
                _services.Settings,
                TextProcessingMode.Chat);
            ChatPromptComboBox.ItemsSource = prompts;
            ChatPromptComboBox.SelectedItem = prompts.FirstOrDefault(preset =>
                                                    string.Equals(
                                                        preset.Id,
                                                        _activeChatConversation?.PromptPresetId,
                                                        StringComparison.Ordinal))
                                                ?? prompts.FirstOrDefault(preset => preset.IsDefault)
                                                ?? prompts.FirstOrDefault();
            var chatWebMode = _activeChatConversation is null
                ? WebAccessModes.Normalize(route?.Route?.WebAccessMode)
                : WebAccessModes.Normalize(
                    _activeChatConversation.WebAccessMode);
            if (!WebAccessModes.IsEnabled(chatWebMode) &&
                (_activeChatConversation?.WebAccessEnabled == true ||
                 (_activeChatConversation is null &&
                  route?.Route?.WebAccessEnabled == true)))
            {
                chatWebMode = WebAccessModes.Always;
            }
            var chatNetworkAllowed = route is not null;
            if (!chatNetworkAllowed)
            {
                chatWebMode = WebAccessModes.Off;
            }
            _pendingChatWebAccessMode = chatWebMode;
            var chatReasoning = ReasoningEfforts.ResolveForModel(
                route?.Model,
                string.IsNullOrWhiteSpace(_activeChatConversation?.ReasoningEffort)
                    ? route?.Route?.ReasoningEffort
                    : _activeChatConversation.ReasoningEffort);
            ChatWebAccessModeComboBox.SelectedItem =
                ChatWebAccessModeComboBox.Items
                    .OfType<WebAccessOption>()
                    .FirstOrDefault(option =>
                        string.Equals(
                            option.Code,
                            chatWebMode,
                            StringComparison.Ordinal))
                ?? ChatWebAccessModeComboBox.Items
                    .OfType<WebAccessOption>()
                    .First();
            ChatWebAccessModeComboBox.IsEnabled = chatNetworkAllowed;
            ChatWebAccessModeComboBox.ToolTip =
                ChatWebAccessModeComboBox.IsEnabled
                    ? "网页参考与云端/本地模型路由相互独立；关闭：不搜索；自动：仅时效或查证问题搜索；必须：每次都搜索。"
                    : "当前没有可用的聊天模型；请先在“模型与任务”中配置聊天模型。";
            ChatReasoningComboBox.SelectedItem = ChatReasoningComboBox.Items
                .OfType<ReasoningOption>()
                .FirstOrDefault(option =>
                    string.Equals(
                        option.Code,
                        chatReasoning,
                        StringComparison.Ordinal))
                ?? ChatReasoningComboBox.Items.OfType<ReasoningOption>().First();
            UpdateChatReasoningAvailability(
                ChatModelComboBox.SelectedItem as ModelProfile);
            _chatConversations = _services.ChatService.LoadConversations().ToList();
            ApplyChatSearch();
            if (_activeChatConversation is null && _chatConversations.Count > 0)
            {
                _activeChatConversation = _chatConversations[0];
            }
            ChatConversationListBox.SelectedItem = _chatConversations.FirstOrDefault(conversation =>
                string.Equals(
                    conversation.Id,
                    _activeChatConversation?.Id,
                    StringComparison.Ordinal));
        }
        finally
        {
            _updatingChatSelectors = false;
        }
        RenderChatConversation();
        UpdateChatSendAvailability();
        if (ChatHistoryStatisticsText is not null)
        {
            UpdateChatHistoryStatistics();
        }
    }

    private void LoadHistory()
    {
        try
        {
            var items = _services.HistoryStore.Load();
            HistoryListBox.ItemsSource = items;
            HistoryEmptyText.Visibility = items.Count == 0
                ? Visibility.Visible
                : Visibility.Collapsed;
            HistoryStoragePathTextBox.Text =
                Path.GetDirectoryName(_services.HistoryStore.CurrentHistoryFile) ??
                _services.Paths.RootDirectory;
            HistoryLimitComboBox.SelectedItem = HistoryLimitComboBox.Items
                .OfType<HistoryLimitOption>()
                .FirstOrDefault(option =>
                    option.MaximumItems == _services.Settings.History.MaximumItems)
                ?? HistoryLimitComboBox.Items.OfType<HistoryLimitOption>().First();
            HistoryRetentionComboBox.SelectedItem = HistoryRetentionComboBox.Items
                .OfType<RetentionOption>()
                .FirstOrDefault(option =>
                    option.Days == _services.Settings.History.RetentionDays)
                ?? HistoryRetentionComboBox.Items.OfType<RetentionOption>().First();
            HistoryStatusText.Text =
                $"当前显示 {items.Count:N0} 条；历史正文使用 DPAPI 加密。";
            GlobalStatusText.Text = "历史记录已载入。";
        }
        catch (Exception exception)
        {
            GlobalStatusText.Text = exception.Message;
            GlobalStatusText.Foreground = (Brush)FindResource("DangerBrush");
        }
    }

    private void SaveHistoryPolicy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (HistoryLimitComboBox.SelectedItem is HistoryLimitOption limit)
            {
                _services.Settings.History.MaximumItems = limit.MaximumItems;
            }
            if (HistoryRetentionComboBox.SelectedItem is RetentionOption retention)
            {
                _services.Settings.History.RetentionDays = retention.Days;
            }
            _services.SaveSettings();
            var removed = _services.HistoryStore.ApplyPolicy();
            LoadHistory();
            HistoryStatusText.Text = removed > 0
                ? $"历史条数和保留期限已保存，已实际清理 {removed:N0} 条旧记录。"
                : "历史条数和保留期限已保存并应用。";
            GlobalStatusText.Text = HistoryStatusText.Text;
        }
        catch (Exception exception)
        {
            HistoryStatusText.Text = exception.Message;
            GlobalStatusText.Text = exception.Message;
        }
    }

    private void ChangeHistoryDirectory_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "选择翻译历史文件的保存目录。迁移成功后原位置不再保留。",
            ShowNewFolderButton = true,
            SelectedPath = Path.GetDirectoryName(
                _services.HistoryStore.CurrentHistoryFile) ?? _services.Paths.RootDirectory
        };
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
        {
            return;
        }

        var source = _services.HistoryStore.CurrentHistoryFile;
        var target = _services.HistoryStore.ResolveHistoryFile(dialog.SelectedPath);
        if (string.Equals(
                Path.GetFullPath(source),
                Path.GetFullPath(target),
                StringComparison.OrdinalIgnoreCase))
        {
            HistoryStatusText.Text = "目标目录与当前历史目录相同。";
            return;
        }
        if (System.Windows.MessageBox.Show(
                $"将把历史文件迁移到：\n{Path.GetDirectoryName(target)}\n\n" +
                "这是迁移而不是复制，成功后原位置不再保留历史文件。是否继续？",
                "迁移翻译历史",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            _services.MoveHistoryDirectory(dialog.SelectedPath);
            LoadHistory();
            HistoryStatusText.Text = "历史文件迁移成功，原文件已删除。";
            GlobalStatusText.Text = HistoryStatusText.Text;
        }
        catch (Exception exception)
        {
            HistoryStatusText.Text = $"迁移失败：{exception.Message}";
            GlobalStatusText.Text = HistoryStatusText.Text;
        }
    }

    private void ResetHistoryDirectory_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_services.Settings.History.StorageDirectory))
        {
            HistoryStatusText.Text = "当前已经使用主数据目录中的默认历史位置。";
            return;
        }
        if (System.Windows.MessageBox.Show(
                "将把历史文件迁回主数据目录，原自定义目录不再保留历史文件。是否继续？",
                "恢复默认历史目录",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            _services.MoveHistoryDirectory(targetDirectory: null);
            LoadHistory();
            HistoryStatusText.Text = "历史文件已迁回默认目录。";
            GlobalStatusText.Text = HistoryStatusText.Text;
        }
        catch (Exception exception)
        {
            HistoryStatusText.Text = $"恢复默认目录失败：{exception.Message}";
            GlobalStatusText.Text = HistoryStatusText.Text;
        }
    }

    private void LoadDictionaryStatus()
    {
        var statistics = _services.LocalDictionary.GetStatistics();
        DictionaryEmptyText.Text = statistics is null
            ? "尚未安装离线词典包。请先点击“管理离线包”导入。"
            : $"{statistics.PackName} · {statistics.Version} · " +
              $"{statistics.EntryCount:N0} 词条 / {statistics.FormCount:N0} 词形 · 已就绪";
    }

    private void UpdateWorkspaceModelDisplay()
    {
        var route = UnifiedModelRouteResolver.Resolve(
            _services.Settings,
            _workspaceMode);
        var model = route?.Model.DisplayName ?? "未配置";
        WorkspaceModelText.Text = $"本次使用：{model}";
        WorkspaceSubtitleText.Text =
            $"翻译：{ModelDisplayCatalog.GetTranslationModelDisplay(_services.Settings)}"
            + Environment.NewLine
            + $"文字任务：{ModelDisplayCatalog.GetTextTaskModelDisplay(_services.Settings)}"
            + Environment.NewLine
            + $"路由：{ModelDisplayCatalog.GetRoutingDisplay(_services.Settings)}";
        SidebarPrimaryModelText.Text =
            UnifiedModelRouteResolver.Resolve(_services.Settings, TextProcessingMode.Explain)
                ?.Model.DisplayName ?? "未配置";
        SidebarTranslationModelText.Text =
            UnifiedModelRouteResolver.Resolve(_services.Settings, TextProcessingMode.Translate)
                ?.Model.DisplayName ?? "未配置";
        UpdateWorkspaceTaskButtons();
        UpdateChatSendAvailability();
    }

    private void UpdateWorkspacePromptOptions(TextProcessingMode mode)
    {
        _updatingWorkspace = true;
        try
        {
            var presets = PromptPresetCatalog.GetPresets(_services.Settings, mode);
            var route = UnifiedModelRouteResolver.Resolve(_services.Settings, mode);
            WorkspacePromptComboBox.ItemsSource = presets;
            WorkspacePromptComboBox.SelectedItem =
                presets.FirstOrDefault(preset => preset.IsDefault)
                ?? presets.FirstOrDefault(preset =>
                    string.Equals(
                        preset.Id,
                        route?.PromptPreset?.Id,
                        StringComparison.Ordinal))
                ?? presets.FirstOrDefault();
            var reasoning = ReasoningEfforts.ResolveForModel(
                route?.Model,
                route?.Route?.ReasoningEffort);
            var workspaceWebMode = WebAccessModes.Normalize(
                route?.Route?.WebAccessMode);
            if (!WebAccessModes.IsEnabled(workspaceWebMode) &&
                route?.Route?.WebAccessEnabled == true)
            {
                workspaceWebMode = WebAccessModes.Always;
            }
            if (mode == TextProcessingMode.Translate)
            {
                workspaceWebMode = _pendingWorkspaceWebAccessMode;
            }
            else
            {
                _pendingWorkspaceWebAccessMode = workspaceWebMode;
            }
            WorkspaceWebAccessModeComboBox.SelectedItem =
                WorkspaceWebAccessModeComboBox.Items
                    .OfType<WebAccessOption>()
                    .FirstOrDefault(option =>
                        string.Equals(
                            option.Code,
                            workspaceWebMode,
                            StringComparison.Ordinal))
                ?? WorkspaceWebAccessModeComboBox.Items
                    .OfType<WebAccessOption>()
                    .First();
            WorkspaceReasoningComboBox.SelectedItem =
                WorkspaceReasoningComboBox.Items
                    .OfType<ReasoningOption>()
                    .FirstOrDefault(option =>
                        string.Equals(
                            option.Code,
                            reasoning,
                            StringComparison.Ordinal))
                ?? WorkspaceReasoningComboBox.Items.OfType<ReasoningOption>().First();
            WorkspaceReasoningComboBox.IsEnabled =
                ReasoningEfforts.IsAvailable(route?.Model);
            WorkspaceReasoningComboBox.ToolTip =
                ReasoningEfforts.IsAvailable(route?.Model)
                    ? "关闭思考可降低普通文字任务的延迟和输出波动。"
                    : "当前模型未启用思考能力，或已在模型设置中默认关闭思考。";
            WorkspaceWebAccessModeComboBox.IsEnabled = true;
            WorkspaceWebAccessHintText.Text =
                mode == TextProcessingMode.Translate
                    ? "翻译不使用，将应用到下一项文字任务"
                    : string.Empty;
            WorkspaceWebAccessModeComboBox.ToolTip =
                mode == TextProcessingMode.Translate
                    ? "翻译任务直接翻译原文，不使用网页参考。"
                    : "网页参考与云端/本地模型路由相互独立；关闭：不搜索；自动：仅时效或查证问题搜索；必须：每次都搜索。";
        }
        finally
        {
            _updatingWorkspace = false;
        }
    }

    private void ShowPage(string page)
    {
        if (!_pages.ContainsKey(page))
        {
            page = "workspace";
        }
        foreach (var pair in _pages)
        {
            pair.Value.Visibility = string.Equals(pair.Key, page, StringComparison.Ordinal)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
        foreach (var pair in _navigationButtons)
        {
            var selected = string.Equals(pair.Key, page, StringComparison.Ordinal);
            pair.Value.Background = selected
                ? (Brush)FindResource("AccentBrush")
                : Brushes.Transparent;
            pair.Value.Foreground = selected
                ? Brushes.White
                : pair.Key == "settings"
                    ? new SolidColorBrush(Color.FromRgb(142, 154, 176))
                    : new SolidColorBrush(Color.FromRgb(213, 219, 230));
        }
        BreadcrumbText.Text = PageDisplayName(page);
        if (page == "api")
        {
            LoadApiServicesPage();
        }
        else if (page == "routing")
        {
            LoadRoutingPage();
        }
        else if (page == "prompts")
        {
            LoadPromptPage();
        }
        else if (page == "selection")
        {
            LoadSelectionPage();
        }
        else if (page == "startup")
        {
            LoadStartupPage();
        }
        else if (page == "chat")
        {
            LoadChatWorkspace();
        }
        else if (page == "history")
        {
            LoadHistory();
        }
    }

    private static string PageDisplayName(string page)
    {
        return page switch
        {
            "chat" => "对话助手",
            "api" => "API 与服务",
            "routing" => "模型与任务",
            "prompts" => "提示词中心",
            "selection" => "划词与截图",
            "startup" => "启动与本地运行",
            "privacy" => "数据与隐私",
            "history" => "历史与存储",
            "dictionary" => "离线词典",
            "settings" => "高级设置与诊断",
            _ => "文字工作台"
        };
    }

    private void Navigation_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string page })
        {
            ShowPage(page);
        }
    }

    private void OpenSettingsFromTop_Click(object sender, RoutedEventArgs e)
    {
        ShowPage("api");
    }

    private void SimpleMode_Click(object sender, RoutedEventArgs e)
    {
        _expertModeDraft = false;
        SimpleRoutingPanel.Visibility = Visibility.Visible;
        ExpertRoutesCard.Visibility = Visibility.Collapsed;
        UpdateRoutingModeButtons();
        RoutingStatusText.Text = "简单模式";
    }

    private void ExpertMode_Click(object sender, RoutedEventArgs e)
    {
        _expertModeDraft = true;
        SimpleRoutingPanel.Visibility = Visibility.Collapsed;
        ExpertRoutesCard.Visibility = Visibility.Visible;
        UpdateRoutingModeButtons();
        RoutingStatusText.Text = "专家模式";
    }

    private void UpdateRoutingModeButtons()
    {
        SimpleModeButton.Background = _expertModeDraft
            ? Brushes.Transparent
            : (Brush)FindResource("AccentBrush");
        SimpleModeButton.Foreground = _expertModeDraft
            ? (Brush)FindResource("TextSecondaryBrush")
            : Brushes.White;
        ExpertModeButton.Background = _expertModeDraft
            ? (Brush)FindResource("AccentBrush")
            : Brushes.Transparent;
        ExpertModeButton.Foreground = _expertModeDraft
            ? Brushes.White
            : (Brush)FindResource("TextSecondaryBrush");
    }

    private void SaveRouting_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var primaryModelId =
                (PrimaryModelComboBox.SelectedItem as ModelProfile)?.Id ??
                throw new InvalidOperationException("请选择主模型。");
            var translationModelId =
                (TranslationModelComboBox.SelectedItem as ModelProfile)?.Id ??
                throw new InvalidOperationException("请选择翻译模型。");
            var fallbackModelId =
                (FallbackModelComboBox.SelectedItem as ModelProfile)?.Id ?? string.Empty;
            var warnings = new List<string>();
            if (_expertModeDraft)
            {
                var selections = _routingRows.Select(row =>
                {
                    var modelId =
                        (row.ModelComboBox.SelectedItem as ModelProfile)?.Id ??
                        throw new InvalidOperationException(
                            $"请选择“{TextTaskCatalog.GetTaskName(row.Mode)}”任务的模型。");
                    return new ModelRouteSelection(
                        row.Mode,
                        modelId,
                        (row.PromptComboBox.SelectedItem as PromptPreset)?.Id ??
                        string.Empty,
                        (row.OutputLanguageComboBox.SelectedItem as LanguageOption)?.Code ??
                        LanguageCatalog.Auto,
                        _services.Settings.DefaultTone);
                }).ToList();
                ModelRoutingConfigurationService.ApplyExpert(
                    _services.Settings,
                    selections,
                    fallbackModelId);
                foreach (var selection in selections.Where(selection =>
                             selection.Mode != TextProcessingMode.Translate))
                {
                    var warning = ModelRoutingConfigurationService
                        .GetCompatibilityWarning(
                            _services.Settings,
                            selection.ModelId,
                            selection.Mode,
                            $"“{TextTaskCatalog.GetTaskName(selection.Mode)}”任务模型");
                    if (!string.IsNullOrWhiteSpace(warning))
                    {
                        warnings.Add(warning);
                    }
                }
            }
            else
            {
                ModelRoutingConfigurationService.ApplySimple(
                    _services.Settings,
                    primaryModelId,
                    translationModelId,
                    fallbackModelId);
                var primaryWarning = ModelRoutingConfigurationService
                    .GetCompatibilityWarning(
                        _services.Settings,
                        primaryModelId,
                        TextProcessingMode.Explain,
                        "主模型");
                if (!string.IsNullOrWhiteSpace(primaryWarning))
                {
                    warnings.Add(primaryWarning);
                }
                if (!string.IsNullOrWhiteSpace(fallbackModelId))
                {
                    var fallbackWarning = ModelRoutingConfigurationService
                        .GetCompatibilityWarning(
                            _services.Settings,
                            fallbackModelId,
                            TextProcessingMode.Explain,
                            "备用模型");
                    if (!string.IsNullOrWhiteSpace(fallbackWarning))
                    {
                        warnings.Add(fallbackWarning);
                    }
                }
            }
            _services.SaveSettings();
            var distinctWarnings = warnings.Distinct(StringComparer.Ordinal).ToList();
            RoutingStatusText.Text = distinctWarnings.Count == 0
                ? "任务配置已保存。"
                : "任务配置已保存，但存在兼容性警告：" +
                  Environment.NewLine +
                  string.Join(Environment.NewLine, distinctWarnings);
            UpdateWorkspaceModelDisplay();
            UpdateWorkspacePromptOptions(_workspaceMode);
            LoadChatWorkspace();
            GlobalStatusText.Text = RoutingStatusText.Text;
            if (distinctWarnings.Count > 0)
            {
                System.Windows.MessageBox.Show(
                    string.Join(Environment.NewLine + Environment.NewLine, distinctWarnings),
                    "模型兼容性警告",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }
        catch (Exception exception)
        {
            RoutingStatusText.Text = exception.Message;
            GlobalStatusText.Text = exception.Message;
        }
    }

    private void ResetRouting_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ModelRoutingConfigurationService.ResetToRecommended(_services.Settings);
            _expertModeDraft = false;
            _services.SaveSettings();
            LoadRoutingPage();
            UpdateWorkspaceModelDisplay();
            UpdateWorkspacePromptOptions(_workspaceMode);
            LoadChatWorkspace();
            RoutingStatusText.Text = "已恢复推荐配置。";
        }
        catch (Exception exception)
        {
            RoutingStatusText.Text = exception.Message;
        }
    }

    private async Task RefreshRoutingRuntimeStatusAsync()
    {
        var configuration = _services.Settings.ApiConfiguration;
        var enabledServices = configuration.Services.Count(service =>
            service.Kind == ApiServiceKinds.OpenAiCompatible &&
            service.IsEnabled &&
            service.IsConfigured);
        RoutingDeepSeekStatusText.Text =
            $"• OpenAI 兼容服务：{enabledServices} 个已配置";
        RoutingTencentStatusText.Text =
            $"• 腾讯云 TMT：{(configuration.Services.Any(service => service.Kind == ApiServiceKinds.TencentTmt && service.IsEnabled && service.IsConfigured) ? "已配置" : "未配置")}";
        try
        {
            var models = await _services.OllamaDiscovery.GetModelsAsync(
                OllamaRuntimeCatalog.ResolveBaseUrl(_services.Settings),
                CancellationToken.None);
            RoutingOllamaStatusText.Text = $"• 本机 Ollama：已连接，{models.Count} 个模型";
            RoutingHyMt2StatusText.Text =
                $"• Hy-MT2：{(models.Any(model => HyMt2PromptBuilder.IsTencentHyMt2Model(model.Name)) ? "已安装" : "未安装")}";
            var running = await _services.OllamaDiscovery.GetRunningModelsAsync(
                OllamaRuntimeCatalog.ResolveBaseUrl(_services.Settings),
                CancellationToken.None);
            var vramBytes = running.Sum(model => model.SizeVramBytes);
            var vramGb = vramBytes / 1024d / 1024d / 1024d;
            RoutingVramText.Text = running.Count == 0
                ? "未加载模型"
                : $"{vramGb:N1} GB";
            RoutingVramProgressBar.Value = Math.Min(8, vramGb);
            RoutingVramDetailText.Text = running.Count == 0
                ? "本地模型未加载。"
                : string.Join(
                    "、",
                    running.Select(model =>
                        $"{ModelDisplayCatalog.GetFriendlyModelName(model.Name)}（{model.ContextLength:N0} Token）"));
        }
        catch (Exception exception)
        {
            RoutingOllamaStatusText.Text = "• 本机 Ollama：未连接";
            RoutingHyMt2StatusText.Text = "• Hy-MT2：状态未知";
            RoutingVramText.Text = "—";
            RoutingVramDetailText.Text = exception.Message;
        }
    }

    private void PromptTask_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PromptTaskListBox.SelectedItem is TextTaskOption option)
        {
            _promptTask = option.Mode;
            LoadPromptPresets(option.Mode, null);
        }
    }

    private void PromptPreset_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PromptPresetListBox.SelectedItem is PromptPreset preset)
        {
            ShowPromptPreset(preset);
        }
    }

    private void ShowPromptPreset(PromptPreset? preset)
    {
        _editingPromptPreset = preset;
        PromptNameTextBox.Text = preset?.Name ?? string.Empty;
        PromptDescriptionTextBox.Text = preset?.Description ?? string.Empty;
        PromptTemplateTextBox.Text = preset?.Template ?? string.Empty;
        PromptKindText.Text = preset is null
            ? "未选择方案"
            : preset.IsBuiltIn
                ? "内置方案，保存会创建自定义副本"
                : "我的方案";
        DeletePromptButton.IsEnabled = preset is { IsBuiltIn: false };
        PromptStatusText.Text = "变量：{source_text} {target_language} {tone} {question}";
    }

    private void SaveAdditionalPrompts_Click(object sender, RoutedEventArgs e)
    {
        if (AdditionalPromptScopeComboBox.SelectedItem is not
            AdditionalPromptScopeOption scope)
        {
            return;
        }
        var value = ScopedAdditionalPromptTextBox.Text.Trim();
        if (string.Equals(
                scope.ScopeKey,
                AdditionalPromptScopes.General,
                StringComparison.Ordinal))
        {
            _services.Settings.Prompts.GeneralAdditionalPrompt = value;
        }
        else if (string.Equals(
                     scope.ScopeKey,
                     AdditionalPromptScopes.HyMt2,
                     StringComparison.Ordinal))
        {
            _services.Settings.Prompts.HyMt2AdditionalPrompt = value;
        }
        else
        {
            _services.Settings.Prompts.ModelAdditionalPrompts[scope.ScopeKey] = value;
        }
        _services.SaveSettings();
        AdditionalPromptStatusText.Text =
            $"“{scope.DisplayName}”附加要求已保存，下一次执行时生效。";
        GlobalStatusText.Text = "全局附加要求已保存。";
    }

    private void AdditionalPromptScope_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        LoadAdditionalPromptForScope();
    }

    private void LoadAdditionalPromptForScope()
    {
        if (AdditionalPromptScopeComboBox.SelectedItem is not
            AdditionalPromptScopeOption scope)
        {
            ScopedAdditionalPromptTextBox.Text = string.Empty;
            return;
        }

        ScopedAdditionalPromptTextBox.Text = scope.ScopeKey switch
        {
            AdditionalPromptScopes.General =>
                _services.Settings.Prompts.GeneralAdditionalPrompt,
            AdditionalPromptScopes.HyMt2 =>
                _services.Settings.Prompts.HyMt2AdditionalPrompt,
            _ => _services.Settings.Prompts.ModelAdditionalPrompts
                .GetValueOrDefault(scope.ScopeKey, string.Empty)
        };
    }

    private void NewPrompt_Click(object sender, RoutedEventArgs e)
    {
        var preset = new PromptPreset
        {
            Id = $"custom-{Guid.NewGuid():N}",
            Task = ModelCapabilities.FromMode(_promptTask),
            Name = "新提示词方案",
            Description = string.Empty,
            Template = "待处理内容：\n{source_text}",
            IsBuiltIn = false,
            Version = PromptPresetCatalog.CatalogVersion
        };
        _services.Settings.ApiConfiguration.PromptPresets.Add(preset);
        _services.SaveSettings();
        LoadPromptPresets(_promptTask, preset.Id);
    }

    private void SavePrompt_Click(object sender, RoutedEventArgs e)
    {
        if (_editingPromptPreset is null)
        {
            return;
        }
        var name = PromptNameTextBox.Text.Trim();
        var template = PromptTemplateTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(template))
        {
            PromptStatusText.Text = "方案名称和提示词模板不能为空。";
            return;
        }
        if (template.Length > 20_000)
        {
            PromptStatusText.Text = "提示词模板不能超过 20,000 字符。";
            return;
        }
        var configuration = _services.Settings.ApiConfiguration;
        var preset = _editingPromptPreset;
        if (preset.IsBuiltIn)
        {
            preset = new PromptPreset
            {
                Id = $"custom-{Guid.NewGuid():N}",
                Task = preset.Task,
                IsBuiltIn = false,
                IsDefault = true,
                Version = PromptPresetCatalog.CatalogVersion
            };
            configuration.PromptPresets.Add(preset);
        }
        foreach (var other in configuration.PromptPresets.Where(item =>
                     string.Equals(item.Task, preset.Task, StringComparison.OrdinalIgnoreCase)))
        {
            other.IsDefault = false;
        }
        preset.Name = name;
        preset.Description = PromptDescriptionTextBox.Text.Trim();
        preset.Template = template;
        preset.IsDefault = true;
        foreach (var route in configuration.TaskRoutes.Where(route =>
                     string.Equals(route.Task, preset.Task, StringComparison.OrdinalIgnoreCase)))
        {
            route.PromptPresetId = preset.Id;
        }
        _services.SaveSettings();
        LoadPromptPresets(_promptTask, preset.Id);
        UpdateWorkspacePromptOptions(_workspaceMode);
        PromptStatusText.Text = "方案已保存并设为当前任务默认方案。";
    }

    private void DeletePrompt_Click(object sender, RoutedEventArgs e)
    {
        if (_editingPromptPreset is null)
        {
            return;
        }
        if (_editingPromptPreset.IsBuiltIn)
        {
            PromptStatusText.Text = "内置方案不能删除。";
            return;
        }
        var configuration = _services.Settings.ApiConfiguration;
        var removedPrompt = _editingPromptPreset;
        configuration.PromptPresets.Remove(removedPrompt);
        foreach (var route in configuration.TaskRoutes.Where(route =>
                     string.Equals(
                         route.PromptPresetId,
                         removedPrompt.Id,
                         StringComparison.Ordinal)))
        {
            var mode = TextTaskCatalog.Tasks
                .FirstOrDefault(task => string.Equals(
                    ModelCapabilities.FromMode(task.Mode),
                    route.Task,
                    StringComparison.OrdinalIgnoreCase))
                ?.Mode;
            route.PromptPresetId = mode is null
                ? string.Empty
                : PromptPresetCatalog.GetPresets(_services.Settings, mode.Value)
                    .FirstOrDefault(preset => preset.IsDefault)?.Id ?? string.Empty;
        }
        _services.SaveSettings();
        LoadPromptPresets(_promptTask, null);
        UpdateWorkspacePromptOptions(_workspaceMode);
        PromptStatusText.Text = "方案已删除。";
    }

    private void PreviewPrompt_Click(object sender, RoutedEventArgs e)
    {
        if (_editingPromptPreset is null)
        {
            return;
        }
        var request = new TranslationRequest(
            "示例原文",
            LanguageCatalog.Auto,
            _services.Settings.DefaultTargetLanguage,
            UseAi: false,
            Mode: _promptTask,
            Tone: _services.Settings.DefaultTone,
            UserQuestion: "示例问题");
        var preview = PromptExecutionPreviewBuilder.Build(
            _services.Settings,
            request,
            PromptTemplateTextBox.Text);
        new PromptPreviewWindow(
            $"模型：{preview.Provider}{Environment.NewLine}" +
            $"协议：{preview.Protocol}{Environment.NewLine}{Environment.NewLine}" +
            $"【系统规则 / Instructions】{Environment.NewLine}" +
            preview.Instructions +
            Environment.NewLine + Environment.NewLine +
            $"【用户消息 / Input】{Environment.NewLine}" +
            preview.UserMessage +
            Environment.NewLine + Environment.NewLine +
            $"【运行说明】{Environment.NewLine}{preview.Note}")
        {
            Owner = this
        }.ShowDialog();
    }

    private void ImportPrompt_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "提示词方案|*.json",
            Title = "导入提示词方案"
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }
        try
        {
            var preset = JsonSerializer.Deserialize<PromptPreset>(
                File.ReadAllText(dialog.FileName),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (preset is null ||
                string.IsNullOrWhiteSpace(preset.Name) ||
                string.IsNullOrWhiteSpace(preset.Template))
            {
                throw new InvalidDataException("提示词方案文件不完整。");
            }
            if (!ModelCapabilities.General.Contains(
                    preset.Task,
                    StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("提示词方案包含未知任务类型。");
            }
            if (preset.Template.Length > 20_000)
            {
                throw new InvalidDataException("提示词模板不能超过 20,000 字符。");
            }
            preset.Id = $"custom-{Guid.NewGuid():N}";
            preset.IsBuiltIn = false;
            preset.IsDefault = false;
            preset.Version = PromptPresetCatalog.CatalogVersion;
            _services.Settings.ApiConfiguration.PromptPresets.Add(preset);
            _services.SaveSettings();
            _promptTask = TextTaskCatalog.Tasks.FirstOrDefault(task =>
                              ModelCapabilities.FromMode(task.Mode) == preset.Task)
                          ?.Mode ?? _promptTask;
            PromptTaskListBox.SelectedItem = TextTaskCatalog.Tasks.FirstOrDefault(task =>
                task.Mode == _promptTask);
            LoadPromptPresets(_promptTask, preset.Id);
            PromptStatusText.Text = $"已导入 {preset.Name}。";
        }
        catch (Exception exception)
        {
            PromptStatusText.Text = $"导入失败：{exception.Message}";
        }
    }

    private void ExportPrompt_Click(object sender, RoutedEventArgs e)
    {
        if (_editingPromptPreset is null)
        {
            return;
        }
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "提示词方案|*.json",
            FileName = SanitizeFileName(_editingPromptPreset.Name) + ".json",
            AddExtension = true,
            DefaultExt = ".json"
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }
        File.WriteAllText(
            dialog.FileName,
            JsonSerializer.Serialize(
                _editingPromptPreset,
                new JsonSerializerOptions { WriteIndented = true }),
            new UTF8Encoding(false));
        PromptStatusText.Text = "提示词方案已导出。";
    }

    private void BuildSelectionRows()
    {
        SelectionActionsPanel.Children.Clear();
        _selectionActionChecks.Clear();
        for (var index = 0; index < _selectionActionOrder.Count; index++)
        {
            var code = _selectionActionOrder[index];
            var action = SelectionActionCatalog.All.FirstOrDefault(item =>
                string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase));
            if (action is null)
            {
                continue;
            }
            var row = new Border
            {
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 7),
                Background = new SolidColorBrush(Color.FromRgb(250, 251, 253)),
                BorderBrush = (Brush)FindResource("BorderBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8)
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var checkBox = new CheckBox
            {
                IsChecked = _selectionActionEnabledDraft.Contains(code),
                VerticalAlignment = VerticalAlignment.Center,
                Tag = code
            };
            checkBox.Checked += (_, _) => _selectionActionEnabledDraft.Add(code);
            checkBox.Unchecked += (_, _) => _selectionActionEnabledDraft.Remove(code);
            grid.Children.Add(checkBox);
            _selectionActionChecks[code] = checkBox;
            var text = new StackPanel { Margin = new Thickness(9, 0, 8, 0) };
            text.Children.Add(new TextBlock
            {
                Text = action.DisplayName,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold
            });
            text.Children.Add(new TextBlock
            {
                Text = action.Description,
                Margin = new Thickness(0, 2, 0, 0),
                Style = (Style)FindResource("MutedTextStyle")
            });
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);
            var up = new Button
            {
                Content = "上移",
                Width = 52,
                Height = 28,
                Padding = new Thickness(6, 0, 6, 0),
                IsEnabled = index > 0,
                Tag = code,
                Style = (Style)FindResource("SecondaryButtonStyle")
            };
            up.Click += (_, _) => MoveSelectionAction(code, -1);
            Grid.SetColumn(up, 2);
            grid.Children.Add(up);
            var down = new Button
            {
                Content = "下移",
                Width = 52,
                Height = 28,
                Margin = new Thickness(5, 0, 0, 0),
                Padding = new Thickness(6, 0, 6, 0),
                IsEnabled = index < _selectionActionOrder.Count - 1,
                Tag = code,
                Style = (Style)FindResource("SecondaryButtonStyle")
            };
            down.Click += (_, _) => MoveSelectionAction(code, 1);
            Grid.SetColumn(down, 3);
            grid.Children.Add(down);
            row.Child = grid;
            SelectionActionsPanel.Children.Add(row);
        }
    }

    private void MoveSelectionAction(string code, int direction)
    {
        var index = _selectionActionOrder.FindIndex(item =>
            string.Equals(item, code, StringComparison.OrdinalIgnoreCase));
        var target = index + direction;
        if (index < 0 || target < 0 || target >= _selectionActionOrder.Count)
        {
            return;
        }
        (_selectionActionOrder[index], _selectionActionOrder[target]) =
            (_selectionActionOrder[target], _selectionActionOrder[index]);
        BuildSelectionRows();
    }

    private void SaveSelectionActions_Click(object sender, RoutedEventArgs e)
    {
        var actions = _selectionActionOrder
            .Where(code => _selectionActionChecks.TryGetValue(code, out var checkBox) &&
                           checkBox.IsChecked == true)
            .ToList();
        if (actions.Count == 0)
        {
            SelectionStatusText.Text = "至少保留一个快捷栏功能。";
            return;
        }
        _services.Settings.SelectionToolbar.Actions = actions;
        _services.Settings.SelectionToolbar.Enabled =
            SelectionToolbarEnabledCheckBox.IsChecked == true;
        _services.Settings.Screenshots.MiddleButtonCaptureEnabled =
            MiddleButtonCaptureCheckBox.IsChecked == true;
        _services.Settings.Screenshots.MiddleButtonTriggerMode =
            (MiddleCaptureModeComboBox.SelectedItem as MiddleCaptureModeOption)?.Code ??
            MiddleCaptureModes.LongPressToCapture;
        _services.Settings.SelectionToolbar.ExcludedProcesses =
            ProcessNameUtility.Parse(ExcludedProcessesTextBox.Text).ToList();
        var explainRoute = UnifiedModelRouteResolver.Resolve(
            _services.Settings,
            TextProcessingMode.Explain)?.Route;
        if (explainRoute is not null)
        {
            var mode =
                (SelectionExplainWebAccessModeComboBox.SelectedItem as WebAccessOption)
                ?.Code ?? WebAccessModes.Off;
            explainRoute.WebAccessMode = WebAccessModes.Normalize(mode);
            explainRoute.WebAccessEnabled =
                WebAccessModes.IsEnabled(explainRoute.WebAccessMode);
        }
        _services.SaveSettings();
        var applyError = System.Windows.Application.Current is App app
            ? app.ApplySelectionToolbarSetting()
            : null;
        SelectionStatusText.Text = string.IsNullOrWhiteSpace(applyError)
            ? "选区与快捷栏配置已保存。"
            : $"配置已保存，但鼠标监听未启动：{applyError}";
        GlobalStatusText.Text = SelectionStatusText.Text;
    }

    private void ResetSelectionActions_Click(object sender, RoutedEventArgs e)
    {
        SelectionToolbarEnabledCheckBox.IsChecked = true;
        MiddleButtonCaptureCheckBox.IsChecked = true;
        MiddleCaptureModeComboBox.SelectedItem = MiddleCaptureModeComboBox.Items
            .OfType<MiddleCaptureModeOption>()
            .First(option => string.Equals(
                option.Code,
                MiddleCaptureModes.LongPressToCapture,
                StringComparison.Ordinal));
        SelectionExplainWebAccessModeComboBox.SelectedItem =
            SelectionExplainWebAccessModeComboBox.Items
                .OfType<WebAccessOption>()
                .First(option =>
                    string.Equals(
                        option.Code,
                        WebAccessModes.Off,
                        StringComparison.Ordinal));
        ExcludedProcessesTextBox.Clear();
        _selectionActionEnabledDraft.Clear();
        _selectionActionEnabledDraft.UnionWith(SelectionActionCatalog.DefaultCodes);
        _selectionActionOrder.Clear();
        _selectionActionOrder.AddRange(SelectionActionCatalog.DefaultCodes);
        foreach (var action in SelectionActionCatalog.All)
        {
            if (!_selectionActionOrder.Contains(action.Code, StringComparer.OrdinalIgnoreCase))
            {
                _selectionActionOrder.Add(action.Code);
            }
        }
        BuildSelectionRows();
        SelectionStatusText.Text = "已恢复默认顺序，保存后生效。";
    }

    private void SaveStartup_Click(object sender, RoutedEventArgs e)
    {
        var settings = _services.Settings;
        var previous = settings.ApplicationStartup.Enabled;
        settings.ApplicationStartup.Enabled = StartupApplicationCheckBox.IsChecked == true;
        settings.Offline.StartLocalModelWithApp = StartupOllamaCheckBox.IsChecked == true;
        settings.Offline.HyMt2.PreloadWithApp = StartupHyMt2PreloadCheckBox.IsChecked == true;
        settings.Offline.PreloadModelId =
            (StartupPreloadModelComboBox.SelectedItem as PreloadModelOption)?.Id ??
            string.Empty;
        if (OfflineRoutingModeComboBox.SelectedItem is RoutingModeOption routingMode)
        {
            settings.Offline.RoutingMode = routingMode.Code;
        }
        if (!_services.StartupRegistration.Apply(
                settings.ApplicationStartup.Enabled,
                out var error))
        {
            settings.ApplicationStartup.Enabled = previous;
            StartupStatusText.Text = $"保存失败：{error}";
            return;
        }
        _services.SaveSettings();
        if (settings.Offline.HyMt2.PreloadWithApp &&
            System.Windows.Application.Current is App app)
        {
            _ = app.EnsureHyMt2PreloadedAsync(force: true);
        }
        else if (settings.Offline.StartLocalModelWithApp &&
                 System.Windows.Application.Current is App localApp)
        {
            _ = localApp.EnsureLocalModelServiceStartedAsync(force: true);
        }
        StartupStatusText.Text = "启动设置已保存。";
        GlobalStatusText.Text = "启动设置已保存。";
        UpdateWorkspaceModelDisplay();
        UpdateWorkspacePromptOptions(_workspaceMode);
        LoadChatWorkspace();
        LoadStartupPage();
    }

    private async void TestStartup_Click(object sender, RoutedEventArgs e)
    {
        if (System.Windows.Application.Current is not App app)
        {
            return;
        }
        StartupStatusText.Text = "正在测试本地启动…";
        var local = await app.EnsureLocalModelServiceStartedAsync(force: true);
        if (!local)
        {
            StartupStatusText.Text = "Ollama 启动失败。";
            return;
        }
        if (StartupHyMt2PreloadCheckBox.IsChecked == true)
        {
            var preload = await app.EnsureHyMt2PreloadedAsync(force: true);
            StartupStatusText.Text = preload
                ? "Ollama 正常，Hy-MT2 已预加载。"
                : "Ollama 正常，但 Hy-MT2 预加载失败。";
        }
        else
        {
            StartupStatusText.Text = "Ollama 服务运行正常。";
        }
    }

    private void SaveAdvancedSettings_Click(object sender, RoutedEventArgs e)
    {
        var hotkeys = new[]
        {
            SelectionHotkeyTextBox.Text.Trim(),
            ScreenshotHotkeyTextBox.Text.Trim(),
            QuickInputHotkeyTextBox.Text.Trim()
        };
        if (hotkeys.Any(value => !HotkeyGesture.TryParse(value, out _)) ||
            hotkeys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3)
        {
            SettingsStatusText.Text = "快捷键格式无效或存在重复。";
            return;
        }
        var settings = _services.Settings;
        settings.Hotkeys.SelectionTranslation = hotkeys[0];
        settings.Hotkeys.ScreenshotTranslation = hotkeys[1];
        settings.Hotkeys.QuickInput = hotkeys[2];
        settings.SelectionToolbar.AutoTranslate =
            SelectionAutoTranslateCheckBox.IsChecked == true;
        if (AutoTranslateLimitComboBox.SelectedItem is LimitOption limit)
        {
            settings.SelectionToolbar.AutoTranslateDailyTokenLimit = limit.Tokens;
        }
        settings.SelectionToolbar.AutoTranslateIncludeLocalModelsInTokenLimit =
            AutoTranslateIncludeLocalTokenCheckBox.IsChecked == true;
        if (WorkspaceTokenLimitComboBox.SelectedItem is LimitOption workspaceLimit)
        {
            settings.WorkspaceDailyTokenLimit = workspaceLimit.Tokens;
        }
        settings.WorkspaceIncludeLocalModelsInTokenLimit =
            WorkspaceIncludeLocalTokenCheckBox.IsChecked == true;
        settings.History.Enabled = HistoryEnabledCheckBox.IsChecked == true;
        settings.ChatHistory.Enabled =
            ChatHistoryEnabledCheckBox.IsChecked == true;
        settings.Cache.Enabled = CacheEnabledCheckBox.IsChecked == true;
        settings.Cache.UseForRepeatedTranslations =
            CacheRepeatHitCheckBox.IsChecked == true;
        if (CacheLimitComboBox.SelectedItem is CacheLimitOption cacheLimit)
        {
            settings.Cache.MaximumEntries = cacheLimit.MaximumEntries;
        }
        if (CacheRetentionComboBox.SelectedItem is RetentionOption cacheRetention)
        {
            settings.Cache.RetentionDays = cacheRetention.Days;
        }
        if (ChatHistoryLimitComboBox.SelectedItem is HistoryLimitOption chatLimit)
        {
            settings.ChatHistory.MaximumConversations = chatLimit.MaximumItems;
        }
        if (ChatHistoryRetentionComboBox.SelectedItem is RetentionOption chatRetention)
        {
            settings.ChatHistory.RetentionDays = chatRetention.Days;
        }
        settings.Updates.ManifestUrl = UpdateManifestUrlTextBox.Text.Trim();
        settings.Updates.CheckOnStartup =
            UpdateCheckOnStartupCheckBox.IsChecked == true;
        _services.SaveSettings();
        _services.TranslationCache.ApplyPolicy();
        UpdateCacheStatistics();
        UpdateChatHistoryStatistics();
        LoadChatWorkspace();
        UpdateHotkeyText();
        if (System.Windows.Application.Current is App app)
        {
            var failures = app.RegisterHotkeys();
            app.ApplySelectionToolbarSetting();
            SettingsStatusText.Text = failures.Count == 0
                ? "高级设置已保存。"
                : string.Join("  ", failures);
        }
    }

    private void UpdateCacheStatistics()
    {
        var statistics = _services.TranslationCache.GetStatistics();
        CacheStatisticsText.Text =
            $"缓存统计：{statistics.EntryCount:N0} 条 · {FormatFileSize(statistics.FileBytes)}";
        CacheEntriesListBox.ItemsSource = _services.TranslationCache.GetEntries();
    }

    private void DeleteCacheEntry_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string key } ||
            string.IsNullOrWhiteSpace(key))
        {
            return;
        }
        if (!_services.TranslationCache.Delete(key))
        {
            SettingsStatusText.Text = "这条缓存已不存在。";
            UpdateCacheStatistics();
            return;
        }

        UpdateCacheStatistics();
        SettingsStatusText.Text = "已删除 1 条翻译缓存。";
    }

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        var url = UpdateManifestUrlTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(url))
        {
            UpdateStatusText.Text = "请先填写更新清单 URL。";
            return;
        }

        _services.Settings.Updates.ManifestUrl = url;
        _services.SaveSettings();
        UpdateStatusText.Text = "正在检查更新…";
        DownloadUpdateButton.Visibility = Visibility.Collapsed;
        OpenUpdateFolderButton.Visibility = Visibility.Collapsed;
        try
        {
            _availableUpdate = await _services.UpdateService.CheckAsync(
                url,
                CancellationToken.None);
            if (!_availableUpdate.UpdateAvailable)
            {
                UpdateStatusText.Text =
                    $"当前已是最新版本 {_availableUpdate.CurrentVersion.ToString(3)}。";
                return;
            }

            UpdateStatusText.Text =
                $"发现新版本 {_availableUpdate.LatestVersion.ToString(3)}。" +
                (string.IsNullOrWhiteSpace(_availableUpdate.ReleaseNotes)
                    ? string.Empty
                    : Environment.NewLine + _availableUpdate.ReleaseNotes);
            DownloadUpdateButton.Visibility = Visibility.Visible;
        }
        catch (Exception exception)
        {
            _availableUpdate = null;
            UpdateStatusText.Text = exception.Message;
        }
    }

    private async void DownloadUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_availableUpdate is null || !_availableUpdate.UpdateAvailable)
        {
            UpdateStatusText.Text = "请先检查更新。";
            return;
        }

        DownloadUpdateButton.IsEnabled = false;
        try
        {
            var progress = new Progress<double>(value =>
                UpdateStatusText.Text = $"正在下载更新：{value:N0}%");
            _downloadedUpdate = await _services.UpdateService.DownloadAsync(
                _availableUpdate,
                progress,
                CancellationToken.None);
            UpdateStatusText.Text =
                $"更新包已下载并通过 SHA256 校验。\n{_downloadedUpdate.FilePath}";
            OpenUpdateFolderButton.Visibility = Visibility.Visible;
            DownloadUpdateButton.Visibility = Visibility.Collapsed;
        }
        catch (Exception exception)
        {
            UpdateStatusText.Text = $"下载失败：{exception.Message}";
        }
        finally
        {
            DownloadUpdateButton.IsEnabled = true;
        }
    }

    private void OpenUpdateFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_downloadedUpdate is null)
        {
            return;
        }
        UpdateService.OpenDownloadDirectory(_downloadedUpdate);
    }

    private void UpdateChatHistoryStatistics()
    {
        _services.ChatHistoryStore.ApplyPolicy();
        var statistics = _services.ChatHistoryStore.GetStatistics();
        var size = FormatFileSize(statistics.FileBytes);
        ChatHistoryStatisticsText.Text = statistics.ConversationCount == 0
            ? $"聊天历史：0 个会话 · {size}"
            : $"聊天历史：{statistics.ConversationCount:N0} 个会话 · {size} · " +
              $"最近更新 {statistics.NewestUpdatedAt:yyyy-MM-dd HH:mm}";
    }

    private void ClearCache_Click(object sender, RoutedEventArgs e)
    {
        var statistics = _services.TranslationCache.GetStatistics();
        if (statistics.EntryCount == 0)
        {
            SettingsStatusText.Text = "当前没有可清理的翻译缓存。";
            return;
        }
        if (System.Windows.MessageBox.Show(
                $"确定清空 {statistics.EntryCount:N0} 条翻译缓存吗？历史记录不会受影响。",
                "清空翻译缓存",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }
        _services.TranslationCache.Clear();
        UpdateCacheStatistics();
        SettingsStatusText.Text = "翻译缓存已清空。";
        GlobalStatusText.Text = SettingsStatusText.Text;
    }

    private void HotkeyTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox textBox)
        {
            return;
        }

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.None)
        {
            return;
        }

        var displayText = HotkeyGesture.FromKeyboardEvent(e);
        if (HotkeyGesture.TryParse(displayText, out var gesture) && gesture is not null)
        {
            textBox.Text = gesture.DisplayText;
            textBox.CaretIndex = textBox.Text.Length;
            e.Handled = true;
        }
    }

    private static string FormatFileSize(long bytes)
    {
        if (bytes < 1_024)
        {
            return $"{bytes} B";
        }
        if (bytes < 1_024 * 1_024)
        {
            return $"{bytes / 1_024d:N1} KB";
        }
        return $"{bytes / 1_024d / 1_024d:N1} MB";
    }

    private static IReadOnlyList<ReasoningOption> CreateReasoningOptions()
    {
        return
        [
            new(ReasoningEfforts.Off, "关闭思考"),
            new(ReasoningEfforts.Low, "思考·低"),
            new(ReasoningEfforts.Medium, "思考·中"),
            new(ReasoningEfforts.High, "思考·高")
        ];
    }

    private static IReadOnlyList<WebAccessOption> CreateWebAccessOptions()
    {
        return
        [
            new(WebAccessModes.Off, "网页参考：关闭"),
            new(WebAccessModes.Auto, "网页参考：自动"),
            new(WebAccessModes.Always, "网页参考：必须")
        ];
    }

    private void OpenOfflinePacks_Click(object sender, RoutedEventArgs e)
    {
        new OfflinePacksWindow(_services, this).ShowDialog();
        LoadDictionaryStatus();
    }

    private void OpenDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        new DiagnosticsWindow(_services, this).ShowDialog();
    }

    private void OpenDataDirectory_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_services.Paths.RootDirectory);
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{_services.Paths.RootDirectory}\"",
            UseShellExecute = true
        });
    }

    private void SearchDictionary_Click(object sender, RoutedEventArgs e)
    {
        SearchDictionary();
    }

    private void DictionaryQuery_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SearchDictionary();
        }
    }

    private void SearchDictionary()
    {
        var word = DictionaryQueryTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(word))
        {
            return;
        }
        if (!_services.LocalDictionary.TryLookup(word, out var entry) || entry is null)
        {
            DictionaryResultPanel.Visibility = Visibility.Collapsed;
            DictionaryEmptyText.Visibility = Visibility.Visible;
            DictionaryEmptyText.Text = "离线词典没有找到该词。中文词请使用文字工作台解释。";
            return;
        }
        DictionaryResultPanel.Visibility = Visibility.Visible;
        DictionaryEmptyText.Visibility = Visibility.Collapsed;
        DictionaryWordText.Text = entry.Word;
        DictionaryPhoneticText.Text = string.IsNullOrWhiteSpace(entry.Phonetic)
            ? string.Empty
            : $"/{entry.Phonetic.Trim('/')}/";
        DictionaryPartOfSpeechText.Text = entry.PartOfSpeech;
        DictionaryTranslationText.Text = entry.Translation;
        DictionaryDefinitionText.Text = entry.Definition;
    }

    private void ExportHistory_Click(object sender, RoutedEventArgs e)
    {
        var items = _services.HistoryStore.Load();
        if (items.Count == 0)
        {
            HistoryStatusText.Text = "当前没有可导出的翻译历史。";
            return;
        }
        if (System.Windows.MessageBox.Show(
                "导出的 CSV 会包含明文原文和译文，是否继续？",
                "导出历史",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "CSV 文件|*.csv",
            FileName = $"YiDaZi-history-{DateTime.Now:yyyyMMdd-HHmm}.csv",
            AddExtension = true,
            DefaultExt = ".csv"
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }
        _services.HistoryStore.ExportCsv(dialog.FileName);
        GlobalStatusText.Text = $"已导出 {items.Count} 条历史。";
    }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        if (_services.HistoryStore.Load().Count == 0)
        {
            HistoryStatusText.Text = "当前没有可清空的翻译历史。";
            return;
        }
        if (System.Windows.MessageBox.Show(
                "确定清空全部本地翻译历史吗？",
                "清空历史",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }
        _services.HistoryStore.Clear();
        LoadHistory();
    }

    private void DeleteHistoryItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: Guid id })
        {
            return;
        }
        if (System.Windows.MessageBox.Show(
                "确定删除这条翻译历史吗？",
                "删除单条历史",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        if (_services.HistoryStore.Delete(id))
        {
            LoadHistory();
            HistoryStatusText.Text = "已删除 1 条翻译历史。";
        }
    }

    private void PasteInput_Click(object sender, RoutedEventArgs e)
    {
        if (System.Windows.Clipboard.ContainsText())
        {
            SourceTextBox.Text = System.Windows.Clipboard.GetText();
        }
    }

    private async void TranslateFile_Click(object sender, RoutedEventArgs e)
    {
        if (_workspaceTaskBusy)
        {
            GlobalStatusText.Text = "当前文字任务尚未完成，请稍后。";
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择要翻译的文件",
            Filter =
                "支持的文件|*.txt;*.md;*.markdown;*.json;*.csv;*.log;*.xml;*.yaml;*.yml;" +
                "*.html;*.htm;*.srt;*.vtt;*.docx;*.cs;*.py;*.js;*.ts;*.css;*.sql|" +
                "Word 文档|*.docx|所有文件|*.*",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var document = DocumentTextExtractionService.Read(dialog.FileName);
            SourceTextBox.Text = document.Text;
            SourceFileText.Text =
                $"{document.FileName} · {document.CharacterCount:N0} 字符";
            SourceFileText.Visibility = Visibility.Visible;
            GlobalStatusText.Text = $"已读取文件 {document.FileName}，开始翻译。";
            await RunWorkspaceTaskAsync(TextProcessingMode.Translate);
        }
        catch (Exception exception)
        {
            SourceFileText.Visibility = Visibility.Collapsed;
            GlobalStatusText.Text = exception.Message;
            GlobalStatusText.Foreground = (Brush)FindResource("DangerBrush");
        }
    }

    private void ClearInput_Click(object sender, RoutedEventArgs e)
    {
        SourceTextBox.Clear();
        WorkspaceResultTextBox.Clear();
        WorkspaceProviderText.Text = string.Empty;
        SourceFileText.Visibility = Visibility.Collapsed;
        WorkspaceChatMessagesPanel.Children.Clear();
        _workspaceChatConversation = null;
        ShowWorkspaceResult();
    }

    private void SourceTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        SourceCharacterCountText.Text = $"{SourceTextBox.Text.Length:N0} 字符";
        if (string.IsNullOrWhiteSpace(SourceTextBox.Text))
        {
            SourceFileText.Visibility = Visibility.Collapsed;
        }
    }

    private void QuickTask_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string modeText } &&
            Enum.TryParse<TextProcessingMode>(modeText, ignoreCase: true, out var mode))
        {
            _ = RunWorkspaceTaskAsync(mode);
        }
    }

    private async Task RunWorkspaceTaskAsync(
        TextProcessingMode mode,
        bool bypassCache = false)
    {
        if (_workspaceTaskBusy)
        {
            GlobalStatusText.Text = "当前文字任务尚未完成，请等待后再执行其他任务。";
            return;
        }
        var text = SourceTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            GlobalStatusText.Text = "请先输入或粘贴内容。";
            return;
        }
        ApplyPendingWorkspaceWebAccessMode(mode);
        var resolvedRoute = UnifiedModelRouteResolver.Resolve(_services.Settings, mode);
        if (resolvedRoute is null)
        {
            GlobalStatusText.Text =
                $"“{TextTaskCatalog.GetTaskName(mode)}”没有可用的已配置模型，请先检查“模型与任务”。";
            return;
        }
        var extraRequestTokens =
            mode != TextProcessingMode.Translate &&
            WebAccessModes.IsEnabled(resolvedRoute.Route?.WebAccessMode)
                ? WebRetrievalService.EstimateMaximumContextTokens(
                    resolvedRoute.Model.ContextTokens)
                : 0;
        var enforceTokenLimit =
            !ModelDisplayCatalog.IsLocalRoute(resolvedRoute) ||
            _services.Settings.WorkspaceIncludeLocalModelsInTokenLimit;
        TokenBudgetReservation? workspaceTokenReservation = null;
        if (enforceTokenLimit &&
            !_services.TokenUsageStore.TryReserve(
                TokenUsageScope.Workspace,
                DailyTokenUsageStore.EstimateRequestTokens(text, extraRequestTokens),
                _services.Settings.WorkspaceDailyTokenLimit,
                out workspaceTokenReservation))
        {
            GlobalStatusText.Text = "今日文字工作台 Token 额度已用完，可在“高级设置与诊断”中调整。";
            UpdateWorkspaceTokenUsageHint();
            return;
        }
        _workspaceTaskBusy = true;
        UpdateWorkspaceTaskButtons();
        _workspaceMode = mode;
        UpdateWorkspaceTaskButtons();
        UpdateWorkspacePromptOptions(mode);
        UpdateWorkspaceModelDisplay();
        var prompt = WorkspacePromptComboBox.SelectedItem as PromptPreset;
        var tone = (WorkspaceToneComboBox.SelectedItem as ToneOption)?.Code ?? "neutral";
        var selectedTarget = (WorkspaceTargetLanguageComboBox.SelectedItem as LanguageOption)?.Code
                             ?? LanguageCatalog.Auto;
        var routeOutput = UnifiedModelRouteResolver.Resolve(
            _services.Settings,
            mode)?.Route?.OutputLanguage;
        var target = string.Equals(
                selectedTarget,
                LanguageCatalog.Auto,
                StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(routeOutput)
                ? routeOutput
                : selectedTarget;
        GlobalStatusText.Text = $"正在{TextTaskCatalog.GetTaskName(mode)}…";
        try
        {
            var result = await ((App)System.Windows.Application.Current)
                .TranslateAndRecordAsync(
                    new TranslationRequest(
                        text,
                        LanguageCatalog.Auto,
                        target,
                        UseAi: false,
                        Mode: mode,
                        Tone: tone,
                        BypassCache: bypassCache,
                        PromptPresetId: prompt?.Id,
                        UserQuestion: mode == TextProcessingMode.Answer
                            ? AnswerTaskPolicy.BuildQuestion(text)
                            : null),
                    CancellationToken.None);
            if (workspaceTokenReservation is not null)
            {
                if (result.FromCache)
                {
                    _services.TokenUsageStore.Refund(workspaceTokenReservation);
                }
                else
                {
                    _services.TokenUsageStore.Complete(
                        workspaceTokenReservation,
                        DailyTokenUsageStore.EstimateCompletedTokens(text, result.Text) +
                        result.WebContextTokens);
                }
                workspaceTokenReservation = null;
            }
            _lastWorkspaceProvider = result.Provider;
            WorkspaceResultTextBox.Text = result.Text;
            WorkspaceProviderText.Text = result.Provider;
            WorkspaceResultTitleText.Text = mode switch
            {
                TextProcessingMode.Translate => "翻译结果",
                TextProcessingMode.Explain => "解释结果",
                TextProcessingMode.Meaning => "含义解读",
                TextProcessingMode.Summarize => "总结结果",
                TextProcessingMode.Answer => "问答结果",
                TextProcessingMode.Polish => "润色结果",
                TextProcessingMode.Rewrite => "改写结果",
                TextProcessingMode.Expand => "扩写结果",
                _ => "处理结果"
            };
            _workspaceChatConversation = null;
            ShowWorkspaceResult();
            GlobalStatusText.Text =
                $"{TextTaskCatalog.GetTaskName(mode)}完成 · {result.Provider}";
        }
        catch (Exception exception)
        {
            _services.TokenUsageStore.Refund(workspaceTokenReservation);
            workspaceTokenReservation = null;
            WorkspaceResultTextBox.Text = exception.Message;
            WorkspaceProviderText.Text = string.Empty;
            ShowWorkspaceResult();
            GlobalStatusText.Text = exception.Message;
            GlobalStatusText.Foreground = (Brush)FindResource("DangerBrush");
        }
        finally
        {
            _services.TokenUsageStore.Refund(workspaceTokenReservation);
            _workspaceTaskBusy = false;
            UpdateWorkspaceTaskButtons();
            UpdateWorkspaceTokenUsageHint();
        }
    }

    private void ApplyPendingWorkspaceWebAccessMode(TextProcessingMode mode)
    {
        if (_workspaceMode != TextProcessingMode.Translate ||
            mode == TextProcessingMode.Translate ||
            !_hasPendingWorkspaceWebAccessSelection)
        {
            return;
        }

        var targetRoute = UnifiedModelRouteResolver.Resolve(
            _services.Settings,
            mode)?.Route;
        if (targetRoute is not null)
        {
            targetRoute.WebAccessMode = WebAccessModes.Normalize(
                _pendingWorkspaceWebAccessMode);
            targetRoute.WebAccessEnabled =
                WebAccessModes.IsEnabled(targetRoute.WebAccessMode);
            _services.SaveSettings();
        }
        _hasPendingWorkspaceWebAccessSelection = false;
    }

    private void UpdateWorkspaceTaskButtons()
    {
        var buttons = new[]
        {
            (TranslateTaskButton, TextProcessingMode.Translate),
            (ExplainTaskButton, TextProcessingMode.Explain),
            (SummarizeTaskButton, TextProcessingMode.Summarize),
            (AnswerTaskButton, TextProcessingMode.Answer),
            (PolishTaskButton, TextProcessingMode.Polish),
            (RewriteTaskButton, TextProcessingMode.Rewrite),
            (ExpandTaskButton, TextProcessingMode.Expand)
        };
        foreach (var (button, mode) in buttons)
        {
            var route = UnifiedModelRouteResolver.Resolve(_services.Settings, mode);
            var available = route is not null && route.Service.IsConfigured;
            var selected = mode == _workspaceMode;
            button.Background = selected
                ? (Brush)FindResource("AccentBrush")
                : Brushes.White;
            button.Foreground = selected
                ? Brushes.White
                : (Brush)FindResource("AccentBrush");
            button.IsEnabled = available && !_workspaceTaskBusy;
            button.ToolTip = available
                ? _workspaceTaskBusy
                    ? "当前任务执行中"
                    : $"使用 {route!.Model.DisplayName}"
                : $"“{TextTaskCatalog.GetTaskName(mode)}”没有可用的已配置模型";
        }
        var chatAvailable = UnifiedModelRouteResolver.Resolve(
            _services.Settings,
            TextProcessingMode.Chat) is not null;
        var translationAvailable = UnifiedModelRouteResolver.Resolve(
            _services.Settings,
            TextProcessingMode.Translate) is not null;
        TranslateFileButton.IsEnabled = translationAvailable && !_workspaceTaskBusy;
        WorkspaceChatSendButton.IsEnabled = chatAvailable;
        WorkspaceChatInputTextBox.IsEnabled = chatAvailable;
    }

    private void WorkspacePrompt_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // The selected prompt is applied on the next task execution.
    }

    private void WorkspaceWebAccessMode_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (_updatingWorkspace ||
            WorkspaceWebAccessModeComboBox.SelectedItem is not WebAccessOption option)
        {
            return;
        }
        if (_workspaceMode == TextProcessingMode.Translate)
        {
            _pendingWorkspaceWebAccessMode = WebAccessModes.Normalize(option.Code);
            _hasPendingWorkspaceWebAccessSelection = true;
            GlobalStatusText.Text = WebAccessModes.IsEnabled(
                _pendingWorkspaceWebAccessMode)
                ? "网页参考已设为下一项解释、总结或问答任务的模式；翻译本身不使用网页。"
                : "网页参考已关闭。";
            return;
        }
        var route = UnifiedModelRouteResolver.Resolve(
            _services.Settings,
            _workspaceMode)?.Route;
        if (route is null)
        {
            return;
        }
        route.WebAccessMode = _workspaceMode != TextProcessingMode.Translate
            ? WebAccessModes.Normalize(option.Code)
            : WebAccessModes.Off;
        route.WebAccessEnabled = WebAccessModes.IsEnabled(route.WebAccessMode);
        _services.SaveSettings();
        GlobalStatusText.Text = route.WebAccessMode switch
        {
            WebAccessModes.Auto =>
                $"“{TextTaskCatalog.GetTaskName(_workspaceMode)}”会按问题自动决定是否检索网页。",
            WebAccessModes.Always =>
                $"“{TextTaskCatalog.GetTaskName(_workspaceMode)}”每次都会检索网页。",
            _ => $"“{TextTaskCatalog.GetTaskName(_workspaceMode)}”网页参考已关闭。"
        };
    }

    private void WorkspaceReasoning_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (_updatingWorkspace ||
            WorkspaceReasoningComboBox.SelectedItem is not ReasoningOption option)
        {
            return;
        }
        var resolvedRoute = UnifiedModelRouteResolver.Resolve(
            _services.Settings,
            _workspaceMode);
        if (resolvedRoute?.Route is null)
        {
            return;
        }
        resolvedRoute.Route.ReasoningEffort = ReasoningEfforts.ResolveForModel(
            resolvedRoute.Model,
            option.Code);
        _services.SaveSettings();
    }

    private void WorkspaceTargetLanguage_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (_updatingWorkspace ||
            WorkspaceTargetLanguageComboBox.SelectedItem is not LanguageOption language)
        {
            return;
        }
        _services.Settings.DefaultTargetLanguage = language.Code;
        _services.SaveSettings();
    }

    private void WorkspaceTone_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingWorkspace ||
            WorkspaceToneComboBox.SelectedItem is not ToneOption tone)
        {
            return;
        }
        _services.Settings.DefaultTone = tone.Code;
        foreach (var route in _services.Settings.ApiConfiguration.TaskRoutes)
        {
            route.Tone = tone.Code;
        }
        _services.SaveSettings();
    }

    private void CopyWorkspaceResult_Click(object sender, RoutedEventArgs e)
    {
        var text = WorkspaceChatView.Visibility == Visibility.Visible
            ? string.Join(
                Environment.NewLine,
                _workspaceChatConversation?.Messages.Select(message =>
                    $"{message.Role}: {message.Content}") ?? [])
            : WorkspaceResultTextBox.Text;
        if (!string.IsNullOrWhiteSpace(text))
        {
            System.Windows.Clipboard.SetText(text);
            GlobalStatusText.Text = "结果已复制。";
        }
    }

    private async void RegenerateWorkspaceResult_Click(object sender, RoutedEventArgs e)
    {
        if (WorkspaceChatView.Visibility == Visibility.Visible)
        {
            ShowWorkspaceResult();
        }
        await RunWorkspaceTaskAsync(_workspaceMode, bypassCache: true);
    }

    private void WorkspaceChatInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = SendWorkspaceChatAsync();
        }
    }

    private void WorkspaceChatSend_Click(object sender, RoutedEventArgs e)
    {
        if (_workspaceChatCancellation is not null)
        {
            _workspaceChatCancellation.Cancel();
            return;
        }
        _ = SendWorkspaceChatAsync();
    }

    private async Task SendWorkspaceChatAsync()
    {
        var question = _workspaceChatPlaceholderActive
            ? string.Empty
            : WorkspaceChatInputTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(question))
        {
            WorkspaceChatInputTextBox.Focus();
            return;
        }
        var chatContext =
            SourceTextBox.Text.Trim() +
            Environment.NewLine +
            "CURRENT_RESULT:" +
            Environment.NewLine +
            WorkspaceResultTextBox.Text.Trim();
        var chatRoute = UnifiedModelRouteResolver.Resolve(
            _services.Settings,
            TextProcessingMode.Chat);
        var chatWebMode = chatRoute?.Route?.WebAccessMode;
        var extraChatTokens = WebAccessModes.IsEnabled(chatWebMode)
            ? WebRetrievalService.EstimateMaximumContextTokens(
                chatRoute?.Model.ContextTokens ?? 4_096)
            : 0;
        var budgetSource = string.Join(
            Environment.NewLine,
            _workspaceChatConversation?.Messages.Select(message => message.Content) ?? []);
        budgetSource += Environment.NewLine + chatContext + Environment.NewLine + question;
        var enforceChatTokenLimit =
            (chatRoute is not null && !ModelDisplayCatalog.IsLocalRoute(chatRoute)) ||
            _services.Settings.WorkspaceIncludeLocalModelsInTokenLimit;
        TokenBudgetReservation? chatTokenReservation = null;
        if (enforceChatTokenLimit &&
            !_services.TokenUsageStore.TryReserve(
                TokenUsageScope.Workspace,
                DailyTokenUsageStore.EstimateRequestTokens(
                    budgetSource,
                    extraChatTokens),
                _services.Settings.WorkspaceDailyTokenLimit,
                out chatTokenReservation))
        {
            GlobalStatusText.Text = "今日文字工作台 Token 额度已用完，可在“高级设置与诊断”中调整。";
            UpdateWorkspaceTokenUsageHint();
            return;
        }
        _workspaceChatConversation ??= _services.ChatService.CreateConversation(
            contextText: chatContext);
        ShowWorkspaceChat();
        var userBubble = AppendWorkspaceBubble("user", question);
        var assistantBubble = AppendWorkspaceBubble("assistant", string.Empty);
        WorkspaceChatInputTextBox.Clear();
        WorkspaceChatInputTextBox.Foreground = (Brush)FindResource("TextPrimaryBrush");
        _workspaceChatPlaceholderActive = false;
        WorkspaceChatInputTextBox.IsEnabled = false;
        WorkspaceChatSendButton.Content = "停止";
        _workspaceChatCancellation = new CancellationTokenSource();
        WorkspaceChatProgressBar.Visibility = Visibility.Visible;
        try
        {
            var result = await _services.ChatService.SendStreamingAsync(
                _workspaceChatConversation,
                question,
                chunk =>
                {
                    assistantBubble.Text += chunk;
                    WorkspaceChatScrollViewer.ScrollToEnd();
                },
                _workspaceChatCancellation.Token);
            if (chatTokenReservation is not null)
            {
                _services.TokenUsageStore.Complete(
                    chatTokenReservation,
                    DailyTokenUsageStore.EstimateCompletedTokens(
                        budgetSource,
                        result.Message.Content) +
                    _workspaceChatConversation.LastWebContextTokens);
                chatTokenReservation = null;
            }
            GlobalStatusText.Text = result.Cancelled
                ? "聊天已停止。"
                : "聊天回复完成。";
        }
        catch (OperationCanceledException)
        {
            _services.TokenUsageStore.Refund(chatTokenReservation);
            chatTokenReservation = null;
            if (string.IsNullOrWhiteSpace(assistantBubble.Text))
            {
                assistantBubble.Text = "已停止生成。";
            }
        }
        catch (Exception exception)
        {
            if (chatTokenReservation is not null &&
                !string.IsNullOrWhiteSpace(assistantBubble.Text))
            {
                _services.TokenUsageStore.Complete(
                    chatTokenReservation,
                    DailyTokenUsageStore.EstimateCompletedTokens(
                        budgetSource,
                        assistantBubble.Text) +
                    _workspaceChatConversation.LastWebContextTokens);
            }
            else
            {
                _services.TokenUsageStore.Refund(chatTokenReservation);
            }
            chatTokenReservation = null;
            assistantBubble.Text = string.IsNullOrWhiteSpace(assistantBubble.Text)
                ? exception.Message
                : assistantBubble.Text +
                  Environment.NewLine +
                  Environment.NewLine +
                  $"[连接中断] {exception.Message}";
            GlobalStatusText.Text = exception.Message;
        }
        finally
        {
            _services.TokenUsageStore.Refund(chatTokenReservation);
            _workspaceChatCancellation?.Dispose();
            _workspaceChatCancellation = null;
            WorkspaceChatProgressBar.Visibility = Visibility.Collapsed;
            WorkspaceChatInputTextBox.IsEnabled = true;
            WorkspaceChatSendButton.Content = "发送";
            WorkspaceChatInputTextBox.Focus();
            UpdateWorkspaceTokenUsageHint();
        }
    }

    private void ShowWorkspaceResult()
    {
        WorkspaceChatView.Visibility = Visibility.Collapsed;
        WorkspaceResultTextBox.Visibility = Visibility.Visible;
        WorkspaceEmptyState.Visibility = string.IsNullOrWhiteSpace(
            WorkspaceResultTextBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
        BackToWorkspaceResultButton.Visibility = Visibility.Collapsed;
    }

    private void ShowWorkspaceChat()
    {
        WorkspaceResultTextBox.Visibility = Visibility.Collapsed;
        WorkspaceEmptyState.Visibility = Visibility.Collapsed;
        WorkspaceChatView.Visibility = Visibility.Visible;
        WorkspaceChatContextText.Text =
            "已带入左侧原文和当前结果，可以继续追问。";
        BackToWorkspaceResultButton.Visibility = Visibility.Visible;
    }

    private void BackToWorkspaceResult_Click(object sender, RoutedEventArgs e)
    {
        ShowWorkspaceResult();
    }

    private TextBlock AppendWorkspaceBubble(string role, string content)
    {
        var isUser = string.Equals(role, "user", StringComparison.OrdinalIgnoreCase);
        var bubble = new Border
        {
            MaxWidth = 420,
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 4, 0, 4),
            HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Background = isUser
                ? (Brush)FindResource("AccentBrush")
                : new SolidColorBrush(Color.FromRgb(246, 248, 251)),
            BorderBrush = isUser
                ? (Brush)FindResource("AccentBrush")
                : (Brush)FindResource("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9)
        };
        var text = new TextBlock
        {
            Text = content,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 11,
            LineHeight = 19,
            Foreground = isUser
                ? Brushes.White
                : (Brush)FindResource("TextPrimaryBrush")
        };
        bubble.Child = text;
        WorkspaceChatMessagesPanel.Children.Add(bubble);
        Dispatcher.BeginInvoke(
            new Action(() => WorkspaceChatScrollViewer.ScrollToEnd()),
            DispatcherPriority.Background);
        return text;
    }

    private void NewChat_Click(object sender, RoutedEventArgs e)
    {
        if (_chatCancellation is not null)
        {
            GlobalStatusText.Text = "请先停止当前生成。";
            return;
        }
        var model = ChatModelComboBox.SelectedItem as ModelProfile;
        var prompt = ChatPromptComboBox.SelectedItem as PromptPreset;
        _activeChatConversation = _services.ChatService.CreateConversation(
            model?.Id,
            prompt?.Id);
        ApplyPendingChatWebAccessMode(_activeChatConversation);
        ChatConversationListBox.SelectedItem = null;
        RenderChatConversation();
        ChatInputTextBox.Focus();
    }

    private void RenameChat_Click(object sender, RoutedEventArgs e)
    {
        _activeChatConversation ??= _services.ChatService.CreateConversation(
            (ChatModelComboBox.SelectedItem as ModelProfile)?.Id,
            (ChatPromptComboBox.SelectedItem as PromptPreset)?.Id);
        ChatTitleEditTextBox.Text = _activeChatConversation.Title;
        ChatTitleText.Visibility = Visibility.Collapsed;
        RenameChatButton.Visibility = Visibility.Collapsed;
        ChatTitleEditTextBox.Visibility = Visibility.Visible;
        SaveChatTitleButton.Visibility = Visibility.Visible;
        CancelChatTitleButton.Visibility = Visibility.Visible;
        ChatTitleEditTextBox.Focus();
        ChatTitleEditTextBox.SelectAll();
    }

    private void SaveChatTitle_Click(object sender, RoutedEventArgs e)
    {
        SaveChatTitle();
    }

    private void CancelChatTitle_Click(object sender, RoutedEventArgs e)
    {
        HideChatTitleEditor();
        ChatTitleText.Text =
            _activeChatConversation?.Title ?? ChatTitleGenerator.NewConversationTitle;
    }

    private void ChatTitleEdit_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            SaveChatTitle();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            HideChatTitleEditor();
            ChatTitleText.Text =
                _activeChatConversation?.Title ?? ChatTitleGenerator.NewConversationTitle;
        }
    }

    private void SaveChatTitle()
    {
        if (_activeChatConversation is null)
        {
            HideChatTitleEditor();
            return;
        }

        var title = ChatTitleEditTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            GlobalStatusText.Text = "对话名称不能为空。";
            ChatTitleEditTextBox.Focus();
            return;
        }

        _activeChatConversation.Title = title;
        if (_activeChatConversation.Messages.Count > 0)
        {
            _services.ChatService.Save(_activeChatConversation);
        }
        HideChatTitleEditor();
        RefreshChatConversationList();
        ChatTitleText.Text = title;
        GlobalStatusText.Text = "对话名称已保存。";
    }

    private void HideChatTitleEditor()
    {
        ChatTitleEditTextBox.Visibility = Visibility.Collapsed;
        ChatTitleText.Visibility = Visibility.Visible;
        RenameChatButton.Visibility = Visibility.Visible;
        SaveChatTitleButton.Visibility = Visibility.Collapsed;
        CancelChatTitleButton.Visibility = Visibility.Collapsed;
    }

    private void DeleteChat_Click(object sender, RoutedEventArgs e)
    {
        if (_chatCancellation is not null)
        {
            GlobalStatusText.Text = "请先停止当前生成。";
            return;
        }
        if (_activeChatConversation is null)
        {
            GlobalStatusText.Text = "当前没有选中的对话。";
            return;
        }
        if (System.Windows.MessageBox.Show(
                $"确定删除对话“{_activeChatConversation.Title}”吗？",
                "删除对话",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }
        _services.ChatService.Delete(_activeChatConversation.Id);
        _activeChatConversation = null;
        LoadChatWorkspace();
    }

    private void ClearChatHistory_Click(object sender, RoutedEventArgs e)
    {
        if (_chatCancellation is not null)
        {
            GlobalStatusText.Text = "请先停止当前生成。";
            return;
        }
        var conversations = _services.ChatService.LoadConversations();
        if (conversations.Count == 0)
        {
            GlobalStatusText.Text = "当前没有可清空的对话历史。";
            return;
        }
        if (System.Windows.MessageBox.Show(
                $"确定清空全部 {conversations.Count:N0} 个对话吗？此操作不可恢复。",
                "清空全部对话",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }
        _services.ChatService.Clear();
        _activeChatConversation = null;
        LoadChatWorkspace();
        UpdateChatHistoryStatistics();
        GlobalStatusText.Text = "全部对话历史已清空。";
    }

    private void ChatSearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyChatSearch();
    }

    private void ApplyChatSearch()
    {
        if (ChatConversationListBox is null)
        {
            return;
        }
        var keyword = ChatSearchTextBox?.Text.Trim() ?? string.Empty;
        ChatConversationListBox.ItemsSource = string.IsNullOrWhiteSpace(keyword)
            ? _chatConversations
            : _chatConversations.Where(conversation =>
                conversation.Title.Contains(keyword, StringComparison.CurrentCultureIgnoreCase) ||
                conversation.Messages.Any(message =>
                    message.Content.Contains(
                        keyword,
                        StringComparison.CurrentCultureIgnoreCase)))
                .ToList();
    }

    private void ChatConversation_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        HideChatTitleEditor();
        if (_updatingChatSelectors ||
            ChatConversationListBox.SelectedItem is not ChatConversation conversation)
        {
            return;
        }
        _activeChatConversation = conversation;
        _updatingChatSelectors = true;
        try
        {
            ChatModelComboBox.SelectedItem = ChatModelComboBox.Items
                .OfType<ModelProfile>()
                .FirstOrDefault(model => string.Equals(
                    model.Id,
                    conversation.ModelProfileId,
                    StringComparison.Ordinal));
            ChatPromptComboBox.SelectedItem = ChatPromptComboBox.Items
                .OfType<PromptPreset>()
                .FirstOrDefault(preset => string.Equals(
                    preset.Id,
                    conversation.PromptPresetId,
                    StringComparison.Ordinal));
        }
        finally
        {
            _updatingChatSelectors = false;
        }
        RenderChatConversation();
    }

    private void ChatModel_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateChatSendAvailability();
        UpdateChatReasoningAvailability(
            ChatModelComboBox.SelectedItem as ModelProfile);
        if (_updatingChatSelectors ||
            _activeChatConversation is null ||
            ChatModelComboBox.SelectedItem is not ModelProfile model)
        {
            return;
        }
        _activeChatConversation.ModelProfileId = model.Id;
    }

    private void UpdateChatReasoningAvailability(ModelProfile? model)
    {
        var available = ReasoningEfforts.IsAvailable(model);
        ChatReasoningComboBox.IsEnabled = available;
        ChatReasoningComboBox.ToolTip = available
            ? "关闭思考可降低普通聊天的延迟和输出波动。"
            : "当前模型未启用思考能力，或已在模型设置中默认关闭思考。";
        if (!available &&
            ChatReasoningComboBox.SelectedItem is ReasoningOption current &&
            current.Code != ReasoningEfforts.Off)
        {
            ChatReasoningComboBox.SelectedItem =
                ChatReasoningComboBox.Items.OfType<ReasoningOption>()
                    .First(option => option.Code == ReasoningEfforts.Off);
        }
    }

    private void ChatWebAccessMode_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (_updatingChatSelectors ||
            ChatWebAccessModeComboBox.SelectedItem is not WebAccessOption option)
        {
            return;
        }
        var mode = WebAccessModes.Normalize(option.Code);
        _pendingChatWebAccessMode = mode;
        if (_activeChatConversation is not null)
        {
            _activeChatConversation.WebAccessMode = mode;
            _activeChatConversation.WebAccessEnabled =
                WebAccessModes.IsEnabled(mode);
            if (_activeChatConversation.Messages.Count > 0)
            {
                _services.ChatService.Save(_activeChatConversation);
            }
        }
        GlobalStatusText.Text = mode switch
        {
            WebAccessModes.Auto => "当前对话会按问题自动判断是否检索网页。",
            WebAccessModes.Always => "当前对话每次提问都会检索网页。",
            _ => "当前对话的网页参考已关闭。"
        };
    }

    private void ApplyPendingChatWebAccessMode(ChatConversation conversation)
    {
        var mode =
            (ChatWebAccessModeComboBox.SelectedItem as WebAccessOption)?.Code
            ?? _pendingChatWebAccessMode;
        conversation.WebAccessMode = WebAccessModes.Normalize(mode);
        conversation.WebAccessEnabled =
            WebAccessModes.IsEnabled(conversation.WebAccessMode);
    }

    private void ChatReasoning_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (_updatingChatSelectors ||
            ChatReasoningComboBox.SelectedItem is not ReasoningOption option)
        {
            return;
        }
        var route = UnifiedModelRouteResolver.Resolve(
            _services.Settings,
            TextProcessingMode.Chat)?.Route;
        if (route is not null)
        {
            route.ReasoningEffort = ReasoningEfforts.ResolveForModel(
                ChatModelComboBox.SelectedItem as ModelProfile,
                option.Code);
        }
        if (_activeChatConversation is not null)
        {
            _activeChatConversation.ReasoningEffort =
                ReasoningEfforts.ResolveForModel(
                    ChatModelComboBox.SelectedItem as ModelProfile,
                    option.Code);
            if (_activeChatConversation.Messages.Count > 0)
            {
                _services.ChatService.Save(_activeChatConversation);
            }
        }
        _services.SaveSettings();
    }

    private void UpdateChatSendAvailability()
    {
        if (_chatCancellation is not null)
        {
            ChatSendButton.IsEnabled = true;
            return;
        }

        var model = ChatModelComboBox.SelectedItem as ModelProfile;
        var available = model is not null &&
                        _services.Settings.ApiConfiguration.Services.Any(service =>
                            service.IsEnabled &&
                            service.IsConfigured &&
                            string.Equals(
                                service.Id,
                                model.ServiceId,
                                StringComparison.Ordinal));
        ChatSendButton.IsEnabled = available;
        ChatInputTextBox.IsEnabled = available;
        ChatInputTextBox.ToolTip = available
            ? string.Empty
            : "当前没有已配置的聊天模型";
    }

    private void ChatPrompt_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingChatSelectors ||
            _activeChatConversation is null ||
            ChatPromptComboBox.SelectedItem is not PromptPreset prompt)
        {
            return;
        }
        _activeChatConversation.PromptPresetId = prompt.Id;
    }

    private void RenderChatConversation()
    {
        HideChatTitleEditor();
        ChatMessagesPanel.Children.Clear();
        if (_activeChatConversation is null)
        {
            ChatTitleText.Text = ChatTitleGenerator.NewConversationTitle;
            ChatContextPanel.Visibility = Visibility.Collapsed;
            ChatMessagesPanel.Children.Add(new TextBlock
            {
                Text = "选择模型和提示词方案，然后输入问题。",
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 40, 0, 0),
                Style = (Style)FindResource("MutedTextStyle")
            });
            return;
        }
        ChatTitleText.Text = _activeChatConversation.Title;
        ChatContextPanel.Visibility = string.IsNullOrWhiteSpace(
            _activeChatConversation.ContextText)
            ? Visibility.Collapsed
            : Visibility.Visible;
        ChatContextText.Text = _activeChatConversation.ContextText;
        foreach (var message in _activeChatConversation.Messages)
        {
            AppendChatBubble(message.Role, message.Content);
        }
        Dispatcher.BeginInvoke(
            new Action(() => ChatMessagesScrollViewer.ScrollToEnd()),
            DispatcherPriority.Background);
    }

    private void ChatInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            _ = SendChatAsync();
        }
    }

    private void ChatSend_Click(object sender, RoutedEventArgs e)
    {
        if (_chatCancellation is not null)
        {
            _chatCancellation.Cancel();
            return;
        }
        _ = SendChatAsync();
    }

    private async Task SendChatAsync()
    {
        var text = _chatInputPlaceholderActive
            ? string.Empty
            : ChatInputTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            ChatInputTextBox.Focus();
            return;
        }
        if (_activeChatConversation is null)
        {
            var model = ChatModelComboBox.SelectedItem as ModelProfile;
            var prompt = ChatPromptComboBox.SelectedItem as PromptPreset;
            _activeChatConversation = _services.ChatService.CreateConversation(
                model?.Id,
                prompt?.Id);
            ApplyPendingChatWebAccessMode(_activeChatConversation);
        }
        _activeChatConversation.ModelProfileId =
            (ChatModelComboBox.SelectedItem as ModelProfile)?.Id ?? string.Empty;
        _activeChatConversation.PromptPresetId =
            (ChatPromptComboBox.SelectedItem as PromptPreset)?.Id ?? string.Empty;
        AppendChatBubble("user", text);
        var assistant = AppendChatBubble("assistant", string.Empty);
        ChatInputTextBox.Clear();
        ChatInputTextBox.IsEnabled = false;
        SetChatInteractionBusy(isBusy: true);
        ChatInputTextBox.Foreground = (Brush)FindResource("TextPrimaryBrush");
        _chatInputPlaceholderActive = false;
        ChatSendButton.Content = "停止";
        _chatCancellation = new CancellationTokenSource();
        ChatProgressBar.Visibility = Visibility.Visible;
        try
        {
            var result = await _services.ChatService.SendStreamingAsync(
                _activeChatConversation,
                text,
                chunk =>
                {
                    assistant.Text += chunk;
                    ChatMessagesScrollViewer.ScrollToEnd();
                },
                _chatCancellation.Token);
            ChatTitleText.Text = _activeChatConversation.Title;
            GlobalStatusText.Text = result.Cancelled ? "已停止生成。" : "聊天回复完成。";
        }
        catch (OperationCanceledException)
        {
            if (string.IsNullOrWhiteSpace(assistant.Text))
            {
                assistant.Text = "已停止生成。";
            }
        }
        catch (Exception exception)
        {
            assistant.Text = string.IsNullOrWhiteSpace(assistant.Text)
                ? exception.Message
                : assistant.Text +
                  Environment.NewLine +
                  Environment.NewLine +
                  $"[连接中断] {exception.Message}";
            GlobalStatusText.Text = exception.Message;
        }
        finally
        {
            _chatCancellation?.Dispose();
            _chatCancellation = null;
            ChatSendButton.Content = "发送";
            ChatProgressBar.Visibility = Visibility.Collapsed;
            SetChatInteractionBusy(isBusy: false);
            UpdateChatSendAvailability();
            RefreshChatConversationList();
            ChatInputTextBox.Focus();
        }
    }

    private void RefreshChatConversationList()
    {
        _chatConversations = _services.ChatService.LoadConversations().ToList();
        ApplyChatSearch();
        ChatConversationListBox.SelectedItem = _chatConversations.FirstOrDefault(conversation =>
            string.Equals(
                conversation.Id,
                _activeChatConversation?.Id,
                StringComparison.Ordinal));
        ChatTitleText.Text = _activeChatConversation?.Title ?? ChatTitleGenerator.NewConversationTitle;
    }

    private void SetChatInteractionBusy(bool isBusy)
    {
        ChatModelComboBox.IsEnabled = !isBusy;
        ChatPromptComboBox.IsEnabled = !isBusy;
        ChatConversationListBox.IsEnabled = !isBusy;
        ChatSearchTextBox.IsEnabled = !isBusy;
        NewChatButton.IsEnabled = !isBusy;
        DeleteChatButton.IsEnabled = !isBusy;
        ClearChatHistoryButton.IsEnabled = !isBusy;
        ExportChatButton.IsEnabled = !isBusy;
        AttachChatFileButton.IsEnabled = !isBusy;
    }

    private TextBlock AppendChatBubble(string role, string content)
    {
        var isUser = string.Equals(role, "user", StringComparison.OrdinalIgnoreCase);
        var bubble = new Border
        {
            MaxWidth = 620,
            Padding = new Thickness(11, 8, 11, 8),
            Margin = new Thickness(0, 5, 0, 5),
            HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Background = isUser
                ? (Brush)FindResource("AccentBrush")
                : new SolidColorBrush(Color.FromRgb(246, 248, 251)),
            BorderBrush = isUser
                ? (Brush)FindResource("AccentBrush")
                : (Brush)FindResource("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9)
        };
        var text = new TextBlock
        {
            Text = content,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 11,
            LineHeight = 19,
            Foreground = isUser
                ? Brushes.White
                : (Brush)FindResource("TextPrimaryBrush")
        };
        bubble.Child = text;
        ChatMessagesPanel.Children.Add(bubble);
        Dispatcher.BeginInvoke(
            new Action(() => ChatMessagesScrollViewer.ScrollToEnd()),
            DispatcherPriority.Background);
        return text;
    }

    private void AttachChatFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "文本文件|*.txt;*.md;*.json;*.csv;*.log|所有文件|*.*",
            Title = "选择聊天上下文文件"
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }
        try
        {
            var text = File.ReadAllText(dialog.FileName);
            if (text.Length > 200_000)
            {
                throw new InvalidOperationException(
                    "文件超过 200,000 字符，请先截取需要处理的部分。");
            }
            _activeChatConversation ??= _services.ChatService.CreateConversation(
                (ChatModelComboBox.SelectedItem as ModelProfile)?.Id,
                (ChatPromptComboBox.SelectedItem as PromptPreset)?.Id);
            var fileBlock =
                $"FILE: {Path.GetFileName(dialog.FileName)}" + Environment.NewLine +
                text.Trim();
            _activeChatConversation.ContextText = string.IsNullOrWhiteSpace(
                _activeChatConversation.ContextText)
                ? fileBlock
                : _activeChatConversation.ContextText +
                  Environment.NewLine + Environment.NewLine +
                  fileBlock;
            ChatContextPanel.Visibility = Visibility.Visible;
            ChatContextText.Text = _activeChatConversation.ContextText;
            GlobalStatusText.Text =
                $"已添加 {Path.GetFileName(dialog.FileName)} 作为上下文。";
        }
        catch (Exception exception)
        {
            GlobalStatusText.Text = exception.Message;
        }
    }

    private void ExportChat_Click(object sender, RoutedEventArgs e)
    {
        if (_chatCancellation is not null)
        {
            GlobalStatusText.Text = "请先停止当前生成。";
            return;
        }
        if (_activeChatConversation is null ||
            _activeChatConversation.Messages.Count == 0)
        {
            GlobalStatusText.Text = "当前没有可导出的聊天消息。";
            return;
        }
        if (System.Windows.MessageBox.Show(
                "导出的 Markdown 将包含明文聊天内容，是否继续？",
                "导出对话",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Markdown 文件|*.md",
            FileName = SanitizeFileName(_activeChatConversation.Title) + ".md",
            AddExtension = true,
            DefaultExt = ".md"
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }
        var lines = new List<string>
        {
            $"# {_activeChatConversation.Title}",
            string.Empty,
            $"导出时间：{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}"
        };
        if (!string.IsNullOrWhiteSpace(_activeChatConversation.ContextText))
        {
            lines.Add(string.Empty);
            lines.Add("## 上下文");
            lines.Add(string.Empty);
            lines.Add(_activeChatConversation.ContextText);
        }
        foreach (var message in _activeChatConversation.Messages)
        {
            lines.Add(string.Empty);
            lines.Add($"## {(message.Role == "user" ? "用户" : "助手")}");
            lines.Add(string.Empty);
            lines.Add(message.Content);
        }
        File.WriteAllText(
            dialog.FileName,
            string.Join(Environment.NewLine, lines),
            new UTF8Encoding(true));
        GlobalStatusText.Text = "对话已导出。";
    }

    private void AddApiService_Click(object sender, RoutedEventArgs e)
    {
        ShowApiEditor(null);
    }

    private void EditApiService_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string serviceId })
        {
            ShowApiEditor(serviceId);
        }
    }

    private void ShowApiEditor(string? serviceId)
    {
        var editor = new ApiServiceEditorWindow(_services, serviceId)
        {
            Owner = this
        };
        if (editor.ShowDialog() == true)
        {
            LoadApiServicesPage();
            LoadRoutingPage();
            UpdateWorkspaceModelDisplay();
        }
    }

    private void SetServiceEnabled(ApiServiceProfile service, bool enabled)
    {
        service.IsEnabled = enabled;
        foreach (var model in _services.Settings.ApiConfiguration.Models.Where(model =>
                     string.Equals(model.ServiceId, service.Id, StringComparison.Ordinal)))
        {
            model.IsEnabled = enabled;
        }
        _services.SaveSettings();
        LoadApiServicesPage();
        LoadRoutingPage();
        UpdateWorkspaceModelDisplay();
    }

    private void DeleteApiService(ApiServiceProfile service)
    {
        var configuration = _services.Settings.ApiConfiguration;
        var modelIds = configuration.Models.Where(model =>
                string.Equals(model.ServiceId, service.Id, StringComparison.Ordinal))
            .Select(model => model.Id)
            .ToHashSet(StringComparer.Ordinal);
        if (modelIds.Any(modelId =>
                string.Equals(configuration.PrimaryModelId, modelId, StringComparison.Ordinal) ||
                string.Equals(configuration.TranslationModelId, modelId, StringComparison.Ordinal) ||
                string.Equals(configuration.FallbackModelId, modelId, StringComparison.Ordinal) ||
                configuration.TaskRoutes.Any(route =>
                    string.Equals(route.PrimaryModelId, modelId, StringComparison.Ordinal) ||
                    string.Equals(route.FallbackModelId, modelId, StringComparison.Ordinal))))
        {
            System.Windows.MessageBox.Show(
                "该服务的模型正在承担任务，请先修改任务路由。",
                "无法删除",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }
        if (System.Windows.MessageBox.Show(
                $"确定删除 API 服务“{service.Name}”吗？",
                "删除 API 服务",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }
        configuration.Services.Remove(service);
        configuration.Models.RemoveAll(model => modelIds.Contains(model.Id));
        _services.SaveSettings();
        LoadApiServicesPage();
        LoadRoutingPage();
    }

    private async Task TestApiServiceAsync(ApiServiceProfile service)
    {
        var model = _services.Settings.ApiConfiguration.Models.FirstOrDefault(item =>
            string.Equals(item.ServiceId, service.Id, StringComparison.Ordinal));
        if (model is null)
        {
            GlobalStatusText.Text = "该服务没有配置模型。";
            return;
        }
        try
        {
            TranslationResult result;
            if (service.Kind == ApiServiceKinds.Ollama)
            {
                var models = await _services.OllamaDiscovery.GetModelsAsync(
                    service.BaseUrl,
                    CancellationToken.None);
                result = new TranslationResult(
                    models.Count.ToString(),
                    $"Ollama · {models.Count} 个模型",
                    LanguageCatalog.Auto);
            }
            else
            {
                var scoped = CreateScopedSettings(service, model);
                result = service.Kind switch
                {
                    ApiServiceKinds.TencentTmt =>
                        await _services.TranslationService.TestTencentAsync(
                            scoped,
                            CancellationToken.None),
                    ApiServiceKinds.MicrosoftTranslator =>
                        await _services.TranslationService.TestMicrosoftAsync(
                            scoped,
                            CancellationToken.None),
                    _ => await _services.TranslationService.TestAiAsync(
                        scoped,
                        CancellationToken.None)
                };
            }
            service.LastTestedAt = DateTimeOffset.Now;
            service.LastTestMessage = $"连接成功 · {result.Provider}";
            _services.SaveSettings();
            LoadApiServicesPage();
            GlobalStatusText.Text = "API 连接测试完成。";
        }
        catch (Exception exception)
        {
            service.LastTestedAt = DateTimeOffset.Now;
            service.LastTestMessage = $"测试失败 · {exception.Message}";
            _services.SaveSettings();
            LoadApiServicesPage();
            GlobalStatusText.Text = exception.Message;
        }
    }

    private static AppSettings CreateScopedSettings(
        ApiServiceProfile service,
        ModelProfile model)
    {
        return new AppSettings
        {
            FastTranslationProvider = service.Kind switch
            {
                ApiServiceKinds.Ollama => FastTranslationProviders.LocalGeneral,
                ApiServiceKinds.TencentTmt => FastTranslationProviders.Tencent,
                ApiServiceKinds.MicrosoftTranslator => FastTranslationProviders.Microsoft,
                _ => FastTranslationProviders.Ai
            },
            Ai = new AiTranslatorSettings
            {
                Id = service.Id,
                Name = model.DisplayName,
                ProviderPreset = service.TemplateId,
                ApiFormat = service.Protocol,
                BaseUrl = service.BaseUrl,
                Model = model.ModelId,
                ProtectedApiKey = service.ProtectedApiKey,
                DisableThinking = model.DisableThinking
            },
            Tencent = new TencentTranslatorSettings
            {
                ProtectedSecretId = service.ProtectedSecretId,
                ProtectedSecretKey = service.ProtectedSecretKey,
                Region = service.Region,
                ProjectId = service.ProjectId
            },
            Microsoft = new MicrosoftTranslatorSettings
            {
                ProtectedApiKey = service.ProtectedApiKey,
                Region = service.Region
            },
            Offline = new OfflineSettings
            {
                RoutingMode = OfflineRoutingModes.Auto,
                LocalAi = new LocalAiSettings
                {
                    BaseUrl = service.BaseUrl,
                    Model = model.ModelId,
                    DisableThinking = model.DisableThinking
                }
            }
        };
    }

    private static string ServiceKindDisplay(string kind)
    {
        return kind switch
        {
            ApiServiceKinds.Ollama => "本机 Ollama",
            ApiServiceKinds.TencentTmt => "腾讯云翻译",
            ApiServiceKinds.MicrosoftTranslator => "微软翻译",
            _ => "OpenAI 兼容"
        };
    }

    private static Brush GetServiceBadgeBrush(ApiServiceProfile service)
    {
        return service.Kind switch
        {
            ApiServiceKinds.Ollama => new SolidColorBrush(Color.FromRgb(33, 166, 121)),
            ApiServiceKinds.TencentTmt => new SolidColorBrush(Color.FromRgb(235, 130, 20)),
            ApiServiceKinds.MicrosoftTranslator => new SolidColorBrush(Color.FromRgb(110, 123, 143)),
            _ when string.Equals(
                service.TemplateId,
                AiProviderPresets.Glm,
                StringComparison.OrdinalIgnoreCase) =>
                new SolidColorBrush(Color.FromRgb(124, 92, 231)),
            _ => new SolidColorBrush(Color.FromRgb(40, 104, 243))
        };
    }

    private static string GetServiceBadgeText(ApiServiceProfile service)
    {
        return service.Kind switch
        {
            ApiServiceKinds.Ollama => "OL",
            ApiServiceKinds.TencentTmt => "TMT",
            ApiServiceKinds.MicrosoftTranslator => "MS",
            _ when string.Equals(
                service.TemplateId,
                AiProviderPresets.Glm,
                StringComparison.OrdinalIgnoreCase) =>
                "GLM",
            _ when !string.IsNullOrWhiteSpace(service.Name) =>
                service.Name[..Math.Min(2, service.Name.Length)].ToUpperInvariant(),
            _ => "API"
        };
    }

    private void UpdateHotkeyText()
    {
        SidebarHotkeyText.Text =
            $"划词  {_services.Settings.Hotkeys.SelectionTranslation}" + Environment.NewLine +
            $"截图  {_services.Settings.Hotkeys.ScreenshotTranslation}" + Environment.NewLine +
            $"输入  {_services.Settings.Hotkeys.QuickInput}";
    }

    private void UpdateAutoTranslationUsageHint()
    {
        var limit = _services.Settings.SelectionToolbar.AutoTranslateDailyTokenLimit;
        var usage = _services.TokenUsageStore.GetToday();
        var tokens = usage.AutoSelectionTokens;
        var requests = usage.AutoSelectionRequests;
        var localScope = _services.Settings.SelectionToolbar
            .AutoTranslateIncludeLocalModelsInTokenLimit
            ? "本地和云端均计入"
            : "云端计入，本机模型不计入";
        AutoTranslationUsageText.Text =
            limit > 0
                ? $"今日预计使用 {tokens:N0} / {limit:N0} Token，共 {requests:N0} 次自动划词；{localScope}"
                : $"今日预计使用 {tokens:N0} Token，共 {requests:N0} 次自动划词；{localScope}（不限制）";
    }

    private void UpdateWorkspaceTokenUsageHint()
    {
        var limit = _services.Settings.WorkspaceDailyTokenLimit;
        var usage = _services.TokenUsageStore.GetToday();
        var localScope = _services.Settings.WorkspaceIncludeLocalModelsInTokenLimit
            ? "本地和云端均计入"
            : "云端计入，本机模型不计入";
        WorkspaceTokenUsageText.Text =
            limit > 0
                ? $"今日预计使用 {usage.WorkspaceTokens:N0} / {limit:N0} Token，共 {usage.WorkspaceRequests:N0} 次文字任务；{localScope}"
                : $"今日预计使用 {usage.WorkspaceTokens:N0} Token，共 {usage.WorkspaceRequests:N0} 次文字任务；{localScope}（不限制）";
    }

    private void SelectLanguage(string targetLanguage)
    {
        WorkspaceTargetLanguageComboBox.SelectedItem =
            WorkspaceTargetLanguageComboBox.Items.OfType<LanguageOption>().FirstOrDefault(option =>
                string.Equals(
                    option.Code,
                    targetLanguage,
                    StringComparison.OrdinalIgnoreCase))
            ?? WorkspaceTargetLanguageComboBox.Items.OfType<LanguageOption>().First();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter &&
            Keyboard.Modifiers.HasFlag(ModifierKeys.Control) &&
            WorkspacePage.Visibility == Visibility.Visible)
        {
            e.Handled = true;
            _ = RunWorkspaceTaskAsync(_workspaceMode);
        }
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }
        e.Cancel = true;
        Hide();
    }

    private static string SanitizeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var sanitized = new string(value
            .Select(character => invalid.Contains(character) ? '_' : character)
            .ToArray())
            .Trim();
        return string.IsNullOrWhiteSpace(sanitized) ? "YiDaZi-chat" : sanitized;
    }

    private sealed record RoutingRowControls(
        TextProcessingMode Mode,
        ComboBox ModelComboBox,
        ComboBox PromptComboBox,
        ComboBox OutputLanguageComboBox);

    private sealed record LimitOption(int Tokens, string DisplayName);

    private sealed record CacheLimitOption(int MaximumEntries, string DisplayName);

    private sealed record RetentionOption(int Days, string DisplayName);

    private sealed record HistoryLimitOption(int MaximumItems, string DisplayName);

    private sealed record RoutingModeOption(string Code, string DisplayName);

    private sealed record MiddleCaptureModeOption(string Code, string DisplayName);

    private sealed record PreloadModelOption(string Id, string DisplayName);

    private sealed record ReasoningOption(string Code, string DisplayName);

    private sealed record WebAccessOption(string Code, string DisplayName);

    private sealed record AdditionalPromptScopeOption(
        string ScopeKey,
        string DisplayName);

    private static class AdditionalPromptScopes
    {
        public const string General = "general";

        public const string HyMt2 = "hy-mt2";
    }
}
