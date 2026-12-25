using System.Threading;
using System.Diagnostics;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using YiDaZi.Models;
using YiDaZi.Services;

namespace YiDaZi;

public partial class App : System.Windows.Application
{
    private const string MutexName = @"Local\YiDaZi-0B5FBDC8-8DF7-4C11-A714-6F4F8B29E1C2";

    private Mutex? _singleInstanceMutex;
    private bool _ownsMutex;
    private MainWindow? _mainWindow;
    private GlobalHotkeyService? _hotkeyService;
    private ClipboardCaptureService? _clipboardCaptureService;
    private ScreenOcrService? _screenOcrService;
    private GlobalMouseHookService? _mouseHookService;
    private TextToSpeechService? _textToSpeechService;
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private System.Windows.Forms.ToolStripMenuItem? _pauseAutoTranslateMenuItem;
    private SelectionToolbarWindow? _selectionToolbar;
    private MiddleDragOverlayWindow? _middleDragOverlay;
    private readonly SemaphoreSlim _selectionCaptureGate = new(1, 1);
    private readonly SemaphoreSlim _screenshotCaptureGate = new(1, 1);
    private DateTime _lastMouseSelectionCapture;
    private int _hotkeyBusy;
    private bool _isExiting;
    private bool _autoTranslatePaused;
    private bool _middleDragCancelled;
    private Task<bool>? _localModelStartupTask;
    private Task<bool>? _hyMt2PreloadTask;

    public AppServices Services { get; private set; } = null!;

    public App()
    {
        StartupTrace.Write("App constructed");
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        StartupTrace.Write("OnStartup entered");
        base.OnStartup(e);
        StartupTrace.Write("OnStartup base completed");
        var startInBackground = StartupOptions.IsBackgroundLaunch(e.Args);

        _singleInstanceMutex = new Mutex(
            initiallyOwned: true,
            name: MutexName,
            createdNew: out var isFirstInstance);

        if (!isFirstInstance)
        {
            StartupTrace.Write("Second instance detected");
            if (!startInBackground)
            {
                System.Windows.MessageBox.Show(
                    "译搭子已经在运行，请从系统托盘打开。",
                    "译搭子",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }

            Shutdown();
            return;
        }

        StartupTrace.Write("First instance confirmed");
        _ownsMutex = true;
        try
        {
            Services = new AppServices();
        }
        catch (Exception exception)
        {
            StartupTrace.Write($"Services initialization failed: {exception.GetType().Name}");
            System.Windows.MessageBox.Show(
                $"无法加载译搭子的数据目录。\n\n{exception.Message}\n\n" +
                "请恢复 D 盘连接或修正本机数据目录配置后重试。",
                "译搭子",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown();
            return;
        }

        StartupTrace.Write("Services initialized");
        if (!Services.StartupRegistration.Apply(
                Services.Settings.ApplicationStartup.Enabled,
                out var startupError))
        {
            StartupTrace.Write($"Startup registration failed: {startupError}");
        }

        if (TryHandleOfflinePackImport(e.Args))
        {
            Shutdown();
            return;
        }
        _hotkeyService = new GlobalHotkeyService();
        _hotkeyService.HotkeyPressed += HotkeyService_HotkeyPressed;
        _clipboardCaptureService = new ClipboardCaptureService();
        if (!Services.Settings.LegacyClipboardMarkerCleanupCompleted &&
            ClipboardCaptureService.TryClearStaleTextMarker())
        {
            Services.Settings.LegacyClipboardMarkerCleanupCompleted = true;
            Services.SaveSettings();
        }
        _screenOcrService = new ScreenOcrService();
        _textToSpeechService = new TextToSpeechService();
        _mouseHookService = new GlobalMouseHookService(Dispatcher);
        _mouseHookService.SelectionGestureCompleted += MouseHook_SelectionGestureCompleted;
        _mouseHookService.PointerPressed += MouseHook_PointerPressed;
        _mouseHookService.MiddleDragStarted += MouseHook_MiddleDragStarted;
        _mouseHookService.MiddleDragMoved += MouseHook_MiddleDragMoved;
        _mouseHookService.MiddleDragCompleted += MouseHook_MiddleDragCompleted;
        _mouseHookService.MiddleClickCaptureRequested +=
            MouseHook_MiddleClickCaptureRequested;

        _mainWindow = new MainWindow(Services);
        StartupTrace.Write("Main window constructed");
        MainWindow = _mainWindow;
        if (startInBackground)
        {
            new WindowInteropHelper(_mainWindow).EnsureHandle();
            StartupTrace.Write("Main window initialized in background");
        }
        else
        {
            _mainWindow.Show();
            StartupTrace.Write("Main window shown");
        }

        SetupTrayIcon();
        StartupTrace.Write("Tray initialized");
        RegisterHotkeys();
        StartupTrace.Write("Hotkeys registered");
        ApplySelectionToolbarSetting();
        StartupTrace.Write("Selection toolbar setting applied");
        if (Services.Settings.Offline.HyMt2.PreloadWithApp)
        {
            _ = EnsureHyMt2PreloadedAsync();
        }
        else if (Services.Settings.Offline.StartLocalModelWithApp)
        {
            _ = EnsureLocalModelServiceStartedAsync();
        }
        if (Services.Settings.Updates.CheckOnStartup &&
            !string.IsNullOrWhiteSpace(Services.Settings.Updates.ManifestUrl))
        {
            _ = CheckForUpdatesOnStartupAsync();
        }

        if (!startInBackground &&
            !Services.Settings.Tencent.HasCredentials &&
            !Services.Settings.Microsoft.HasApiKey &&
            !Services.Settings.Ai.IsConfigured)
        {
            _mainWindow.ShowSettings();
            StartupTrace.Write("Settings page shown");
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(1500);
                Services.LocalDictionary.Warmup();
            }
            catch
            {
                // Dictionary warmup is optional and must not affect startup.
            }
        });

        DispatcherUnhandledException += App_DispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
        SystemEvents.DisplaySettingsChanged += SystemEvents_DisplaySettingsChanged;
    }

