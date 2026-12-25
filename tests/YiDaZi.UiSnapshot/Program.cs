using System.Reflection;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using YiDaZi.Models;
using YiDaZi.Services;

namespace YiDaZi.UiSnapshot;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var outputDirectory = args.Length > 0
            ? Path.GetFullPath(args[0])
            : Path.Combine(AppContext.BaseDirectory, "ui-snapshots");
        var dataDirectory = Path.Combine(
            Path.GetTempPath(),
            "YiDaZiUiSnapshot",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(outputDirectory);
        Environment.SetEnvironmentVariable("YIDAZI_TEST_DATA_DIR", dataDirectory);

        try
        {
            var application = new App();
            application.InitializeComponent();
            var services = new AppServices();
            SeedRoutingSnapshot(services.Settings);
            SeedDataSnapshots(services);
            var mainWindow = new MainWindow(services)
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -20000,
                Top = -20000,
                ShowInTaskbar = false
            };

            mainWindow.Show();
            RequireControl<Button>(mainWindow, "PolishTaskButton");
            RequireControl<Button>(mainWindow, "RewriteTaskButton");
            RequireControl<Button>(mainWindow, "ExpandTaskButton");
            RequireControl<CheckBox>(mainWindow, "SelectionToolbarEnabledCheckBox");
            RequireControl<CheckBox>(mainWindow, "MiddleButtonCaptureCheckBox");
            RequireControl<TextBox>(mainWindow, "ExcludedProcessesTextBox");
            RequireControl<ComboBox>(mainWindow, "OfflineRoutingModeComboBox");
            RequireControl<TextBox>(mainWindow, "HistoryStoragePathTextBox");
            RequireControl<ComboBox>(mainWindow, "HistoryLimitComboBox");
            RequireControl<ComboBox>(mainWindow, "AdditionalPromptScopeComboBox");
            RequireControl<TextBox>(mainWindow, "ScopedAdditionalPromptTextBox");
            RequireControl<Button>(mainWindow, "TranslateFileButton");
            RequireControl<ComboBox>(mainWindow, "WorkspaceWebAccessModeComboBox");
            RequireControl<TextBlock>(mainWindow, "WorkspaceWebAccessHintText");
            RequireControl<ComboBox>(mainWindow, "WorkspaceReasoningComboBox");
            RequireControl<ComboBox>(mainWindow, "ChatWebAccessModeComboBox");
            RequireControl<ComboBox>(mainWindow, "ChatReasoningComboBox");
            RequireControl<ComboBox>(
                mainWindow,
                "SelectionExplainWebAccessModeComboBox");
            RequireControl<Button>(mainWindow, "RenameChatButton");
            RequireControl<TextBox>(mainWindow, "ChatTitleEditTextBox");
            RequireControl<ComboBox>(mainWindow, "StartupPreloadModelComboBox");
            RequireControl<TextBox>(mainWindow, "UpdateManifestUrlTextBox");
            RequireControl<ListBox>(mainWindow, "CacheEntriesListBox");
            RequireControl<TextBlock>(mainWindow, "AutoTranslationUsageText");
            RequireControl<CheckBox>(
                mainWindow,
                "AutoTranslateIncludeLocalTokenCheckBox");
            RequireControl<ComboBox>(mainWindow, "WorkspaceTokenLimitComboBox");
            RequireControl<CheckBox>(
                mainWindow,
                "WorkspaceIncludeLocalTokenCheckBox");
            RequireControl<TextBlock>(mainWindow, "WorkspaceTokenUsageText");
            RequireControl<TextBlock>(mainWindow, "CacheStatisticsText");
            RequireControl<Button>(mainWindow, "ClearChatHistoryButton");
            if (mainWindow.FindName("MeaningTaskButton") is not null)
            {
                throw new InvalidOperationException(
                    "Obsolete MeaningTaskButton is still present.");
            }
            var showPage = typeof(MainWindow).GetMethod(
                "ShowPage",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (showPage is null)
            {
                throw new InvalidOperationException("Main window has no page navigation.");
            }

            showPage.Invoke(mainWindow, ["workspace"]);
            mainWindow.UpdateLayout();
            var workspaceWebCombo =
                RequireControl<ComboBox>(mainWindow, "WorkspaceWebAccessModeComboBox");
            workspaceWebCombo.SelectedIndex = 1;
            var translateRoute = services.Settings.ApiConfiguration.TaskRoutes
                .Single(route => string.Equals(
                    route.Task,
                    ModelCapabilities.Translate,
                    StringComparison.Ordinal));
            if (translateRoute.WebAccessMode != WebAccessModes.Off)
            {
                throw new InvalidOperationException(
                    "Translation route unexpectedly accepted web access.");
            }
            var applyPendingWorkspaceWebMode = typeof(MainWindow).GetMethod(
                "ApplyPendingWorkspaceWebAccessMode",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (applyPendingWorkspaceWebMode is null)
            {
                throw new InvalidOperationException(
                    "Workspace pending web mode applier was not found.");
            }
            applyPendingWorkspaceWebMode.Invoke(
                mainWindow,
                [TextProcessingMode.Explain]);
            var explainRoute = services.Settings.ApiConfiguration.TaskRoutes
                .Single(route => string.Equals(
                    route.Task,
                    ModelCapabilities.Explain,
                    StringComparison.Ordinal));
            if (explainRoute.WebAccessMode != WebAccessModes.Auto)
            {
                throw new InvalidOperationException(
                    "Workspace pending web mode did not apply to the next task.");
            }
            explainRoute.WebAccessMode = WebAccessModes.Off;
            explainRoute.WebAccessEnabled = false;
            services.SaveSettings();
            workspaceWebCombo.SelectedIndex = 0;
            mainWindow.UpdateLayout();
            Render(mainWindow.Content as FrameworkElement,
                Path.Combine(outputDirectory, "translation.png"));
            showPage.Invoke(mainWindow, ["api"]);
            mainWindow.UpdateLayout();
            Render(
                mainWindow.Content as FrameworkElement,
                Path.Combine(outputDirectory, "api-services.png"));
            showPage.Invoke(mainWindow, ["routing"]);
            mainWindow.UpdateLayout();
            var expectedModelCount = services.Settings.ApiConfiguration.Models.Count;
            if (RequireControl<ComboBox>(mainWindow, "PrimaryModelComboBox").Items.Count !=
                    expectedModelCount ||
                RequireControl<ComboBox>(mainWindow, "TranslationModelComboBox").Items.Count !=
                    expectedModelCount ||
                RequireControl<ComboBox>(mainWindow, "FallbackModelComboBox").Items.Count !=
                    expectedModelCount + 1)
            {
                throw new InvalidOperationException(
                    "Simple routing dropdowns do not contain every saved model.");
            }
            Render(
                mainWindow.Content as FrameworkElement,
                Path.Combine(outputDirectory, "model-routing.png"));
            if (mainWindow.FindName("ExpertModeButton") is Button expertModeButton)
            {
                expertModeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                mainWindow.UpdateLayout();
                var expertRoutes =
                    RequireControl<Panel>(mainWindow, "ExpertRoutesPanel");
                foreach (var row in expertRoutes.Children.OfType<Grid>())
                {
                    if (row.Children.Count > 1 &&
                        row.Children[1] is ComboBox modelCombo &&
                        modelCombo.Items.Count != expectedModelCount)
                    {
                        throw new InvalidOperationException(
                            "Expert routing model dropdown does not contain every saved model.");
                    }
                }
                Render(
                    mainWindow.Content as FrameworkElement,
                    Path.Combine(outputDirectory, "model-routing-expert.png"));
                if (mainWindow.FindName("SimpleModeButton") is Button simpleModeButton)
                {
                    simpleModeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
            }
            showPage.Invoke(mainWindow, ["startup"]);
            mainWindow.UpdateLayout();
            Render(
                mainWindow.Content as FrameworkElement,
                Path.Combine(outputDirectory, "startup-settings.png"));
            showPage.Invoke(mainWindow, ["privacy"]);
            mainWindow.UpdateLayout();
            Render(
                mainWindow.Content as FrameworkElement,
                Path.Combine(outputDirectory, "privacy.png"));
            showPage.Invoke(mainWindow, ["selection"]);
            services.Settings.Offline.RoutingMode = OfflineRoutingModes.OfflineOnly;
            showPage.Invoke(mainWindow, ["selection"]);
            mainWindow.UpdateLayout();
            if (!RequireControl<ComboBox>(
                    mainWindow,
                    "SelectionExplainWebAccessModeComboBox").IsEnabled)
            {
                throw new InvalidOperationException(
                    "Local explanation web reference was disabled by offline-only routing.");
            }
            var snapshotExplainRoute = services.Settings.ApiConfiguration.TaskRoutes
                .Single(route => string.Equals(
                    route.Task,
                    ModelCapabilities.Explain,
                    StringComparison.Ordinal));
            var originalExplainModelId = snapshotExplainRoute.PrimaryModelId;
            snapshotExplainRoute.PrimaryModelId = "snapshot-cloud";
            showPage.Invoke(mainWindow, ["selection"]);
            mainWindow.UpdateLayout();
            if (!RequireControl<ComboBox>(
                    mainWindow,
                    "SelectionExplainWebAccessModeComboBox").IsEnabled)
            {
                throw new InvalidOperationException(
                    "Web reference was incorrectly coupled to the cloud/local model route.");
            }
            snapshotExplainRoute.PrimaryModelId = originalExplainModelId;
            showPage.Invoke(mainWindow, ["selection"]);
            mainWindow.UpdateLayout();
            RequireControl<ComboBox>(
                    mainWindow,
                    "SelectionExplainWebAccessModeComboBox").SelectedIndex = 1;
            var saveSelectionActions = typeof(MainWindow).GetMethod(
                "SaveSelectionActions_Click",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (saveSelectionActions is null)
            {
                throw new InvalidOperationException(
                    "Selection save handler was not found.");
            }
            saveSelectionActions.Invoke(
                mainWindow,
                [mainWindow, new RoutedEventArgs()]);
            var savedExplainWebMode = services.Settings.ApiConfiguration.TaskRoutes
                .Single(route => string.Equals(
                    route.Task,
                    ModelCapabilities.Explain,
                    StringComparison.Ordinal))
                .WebAccessMode;
            if (savedExplainWebMode != WebAccessModes.Auto)
            {
                throw new InvalidOperationException(
                    "Selection explanation web mode was not saved.");
            }
            RequireControl<TextBlock>(
                    mainWindow,
                    "SelectionStatusText").Text =
                "解释网页参考已保存；自动模式按问题决定是否检索。";
            RequireControl<TextBlock>(
                    mainWindow,
                    "GlobalStatusText").Text =
                "选区与快捷栏配置已保存。";
            Render(
                mainWindow.Content as FrameworkElement,
                Path.Combine(outputDirectory, "selection-settings.png"));
            showPage.Invoke(mainWindow, ["chat"]);
            mainWindow.UpdateLayout();
            if (!RequireControl<ComboBox>(
                    mainWindow,
                    "ChatWebAccessModeComboBox").IsEnabled)
            {
                throw new InvalidOperationException(
                    "Local chat web reference was disabled by offline-only routing.");
            }
            services.Settings.Offline.RoutingMode = OfflineRoutingModes.OnlineFirst;
            showPage.Invoke(mainWindow, ["selection"]);
            mainWindow.UpdateLayout();
            showPage.Invoke(mainWindow, ["prompts"]);
            mainWindow.UpdateLayout();
            Render(
                mainWindow.Content as FrameworkElement,
                Path.Combine(outputDirectory, "prompt-center.png"));
            showPage.Invoke(mainWindow, ["chat"]);
            mainWindow.UpdateLayout();
            Render(
                mainWindow.Content as FrameworkElement,
                Path.Combine(outputDirectory, "chat-workspace.png"));
            RequireControl<Button>(mainWindow, "RenameChatButton")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            RequireControl<TextBox>(mainWindow, "ChatTitleEditTextBox").Text =
                "部署检查与问答";
            RequireControl<Button>(mainWindow, "SaveChatTitleButton")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            mainWindow.UpdateLayout();
            if (!string.Equals(
                    RequireControl<TextBlock>(mainWindow, "ChatTitleText").Text,
                    "部署检查与问答",
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "Chat rename did not update the title.");
            }
            Render(
                mainWindow.Content as FrameworkElement,
                Path.Combine(outputDirectory, "chat-workspace-renamed.png"));
            var chatWebToggle =
                RequireControl<ComboBox>(mainWindow, "ChatWebAccessModeComboBox");
            var globalChatMode = services.Settings.ApiConfiguration.TaskRoutes
                .Single(route => string.Equals(
                    route.Task,
                    ModelCapabilities.Chat,
                    StringComparison.Ordinal))
                .WebAccessMode;
            chatWebToggle.SelectedIndex = 2;
            mainWindow.UpdateLayout();
            var selectedConversation =
                RequireControl<ListBox>(mainWindow, "ChatConversationListBox")
                    .SelectedItem as ChatConversation;
            if (selectedConversation?.WebAccessMode != WebAccessModes.Always)
            {
                throw new InvalidOperationException(
                    "Chat web mode did not update the current conversation.");
            }
            if (!string.Equals(
                    globalChatMode,
                    services.Settings.ApiConfiguration.TaskRoutes
                        .Single(route => string.Equals(
                            route.Task,
                            ModelCapabilities.Chat,
                            StringComparison.Ordinal))
                        .WebAccessMode,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "Chat web mode polluted the global route.");
            }
            Render(
                mainWindow.Content as FrameworkElement,
                Path.Combine(outputDirectory, "chat-workspace-web-on.png"));
            chatWebToggle.SelectedIndex = 0;

            showPage.Invoke(mainWindow, ["workspace"]);
            mainWindow.Width = mainWindow.MinWidth;
            mainWindow.Height = mainWindow.MinHeight;
            mainWindow.UpdateLayout();
            Render(mainWindow.Content as FrameworkElement,
                Path.Combine(outputDirectory, "translation-minimum.png"));
            showPage.Invoke(mainWindow, ["settings"]);
            mainWindow.UpdateLayout();
            Render(mainWindow.Content as FrameworkElement,
                Path.Combine(outputDirectory, "settings-minimum.png"));
            BringIntoView(mainWindow, "CacheEntriesListBox");
            Render(mainWindow.Content as FrameworkElement,
                Path.Combine(outputDirectory, "settings-cache-management.png"));
            BringIntoView(mainWindow, "ChatHistoryRetentionComboBox");
            Render(mainWindow.Content as FrameworkElement,
                Path.Combine(outputDirectory, "settings-chat-history-policy.png"));
            BringIntoView(mainWindow, "UpdateManifestUrlTextBox");
            RequireControl<ScrollViewer>(
                mainWindow,
                "AdvancedSettingsScrollViewer").ScrollToEnd();
            mainWindow.UpdateLayout();
            Render(mainWindow.Content as FrameworkElement,
                Path.Combine(outputDirectory, "settings-update.png"));
            showPage.Invoke(mainWindow, ["history"]);
            mainWindow.UpdateLayout();
            Render(mainWindow.Content as FrameworkElement,
                Path.Combine(outputDirectory, "history-storage-minimum.png"));
            showPage.Invoke(mainWindow, ["dictionary"]);
            mainWindow.UpdateLayout();
            Render(mainWindow.Content as FrameworkElement,
                Path.Combine(outputDirectory, "dictionary-minimum.png"));

            var card = new FloatingTranslationWindow(
                services,
                "Please review the API documentation before the meeting.",
                "zh-Hans");
            SetText(card, "ProviderText", "微软翻译");
            SetText(card, "TranslatedTextBox", "请在会议前审阅 API 文档。");
            SetText(card, "StatusText", "15 字符");
            if (card.FindName("PinButton") is Button pinButton)
            {
                pinButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!card.IsPinned)
                {
                    throw new InvalidOperationException("Translation card pin toggle failed.");
                }
            }

            RenderCard(card, Path.Combine(outputDirectory, "translation-card.png"));

            var selectionToolbar = new SelectionToolbarWindow(
                "Please review the API documentation.",
                processName: "chrome");
            var actionPanel = selectionToolbar.FindName("ActionButtonsPanel") as Panel
                              ?? throw new InvalidOperationException(
                                  "Selection toolbar has no actions panel.");
            var chatButton = actionPanel.Children
                .OfType<Button>()
                .FirstOrDefault(button => string.Equals(
                    button.Content?.ToString(),
                    "聊天",
                    StringComparison.Ordinal));
            if (chatButton is null)
            {
                throw new InvalidOperationException("Selection toolbar has no chat button.");
            }
            var chatRequested = false;
            selectionToolbar.ChatRequested += (_, _) => chatRequested = true;
            chatButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!chatRequested)
            {
                throw new InvalidOperationException("Selection chat event was not raised.");
            }

            var selectionToolbarForSnapshot = new SelectionToolbarWindow(
                "Please review the API documentation.",
                processName: "chrome");
            var selectionToolbarContent =
                (FrameworkElement)selectionToolbarForSnapshot.Content;
            selectionToolbarContent.Measure(
                new Size(760, double.PositiveInfinity));
            var selectionToolbarHeight = Math.Max(
                62d,
                Math.Ceiling(selectionToolbarContent.DesiredSize.Height));
            RenderWindowContent(
                selectionToolbarForSnapshot,
                760,
                (int)selectionToolbarHeight,
                Path.Combine(outputDirectory, "selection-toolbar.png"));

            var floatingChat = new FloatingChatWindow(
                services,
                "A circuit breaker temporarily stops requests to a failing service.");
            RenderWindowContent(
                floatingChat,
                430,
                190,
                Path.Combine(outputDirectory, "selection-chat-composer.png"));

            var diagnosticsWindow = new DiagnosticsWindow(services, mainWindow);
            RenderWindowContent(
                diagnosticsWindow,
                760,
                560,
                Path.Combine(outputDirectory, "diagnostics.png"));

            var offlinePacksWindow = new OfflinePacksWindow(services, mainWindow);
            RequireControl<ListBox>(offlinePacksWindow, "InstalledPacksListBox").ItemsSource =
            new[]
            {
                new OfflinePackInfo(
                    new OfflinePackManifest
                    {
                        Id = "snapshot-dictionary",
                        Name = "界面测试词典",
                        Type = "dictionary",
                        Version = "1.0",
                        SourceLanguage = "英语",
                        TargetLanguage = "简体中文",
                        License = "Test",
                        SizeBytes = 1024
                    },
                    Path.GetTempPath())
            };
            RequireControl<TextBlock>(offlinePacksWindow, "EmptyText").Visibility =
                Visibility.Collapsed;
            offlinePacksWindow.UpdateLayout();
            RenderWindowContent(
                offlinePacksWindow,
                760,
                560,
                Path.Combine(outputDirectory, "offline-packs.png"));

            var apiEditorWindow = new ApiServiceEditorWindow(services);
            RenderWindowContent(
                apiEditorWindow,
                640,
                700,
                Path.Combine(outputDirectory, "api-service-editor.png"));

            var promptPreviewWindow = new PromptPreviewWindow(
                "You are a language-processing engine.\n\nTask template:\n解释示例原文。\n\nSOURCE_TEXT_BEGIN\n示例原文\nSOURCE_TEXT_END");
            RenderWindowContent(
                promptPreviewWindow,
                760,
                640,
                Path.Combine(outputDirectory, "prompt-preview.png"));

            var ollamaService = services.Settings.ApiConfiguration.Services.Single(service =>
                service.Kind == ApiServiceKinds.Ollama);
            ollamaService.IsEnabled = false;
            typeof(MainWindow).GetMethod(
                    "UpdateWorkspaceModelDisplay",
                    BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(mainWindow, null);
            if (RequireControl<Button>(mainWindow, "TranslateTaskButton").IsEnabled ||
                RequireControl<Button>(mainWindow, "WorkspaceChatSendButton").IsEnabled ||
                RequireControl<Button>(mainWindow, "ChatSendButton").IsEnabled)
            {
                throw new InvalidOperationException(
                    "Workspace task controls did not follow model availability.");
            }
            ollamaService.IsEnabled = true;
            typeof(MainWindow).GetMethod(
                    "UpdateWorkspaceModelDisplay",
                    BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(mainWindow, null);
            if (!RequireControl<Button>(mainWindow, "TranslateTaskButton").IsEnabled ||
                !RequireControl<Button>(mainWindow, "WorkspaceChatSendButton").IsEnabled)
            {
                throw new InvalidOperationException(
                    "Workspace task controls did not recover after model availability.");
            }
            typeof(MainWindow).GetField(
                    "_workspaceTaskBusy",
                    BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(mainWindow, true);
            typeof(MainWindow).GetMethod(
                    "UpdateWorkspaceTaskButtons",
                    BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(mainWindow, null);
            if (RequireControl<Button>(mainWindow, "TranslateTaskButton").IsEnabled)
            {
                throw new InvalidOperationException(
                    "Workspace task controls were not disabled while another task was running.");
            }
            typeof(MainWindow).GetField(
                    "_workspaceTaskBusy",
                    BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(mainWindow, false);

            mainWindow.PrepareForExit();
            mainWindow.Close();
            Console.WriteLine($"UI snapshots written to {outputDirectory}");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
        finally
        {
            Environment.SetEnvironmentVariable("YIDAZI_TEST_DATA_DIR", null);
            if (Directory.Exists(dataDirectory))
            {
                Directory.Delete(dataDirectory, recursive: true);
            }
        }
    }

    private static T RequireControl<T>(FrameworkElement root, string name)
        where T : FrameworkElement
    {
        return root.FindName(name) as T
               ?? throw new InvalidOperationException(
                   $"Required control '{name}' was not found or has the wrong type.");
    }

    private static void SeedRoutingSnapshot(AppSettings settings)
    {
        var configuration = settings.ApiConfiguration;
        configuration.Initialized = true;
        configuration.Services =
        [
            new ApiServiceProfile
            {
                Id = "snapshot-openai",
                Name = "OpenAI 兼容服务",
                Kind = ApiServiceKinds.OpenAiCompatible,
                Protocol = AiApiFormats.ChatCompletions,
                BaseUrl = "https://example.invalid/v1",
                ProtectedApiKey = "snapshot-placeholder",
                IsEnabled = true,
                LastTestMessage = "连接成功"
            },
            new ApiServiceProfile
            {
                Id = "snapshot-ollama",
                Name = "本机 Ollama",
                Kind = ApiServiceKinds.Ollama,
                Protocol = "ollama",
                BaseUrl = "http://127.0.0.1:11434",
                IsEnabled = true
            }
        ];
        configuration.Models =
        [
            new ModelProfile
            {
                Id = "snapshot-cloud",
                ServiceId = "snapshot-openai",
                ModelId = "example-chat-model",
                DisplayName = "云端 example-chat-model",
                Capabilities = [.. ModelCapabilities.General],
                IsEnabled = true
            },
            new ModelProfile
            {
                Id = "snapshot-general",
                ServiceId = "snapshot-ollama",
                ModelId = "qwen3.5:9b",
                DisplayName = "本地 Qwen3.5 9B",
                Capabilities = [.. ModelCapabilities.General],
                IsEnabled = true
            },
            new ModelProfile
            {
                Id = "snapshot-hy-mt2",
                ServiceId = "snapshot-ollama",
                ModelId = "hy-mt2:1.8b-q8",
                DisplayName = "本地 Hy-MT2 · 1.8B",
                Capabilities = [.. ModelCapabilities.TranslationOnly],
                IsEnabled = true
            }
        ];
        PromptPresetCatalog.EnsureBuiltIns(configuration);
        ModelRoutingConfigurationService.ApplySimple(
            settings,
            "snapshot-general",
            "snapshot-hy-mt2",
            "snapshot-cloud");
    }

    private static void SeedDataSnapshots(AppServices services)
    {
        services.HistoryStore.Add(new HistoryItem
        {
            Original = "Please review the deployment checklist before Friday.",
            Translation = "请在周五之前审阅部署检查清单。",
            SourceLanguage = "en",
            TargetLanguage = "zh-Hans",
            Provider = "本地 Hy-MT2 · 1.8B",
            CreatedAt = DateTimeOffset.Now
        });
        services.TranslationCache.Set(
            "ui-snapshot-cache",
            "用于验证缓存条目预览、时间和单条删除按钮。");
        services.ChatHistoryStore.Upsert(new ChatConversation
        {
            Title = "界面快照会话",
            ModelProfileId = "snapshot-general",
            PromptPresetId = "builtin-chat-general",
            ReasoningEffort = ReasoningEfforts.Medium,
            Messages =
            [
                new ChatConversationMessage
                {
                    Role = "user",
                    Content = "解释这条部署说明。"
                },
                new ChatConversationMessage
                {
                    Role = "assistant",
                    Content = "这是用于界面检查的示例回复。"
                }
            ]
        });
    }

    private static void SetText(DependencyObject root, string elementName, string text)
    {
        if (root is FrameworkElement frameworkElement &&
            frameworkElement.FindName(elementName) is TextBox textBox)
        {
            textBox.Text = text;
        }
        else if (root is FrameworkElement richTextRoot &&
                 richTextRoot.FindName(elementName) is RichTextBox richTextBox)
        {
            richTextBox.Document = new FlowDocument(new Paragraph(new Run(text)));
        }
        else if (root is FrameworkElement secondRoot &&
                 secondRoot.FindName(elementName) is TextBlock textBlock)
        {
            textBlock.Text = text;
        }
    }

    private static void BringIntoView(FrameworkElement root, string elementName)
    {
        if (root.FindName(elementName) is not FrameworkElement element)
        {
            throw new InvalidOperationException(
                $"Required control '{elementName}' was not found.");
        }

        element.BringIntoView();
        root.UpdateLayout();
    }

    private static void Render(FrameworkElement? element, string outputPath)
    {
        if (element is null)
        {
            throw new InvalidOperationException("Window has no renderable content.");
        }

        element.UpdateLayout();
        var width = Math.Max(1, (int)Math.Ceiling(element.ActualWidth));
        var height = Math.Max(1, (int)Math.Ceiling(element.ActualHeight));
        var bitmap = new RenderTargetBitmap(
            width,
            height,
            96,
            96,
            PixelFormats.Pbgra32);
        bitmap.Render(element);
        Save(bitmap, outputPath);
    }

    private static void RenderCard(FloatingTranslationWindow card, string outputPath)
    {
        if (card.Content is not FrameworkElement content)
        {
            throw new InvalidOperationException("Translation card has no content.");
        }

        const int width = 540;
        const int height = 420;
        content.Measure(new Size(width, height));
        content.Arrange(new Rect(0, 0, width, height));
        content.UpdateLayout();

        var bitmap = new RenderTargetBitmap(
            width,
            height,
            96,
            96,
            PixelFormats.Pbgra32);
        bitmap.Render(content);
        Save(bitmap, outputPath);
    }

    private static void RenderWindowContent(
        Window window,
        int width,
        int height,
        string outputPath)
    {
        if (window.Content is not FrameworkElement content)
        {
            throw new InvalidOperationException("Window has no content.");
        }

        content.Measure(new Size(width, height));
        content.Arrange(new Rect(0, 0, width, height));
        content.UpdateLayout();
        var bitmap = new RenderTargetBitmap(
            width,
            height,
            96,
            96,
            PixelFormats.Pbgra32);
        bitmap.Render(content);
        Save(bitmap, outputPath);
    }

    private static void Save(BitmapSource bitmap, string outputPath)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(outputPath);
        encoder.Save(stream);
    }
}