    public Task<bool> EnsureLocalModelServiceStartedAsync(bool force = false)
    {
        if (force)
        {
            _localModelStartupTask = null;
        }

        if (_localModelStartupTask is { IsCompletedSuccessfully: true } existing &&
            existing.Result)
        {
            return existing;
        }

        return _localModelStartupTask = StartLocalModelServiceAsync();
    }

    public Task<bool> EnsureHyMt2PreloadedAsync(bool force = false)
    {
        if (force)
        {
            _hyMt2PreloadTask = null;
        }

        if (_hyMt2PreloadTask is { IsCompletedSuccessfully: true } existing &&
            existing.Result)
        {
            return existing;
        }

        return _hyMt2PreloadTask = StartHyMt2PreloadAsync();
    }

    private async Task<bool> StartLocalModelServiceAsync()
    {
        try
        {
            var started = await Services.OllamaDiscovery.StartServerIfInstalledAsync(
                    CancellationToken.None);
            if (!started)
            {
                StartupTrace.Write("Local Ollama service was not found");
            }

            return started;
        }
        catch (Exception exception)
        {
            StartupTrace.Write($"Local Ollama auto-start failed: {exception.GetType().Name}");
            Services.RuntimeLog.Write("local-model-start", exception);
            return false;
        }
    }

    private async Task<bool> StartHyMt2PreloadAsync()
    {
        try
        {
            if (!await EnsureLocalModelServiceStartedAsync())
            {
                StartupTrace.Write("Hy-MT2 preload skipped because Ollama is unavailable");
                return false;
            }

            var settings = Services.Settings;
            var profile = HyMt2RuntimeCatalog.Resolve(settings);
            await Services.OllamaDiscovery.PreloadModelAsync(
                profile.BaseUrl,
                profile.ModelId,
                profile.ContextTokens,
                profile.KeepAliveMinutes,
                CancellationToken.None);
            return true;
        }
        catch (Exception exception)
        {
            StartupTrace.Write($"Hy-MT2 preload failed: {exception.GetType().Name}");
            Services.RuntimeLog.Write("hy-mt2-preload", exception);
            return false;
        }
    }

    private async Task CheckForUpdatesOnStartupAsync()
    {
        try
        {
            var update = await Services.UpdateService.CheckAsync(
                Services.Settings.Updates.ManifestUrl,
                CancellationToken.None);
            if (update.UpdateAvailable)
            {
                _trayIcon?.ShowBalloonTip(
                    5000,
                    "发现译搭子新版本",
                    $"新版本 {update.LatestVersion.ToString(3)} 可在“高级设置与诊断”中下载。",
                    System.Windows.Forms.ToolTipIcon.Info);
            }
        }
        catch (Exception exception)
        {
            StartupTrace.Write($"Update check failed: {exception.GetType().Name}");
            Services.RuntimeLog.Write("startup-update-check", exception);
        }
    }

    private bool TryHandleOfflinePackImport(string[] arguments)
    {
        var commandIndex = Array.FindIndex(
            arguments,
            argument => string.Equals(
                argument,
                "--import-offline-pack",
                StringComparison.OrdinalIgnoreCase));
        if (commandIndex < 0 || commandIndex + 1 >= arguments.Length)
        {
            return false;
        }

        var resultFile = string.Empty;
        var resultIndex = Array.FindIndex(
            arguments,
            argument => string.Equals(
                argument,
                "--result-file",
                StringComparison.OrdinalIgnoreCase));
        if (resultIndex >= 0 && resultIndex + 1 < arguments.Length)
        {
            resultFile = Path.GetFullPath(arguments[resultIndex + 1]);
        }

        try
        {
            var installed = Services.OfflinePackManager.InstallFromZip(arguments[commandIndex + 1]);
            Services.Settings.Offline.DictionaryPackId = installed.Manifest.Id;
            Services.SaveSettings();
            Services.LocalDictionary.Warmup();
            WriteCommandResult(resultFile, $"OK|{installed.Manifest.Id}|{installed.Directory}");
        }
        catch (Exception exception)
        {
            WriteCommandResult(resultFile, $"ERROR|{exception.GetType().Name}|{exception.Message}");
        }

        return true;
    }

    private static void WriteCommandResult(string resultFile, string message)
    {
        if (!string.IsNullOrWhiteSpace(resultFile))
        {
            File.WriteAllText(resultFile, message, new System.Text.UTF8Encoding(false));
        }
    }

    public IReadOnlyList<string> RegisterHotkeys()
    {
        if (_hotkeyService is null || _mainWindow is null)
        {
            return ["全局快捷键服务尚未初始化。"];
        }

        var failures = _hotkeyService.Register(_mainWindow, Services.Settings.Hotkeys);
        _mainWindow.RefreshAfterHotkeyRegistration(failures);
        return failures;
    }

    public async Task<TranslationResult> TranslateAndRecordAsync(
        TranslationRequest request,
        CancellationToken cancellationToken)
    {
        var targetLanguage = LanguageCatalog.ResolveForTask(
            request.TargetLanguage,
            request.Mode,
            request.Text);
        var resolvedRequest = request with { TargetLanguage = targetLanguage };
        var cacheKey = Services.TranslationCache.CreateKey(
            resolvedRequest,
            Services.Settings,
            targetLanguage);
        var cacheAllowed = ModelDisplayCatalog.ShouldUseTranslationCache(
            Services.Settings,
            resolvedRequest.Mode);
        var cacheWriteAllowed = ModelDisplayCatalog.ShouldWriteTranslationCache(
            Services.Settings,
            resolvedRequest.Mode);
        if (!request.BypassCache &&
            cacheAllowed &&
            Services.TranslationCache.TryGet(cacheKey, out var cachedTranslation))
        {
            return new TranslationResult(
                cachedTranslation!,
                "缓存",
                targetLanguage,
                FromCache: true);
        }

        var result = await Services.TranslationService.TranslateAsync(
            resolvedRequest,
            Services.Settings,
            cancellationToken);
        if (cacheWriteAllowed)
        {
            Services.TranslationCache.Set(cacheKey, result.Text);
        }

        try
        {
            Services.HistoryStore.Add(new HistoryItem
            {
                Original = request.Text,
                Translation = result.Text,
                SourceLanguage = result.DetectedLanguage ?? request.SourceLanguage,
                TargetLanguage = LanguageCatalog.GetDisplayName(result.TargetLanguage),
                Provider = result.Provider,
                UsedAi = request.UseAi,
                CreatedAt = DateTimeOffset.Now
            });
        }
        catch (Exception exception)
        {
            StartupTrace.Write($"History write failed: {exception.GetType().Name}");
            Services.RuntimeLog.Write("history-write", exception);
        }

        if (_mainWindow?.IsVisible == true)
        {
            _mainWindow.RefreshHistory();
        }

        return result;
    }

    public async Task<TranslationResult> LookupWordAsync(
        string word,
        CancellationToken cancellationToken)
    {
        if (Services.LocalDictionary.TryLookup(word, out var dictionaryEntry) &&
            dictionaryEntry is not null)
        {
            return new TranslationResult(
                dictionaryEntry.DisplayText,
                $"离线词典 · {dictionaryEntry.PackName}",
                "zh-Hans");
        }

        var targetLanguage = LanguageCatalog.ResolveTarget(LanguageCatalog.Auto, word);
        var request = new TranslationRequest(
            word,
            LanguageCatalog.Auto,
            targetLanguage,
            UseAi: false);
        var cacheKey = Services.TranslationCache.CreateKey(
            request,
            Services.Settings,
            targetLanguage);
        var cacheAllowed = ModelDisplayCatalog.ShouldUseTranslationCache(
            Services.Settings,
            TextProcessingMode.Translate);
        var cacheWriteAllowed = ModelDisplayCatalog.ShouldWriteTranslationCache(
            Services.Settings,
            TextProcessingMode.Translate);
        if (cacheAllowed && Services.TranslationCache.TryGet(cacheKey, out var cached))
        {
            return new TranslationResult(
                cached!,
                "缓存",
                targetLanguage,
                FromCache: true);
        }

        var result = await Services.TranslationService.TranslateAsync(
            request,
            Services.Settings,
            cancellationToken);
        if (cacheWriteAllowed)
        {
            Services.TranslationCache.Set(cacheKey, result.Text);
        }
        return result;
    }

    public void ShowTranslationCard(
        string text,
        string? targetLanguage = null,
        TextProcessingMode mode = TextProcessingMode.Translate,
        TokenBudgetReservation? tokenBudgetReservation = null)
    {
        _selectionToolbar?.Close();
        if (string.IsNullOrWhiteSpace(text))
        {
            ShowQuickInput("没有读取到文字，请粘贴或输入内容。");
            return;
        }

        var window = new FloatingTranslationWindow(
            Services,
            text,
            targetLanguage,
            mode,
            tokenBudgetReservation);
        window.OpenSettingsRequested += (_, _) => _mainWindow?.ShowSettings();
        if (tokenBudgetReservation is not null)
        {
            window.TokenUsageRecorded += (_, _) =>
                _mainWindow?.RefreshTokenUsage();
        }
        window.Show();
    }

    public void ShowQuickInput(string? initialMessage = null)
    {
        _selectionToolbar?.Close();
        var existing = Windows
            .OfType<QuickInputWindow>()
            .FirstOrDefault(window => window.IsVisible);
        if (existing is not null)
        {
            existing.Activate();
            return;
        }

        var window = new QuickInputWindow(Services, initialMessage);
        window.TranslateRequested += (_, request) =>
            ShowTranslationCard(request.Text, request.TargetLanguage);
        window.Show();
    }

    public void ShowMainWindow()
    {
        _selectionToolbar?.Close();
        _mainWindow?.ShowAndActivate();
    }

    public void ShowSettings()
    {
        _selectionToolbar?.Close();
        _mainWindow?.ShowSettings();
    }

    public string? ApplySelectionToolbarSetting()
    {
        if (_mouseHookService is null)
        {
            return "鼠标选区服务尚未初始化。";
        }

        if (!Services.Settings.SelectionToolbar.Enabled)
        {
            _selectionToolbar?.Close();
            _selectionToolbar = null;
        }

        if (_pauseAutoTranslateMenuItem is not null)
        {
            _pauseAutoTranslateMenuItem.Enabled = Services.Settings.SelectionToolbar.AutoTranslate;
            _pauseAutoTranslateMenuItem.Checked = _autoTranslatePaused;
        }

        try
        {
            _mouseHookService.MiddleDragThresholdPixels =
                Services.Settings.Screenshots.MiddleDragThresholdPixels;
            _mouseHookService.MiddleButtonCaptureEnabled =
                Services.Settings.Screenshots.MiddleButtonCaptureEnabled;
            _mouseHookService.MiddleButtonTriggerMode =
                MiddleCaptureModes.Normalize(
                    Services.Settings.Screenshots.MiddleButtonTriggerMode);
            _mouseHookService.Start();
            StartupTrace.Write("Mouse hook started");
            return null;
        }
        catch (Exception exception)
        {
            StartupTrace.Write($"Mouse hook failed: {exception.GetType().Name}");
            Services.RuntimeLog.Write("mouse-hook", exception);
            _mouseHookService.Stop();
            return $"无法启动鼠标选区快捷栏：{exception.Message}";
        }
    }

    public void RequestExit()
    {
        if (_isExiting)
        {
            return;
        }

        _isExiting = true;
        _hotkeyService?.Dispose();
        _mouseHookService?.Dispose();
        _middleDragOverlay?.Close();
        _middleDragOverlay = null;
        _textToSpeechService?.Dispose();
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        foreach (var window in Windows.OfType<Window>().ToList())
        {
            if (ReferenceEquals(window, _mainWindow))
            {
                continue;
            }

            window.Close();
        }

        _mainWindow?.PrepareForExit();
        _mainWindow?.Close();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= SystemEvents_DisplaySettingsChanged;
        _hotkeyService?.Dispose();
        _mouseHookService?.Dispose();
        _textToSpeechService?.Dispose();
        _trayIcon?.Dispose();

        if (_ownsMutex)
        {
            try
            {
                _singleInstanceMutex?.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // The mutex may already have been released during shutdown.
            }
        }

        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }

    private void SystemEvents_DisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(
            new Action(() =>
            {
                _middleDragOverlay?.Cancel();
                _middleDragOverlay = null;
                _selectionToolbar?.Close();
                _selectionToolbar = null;
                foreach (var window in Windows
                             .OfType<Window>()
                             .Where(window =>
                                 window is QuickInputWindow or FloatingChatWindow ||
                                 window is FloatingTranslationWindow { IsPinned: false })
                             .ToList())
                {
                    window.Close();
                }
                ApplySelectionToolbarSetting();
                _mainWindow?.RefreshDisplayLayout();
            }),
            DispatcherPriority.Background);
    }

    private void SetupTrayIcon()
    {
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("打开译搭子", null, (_, _) => ShowMainWindow());
        menu.Items.Add("输入翻译", null, (_, _) => ShowQuickInput());
        menu.Items.Add("截图翻译", null, (_, _) => _ = CaptureAndTranslateAsync());
        _pauseAutoTranslateMenuItem = new System.Windows.Forms.ToolStripMenuItem(
            "暂停自动翻译")
        {
            CheckOnClick = true
        };
        _pauseAutoTranslateMenuItem.CheckedChanged += (_, _) =>
        {
            _autoTranslatePaused = _pauseAutoTranslateMenuItem.Checked;
        };
        menu.Items.Add(_pauseAutoTranslateMenuItem);
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => RequestExit());

        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Text = "译搭子",
            Icon = GetApplicationIcon(),
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => ShowMainWindow();
    }

    private static System.Drawing.Icon GetApplicationIcon()
    {
        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath))
        {
            var icon = System.Drawing.Icon.ExtractAssociatedIcon(processPath);
            if (icon is not null)
            {
                return icon;
            }
        }

        return System.Drawing.SystemIcons.Application;
    }

    private async void HotkeyService_HotkeyPressed(object? sender, HotkeyAction action)
    {
        if (Interlocked.Exchange(ref _hotkeyBusy, 1) != 0)
        {
            return;
        }

        try
        {
            switch (action)
            {
                case HotkeyAction.SelectionTranslation:
                    await CaptureSelectionAndTranslateAsync();
                    break;
                case HotkeyAction.ScreenshotTranslation:
                    await CaptureAndTranslateAsync();
                    break;
                case HotkeyAction.QuickInput:
                    ShowQuickInput();
                    break;
            }
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(
                exception.Message,
                "译搭子",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            Volatile.Write(ref _hotkeyBusy, 0);
        }
    }

    private async Task CaptureSelectionAndTranslateAsync()
    {
        if (_clipboardCaptureService is null)
        {
            return;
        }

        if (!await _selectionCaptureGate.WaitAsync(0))
        {
            return;
        }

        SelectionCaptureResult result;
        try
        {
            result = await _clipboardCaptureService.CaptureSelectedTextAsync();
        }
        finally
        {
            _selectionCaptureGate.Release();
        }

        if (!result.Success || string.IsNullOrWhiteSpace(result.Text))
        {
            ShowQuickInput(result.ErrorMessage ?? "没有读取到选中的文字，请手动输入。");
            return;
        }

        ShowTranslationCard(result.Text);
    }

    private async void MouseHook_SelectionGestureCompleted(
        object? sender,
        MouseSelectionGesture gesture)
    {
        if (_isExiting ||
            !Services.Settings.SelectionToolbar.Enabled ||
            _clipboardCaptureService is null ||
            (DateTime.UtcNow - _lastMouseSelectionCapture).TotalMilliseconds < 650)
        {
            return;
        }

        var processName = GetProcessName(gesture.ProcessId);
        if (!string.IsNullOrWhiteSpace(processName) &&
            (ProcessNameUtility.IsScreenshotTool(processName) ||
             ProcessNameUtility.IsExcluded(
                 Services.Settings.SelectionToolbar.ExcludedProcesses ?? [],
                 processName)))
        {
            StartupTrace.Write($"Selection ignored for process {processName}");
            return;
        }

        _lastMouseSelectionCapture = DateTime.UtcNow;
        await Task.Delay(100);
        if (!await _selectionCaptureGate.WaitAsync(0))
        {
            return;
        }

        SelectionCaptureResult result;
        try
        {
            result = await _clipboardCaptureService.CaptureSelectedTextAsync();
        }
        catch
        {
            return;
        }
        finally
        {
            _selectionCaptureGate.Release();
        }

        if (result.Success && !string.IsNullOrWhiteSpace(result.Text))
        {
            var limitExceeded = false;
            if (Services.Settings.SelectionToolbar.AutoTranslate && !_autoTranslatePaused)
            {
                var translationRoute = UnifiedModelRouteResolver.Resolve(
                    Services.Settings,
                    TextProcessingMode.Translate);
                var isLocalModel = translationRoute is not null
                    ? ModelDisplayCatalog.IsLocalRoute(translationRoute)
                    : ModelDisplayCatalog.IsLocalTranslationModel(Services.Settings);
                var enforceTokenLimit =
                    !isLocalModel ||
                    Services.Settings.SelectionToolbar
                        .AutoTranslateIncludeLocalModelsInTokenLimit;
                TokenBudgetReservation? tokenReservation = null;
                var reserved = !enforceTokenLimit ||
                               Services.TokenUsageStore.TryReserve(
                                   TokenUsageScope.AutoSelection,
                                   DailyTokenUsageStore.EstimateRequestTokens(result.Text),
                                   Services.Settings.SelectionToolbar
                                       .AutoTranslateDailyTokenLimit,
                                   out tokenReservation);
                if (reserved)
                {
                    ShowTranslationCard(
                        result.Text,
                        tokenBudgetReservation: tokenReservation);
                    _mainWindow?.RefreshTokenUsage();
                }
                else
                {
                    limitExceeded = true;
                    ShowSelectionToolbar(result.Text, gesture, processName);
                }
            }
            else
            {
                ShowSelectionToolbar(result.Text, gesture, processName);
            }

            if (limitExceeded)
            {
                _selectionToolbar?.SetStatus("今日自动划词 Token 额度已用完");
            }
        }
    }

    private void MouseHook_PointerPressed(object? sender, MouseSelectionGesture gesture)
    {
        if (_isExiting)
        {
            return;
        }

        var clickedRoot = GlobalMouseHookService.GetRootOwnerWindowAtPoint(
            gesture.ScreenX,
            gesture.ScreenY);

        var transientWindows = Windows
            .OfType<Window>()
            .Where(window =>
                window.IsVisible &&
                (window is SelectionToolbarWindow or QuickInputWindow or FloatingChatWindow ||
                 window is FloatingTranslationWindow { IsPinned: false }))
            .ToList();

        foreach (var window in transientWindows)
        {
            var handle = new WindowInteropHelper(window).Handle;
            var windowRoot = GlobalMouseHookService.GetRootOwnerWindow(handle);
            if (clickedRoot == IntPtr.Zero || windowRoot == IntPtr.Zero || clickedRoot != windowRoot)
            {
                window.Close();
            }
        }
    }

    private void MouseHook_MiddleDragStarted(object? sender, MiddleDragGesture gesture)
    {
        if (_isExiting ||
            !Services.Settings.Screenshots.MiddleButtonCaptureEnabled ||
            gesture.ProcessId == (uint)Environment.ProcessId ||
            _middleDragOverlay is not null)
        {
            return;
        }

        _middleDragCancelled = false;
        StartupTrace.Write("Middle drag started");
        var overlay = new MiddleDragOverlayWindow(gesture.StartX, gesture.StartY);
        overlay.Cancelled += (_, _) =>
        {
            _middleDragCancelled = true;
            _middleDragOverlay = null;
        };
        _middleDragOverlay = overlay;
        overlay.Show();
        overlay.UpdateSelection(gesture.CurrentX, gesture.CurrentY);
    }

    private void MouseHook_MiddleClickCaptureRequested(object? sender, EventArgs e)
    {
        if (!_isExiting)
        {
            _ = CaptureAndTranslateAsync();
        }
    }

    private void MouseHook_MiddleDragMoved(object? sender, MiddleDragGesture gesture)
    {
        StartupTrace.Write(
            $"Middle drag move start={gesture.StartX},{gesture.StartY} " +
            $"current={gesture.CurrentX},{gesture.CurrentY} " +
            $"maximum={gesture.MaximumX},{gesture.MaximumY}");
        _middleDragOverlay?.UpdateSelection(gesture.CurrentX, gesture.CurrentY);
    }

    private async void MouseHook_MiddleDragCompleted(object? sender, MiddleDragGesture gesture)
    {
        var overlay = _middleDragOverlay;
        _middleDragOverlay = null;
        var cancelled = _middleDragCancelled;
        _middleDragCancelled = false;
        overlay?.Close();
        StartupTrace.Write(
            $"Middle drag completed cancelled={cancelled} " +
            $"start={gesture.StartX},{gesture.StartY} end={gesture.CurrentX},{gesture.CurrentY}");
        if (cancelled ||
            _isExiting ||
            !Services.Settings.Screenshots.MiddleButtonCaptureEnabled)
        {
            return;
        }

        var monitorLayout = MonitorLayoutService.GetForPoint(
            gesture.StartX,
            gesture.StartY);
        var minimumWidth = ScreenSelectionGeometry.ScaleThresholdForDpi(
            Math.Max(8, Services.Settings.Screenshots.MinimumSelectionPixels),
            monitorLayout.DpiScaleX);
        var minimumHeight = ScreenSelectionGeometry.ScaleThresholdForDpi(
            Math.Max(8, Services.Settings.Screenshots.MinimumSelectionPixels),
            monitorLayout.DpiScaleY);
        var currentRectangle = ScreenSelectionGeometry.Normalize(
            gesture.StartX,
            gesture.StartY,
            gesture.CurrentX,
            gesture.CurrentY,
            minimumWidth,
            minimumHeight);
        var maximumRectangle = ScreenSelectionGeometry.Normalize(
            gesture.StartX,
            gesture.StartY,
            gesture.MaximumX,
            gesture.MaximumY,
            minimumWidth,
            minimumHeight);
        var currentIsAtStart =
            Math.Abs(gesture.CurrentX - gesture.StartX) <= minimumWidth &&
            Math.Abs(gesture.CurrentY - gesture.StartY) <= minimumHeight;
        var rectangle = currentRectangle;
        if (currentRectangle is null ||
            (currentIsAtStart && maximumRectangle is not null))
        {
            rectangle = maximumRectangle ?? currentRectangle;
        }
        if (rectangle is null)
        {
            return;
        }

        if (!await _screenshotCaptureGate.WaitAsync(0))
        {
            return;
        }

        try
        {
            StartupTrace.Write("Middle drag OCR started");
            await Task.Delay(100);
            using var screenshot = CaptureScreenRegion(rectangle.Value);
            await RecognizeAndShowScreenshotAsync(screenshot);
            StartupTrace.Write("Middle drag OCR and translation card completed");
        }
        catch (Exception exception)
        {
            ShowQuickInput($"截图文字识别失败：{exception.Message}");
        }
        finally
        {
            _screenshotCaptureGate.Release();
        }
    }

    private void ShowSelectionToolbar(
        string selectedText,
        MouseSelectionGesture gesture,
        string? processName)
    {
        _selectionToolbar?.Close();

        var toolbar = new SelectionToolbarWindow(
            selectedText,
            processName,
            Services.Settings.SelectionToolbar.Actions);
        _selectionToolbar = toolbar;
        toolbar.TranslateRequested += (_, _) =>
            ShowTranslationCard(selectedText);
        toolbar.ChatRequested += (_, _) =>
        {
            var chat = new FloatingChatWindow(Services, selectedText);
            chat.Show();
        };
        toolbar.TaskRequested += (_, code) =>
        {
            if (Enum.TryParse<TextProcessingMode>(
                    code,
                    ignoreCase: true,
                    out var mode))
            {
                var route = UnifiedModelRouteResolver.Resolve(
                    Services.Settings,
                    mode);
                var targetLanguage = route?.Route?.OutputLanguage;
                if (string.IsNullOrWhiteSpace(targetLanguage) ||
                    string.Equals(
                        targetLanguage,
                        LanguageCatalog.Auto,
                        StringComparison.OrdinalIgnoreCase))
                {
                    targetLanguage = Services.Settings.DefaultTargetLanguage;
                }
                ShowTranslationCard(
                    selectedText,
                    targetLanguage,
                    mode: mode);
            }
        };
        toolbar.SpeakRequested += async (_, _) =>
        {
            try
            {
                if (_textToSpeechService is not null)
                {
                    await _textToSpeechService.SpeakAsync(selectedText);
                    toolbar.SetStatus("正在播放");
                }
            }
            catch (Exception exception)
            {
                toolbar.SetStatus(exception is TranslationServiceException
                    ? exception.Message
                    : "朗读失败");
            }
        };
        toolbar.ExcludeApplicationRequested += (_, application) =>
        {
            try
            {
                var normalized = ProcessNameUtility.Normalize(application);
                var excluded = Services.Settings.SelectionToolbar.ExcludedProcesses ?? [];
                if (!excluded.Any(item => string.Equals(
                        item,
                        normalized,
                        StringComparison.OrdinalIgnoreCase)))
                {
                    excluded.Add(normalized);
                    Services.Settings.SelectionToolbar.ExcludedProcesses = excluded
                        .OrderBy(item => item, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    Services.SaveSettings();
                    _mainWindow?.RefreshSelectionExclusions();
                }

                _trayIcon?.ShowBalloonTip(
                    2500,
                    "已排除应用",
                    $"{normalized}.exe 将不再触发鼠标选区工具。",
                    System.Windows.Forms.ToolTipIcon.Info);
            }
            catch (Exception exception)
            {
                StartupTrace.Write($"Exclude application failed: {exception.GetType().Name}");
            }
        };
        toolbar.Closed += (_, _) =>
        {
            if (ReferenceEquals(_selectionToolbar, toolbar))
            {
                _selectionToolbar = null;
            }
        };
        toolbar.ShowAt(gesture.ScreenX, gesture.ScreenY);
    }

    private static string? GetProcessName(uint processId)
    {
        if (processId == 0)
        {
            return null;
        }

        try
        {
            return Process.GetProcessById((int)processId).ProcessName;
        }
        catch (Exception exception) when (
            exception is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    private async Task CaptureAndTranslateAsync()
    {
        if (_screenOcrService is null || !await _screenshotCaptureGate.WaitAsync(0))
        {
            return;
        }

        try
        {
            var overlay = new ScreenshotOverlayWindow();
            if (overlay.ShowDialog() != true || overlay.CapturedImage is null)
            {
                return;
            }

            using var screenshot = overlay.CapturedImage;
            await RecognizeAndShowScreenshotAsync(screenshot);
        }
        catch (Exception exception)
        {
            ShowQuickInput($"截图文字识别失败：{exception.Message}");
        }
        finally
        {
            _screenshotCaptureGate.Release();
        }
    }

    private async Task RecognizeAndShowScreenshotAsync(System.Drawing.Bitmap screenshot)
    {
        if (_screenOcrService is null)
        {
            throw new InvalidOperationException("截图 OCR 服务尚未初始化。");
        }

        var text = await _screenOcrService.RecognizeAsync(screenshot);
        ShowTranslationCard(text);
    }

    private static System.Drawing.Bitmap CaptureScreenRegion(System.Drawing.Rectangle rectangle)
    {
        var bitmap = new System.Drawing.Bitmap(
            Math.Max(1, rectangle.Width),
            Math.Max(1, rectangle.Height),
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            using var graphics = System.Drawing.Graphics.FromImage(bitmap);
            graphics.CopyFromScreen(
                rectangle.Left,
                rectangle.Top,
                0,
                0,
                new System.Drawing.Size(rectangle.Width, rectangle.Height));
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    private void App_DispatcherUnhandledException(
        object sender,
        DispatcherUnhandledExceptionEventArgs e)
    {
        Services.RuntimeLog.Write("dispatcher-unhandled", e.Exception);
        System.Windows.MessageBox.Show(
            $"程序遇到未处理的问题：{e.Exception.Message}",
            "译搭子",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }

    private static void TaskScheduler_UnobservedTaskException(
        object? sender,
        UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();
    }
}
