using System.Net;
using System.Drawing;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using YiDaZi.Models;
using YiDaZi.Services;

var assertions = 0;
var dataDirectory = Path.Combine(
    Path.GetTempPath(),
    "YiDaZiSmokeTests",
    Guid.NewGuid().ToString("N"));
var previousDataDirectoryOverride =
    Environment.GetEnvironmentVariable("YIDAZI_TEST_DATA_DIR");

try
{
    Environment.SetEnvironmentVariable("YIDAZI_TEST_DATA_DIR", null);
    var pathTestDirectory = Path.Combine(dataDirectory, "path-resolution");
    var fallbackDirectory = Path.Combine(pathTestDirectory, "fallback");
    var bootstrapTarget = Path.Combine(pathTestDirectory, "D-drive-layout", "翻译搭子");
    var bootstrapFile = Path.Combine(pathTestDirectory, "bootstrap.json");
    var defaultPaths = AppPaths.Create(bootstrapFile, fallbackDirectory);
    AssertEqual(
        Path.GetFullPath(fallbackDirectory),
        defaultPaths.RootDirectory,
        "没有引导文件时使用默认数据目录");
    File.WriteAllText(
        bootstrapFile,
        JsonSerializer.Serialize(new { dataRoot = bootstrapTarget }),
        Encoding.UTF8);
    var configuredPaths = AppPaths.Create(bootstrapFile, fallbackDirectory);
    AssertEqual(
        Path.GetFullPath(bootstrapTarget),
        configuredPaths.RootDirectory,
        "bootstrap 引导数据目录生效");
    AssertEqual(
        Path.GetFullPath(bootstrapFile),
        configuredPaths.DataRootSource,
        "bootstrap 文件路径可诊断");
    File.WriteAllText(bootstrapFile, "{\"dataRoot\":\"relative\"}", Encoding.UTF8);
    AssertThrows<InvalidDataException>(
        () => AppPaths.Create(bootstrapFile, fallbackDirectory),
        "拒绝相对数据目录并禁止静默回退");
    File.WriteAllText(bootstrapFile, "{invalid-json", Encoding.UTF8);
    AssertThrows<InvalidDataException>(
        () => AppPaths.Create(bootstrapFile, fallbackDirectory),
        "损坏的引导文件不会静默回退");
    Environment.SetEnvironmentVariable("YIDAZI_TEST_DATA_DIR", dataDirectory);

    AssertEqual(
        "en",
        LanguageCatalog.ResolveTarget("auto", "今天需要完成项目说明。"),
        "中文自动目标");
    AssertEqual(
        "zh-Hans",
        LanguageCatalog.ResolveTarget("auto", "Please review the report."),
        "英文自动目标");
    AssertEqual(
        "zh-Hans",
        LanguageCatalog.ResolveTarget(
            "auto",
            "GitHub 2026/02/11\n" +
            "GitHub - ayshptk/harness-cli: Run any coding agent from a single CLI · GitHub\n" +
            "Run Claude Code with a prompt harness. 中"),
        "单个中文杂字符不会把英文网页卡片判成英译英");
    AssertEqual(
        "zh-Hans",
        LanguageCatalog.ResolveTarget(
            "auto",
            "This long English description mentions 中文 once but remains an English article."),
        "英文长文中的少量中文不会改变整体翻译方向");
    AssertEqual(
        "en",
        LanguageCatalog.ResolveTarget("auto", "请检查本次 API 发布说明。"),
        "中文夹英文术语仍译成英语");
    AssertEqual(
        "en",
        LanguageCatalog.ResolveTarget("auto", "好"),
        "单个中文词按中译英处理");
    AssertEqual(
        "zh-Hans",
        LanguageCatalog.ResolveTarget("auto", "これは日本語の文章です。"),
        "日文自动目标为中文");
    AssertTrue(
        ClipboardCaptureService.IsLegacyTextMarker(
            "\uE000YiDaZi-558c963b976d47738fb09d62b4687e67\uE001"),
        "识别旧版划词剪贴板哨兵");
    AssertFalse(
        ClipboardCaptureService.IsLegacyTextMarker("YiDaZi-558c963b976d47738fb09d62b4687e67"),
        "普通 YiDaZi 文本不会被误判为哨兵");
    AssertFalse(
        ClipboardCaptureService.IsLegacyTextMarker(
            "\uE000YiDaZi-not-a-guid\uE001"),
        "格式不完整的哨兵不会被误判");
    AssertEqual(
        "zh-Hans",
        LanguageCatalog.ResolveTarget("auto", "이것은 한국어 문장입니다."),
        "韩文自动目标为中文");
    AssertEqual(
        "zh-Hans",
        LanguageCatalog.ResolveForTask(
            "auto",
            TextProcessingMode.Answer,
            "昨天十条重点新闻"),
        "中文问答自动使用中文回答");
    AssertEqual(
        "en",
        LanguageCatalog.ResolveForTask(
            "auto",
            TextProcessingMode.Explain,
            "Explain circuit breakers."),
        "英文解释自动使用英文回答");
    AssertEqual(
        "zh-Hans",
        LanguageCatalog.ResolveForTask(
            "auto",
            TextProcessingMode.Chat,
            "请解释这个 API。"),
        "中文聊天自动使用中文回答");
    AssertEqual(
        "en",
        LanguageCatalog.ResolveForTask(
            "en",
            TextProcessingMode.Answer,
            "中文问题"),
        "显式目标语言覆盖自动任务语言");
    AssertEqual(
        "昨天十条重点新闻",
        AnswerTaskPolicy.BuildQuestion("昨天十条重点新闻"),
        "短新闻问答输入直接作为用户问题");
    AssertEqual(
        "请基于这段资料回答其核心问题。",
        AnswerTaskPolicy.BuildQuestion(
            "这是一段没有明确提问的长资料。" + new string('内', 160)),
        "长资料输入使用默认问答问题");
    AssertEqual(
        "ja",
        LanguageCatalog.ResolveTarget("ja", "Hello"),
        "固定目标语言");
    AssertEqual(
        "Ctrl+Alt+T",
        HotkeyGesture.TryParse("Ctrl+Alt+T", out var selectionHotkey)
            ? selectionHotkey!.DisplayText
            : "invalid",
        "默认划词快捷键");
    AssertTrue(
        HotkeyGesture.TryParse("Ctrl+Alt+Space", out _),
        "空格可以作为快捷键按键");
    AssertFalse(
        HotkeyGesture.TryParse("T", out _),
        "不允许无修饰键快捷键");
    AssertTrue(
        StartupOptions.IsBackgroundLaunch(["--background"]),
        "识别开机后台启动参数");
    AssertFalse(
        StartupOptions.IsBackgroundLaunch([]),
        "普通启动不进入后台");
    AssertEqual(
        OfflineRoutingModes.OnlineFirst,
        new AppSettings().Offline.RoutingMode,
        "默认在线优先路由");
    AssertTrue(new AppSettings().Cache.Enabled, "默认启用翻译缓存");
    AssertEqual(0, new AppSettings().Cache.MaximumEntries, "缓存条数默认不限制");
    AssertEqual(0, new AppSettings().Cache.RetentionDays, "缓存默认永久保留");
    AssertFalse(
        new AppSettings().Cache.UseForRepeatedTranslations,
        "默认不用缓存替代重复翻译");
    AssertTrue(
        new AppSettings().Screenshots.MiddleButtonCaptureEnabled,
        "默认启用中键拖动截图");
    AssertEqual(
        MiddleCaptureModes.LongPressToCapture,
        new AppSettings().Screenshots.MiddleButtonTriggerMode,
        "默认中键长按进入截图模式并保留单击");
    AssertEqual(
        MiddleCaptureModes.Drag,
        MiddleCaptureModes.Normalize("drag"),
        "中键兼容拖动模式可显式选择");
    AssertEqual(
        MiddleCaptureModes.LongPressToCapture,
        MiddleCaptureModes.Normalize("click-to-capture"),
        "旧单击触发配置迁移为长按触发");
    AssertEqual(
        8,
        new AppSettings().Screenshots.MiddleDragThresholdPixels,
        "默认中键拖动阈值");
    AssertEqual(
        "本地 Hy-MT2 · 1.8B",
        ModelDisplayCatalog.GetFriendlyModelName("hy-mt2:1.8b-q8"),
        "Hy-MT2 主界面友好名称");
    AssertEqual(
        "本地 Qwen3.5 9B",
        ModelDisplayCatalog.GetFriendlyModelName("qwen3.5:9b"),
        "Qwen 主界面友好名称");
    var hyMt2RuntimeSettings = new AppSettings
    {
        Offline = new OfflineSettings
        {
            HyMt2 = new HyMt2Settings
            {
                FastModel = "hy-mt2:1.8b-q8",
                ContextTokens = 4096,
                KeepAliveMinutes = 10,
                ActiveProfile = HyMt2ModelProfiles.Fast
            },
            LocalAi = new LocalAiSettings
            {
                BaseUrl = "http://127.0.0.1:11434",
                Model = "qwen3.5:9b"
            }
        },
        ApiConfiguration = new UnifiedApiSettings
        {
            Initialized = true,
            Services =
            [
                new ApiServiceProfile
                {
                    Id = "hy-runtime-service",
                    Name = "本机 Ollama",
                    Kind = ApiServiceKinds.Ollama,
                    BaseUrl = "http://127.0.0.1:11500",
                    IsEnabled = true
                }
            ],
            Models =
            [
                new ModelProfile
                {
                    Id = "hy-runtime-quality",
                    ServiceId = "hy-runtime-service",
                    ModelId = "hy-mt2:7b-q4",
                    DisplayName = "本地 Hy-MT2 · 7B",
                    Capabilities = [.. ModelCapabilities.TranslationOnly],
                    ContextTokens = 32768,
                    KeepAliveMinutes = 25,
                    IsEnabled = true
                }
            ],
            TaskRoutes =
            [
                new TaskModelRoute
                {
                    Task = ModelCapabilities.Translate,
                    PrimaryModelId = "hy-runtime-quality",
                    OutputLanguage = LanguageCatalog.Auto,
                    Tone = "neutral"
                }
            ]
        }
    };
    var hyMt2RuntimeProfile = HyMt2RuntimeCatalog.Resolve(hyMt2RuntimeSettings);
    AssertEqual(
        "hy-mt2:7b-q4",
        hyMt2RuntimeProfile.ModelId,
        "Hy-MT2 预加载跟随实际翻译路由");
    AssertEqual(8192, hyMt2RuntimeProfile.ContextTokens, "Hy-MT2 预加载上下文跟随模型路由");
    AssertEqual(25, hyMt2RuntimeProfile.KeepAliveMinutes, "Hy-MT2 预加载保留时间跟随模型路由");
    AssertEqual(
        "http://127.0.0.1:11500",
        hyMt2RuntimeProfile.BaseUrl,
        "Hy-MT2 预加载地址跟随实际服务路由");
    hyMt2RuntimeSettings.ApiConfiguration.Models.Add(new ModelProfile
    {
        Id = "preload-general-local",
        ServiceId = "hy-runtime-service",
        ModelId = "qwen3.5:9b",
        DisplayName = "本地 Qwen",
        Capabilities = [.. ModelCapabilities.General],
        ContextTokens = 16384,
        KeepAliveMinutes = 30,
        IsEnabled = true
    });
    hyMt2RuntimeSettings.Offline.PreloadModelId = "preload-general-local";
    var genericPreloadProfile = HyMt2RuntimeCatalog.Resolve(hyMt2RuntimeSettings);
    AssertEqual(
        "qwen3.5:9b",
        genericPreloadProfile.ModelId,
        "启动预加载可选择任意本地模型");
    AssertEqual(
        16384,
        genericPreloadProfile.ContextTokens,
        "任意本地模型预加载使用自己的上下文配置");
    AssertEqual(
        "http://127.0.0.1:11500",
        OllamaRuntimeCatalog.ResolveBaseUrl(hyMt2RuntimeSettings),
        "Ollama 状态检测跟随实际服务地址");
    var reverseSelection = ScreenSelectionGeometry.Normalize(
        1200,
        800,
        900,
        500,
        12,
        12);
    AssertTrue(reverseSelection is not null, "中键反向框选可识别");
    AssertEqual(900, reverseSelection!.Value.Left, "中键选区左边界");
    AssertEqual(500, reverseSelection.Value.Top, "中键选区上边界");
    AssertEqual(300, reverseSelection.Value.Width, "中键选区宽度");
    AssertEqual(300, reverseSelection.Value.Height, "中键选区高度");
    AssertTrue(
        ScreenSelectionGeometry.Normalize(-1200, 300, -1195, 306, 12, 12) is null,
        "中键过小框选自动取消");
    AssertTrue(
        ScreenSelectionGeometry.ExceedsDragThreshold(10, 10, 18, 10, 8),
        "中键拖动阈值判断");
    AssertEqual(
        12,
        ScreenSelectionGeometry.ScaleThresholdForDpi(8, 1.5),
        "150% DPI 下中键阈值换算");
    AssertEqual(
        8,
        ScreenSelectionGeometry.ScaleThresholdForDpi(8, 1.0),
        "100% DPI 下中键阈值换算");
    AssertEqual(
        10,
        ScreenSelectionGeometry.ScaleThresholdForDpi(8, 1.25),
        "125% DPI 下中键阈值换算");
    var primaryMonitorLayout = MonitorLayoutService.GetForPoint(1, 1);
    AssertTrue(primaryMonitorLayout.Width > 0, "中键捕获可读取当前显示器宽度");
    AssertTrue(primaryMonitorLayout.Height > 0, "中键捕获可读取当前显示器高度");
    AssertTrue(primaryMonitorLayout.DpiScaleX >= 1d, "中键捕获读取当前显示器 DPI");
    AssertTrue(
        ScreenSelectionGeometry.ScaleThresholdForDpi(
            8,
            primaryMonitorLayout.DpiScaleX) >= 8,
        "中键阈值按当前显示器 DPI 动态计算");
    var leftMonitorSelection = ScreenSelectionGeometry.Normalize(
        -50,
        200,
        -500,
        420,
        12,
        12);
    AssertEqual(-500, leftMonitorSelection!.Value.Left, "左侧副屏负坐标选区");
    var localCacheSettings = new AppSettings
    {
        FastTranslationProvider = FastTranslationProviders.LocalHyMt2,
        Cache = new TranslationCacheSettings
        {
            Enabled = true,
            UseForRepeatedTranslations = true
        }
    };
    AssertFalse(
        ModelDisplayCatalog.ShouldUseTranslationCache(
            localCacheSettings,
            TextProcessingMode.Translate),
        "本地模型始终跳过缓存替代");
    var freeCloudCacheSettings = new AppSettings
    {
        FastTranslationProvider = FastTranslationProviders.Ai,
        Ai = new AiTranslatorSettings
        {
            ProviderPreset = AiProviderPresets.Glm,
            BaseUrl = "https://mock.local/v1",
            Model = "glm-4.7-flash",
            ProtectedApiKey = "configured"
        },
        Cache = new TranslationCacheSettings
        {
            Enabled = true,
            UseForRepeatedTranslations = true
        }
    };
    AssertFalse(
        ModelDisplayCatalog.ShouldUseTranslationCache(
            freeCloudCacheSettings,
            TextProcessingMode.Translate),
        "免费云端模型始终跳过缓存替代");
    var unconfiguredRouteSettings = new AppSettings
    {
        ApiConfiguration = new UnifiedApiSettings
        {
            Initialized = true,
            Services =
            [
                new ApiServiceProfile
                {
                    Id = "unconfigured-service",
                    Name = "未填写密钥",
                    Kind = ApiServiceKinds.OpenAiCompatible,
                    BaseUrl = "https://example.invalid/v1",
                    IsEnabled = true
                }
            ],
            Models =
            [
                new ModelProfile
                {
                    Id = "unconfigured-model",
                    ServiceId = "unconfigured-service",
                    ModelId = "unconfigured-model",
                    DisplayName = "未配置模型",
                    Capabilities = [.. ModelCapabilities.General],
                    IsEnabled = true
                }
            ],
            TaskRoutes =
            [
                new TaskModelRoute
                {
                    Task = ModelCapabilities.Explain,
                    PrimaryModelId = "unconfigured-model"
                }
            ]
        }
    };
    AssertTrue(
        UnifiedModelRouteResolver.Resolve(
            unconfiguredRouteSettings,
            TextProcessingMode.Explain) is null,
        "未配置密钥的服务不产生可执行路由");
    AssertEqual(
        0,
        UnifiedModelRouteResolver.GetModelsForTask(
            unconfiguredRouteSettings,
            TextProcessingMode.Explain).Count,
        "未配置服务不进入任务模型下拉");
    unconfiguredRouteSettings.ApiConfiguration.Services[0].ProtectedApiKey = "configured";
    AssertTrue(
        UnifiedModelRouteResolver.Resolve(
            unconfiguredRouteSettings,
            TextProcessingMode.Explain) is not null,
        "补齐密钥后路由恢复可用");
    var offlineTaskDisplaySettings = new AppSettings
    {
        Ai = freeCloudCacheSettings.Ai,
        TextTaskModelMode = TextTaskModelModes.Auto,
        Offline = new OfflineSettings
        {
            RoutingMode = OfflineRoutingModes.OfflineOnly,
            LocalAi = new LocalAiSettings
            {
                BaseUrl = "http://127.0.0.1:11434",
                Model = "qwen3.5:9b"
            }
        }
    };
    AssertEqual(
        "本地 Qwen3.5 9B",
        ModelDisplayCatalog.GetTextTaskModelDisplay(offlineTaskDisplaySettings),
        "仅离线时显示本地文字模型");
    offlineTaskDisplaySettings.TextTaskModelMode = TextTaskModelModes.Disabled;
    AssertFalse(
        ModelDisplayCatalog.IsTextTaskAvailable(offlineTaskDisplaySettings),
        "停用文字任务模型后不可执行");
    AssertEqual("hy-mt2:1.8b-q8", new AppSettings().Offline.HyMt2.FastModel, "Hy-MT2 快速模型默认值");
    AssertEqual("hy-mt2:7b-q4", new AppSettings().Offline.HyMt2.QualityModel, "Hy-MT2 高质量模型默认值");
    AssertEqual(HyMt2ModelProfiles.Fast, new AppSettings().Offline.HyMt2.ActiveProfile, "Hy-MT2 默认档位");
    AssertFalse(
        new AppSettings().Offline.HyMt2.PreloadWithApp,
        "Hy-MT2 默认不随应用预加载");
    AssertTrue(
        new AppSettings().Offline.LocalAi.DisableThinking,
        "本地通用模型默认关闭思考");
    AssertTrue(
        new AppSettings().ApplicationStartup.Enabled,
        "默认启用应用开机自启动");
    AssertTrue(
        new AppSettings().Offline.StartLocalModelWithApp,
        "默认随应用启动本地模型服务");
    AssertTrue(
        new AppSettings().SelectionToolbar.Actions.Contains(
            SelectionActionCodes.Explain,
            StringComparer.OrdinalIgnoreCase) &&
        new AppSettings().SelectionToolbar.Actions.Contains(
            SelectionActionCodes.Summarize,
            StringComparer.OrdinalIgnoreCase),
        "划词快捷栏默认包含解释和总结");
    AssertEqual(
        SelectionActionCodes.Explain,
        SelectionActionCatalog.Normalize(
            [SelectionActionCodes.Chat, SelectionActionCodes.Explain])[1],
        "划词快捷栏保留用户顺序");
    AssertFalse(
        TextTaskCatalog.UserFacingTasks.Any(task =>
            task.Mode == TextProcessingMode.Meaning),
        "文字任务界面不再显示重复的含义入口");
    AssertFalse(
        SelectionActionCatalog.All.Any(action =>
            string.Equals(
                action.Code,
                SelectionActionCodes.Meaning,
                StringComparison.OrdinalIgnoreCase)),
        "划词快捷栏不再提供含义入口");
    AssertFalse(
        SelectionActionCatalog.Normalize(
                [SelectionActionCodes.Translate, SelectionActionCodes.Meaning])
            .Contains(SelectionActionCodes.Meaning, StringComparer.OrdinalIgnoreCase),
        "旧版含义快捷项在加载时被移除");
    AssertEqual(
        TextTaskModelModes.Auto,
        new AppSettings().TextTaskModelMode,
        "文字任务模型默认自动选择");
    AssertEqual("neutral", new AppSettings().DefaultTone, "默认语气");
    AssertTrue(
        HyMt2PromptBuilder.IsTencentHyMt2Model("registry.local/HY_MT2-7B:Q4_K_M"),
        "识别 Hy-MT2 模型名称变体");
    AssertFalse(
        HyMt2PromptBuilder.IsTencentHyMt2Model("qwen3.5:9b"),
        "普通 Ollama 模型不误判为 Hy-MT2");
    var taskPromptExpectations = new Dictionary<TextProcessingMode, string>
    {
        [TextProcessingMode.Translate] = "Translate the text",
        [TextProcessingMode.Polish] = "Improve grammar",
        [TextProcessingMode.Summarize] = "Summarize",
        [TextProcessingMode.Explain] = "Explain",
        [TextProcessingMode.Meaning] = "literal meaning",
        [TextProcessingMode.Answer] = "Answer the user's question",
        [TextProcessingMode.Chat] = "Respond directly",
        [TextProcessingMode.Rewrite] = "Rewrite",
        [TextProcessingMode.Expand] = "Expand"
    };
    foreach (var expectation in taskPromptExpectations)
    {
        var taskPrompt = GeneralTaskPromptBuilder.BuildInstructions(
            new TranslationRequest(
                "text",
                LanguageCatalog.Auto,
                "zh-Hans",
                UseAi: false,
                expectation.Key),
            null);
        AssertTrue(
            taskPrompt.Contains(expectation.Value, StringComparison.Ordinal),
            $"通用任务提示词：{expectation.Key}");
    }
    AssertFalse(
        ReasoningEfforts.IsAvailable(
            new ModelProfile
            {
                SupportsThinking = true,
                DisableThinking = true
            }),
        "模型默认关闭思考时不允许选择思考强度");
    AssertEqual(
        ReasoningEfforts.Off,
        ReasoningEfforts.ResolveForModel(
            new ModelProfile
            {
                SupportsThinking = true,
                DisableThinking = true
            },
            ReasoningEfforts.High),
        "默认关闭思考会强制请求使用关闭状态");
    var previewPreset = new PromptPreset
    {
        Id = "preview-general-prompt",
        Task = ModelCapabilities.Explain,
        Name = "预览方案",
        Template = "PREVIEW_TASK {source_text}",
        IsDefault = true
    };
    var previewSettings = new AppSettings
    {
        Prompts = new PromptSettings
        {
            Initialized = true,
            GeneralAdditionalPrompt = "PREVIEW_GLOBAL",
            ModelAdditionalPrompts =
            {
                ["preview-model"] = "PREVIEW_MODEL_ONLY"
            }
        },
        ApiConfiguration = new UnifiedApiSettings
        {
            Initialized = true,
            Services =
            [
                new ApiServiceProfile
                {
                    Id = "preview-service",
                    Name = "预览服务",
                    Kind = ApiServiceKinds.Ollama,
                    Protocol = "ollama",
                    BaseUrl = "http://127.0.0.1:11434",
                    IsEnabled = true
                }
            ],
            Models =
            [
                new ModelProfile
                {
                    Id = "preview-model",
                    ServiceId = "preview-service",
                    ModelId = "preview-general",
                    DisplayName = "预览通用模型",
                    Capabilities = [.. ModelCapabilities.General],
                    IsEnabled = true
                }
            ],
            PromptPresets = [previewPreset],
            TaskRoutes =
            [
                new TaskModelRoute
                {
                    Task = ModelCapabilities.Explain,
                    PrimaryModelId = "preview-model",
                    PromptPresetId = previewPreset.Id
                }
            ]
        }
    };
    var executionPreview = PromptExecutionPreviewBuilder.Build(
        previewSettings,
        new TranslationRequest(
            "预览原文",
            LanguageCatalog.Auto,
            "zh-Hans",
            UseAi: false,
            Mode: TextProcessingMode.Explain),
        previewPreset.Template);
    AssertTrue(
        executionPreview.Instructions.Contains(
            "PREVIEW_GLOBAL",
            StringComparison.Ordinal) &&
        executionPreview.Instructions.Contains(
            "PREVIEW_MODEL_ONLY",
            StringComparison.Ordinal) &&
        executionPreview.Instructions.Contains(
            "PREVIEW_TASK",
            StringComparison.Ordinal),
        "提示词预览复用真实通用模型和执行请求规则");
    AssertEqual(
        "含义",
        TextTaskCatalog.GetTaskName(TextProcessingMode.Meaning),
        "含义任务名称");
    AssertEqual(
        "问答",
        TextTaskCatalog.GetTaskName(TextProcessingMode.Answer),
        "问答任务名称");
    AssertEqual(
        "聊天",
        TextTaskCatalog.GetTaskName(TextProcessingMode.Chat),
        "聊天任务名称");
    AssertEqual(
        "微服务熔断器如何工作",
        ChatTitleGenerator.Build(
            "请解释一下：微服务熔断器如何工作？",
            contextText: null),
        "聊天标题去掉泛化指令并保留主题");
    AssertEqual(
        "解释：支付重试导致重复扣款",
        ChatTitleGenerator.Build(
            "解释一下",
            "支付重试导致重复扣款。\nCURRENT_RESULT:\n建议增加幂等键。"),
        "泛化提问从上下文生成聊天标题");
    AssertTrue(
        ChatTitleGenerator.IsAutomaticTitle("基于选区提问") &&
        ChatTitleGenerator.IsAutomaticTitle("新对话"),
        "旧聊天占位标题可自动升级");
    AssertTrue(
        ChatTitleGenerator.Build(
            new string('长', 80),
            contextText: null).Length <= 25,
        "自动聊天标题限制显示长度");

    var hyMt2Prompt = HyMt2PromptBuilder.BuildUserPrompt(
        new TranslationRequest("怎么回事", "auto", "en", UseAi: false),
        "怎么回事",
        "保留 GitHub 标识符。");
    AssertTrue(
        hyMt2Prompt.Contains("into English", StringComparison.Ordinal),
        "Hy-MT2 使用完整目标语言名");
    AssertTrue(
        hyMt2Prompt.Contains("Do not answer questions", StringComparison.Ordinal),
        "Hy-MT2 防回答问题");
    AssertTrue(hyMt2Prompt.Contains("保留 GitHub 标识符", StringComparison.Ordinal), "Hy-MT2 附加提示词");
    AssertThrows<TranslationServiceException>(
        () => HyMt2PromptBuilder.BuildUserPrompt(
            new TranslationRequest(
                "text",
                "auto",
                "zh-Hans",
                UseAi: false,
                TextProcessingMode.Summarize),
            "text",
            null),
        "Hy-MT2 拒绝非翻译任务");
    var chunkSource = string.Join(
        Environment.NewLine,
        Enumerable.Repeat("这是用于验证腾讯 Hy-MT2 长文本分块的一段中文。", 240));
    var chunkedText = HyMt2TextChunker.Split(chunkSource, 4096);
    AssertTrue(chunkedText.Count > 1, "Hy-MT2 长文本自动分块");
    AssertEqual(chunkSource, string.Concat(chunkedText), "Hy-MT2 分块无损拼接");
    AssertTrue(
        chunkedText.All(chunk => HyMt2TextChunker.EstimateTokensX100(chunk) <= 4096 * 40),
        "Hy-MT2 分块低于上下文预算");
    AssertEqual(
        AiApiFormats.Responses,
        new AppSettings().Ai.ApiFormat,
        "AI 默认 Responses 协议");
    AssertEqual(
        AiProviderPresets.Custom,
        new AppSettings().Ai.ProviderPreset,
        "AI 默认自定义预设");
    AssertEqual(
        "https://mock.local/v1/responses",
        EndpointPolicy.NormalizeAiEndpoint(
            "https://mock.local/v1",
            AiApiFormats.Responses),
        "HTTPS AI 地址规范化");
    AssertEqual(
        "http://127.0.0.1:8080/responses",
        EndpointPolicy.NormalizeAiEndpoint(
            "http://127.0.0.1:8080",
            AiApiFormats.Responses),
        "允许本机 HTTP 调试地址");
    AssertEqual(
        "https://mock.local/v1/chat/completions",
        EndpointPolicy.NormalizeAiEndpoint(
            "https://mock.local/v1",
            AiApiFormats.ChatCompletions),
        "Chat Completions 地址规范化");
    AssertEqual(
        "https://mock.local/v1/chat/completions",
        EndpointPolicy.NormalizeAiEndpoint(
            "https://mock.local/v1/chat/completions",
            AiApiFormats.ChatCompletions),
        "完整 Chat Completions 地址不重复追加");
    AssertThrows<TranslationServiceException>(
        () => EndpointPolicy.NormalizeAiEndpoint(
            "http://example.com/v1",
            AiApiFormats.Responses),
        "拒绝非本机 HTTP AI 地址");
    AssertEqual(
        "翻译测试",
        ScreenOcrService.NormalizeRecognizedText("翻 译 测 试"),
        "OCR 中文字间空格整理");
    AssertEqual(
        "Hello 2026",
        ScreenOcrService.NormalizeRecognizedText("Hello 2026"),
        "OCR 英文空格保留");
    AssertEqual(
        "review",
        WordSegmentationService.GetWordAt(
            "Please review the API documentation.",
            9,
            "en"),
        "英文点词识别");
    var englishSpan = WordSegmentationService.GetWordSpanAt(
        "Please review the API documentation.",
        9,
        "en");
    AssertEqual(7, englishSpan!.Start, "英文点词起始位置");
    AssertEqual(6, englishSpan.Length, "英文点词长度");
    AssertEqual(
        "review",
        "Please review the API documentation.".Substring(
            englishSpan.Start,
            englishSpan.Length),
        "英文点词精确切片");
    AssertTrue(
        !string.IsNullOrWhiteSpace(
            WordSegmentationService.GetWordAt("这是翻译测试。", 3, "zh-Hans")),
        "中文点词识别");

    var protector = new SecretProtector();
    const string secret = "test-secret-9b42";
    var protectedSecret = protector.Protect(secret);
    AssertTrue(protectedSecret.Length > secret.Length, "密文长度合理");
    AssertFalse(protectedSecret.Contains(secret, StringComparison.Ordinal), "密文不含明文");
    AssertEqual(secret, protector.Unprotect(protectedSecret), "DPAPI 解密");

    var startupTestDirectory = Path.Combine(dataDirectory, "startup-registration");
    var startupRegistration = new StartupRegistrationService(
        startupTestDirectory,
        Environment.ProcessPath ?? throw new InvalidOperationException("Test executable path unavailable."));
    AssertTrue(
        startupRegistration.Apply(enabled: true, out var startupError),
        $"创建开机启动快捷方式 {startupError}");
    AssertTrue(
        File.Exists(startupRegistration.StartupShortcutPath),
        "开机启动快捷方式已创建");
    var unchangedStartupWatch = System.Diagnostics.Stopwatch.StartNew();
    AssertTrue(
        startupRegistration.Apply(enabled: true, out startupError),
        $"重复应用相同开机启动配置 {startupError}");
    unchangedStartupWatch.Stop();
    AssertTrue(
        unchangedStartupWatch.Elapsed < TimeSpan.FromSeconds(10),
        "相同开机快捷方式不会重复阻塞写入");
    AssertTrue(
        startupRegistration.Apply(enabled: false, out startupError),
        $"删除开机启动快捷方式 {startupError}");
    AssertFalse(
        File.Exists(startupRegistration.StartupShortcutPath),
        "关闭后删除开机启动快捷方式");

    var legacyPromptSettings = new AppSettings
    {
        SchemaVersion = 1,
        Ai = new AiTranslatorSettings
        {
            Model = "legacy-model",
            AdditionalPrompt = "旧版的单模型提示词"
        }
    };
    AiProfileManager.EnsureActiveProfile(legacyPromptSettings);
    AssertTrue(SettingsMigrationService.Apply(legacyPromptSettings), "执行设置迁移");
    AssertEqual(
        "旧版的单模型提示词",
        legacyPromptSettings.Prompts.GeneralAdditionalPrompt,
        "激活模型提示词迁移到全局字段");
    AssertEqual(
        "旧版的单模型提示词",
        legacyPromptSettings.Ai.AdditionalPrompt,
        "保留旧单模型提示词兼容数据");
    AssertEqual(11, legacyPromptSettings.SchemaVersion, "设置架构版本升级");
    AssertEqual(
        legacyPromptSettings.SelectionToolbar.AutoTranslateDailyCharacterLimit,
        legacyPromptSettings.SelectionToolbar.AutoTranslateDailyTokenLimit,
        "旧自动划词字符额度迁移为每日 Token 额度");
    AssertTrue(
        legacyPromptSettings.ApiConfiguration.Initialized,
        "统一 API 配置完成迁移");
    AssertTrue(
        legacyPromptSettings.ApiConfiguration.Models.Any(model =>
            string.Equals(model.ModelId, "legacy-model", StringComparison.Ordinal)),
        "旧 AI 模型迁移为统一模型配置");
    AssertTrue(
        legacyPromptSettings.ApiConfiguration.PromptPresets.Count >= 15,
        "内置提示词方案已建立");
    AssertTrue(
        PromptPresetCatalog.GetPresets(
            legacyPromptSettings,
            TextProcessingMode.Meaning).Count >= 2,
        "含义任务具备内置提示词方案");
    AssertTrue(
        PromptPresetCatalog.GetPresets(
            legacyPromptSettings,
            TextProcessingMode.Answer).Count >= 2,
        "问答任务具备内置提示词方案");
    AssertTrue(
        PromptPresetCatalog.GetPresets(
            legacyPromptSettings,
            TextProcessingMode.Chat).Count >= 2,
        "聊天任务具备内置提示词方案");
    var tokenQuotaMigrationSettings = new AppSettings
    {
        SchemaVersion = 8,
        SelectionToolbar = new SelectionToolbarSettings
        {
            AutoTranslateDailyCharacterLimit = 50_000
        }
    };
    AssertTrue(
        SettingsMigrationService.Apply(tokenQuotaMigrationSettings),
        "执行 schema 9 Token 额度迁移");
    AssertEqual(
        50_000,
        tokenQuotaMigrationSettings.SelectionToolbar.AutoTranslateDailyTokenLimit,
        "已有字符额度完整迁移为同数值 Token 额度");
    AssertEqual(
        0,
        tokenQuotaMigrationSettings.WorkspaceDailyTokenLimit,
        "文字工作台 Token 额度默认不限制");
    var webModeMigrationSettings = new AppSettings
    {
        SchemaVersion = 9,
        ApiConfiguration = new UnifiedApiSettings
        {
            Initialized = true,
            Models =
            [
                new ModelProfile
                {
                    Id = "migration-hy-mt2",
                    ServiceId = "migration-local",
                    ModelId = "hy-mt2:1.8b-q8",
                    DisplayName = "本地 Hy-MT2",
                    Capabilities = [.. ModelCapabilities.TranslationOnly],
                    IsEnabled = true
                }
            ],
            TaskRoutes =
            [
                new TaskModelRoute
                {
                    Task = ModelCapabilities.Explain,
                    WebAccessEnabled = true
                },
                new TaskModelRoute
                {
                    Task = ModelCapabilities.Answer,
                    WebAccessMode = WebAccessModes.Auto
                },
                new TaskModelRoute
                {
                    Task = ModelCapabilities.Chat,
                    WebAccessEnabled = false
                }
            ]
        }
    };
    AssertTrue(
        SettingsMigrationService.Apply(webModeMigrationSettings),
        "执行三态网页参考迁移");
    AssertEqual(
        WebAccessModes.Always,
        webModeMigrationSettings.ApiConfiguration.TaskRoutes[0].WebAccessMode,
        "旧联网开迁移为必须检索");
    AssertEqual(
        WebAccessModes.Auto,
        webModeMigrationSettings.ApiConfiguration.TaskRoutes[1].WebAccessMode,
        "已有自动网页参考模式保持不变");
    AssertEqual(
        WebAccessModes.Off,
        webModeMigrationSettings.ApiConfiguration.TaskRoutes[2].WebAccessMode,
        "旧联网关迁移为关闭");
    AssertTrue(
        webModeMigrationSettings.ApiConfiguration.Models[0]
            .Supports(ModelCapabilities.Summarize),
        "旧 Hy-MT2 模型迁移为可尝试通用任务");
    legacyPromptSettings.Prompts.GeneralAdditionalPrompt = "迁移后修改";
    AssertFalse(SettingsMigrationService.Apply(legacyPromptSettings), "迁移不重复执行");
    AssertEqual(
        "迁移后修改",
        legacyPromptSettings.Prompts.GeneralAdditionalPrompt,
        "迁移不会覆盖全局提示词");

    var paths = AppPaths.Create();
    var settingsStore = new SettingsStore(paths);
    var settings = new AppSettings
    {
        DefaultTargetLanguage = "ja",
        Microsoft = new MicrosoftTranslatorSettings
        {
            ProtectedApiKey = protectedSecret,
            Region = "eastasia"
        },
        Ai = new AiTranslatorSettings
        {
            ProviderPreset = AiProviderPresets.Glm,
            ApiFormat = AiApiFormats.ChatCompletions,
            BaseUrl = "https://example.invalid/v1",
            Model = "test-model",
            ProtectedApiKey = protectedSecret
        },
        SelectionToolbar = new SelectionToolbarSettings
        {
            Enabled = true,
            AutoTranslate = true,
            AutoTranslateDailyCharacterLimit = 50_000,
            AutoTranslateDailyTokenLimit = 40_000,
            AutoTranslateIncludeLocalModelsInTokenLimit = true,
            ExcludedProcesses = ["chrome", "WINWORD"]
        },
        WorkspaceDailyTokenLimit = 80_000,
        WorkspaceIncludeLocalModelsInTokenLimit = true,
        Screenshots = new ScreenshotSettings
        {
            MiddleButtonCaptureEnabled = false,
            MiddleDragThresholdPixels = 7
        }
    };
    settingsStore.Save(settings);
    var loadedSettings = settingsStore.Load();
    AssertEqual("ja", loadedSettings.DefaultTargetLanguage, "设置持久化");
    AssertEqual("eastasia", loadedSettings.Microsoft.Region, "区域持久化");
    AssertFalse(
        loadedSettings.Screenshots.MiddleButtonCaptureEnabled,
        "中键截图开关持久化");
    AssertEqual(
        7,
        loadedSettings.Screenshots.MiddleDragThresholdPixels,
        "中键触发阈值持久化");
    AssertEqual(
        AiProviderPresets.Glm,
        loadedSettings.Ai.ProviderPreset,
        "国内模型预设持久化");
    AssertEqual(
        AiApiFormats.ChatCompletions,
        loadedSettings.Ai.ApiFormat,
        "AI 接口协议持久化");
    AiProfileManager.EnsureActiveProfile(loadedSettings);
    AssertEqual(1, loadedSettings.AiProfiles.Count, "旧 AI 设置迁移为配置列表");
    var firstAiProfileId = loadedSettings.ActiveAiProfileId;
    AssertFalse(string.IsNullOrWhiteSpace(firstAiProfileId), "AI 配置 ID 自动生成");
    var secondAiProfile = AiProfileManager.CreateFromActive(loadedSettings);
    AssertEqual(2, loadedSettings.AiProfiles.Count, "保留多个 AI 配置");
    AssertFalse(secondAiProfile.HasApiKey, "复制配置默认不复制密钥");
    loadedSettings.Ai.Name = "这个名字应被模型 ID 覆盖";
    loadedSettings.Ai.AdditionalPrompt = "优先使用简洁术语。";
    loadedSettings.Ai.DisableThinking = false;
    AiProfileManager.CaptureActiveProfile(loadedSettings);
    AssertTrue(
        AiProfileManager.ActivateProfile(loadedSettings, firstAiProfileId),
        "切换回第一个 AI 配置");
    AssertTrue(loadedSettings.Ai.HasApiKey, "切换后保留原配置密钥");
    AssertTrue(
        AiProfileManager.ActivateProfile(loadedSettings, secondAiProfile.Id),
        "切换到第二个 AI 配置");
    AssertEqual(
        loadedSettings.Ai.Model,
        loadedSettings.Ai.Name,
        "配置名称自动等于模型 ID");
    AssertEqual(
        "优先使用简洁术语。",
        loadedSettings.Ai.AdditionalPrompt,
        "切换后读取附加提示词");
    AssertFalse(loadedSettings.Ai.DisableThinking, "切换后读取思考开关");
    AssertTrue(
        AiProfileManager.DeleteActiveProfile(loadedSettings),
        "删除当前 AI 配置");
    AssertEqual(1, loadedSettings.AiProfiles.Count, "删除第二条后保留第一条");
    AssertEqual(firstAiProfileId, loadedSettings.ActiveAiProfileId, "删除后自动切换");
    AssertTrue(
        AiProfileManager.DeleteActiveProfile(loadedSettings),
        "允许删除最后一条 AI 配置");
    AssertEqual(0, loadedSettings.AiProfiles.Count, "删除最后一条后列表为空");
    AssertEqual(string.Empty, loadedSettings.ActiveAiProfileId, "删除最后一条后没有活动配置");
    AssertFalse(loadedSettings.Ai.IsConfigured, "删除最后一条后 AI 未配置");
    var recreatedAiProfile = AiProfileManager.CreateFromActive(loadedSettings);
    AssertEqual(1, loadedSettings.AiProfiles.Count, "空列表可重新新增 AI 配置");
    AssertFalse(recreatedAiProfile.HasApiKey, "重新新增配置不带旧密钥");
    AssertTrue(loadedSettings.SelectionToolbar.Enabled, "鼠标快捷栏设置持久化");
    AssertTrue(loadedSettings.SelectionToolbar.AutoTranslate, "自动翻译开关持久化");
    AssertEqual(
        40_000,
        loadedSettings.SelectionToolbar.AutoTranslateDailyTokenLimit,
        "自动划词每日 Token 额度持久化");
    AssertEqual(
        80_000,
        loadedSettings.WorkspaceDailyTokenLimit,
        "文字工作台每日 Token 额度持久化");
    AssertTrue(
        loadedSettings.SelectionToolbar.AutoTranslateIncludeLocalModelsInTokenLimit,
        "自动划词本机模型计入额度选项持久化");
    AssertTrue(
        loadedSettings.WorkspaceIncludeLocalModelsInTokenLimit,
        "文字工作台本机模型计入额度选项持久化");
    AssertFalse(
        new AppSettings().SelectionToolbar.AutoTranslateIncludeLocalModelsInTokenLimit,
        "自动划词默认不限制本机模型");
    AssertFalse(
        new AppSettings().WorkspaceIncludeLocalModelsInTokenLimit,
        "文字工作台默认不限制本机模型");
    AssertTrue(
        ProcessNameUtility.IsExcluded(loadedSettings.SelectionToolbar.ExcludedProcesses, "chrome.exe"),
        "进程排除大小写和扩展名兼容");
    AssertEqual(
        2,
        ProcessNameUtility.Parse("chrome.exe, WINWORD; Chrome").Count,
        "进程排除列表去重");
    AssertTrue(
        ProcessNameUtility.IsScreenshotTool("SnippingTool.exe") &&
        ProcessNameUtility.IsScreenshotTool("ScreenClippingHost") &&
        ProcessNameUtility.IsScreenshotTool("ScreenSketch.exe"),
        "Windows 截图工具被识别为系统截图界面");
    AssertFalse(
        ProcessNameUtility.IsScreenshotTool("chrome.exe"),
        "普通浏览器不会被误判为截图工具");

    var usageStore = new DailyTokenUsageStore(paths);
    AssertEqual(0L, usageStore.GetToday().AutoSelectionTokens, "自动划词 Token 用量初始为零");
    AssertTrue(
        usageStore.TryReserve(
            TokenUsageScope.AutoSelection,
            12_000,
            20_000,
            out var firstSelectionReservation),
        "自动划词 Token 额度首次预留");
    usageStore.Complete(firstSelectionReservation!, 11_000);
    AssertTrue(
        usageStore.TryReserve(
            TokenUsageScope.AutoSelection,
            9_000,
            20_000,
            out var secondSelectionReservation),
        "自动划词 Token 额度第二次预留");
    usageStore.Complete(secondSelectionReservation!, 9_000);
    AssertFalse(
        usageStore.TryReserve(
            TokenUsageScope.AutoSelection,
            1,
            20_000,
            out _),
        "自动划词 Token 额度阻止超额请求");
    var blockedUsage = usageStore.GetToday();
    AssertEqual(20_000L, blockedUsage.AutoSelectionTokens, "自动划词 Token 计数");
    AssertEqual(2, blockedUsage.AutoSelectionRequests, "自动划词请求计数");
    AssertTrue(
        usageStore.TryReserve(
            TokenUsageScope.AutoSelection,
            1,
            0,
            out var unlimitedReservation),
        "自动划词不限 Token 额度模式");
    usageStore.Refund(unlimitedReservation);
    AssertTrue(
        usageStore.TryReserve(
            TokenUsageScope.Workspace,
            30_000,
            50_000,
            out var workspaceReservation),
        "文字工作台 Token 额度独立预留");
    AssertFalse(
        usageStore.TryReserve(
            TokenUsageScope.Workspace,
            21_000,
            50_000,
            out _),
        "尚未结算的 Token 预留也计入并发额度");
    usageStore.Complete(workspaceReservation!, 28_000);
    var workspaceUsage = usageStore.GetToday();
    AssertEqual(28_000L, workspaceUsage.WorkspaceTokens, "文字工作台 Token 独立计数");
    AssertEqual(1, workspaceUsage.WorkspaceRequests, "文字工作台请求独立计数");
    AssertEqual(
        20_000L,
        workspaceUsage.AutoSelectionTokens,
        "文字工作台用量不会混入自动划词");
    AssertTrue(
        DailyTokenUsageStore.EstimateRequestTokens("A short English request") > 0 &&
        DailyTokenUsageStore.EstimateCompletedTokens("source", "译文") >
        DailyTokenUsageStore.EstimateRequestTokens("source"),
        "每日 Token 额度使用可解释的输入输出估算");

    var settingsJson = File.ReadAllText(paths.SettingsFile);
    AssertFalse(settingsJson.Contains(secret, StringComparison.Ordinal), "设置文件不含明文密钥");

    var historyStore = new HistoryStore(paths, protector, () => loadedSettings);
    const string originalText = "A private sentence for smoke testing.";
    const string translationText = "用于冒烟测试的私有句子。";
    historyStore.Add(new HistoryItem
    {
        Original = originalText,
        Translation = translationText,
        SourceLanguage = "en",
        TargetLanguage = "简体中文",
        Provider = "测试服务"
    });

    var history = historyStore.Load();
    AssertEqual(1, history.Count, "历史记录读取");
    AssertEqual(originalText, history[0].Original, "历史原文解密");
    AssertEqual(translationText, history[0].Translation, "历史译文解密");
    var historyJson = File.ReadAllText(paths.HistoryFile);
    AssertFalse(historyJson.Contains(originalText, StringComparison.Ordinal), "历史文件不含原文");
    AssertFalse(historyJson.Contains(translationText, StringComparison.Ordinal), "历史文件不含译文");

    var chatStore = new ChatHistoryStore(paths, protector);
    var chatConversation = new ChatConversation
    {
        Title = "聊天加密测试",
        ContextText = "聊天上下文敏感内容",
        WebAccessEnabled = true,
        WebAccessMode = WebAccessModes.Always,
        ReasoningEffort = ReasoningEfforts.High,
        Messages =
        [
            new ChatConversationMessage
            {
                Role = "user",
                Content = "聊天中的敏感问题"
            },
            new ChatConversationMessage
            {
                Role = "assistant",
                Content = "聊天中的敏感回答",
                ReasoningContent = "聊天中的敏感思考"
            }
        ]
    };
    chatStore.Upsert(chatConversation);
    var chatJson = File.ReadAllText(chatStore.ChatFile);
    AssertFalse(chatJson.Contains("聊天中的敏感问题", StringComparison.Ordinal), "聊天问题加密");
    AssertFalse(chatJson.Contains("聊天中的敏感回答", StringComparison.Ordinal), "聊天回答加密");
    AssertFalse(chatJson.Contains("聊天中的敏感思考", StringComparison.Ordinal), "聊天思考加密");
    AssertFalse(chatJson.Contains("聊天上下文敏感内容", StringComparison.Ordinal), "聊天上下文加密");
    AssertFalse(chatJson.Contains("聊天加密测试", StringComparison.Ordinal), "聊天标题加密");
    var loadedChatConversations = chatStore.Load();
    AssertEqual(1, loadedChatConversations.Count, "聊天会话持久化");
    AssertEqual(
        "聊天加密测试",
        loadedChatConversations[0].Title,
        "聊天标题解密");
    AssertTrue(
        loadedChatConversations[0].WebAccessEnabled,
        "聊天会话联网开关持久化");
    AssertEqual(
        WebAccessModes.Always,
        loadedChatConversations[0].WebAccessMode,
        "聊天会话三态网页参考持久化");
    AssertEqual(
        ReasoningEfforts.High,
        loadedChatConversations[0].ReasoningEffort,
        "聊天会话思考强度持久化");
    AssertEqual(
        "聊天中的敏感思考",
        loadedChatConversations[0].Messages[1].ReasoningContent,
        "聊天思考解密");
    var legacyChatJson = JsonNode.Parse(File.ReadAllText(chatStore.ChatFile))!.AsArray();
    legacyChatJson[0]!["Title"] = "旧版明文聊天标题";
    legacyChatJson[0]!["ProtectedTitle"] = string.Empty;
    File.WriteAllText(chatStore.ChatFile, legacyChatJson.ToJsonString());
    AssertEqual(
        "旧版明文聊天标题",
        chatStore.Load()[0].Title,
        "旧聊天标题兼容读取");
    AssertFalse(
        File.ReadAllText(chatStore.ChatFile).Contains(
            "旧版明文聊天标题",
            StringComparison.Ordinal),
        "旧聊天标题加载时自动加密迁移");

    var customHistoryDirectory = Path.Combine(dataDirectory, "custom-history");
    var migrationServices = new AppServices();
    var migration = migrationServices.MoveHistoryDirectory(customHistoryDirectory);
    loadedSettings.History.StorageDirectory = customHistoryDirectory;
    AssertEqual(migration.TargetFile, historyStore.CurrentHistoryFile, "自定义历史路径生效");
    AssertTrue(File.Exists(migration.TargetFile), "历史迁移目标文件存在");
    AssertFalse(File.Exists(migration.SourceFile), "历史迁移成功后原文件立即删除");
    AssertEqual(
        customHistoryDirectory,
        migrationServices.Settings.History.StorageDirectory,
        "历史迁移自动保存新路径");
    AssertEqual(originalText, historyStore.Load()[0].Original, "迁移后历史可解密");

    var exportFile = Path.Combine(dataDirectory, "history-export.csv");
    historyStore.ExportCsv(exportFile);
    var exportText = File.ReadAllText(exportFile);
    AssertTrue(exportText.Contains("时间,服务商", StringComparison.Ordinal), "CSV 表头");
    AssertTrue(exportText.Contains(originalText, StringComparison.Ordinal), "CSV 包含明文原文");

    var resetMigration = migrationServices.MoveHistoryDirectory(targetDirectory: null);
    loadedSettings.History.StorageDirectory = string.Empty;
    AssertEqual(paths.HistoryFile, historyStore.CurrentHistoryFile, "恢复默认历史路径");
    AssertTrue(File.Exists(resetMigration.TargetFile), "恢复默认路径时迁移历史");
    AssertFalse(File.Exists(resetMigration.SourceFile), "恢复默认路径后自定义目录文件被移除");

    historyStore.Clear();
    AssertEqual(0, historyStore.Load().Count, "清空历史");

    var mockHandler = new TranslationMockHandler();
    var translationService = new TranslationService(protector, mockHandler);
    var ollamaDiscovery = new OllamaDiscoveryService(mockHandler);
    var preloadRequestsBefore = mockHandler.Requests.Count;
    await ollamaDiscovery.PreloadModelAsync(
        "http://127.0.0.1:11434",
        "hy-mt2:1.8b-q8",
        4096,
        10,
        CancellationToken.None);
    var preloadRequest = mockHandler.Requests
        .Skip(preloadRequestsBefore)
        .Single(request => request.Uri.EndsWith("/api/generate", StringComparison.Ordinal));
    AssertTrue(
        preloadRequest.Body.Contains("\"prompt\":\"\"", StringComparison.Ordinal),
        "Hy-MT2 预加载使用空提示词");
    AssertTrue(
        preloadRequest.Body.Contains("\"num_ctx\":4096", StringComparison.Ordinal),
        "Hy-MT2 预加载携带上下文");
    var microsoftSettings = new AppSettings
    {
        Microsoft = new MicrosoftTranslatorSettings
        {
            ProtectedApiKey = protector.Protect("microsoft-key")
        }
    };
    var microsoftResult = await translationService.TranslateAsync(
        new TranslationRequest("Hello", "auto", "zh-Hans", UseAi: false),
        microsoftSettings,
        CancellationToken.None);
    AssertEqual("你好", microsoftResult.Text, "微软翻译响应解析");
    AssertEqual("微软翻译", microsoftResult.Provider, "微软服务商标记");
    AssertTrue(
        mockHandler.Requests.Any(request =>
            request.Uri.Contains("/translate?", StringComparison.Ordinal) &&
            request.SubscriptionKey == "microsoft-key"),
        "微软翻译请求格式");

    var aiSettings = new AppSettings
    {
        Prompts = new PromptSettings
        {
            Initialized = true,
            GeneralAdditionalPrompt = "Use the approved glossary."
        },
        Ai = new AiTranslatorSettings
        {
            ProviderPreset = AiProviderPresets.DeepSeek,
            ApiFormat = AiApiFormats.Responses,
            BaseUrl = "https://mock.local/v1",
            Model = "mock-translation-model",
            ProtectedApiKey = protector.Protect("ai-key"),
            AdditionalPrompt = "LEGACY_PER_MODEL_PROMPT_MUST_NOT_APPEAR",
            DisableThinking = true
        }
    };
    var aiResult = await translationService.TranslateAsync(
        new TranslationRequest("Hello", "auto", "zh-Hans", UseAi: true),
        aiSettings,
        CancellationToken.None);
    AssertEqual("你好", aiResult.Text, "Responses API 响应解析");
    AssertTrue(
        mockHandler.Requests.Any(request =>
            request.Uri == "https://mock.local/v1/responses" &&
            request.AuthorizationHeader == "Bearer ai-key" &&
            request.Body.Contains("\"store\":false", StringComparison.Ordinal) &&
            request.Body.Contains("\"model\":\"mock-translation-model\"", StringComparison.Ordinal) &&
            request.Body.Contains("\"reasoning\":{\"effort\":\"none\"}", StringComparison.Ordinal) &&
            request.Body.Contains("Never answer the source text", StringComparison.Ordinal) &&
            request.Body.Contains("SOURCE_TEXT_BEGIN", StringComparison.Ordinal) &&
            request.Body.Contains("What is going on?", StringComparison.Ordinal) &&
            request.Body.Contains("Use the approved glossary.", StringComparison.Ordinal) &&
            !request.Body.Contains("LEGACY_PER_MODEL_PROMPT_MUST_NOT_APPEAR", StringComparison.Ordinal)),
        "Responses API 请求格式");

    var summaryResult = await translationService.TranslateAsync(
        new TranslationRequest(
            "A long paragraph that should become a concise summary.",
            "auto",
            "zh-Hans",
            UseAi: true,
            Mode: TextProcessingMode.Summarize,
            Tone: "academic"),
        aiSettings,
        CancellationToken.None);
    AssertTrue(
        summaryResult.Provider.Contains("云端文字模型", StringComparison.Ordinal),
        "AI 文字任务结果标记");
    AssertTrue(
        mockHandler.Requests.Any(request =>
            request.Uri.EndsWith("/responses", StringComparison.Ordinal) &&
            request.Body.Contains("Summarize", StringComparison.Ordinal) &&
            request.Body.Contains("academic", StringComparison.Ordinal)),
        "AI 总结和学术语气提示词");

    var requestsBeforeDisabledTextTask = mockHandler.Requests.Count;
    var disabledTextTaskSettings = new AppSettings
    {
        Ai = aiSettings.Ai,
        TextTaskModelMode = TextTaskModelModes.Disabled
    };
    await AssertThrowsAsync<TranslationServiceException>(
        () => translationService.TranslateAsync(
            new TranslationRequest(
                "Summarize this.",
                "auto",
                "zh-Hans",
                UseAi: false,
                Mode: TextProcessingMode.Summarize),
            disabledTextTaskSettings,
            CancellationToken.None),
        "停用文字任务模型后明确拒绝");
    AssertEqual(
        requestsBeforeDisabledTextTask,
        mockHandler.Requests.Count,
        "停用文字任务模型不产生请求");

    var offlineCloudTaskSettings = new AppSettings
    {
        Ai = aiSettings.Ai,
        TextTaskModelMode = TextTaskModelModes.Cloud,
        Offline = new OfflineSettings
        {
            RoutingMode = OfflineRoutingModes.OfflineOnly
        }
    };
    var requestsBeforeOfflineCloudTask = mockHandler.Requests.Count;
    await AssertThrowsAsync<TranslationServiceException>(
        () => translationService.TranslateAsync(
            new TranslationRequest(
                "Rewrite this.",
                "auto",
                "zh-Hans",
                UseAi: false,
                Mode: TextProcessingMode.Rewrite),
            offlineCloudTaskSettings,
            CancellationToken.None),
        "仅离线时禁用云端文字模型");
    AssertEqual(
        requestsBeforeOfflineCloudTask,
        mockHandler.Requests.Count,
        "仅离线时文字任务不访问云端");

    var offlineLocalTaskSettings = new AppSettings
    {
        TextTaskModelMode = TextTaskModelModes.Local,
        Prompts = new PromptSettings
        {
            Initialized = true,
            GeneralAdditionalPrompt = "GENERAL_TASK_PROMPT",
            HyMt2AdditionalPrompt = "HY_PROMPT_MUST_NOT_APPEAR"
        },
        Offline = new OfflineSettings
        {
            RoutingMode = OfflineRoutingModes.OfflineOnly,
            LocalAi = new LocalAiSettings
            {
                BaseUrl = "http://127.0.0.1:11434",
                Model = "qwen-general"
            }
        }
    };
    var requestsBeforeOfflineLocalTask = mockHandler.Requests.Count;
    await translationService.TranslateAsync(
        new TranslationRequest(
            "Please rewrite this text.",
            "auto",
            "zh-Hans",
            UseAi: false,
            Mode: TextProcessingMode.Rewrite),
        offlineLocalTaskSettings,
        CancellationToken.None);
    var offlineTaskRequest = mockHandler.Requests
        .Skip(requestsBeforeOfflineLocalTask)
        .Single(request => request.Uri.EndsWith("/api/chat", StringComparison.Ordinal));
    AssertTrue(
        offlineTaskRequest.Body.Contains("GENERAL_TASK_PROMPT", StringComparison.Ordinal) &&
        !offlineTaskRequest.Body.Contains("HY_PROMPT_MUST_NOT_APPEAR", StringComparison.Ordinal),
        "本地文字任务只使用通用全局提示词");

    var independentTaskRouteSettings = new AppSettings
    {
        FastTranslationProvider = FastTranslationProviders.Ai,
        TextTaskModelMode = TextTaskModelModes.Local,
        Ai = aiSettings.Ai,
        Offline = new OfflineSettings
        {
            RoutingMode = OfflineRoutingModes.OnlineFirst,
            LocalAi = new LocalAiSettings
            {
                BaseUrl = "http://127.0.0.1:11434",
                Model = "qwen3.5:9b"
            }
        }
    };
    var requestsBeforeIndependentTask = mockHandler.Requests.Count;
    await translationService.TranslateAsync(
        new TranslationRequest(
            "Please improve this sentence.",
            "auto",
            "zh-Hans",
            UseAi: false,
            Mode: TextProcessingMode.Polish),
        independentTaskRouteSettings,
        CancellationToken.None);
    var independentTaskRequests = mockHandler.Requests
        .Skip(requestsBeforeIndependentTask)
        .ToList();
    AssertTrue(
        independentTaskRequests.Count == 1 &&
        independentTaskRequests[0].Uri.EndsWith("/api/chat", StringComparison.Ordinal) &&
        independentTaskRequests[0].Body.Contains("\"model\":\"qwen3.5:9b\"", StringComparison.Ordinal),
        "文字任务始终使用文字任务模型");

    var chatAiSettings = new AppSettings
    {
        FastTranslationProvider = FastTranslationProviders.Ai,
        Prompts = aiSettings.Prompts,
        Ai = new AiTranslatorSettings
        {
            ProviderPreset = AiProviderPresets.Qwen,
            ApiFormat = AiApiFormats.ChatCompletions,
            BaseUrl = "https://mock.local/compatible-mode/v1",
            Model = "qwen-plus",
            ProtectedApiKey = protector.Protect("qwen-key")
        }
    };
    var chatAiResult = await translationService.TranslateAsync(
        new TranslationRequest("Hello", "auto", "zh-Hans", UseAi: false),
        chatAiSettings,
        CancellationToken.None);
    AssertEqual("你好", chatAiResult.Text, "Chat Completions 响应解析");
    AssertTrue(
        mockHandler.Requests.Any(request =>
            request.Uri == "https://mock.local/compatible-mode/v1/chat/completions" &&
            request.AuthorizationHeader == "Bearer qwen-key" &&
            request.Body.Contains("\"messages\":[", StringComparison.Ordinal) &&
            request.Body.Contains("\"role\":\"system\"", StringComparison.Ordinal) &&
            request.Body.Contains("\"model\":\"qwen-plus\"", StringComparison.Ordinal) &&
            request.Body.Contains("\"enable_thinking\":false", StringComparison.Ordinal) &&
            !request.Body.Contains("\"thinking\"", StringComparison.Ordinal) &&
            request.Body.Contains("Never answer the source text", StringComparison.Ordinal)),
        "国内模型 Chat Completions 请求格式");
    using var responsesPromptDocument = JsonDocument.Parse(
        mockHandler.Requests.First(request =>
            request.Uri.EndsWith("/responses", StringComparison.Ordinal)).Body);
    using var chatPromptDocument = JsonDocument.Parse(
        mockHandler.Requests.Last(request =>
            request.Uri.EndsWith("/chat/completions", StringComparison.Ordinal)).Body);
    AssertEqual(
        responsesPromptDocument.RootElement.GetProperty("instructions").GetString(),
        chatPromptDocument.RootElement.GetProperty("messages")[0]
            .GetProperty("content").GetString(),
        "Responses 与 Chat 通用模型共用完全相同的系统提示词");
    chatAiSettings.Ai.ProviderPreset = AiProviderPresets.Glm;
    chatAiSettings.Ai.Model = "glm-4.7-flash";
    var glmChatResult = await translationService.TranslateAsync(
        new TranslationRequest("Hello", "auto", "zh-Hans", UseAi: false),
        chatAiSettings,
        CancellationToken.None);
    AssertEqual("你好", glmChatResult.Text, "GLM Chat Completions 响应解析");
    AssertTrue(
        mockHandler.Requests.Any(request =>
            request.Body.Contains("\"model\":\"glm-4.7-flash\"", StringComparison.Ordinal) &&
            request.Body.Contains(
                "\"thinking\":{\"type\":\"disabled\"}",
                StringComparison.Ordinal)),
        "GLM Chat Completions 显式关闭思考");
    chatAiSettings.Ai.DisableThinking = false;
    await translationService.TranslateAsync(
        new TranslationRequest(
            "Hello",
            "auto",
            "zh-Hans",
            UseAi: false,
            ReasoningEffort: ReasoningEfforts.High),
        chatAiSettings,
        CancellationToken.None);
    AssertTrue(
        mockHandler.Requests.Any(request =>
            request.Body.Contains("\"model\":\"glm-4.7-flash\"", StringComparison.Ordinal) &&
            request.Body.Contains(
                "\"thinking\":{\"type\":\"enabled\"}",
                StringComparison.Ordinal)),
        "GLM 思考开关可重新开启");
    var chatAiConnectionTest = await translationService.TestAiAsync(
        chatAiSettings,
        CancellationToken.None);
    AssertEqual("你好", chatAiConnectionTest.Text, "国内模型连接测试");

    var aiConnectionTest = await translationService.TestAiAsync(
        aiSettings,
        CancellationToken.None);
    AssertEqual("你好", aiConnectionTest.Text, "AI 连接测试");

    var concurrencyHandler = new AiConcurrencyHandler();
    var concurrentService = new TranslationService(protector, concurrencyHandler);
    var concurrentSettings = new AppSettings
    {
        Ai = new AiTranslatorSettings
        {
            ProviderPreset = AiProviderPresets.Glm,
            ApiFormat = AiApiFormats.ChatCompletions,
            BaseUrl = "https://mock.local/paas/v4",
            Model = "glm-4.7-flash",
            ProtectedApiKey = protector.Protect("concurrency-key"),
            DisableThinking = true
        }
    };
    var concurrentResults = await Task.WhenAll(
        Enumerable.Range(0, 3).Select(index =>
            concurrentService.TranslateAsync(
                new TranslationRequest(
                    $"concurrent-{index}",
                    "auto",
                    "zh-Hans",
                    UseAi: true),
                concurrentSettings,
                CancellationToken.None)));
    AssertTrue(
        concurrentResults.All(result => result.Text == "你好"),
        "并发 AI 请求全部完成");
    AssertEqual(1, concurrencyHandler.MaximumConcurrentRequests, "AI 请求串行化");

    var retryHandler = new AiRetryHandler();
    var retryService = new TranslationService(protector, retryHandler);
    var retryResult = await retryService.TranslateAsync(
        new TranslationRequest("retry-once", "auto", "zh-Hans", UseAi: true),
        concurrentSettings,
        CancellationToken.None);
    AssertEqual("你好", retryResult.Text, "AI 429 后重试成功");
    AssertEqual(2, retryHandler.RequestCount, "AI 429 只重试一次");
    var rateLimitError = await AssertThrowsAsync<TranslationServiceException>(
        () => retryService.TranslateAsync(
            new TranslationRequest("always-rate-limit", "auto", "zh-Hans", UseAi: true),
            concurrentSettings,
            CancellationToken.None),
        "持续 429 时返回明确错误");
    AssertTrue(
        rateLimitError.Message.Contains("1305", StringComparison.Ordinal),
        "保留智谱限流错误码");

    var cache = new TranslationCacheService(paths, protector, () => loadedSettings);
    var cachePrompt = new PromptPreset
    {
        Id = "cache-prompt",
        Task = ModelCapabilities.Translate,
        Name = "缓存提示词",
        Template = "CACHE_TEMPLATE_V1 {source_text}",
        IsDefault = true
    };
    var cachePromptSettings = new AppSettings
    {
        ApiConfiguration = new UnifiedApiSettings
        {
            PromptPresets = [cachePrompt]
        }
    };
    var cachePromptRequest = new TranslationRequest(
        "cache prompt sentence",
        "auto",
        "zh-Hans",
        UseAi: false,
        PromptPresetId: cachePrompt.Id);
    var promptCacheKeyBefore = cache.CreateKey(
        cachePromptRequest,
        cachePromptSettings,
        "zh-Hans");
    cachePrompt.Template = "CACHE_TEMPLATE_V2 {source_text}";
    var promptCacheKeyAfter = cache.CreateKey(
        cachePromptRequest,
        cachePromptSettings,
        "zh-Hans");
    AssertFalse(
        string.Equals(
            promptCacheKeyBefore,
            promptCacheKeyAfter,
            StringComparison.Ordinal),
        "提示词模板内容变化会更新翻译缓存键");
    var cacheRequest = new TranslationRequest(
        "cache this sentence",
        "auto",
        "zh-Hans",
        UseAi: false);
    var cacheKey = cache.CreateKey(cacheRequest, aiSettings, "zh-Hans");
    var fastHyMt2Key = cache.CreateKey(
        cacheRequest,
        new AppSettings
        {
            Offline = new OfflineSettings
            {
                HyMt2 = new HyMt2Settings
                {
                    ActiveProfile = HyMt2ModelProfiles.Fast,
                    ContextTokens = 4096
                }
            }
        },
        "zh-Hans");
    var qualityHyMt2Key = cache.CreateKey(
        cacheRequest,
        new AppSettings
        {
            Offline = new OfflineSettings
            {
                HyMt2 = new HyMt2Settings
                {
                    ActiveProfile = HyMt2ModelProfiles.Quality,
                    ContextTokens = 8192
                }
            }
        },
        "zh-Hans");
    AssertFalse(
        string.Equals(fastHyMt2Key, qualityHyMt2Key, StringComparison.Ordinal),
        "Hy-MT2 档位和上下文参与缓存键");
    AssertFalse(
        string.Equals(
            cacheKey,
            cache.CreateKey(
                cacheRequest with { Tone = "casual" },
                aiSettings,
                "zh-Hans"),
            StringComparison.Ordinal),
        "语气参与翻译缓存键");
    loadedSettings.Cache.UseForRepeatedTranslations = true;
    cache.Set(cacheKey, "缓存译文");
    AssertTrue(cache.TryGet(cacheKey, out var cached), "翻译缓存命中");
    AssertEqual("缓存译文", cached, "翻译缓存内容");
    var cacheFile = Path.Combine(paths.RootDirectory, "translation-cache.json");
    AssertFalse(
        File.ReadAllText(cacheFile).Contains("缓存译文", StringComparison.Ordinal),
        "翻译缓存不存明文");
    cache.Clear();
    AssertFalse(cache.TryGet(cacheKey, out _), "翻译缓存清除");
    loadedSettings.Cache.UseForRepeatedTranslations = false;
    cache.Set(cacheKey, "只记录不复用");
    AssertFalse(cache.TryGet(cacheKey, out _), "关闭重复命中时不读取缓存");
    AssertEqual(1, cache.GetStatistics().EntryCount, "关闭重复命中时仍写入缓存");
    loadedSettings.Cache.UseForRepeatedTranslations = true;
    AssertTrue(cache.TryGet(cacheKey, out var deferredCached), "重新开启后读取缓存");
    AssertEqual("只记录不复用", deferredCached, "延迟复用缓存内容");
    cache.Clear();
    loadedSettings.Cache.Enabled = true;
    loadedSettings.Cache.MaximumEntries = 0;
    loadedSettings.Cache.RetentionDays = 0;
    for (var index = 0; index < 5; index++)
    {
        var unlimitedRequest = cacheRequest with { Text = $"unlimited-{index}" };
        cache.Set(
            cache.CreateKey(unlimitedRequest, aiSettings, "zh-Hans"),
            $"缓存-{index}");
    }
    AssertEqual(5, cache.GetStatistics().EntryCount, "不限制缓存条数");
    loadedSettings.Cache.MaximumEntries = 2;
    AssertEqual(3, cache.ApplyPolicy(), "降低缓存上限时立即清理");
    AssertEqual(2, cache.GetStatistics().EntryCount, "缓存策略即时生效");
    var limitedRequest = cacheRequest with { Text = "limited-last" };
    cache.Set(
        cache.CreateKey(limitedRequest, aiSettings, "zh-Hans"),
        "缓存-末尾");
    AssertEqual(2, cache.GetStatistics().EntryCount, "缓存条数设置生效");
    loadedSettings.Cache.Enabled = false;
    var disabledRequest = cacheRequest with { Text = "disabled-cache" };
    cache.Set(
        cache.CreateKey(disabledRequest, aiSettings, "zh-Hans"),
        "不应写入");
    AssertFalse(
        cache.TryGet(
            cache.CreateKey(disabledRequest, aiSettings, "zh-Hans"),
            out _),
        "停用缓存不读取");
    cache.Clear();

    var offlinePackManager = new OfflinePackManager(paths);
    var dictionaryZip = CreateDictionaryPack(dataDirectory, corruptHash: false);
    var installedDictionary = offlinePackManager.InstallFromZip(dictionaryZip);
    loadedSettings.Offline.DictionaryPackId = installedDictionary.Manifest.Id;
    var localDictionary = new LocalDictionaryService(
        offlinePackManager,
        () => loadedSettings.Offline.DictionaryPackId);
    AssertTrue(localDictionary.TryLookup("went", out var dictionaryEntry), "离线词典词形查询");
    AssertEqual("go", dictionaryEntry!.Word, "离线词典词形还原");
    AssertTrue(
        dictionaryEntry.DisplayText.Contains("去；走", StringComparison.Ordinal),
        "离线词典释义");

    var corruptPack = CreateDictionaryPack(dataDirectory, corruptHash: true);
    AssertThrows<InvalidDataException>(
        () => offlinePackManager.InstallFromZip(corruptPack),
        "拒绝 SHA256 不匹配的离线包");
    var traversalPack = CreateMaliciousPack(dataDirectory);
    AssertThrows<InvalidDataException>(
        () => offlinePackManager.InstallFromZip(traversalPack),
        "拒绝路径穿越离线包");
    loadedSettings.Offline.DictionaryPackId = string.Empty;
    offlinePackManager.DeletePack(installedDictionary.Manifest.Id);
    AssertEqual(0, offlinePackManager.GetInstalledPacks().Count, "删除离线包");

    var tencentSettings = new AppSettings
    {
        FastTranslationProvider = FastTranslationProviders.Tencent,
        Tencent = new TencentTranslatorSettings
        {
            ProtectedSecretId = protector.Protect("tencent-id"),
            ProtectedSecretKey = protector.Protect("tencent-key"),
            Region = "ap-guangzhou",
            ProjectId = 0
        }
    };
    var tencentResult = await translationService.TranslateAsync(
        new TranslationRequest("Hello", "auto", "zh-Hans", UseAi: false),
        tencentSettings,
        CancellationToken.None);
    AssertEqual("你好", tencentResult.Text, "腾讯云 TextTranslate 响应解析");
    AssertEqual("腾讯云机器翻译", tencentResult.Provider, "腾讯服务商标记");
    AssertTrue(
        mockHandler.Requests.Any(request =>
            request.TencentAction == "TextTranslate" &&
            request.AuthorizationHeader.StartsWith(
                "TC3-HMAC-SHA256 Credential=tencent-id/",
                StringComparison.Ordinal) &&
            request.AuthorizationHeader.Contains(
                "/tmt/tc3_request",
                StringComparison.Ordinal) &&
            request.Body.Contains("\"SourceText\":\"Hello\"", StringComparison.Ordinal) &&
            request.Body.Contains("\"Source\":\"auto\"", StringComparison.Ordinal) &&
            request.Body.Contains("\"Target\":\"zh\"", StringComparison.Ordinal)),
        "腾讯云 TC3 签名和请求格式");

    var requestsBeforeHyMt2 = mockHandler.Requests.Count;
    var hyMt2Settings = new AppSettings
    {
        FastTranslationProvider = FastTranslationProviders.LocalHyMt2,
        Prompts = new PromptSettings
        {
            Initialized = true,
            GeneralAdditionalPrompt = "MUST_NOT_REACH_HYMT2",
            HyMt2AdditionalPrompt = "HYMT2_ONLY_PREFERENCE"
        },
        Tencent = tencentSettings.Tencent,
        Ai = new AiTranslatorSettings
        {
            BaseUrl = "https://mock.local/v1",
            Model = "mock-ai",
            ProtectedApiKey = protector.Protect("mock-ai-key")
        },
        Offline = new OfflineSettings
        {
            RoutingMode = OfflineRoutingModes.OnlineFirst,
            LocalAi = new LocalAiSettings
            {
                BaseUrl = "http://127.0.0.1:11434",
                Model = "unused-generic-model"
            },
            HyMt2 = new HyMt2Settings
            {
                FastModel = "local-hy-mt2-fast",
                QualityModel = "local-hy-mt2-quality",
                ActiveProfile = HyMt2ModelProfiles.Fast,
                ContextTokens = 4096,
                KeepAliveMinutes = 12
            }
        }
    };
    var hyMt2Result = await translationService.TranslateAsync(
        new TranslationRequest("Hello", "auto", "zh-Hans", UseAi: false),
        hyMt2Settings,
        CancellationToken.None);
    AssertEqual("你好", hyMt2Result.Text, "本地 Hy-MT2 响应解析");
    AssertTrue(
        hyMt2Result.Provider.Contains("本地翻译模型", StringComparison.Ordinal),
        "本地 Hy-MT2 服务商标记");
    var hyMt2Request = mockHandler.Requests
        .Skip(requestsBeforeHyMt2)
        .Single(request => request.Uri == "http://127.0.0.1:11434/api/chat");
    using var hyMt2Payload = JsonDocument.Parse(hyMt2Request.Body);
    var hyMt2Root = hyMt2Payload.RootElement;
    var hyMt2Messages = hyMt2Root.GetProperty("messages");
    var hyMt2Options = hyMt2Root.GetProperty("options");
    AssertEqual(
        "local-hy-mt2-fast",
        hyMt2Root.GetProperty("model").GetString(),
        "Hy-MT2 使用当前快速档模型");
    AssertEqual(1, hyMt2Messages.GetArrayLength(), "Hy-MT2 不发送通用 System Prompt");
    AssertEqual(
        "user",
        hyMt2Messages[0].GetProperty("role").GetString(),
        "Hy-MT2 使用单条 User 提示词");
    AssertTrue(
        hyMt2Messages[0].GetProperty("content").GetString()!
            .Contains("into Simplified Chinese", StringComparison.Ordinal),
        "Hy-MT2 使用稳定英文任务模板");
    AssertTrue(
        hyMt2Messages[0].GetProperty("content").GetString()!
            .Contains("HYMT2_ONLY_PREFERENCE", StringComparison.Ordinal),
        "Hy-MT2 使用独立附加要求");
    AssertFalse(
        hyMt2Messages[0].GetProperty("content").GetString()!
            .Contains("MUST_NOT_REACH_HYMT2", StringComparison.Ordinal),
        "通用附加提示词不会传给 Hy-MT2");
    AssertEqual(0.7, hyMt2Options.GetProperty("temperature").GetDouble(), "Hy-MT2 官方温度参数");
    AssertEqual(0.6, hyMt2Options.GetProperty("top_p").GetDouble(), "Hy-MT2 官方 top_p 参数");
    AssertEqual(20, hyMt2Options.GetProperty("top_k").GetInt32(), "Hy-MT2 官方 top_k 参数");
    AssertEqual(4096, hyMt2Options.GetProperty("num_ctx").GetInt32(), "Hy-MT2 上下文参数");
    AssertEqual("12m", hyMt2Root.GetProperty("keep_alive").GetString(), "Hy-MT2 热加载时间");
    AssertFalse(
        hyMt2Root.TryGetProperty("think", out _),
        "Hy-MT2 不发送通用思考参数");
    AssertFalse(
        mockHandler.Requests.Skip(requestsBeforeHyMt2)
            .Any(request =>
                request.TencentAction == "TextTranslate" ||
                request.Uri.StartsWith("https://mock.local", StringComparison.OrdinalIgnoreCase)),
        "选择本地 Hy-MT2 后不暗中调用任何云端服务");

    var requestsBeforeHyMt2LongText = mockHandler.Requests.Count(request =>
        request.Uri == "http://127.0.0.1:11434/api/chat");
    var longHyMt2Result = await translationService.TranslateAsync(
        new TranslationRequest(
            new string('中', 1_900),
            "auto",
            "en",
            UseAi: false),
        hyMt2Settings,
        CancellationToken.None);
    AssertEqual("你好你好", longHyMt2Result.Text, "Hy-MT2 长文本分块后合并结果");
    AssertTrue(
        mockHandler.Requests.Count(request =>
            request.Uri == "http://127.0.0.1:11434/api/chat") -
        requestsBeforeHyMt2LongText >= 2,
        "Hy-MT2 长文本实际拆成多次本地请求");

    hyMt2Settings.Offline.RoutingMode = OfflineRoutingModes.OfflineOnly;
    hyMt2Settings.Offline.LocalAi.Model = "generic-local";
    var requestsBeforeHyMt2TaskRouting = mockHandler.Requests.Count;
    var summarizedLocally = await translationService.TranslateAsync(
        new TranslationRequest(
            "请总结这段文字",
            "auto",
            "en",
            UseAi: false,
            TextProcessingMode.Summarize),
        hyMt2Settings,
        CancellationToken.None);
    AssertEqual("你好", summarizedLocally.Text, "非翻译任务改用通用本地模型");
    var genericTaskRequest = mockHandler.Requests
        .Skip(requestsBeforeHyMt2TaskRouting)
        .Single(request => request.Uri.EndsWith("/api/chat", StringComparison.Ordinal));
    AssertTrue(
        genericTaskRequest.Body.Contains("\"model\":\"generic-local\"", StringComparison.Ordinal) &&
        genericTaskRequest.Body.Contains("\"role\":\"system\"", StringComparison.Ordinal) &&
        !genericTaskRequest.Body.Contains("local-hy-mt2-fast", StringComparison.Ordinal),
        "Hy-MT2 不被用于润色总结等通用任务");

    var requestsBeforeLocal = mockHandler.Requests.Count;
    var localSettings = new AppSettings
    {
        Offline = new OfflineSettings
        {
            RoutingMode = OfflineRoutingModes.OfflineOnly,
            LocalAi = new LocalAiSettings
            {
                BaseUrl = "http://127.0.0.1:11434",
                Model = "local-test-model"
            }
        },
        Tencent = tencentSettings.Tencent
    };
    var localResult = await translationService.TranslateAsync(
        new TranslationRequest("Hello", "auto", "zh-Hans", UseAi: false),
        localSettings,
        CancellationToken.None);
    AssertTrue(
        localResult.Provider.Contains("本地文字模型", StringComparison.Ordinal),
        "仅离线模式使用本地模型");
    AssertFalse(
        mockHandler.Requests.Skip(requestsBeforeLocal).Any(request =>
            request.TencentAction == "TextTranslate"),
        "仅离线模式禁止腾讯云请求");
    AssertTrue(
        mockHandler.Requests.Skip(requestsBeforeLocal).Any(request =>
            request.Uri == "http://127.0.0.1:11434/api/chat" &&
            request.Body.Contains("\"stream\":false", StringComparison.Ordinal) &&
            request.Body.Contains("\"model\":\"local-test-model\"", StringComparison.Ordinal) &&
            request.Body.Contains("\"think\":false", StringComparison.Ordinal)),
        "Ollama Chat API 请求格式");

    var localMemoryError = await AssertThrowsAsync<TranslationServiceException>(
        () => translationService.TranslateAsync(
            new TranslationRequest(
                "TRIGGER_LOCAL_MEMORY_ERROR",
                LanguageCatalog.Auto,
                "zh-Hans",
                UseAi: false),
            localSettings,
            CancellationToken.None),
        "Ollama 字符串 message 错误不会导致 JSON 解析崩溃");
    AssertTrue(
        localMemoryError.Message.Contains("显存或系统内存不足", StringComparison.Ordinal) &&
        localMemoryError.Message.Contains("Hy-MT2 1.8B", StringComparison.Ordinal),
        "Ollama 显存不足错误提供可操作提示");
    var localRootStringError = await AssertThrowsAsync<TranslationServiceException>(
        () => translationService.TranslateAsync(
            new TranslationRequest(
                "TRIGGER_LOCAL_ROOT_STRING_ERROR",
                LanguageCatalog.Auto,
                "zh-Hans",
                UseAi: false),
            localSettings,
            CancellationToken.None),
        "Ollama 根节点字符串错误不会导致 JSON 解析崩溃");
    AssertTrue(
        localRootStringError.Message.Contains(
            "显存或系统内存不足",
            StringComparison.Ordinal),
        "Ollama 根节点字符串错误仍提供资源不足提示");
    var localHttpMemoryError = await AssertThrowsAsync<TranslationServiceException>(
        () => translationService.TranslateAsync(
            new TranslationRequest(
                "TRIGGER_LOCAL_HTTP_MEMORY_ERROR",
                LanguageCatalog.Auto,
                "zh-Hans",
                UseAi: false),
            localSettings,
            CancellationToken.None),
        "Ollama HTTP 500 字符串错误不会导致解析崩溃");
    AssertTrue(
        localHttpMemoryError.Message.Contains(
            "显存或系统内存不足",
            StringComparison.Ordinal),
        "Ollama HTTP 500 资源错误提供可操作提示");
    var localCrashError = await AssertThrowsAsync<TranslationServiceException>(
        () => translationService.TranslateAsync(
            new TranslationRequest(
                "TRIGGER_LOCAL_CRASH",
                LanguageCatalog.Auto,
                "zh-Hans",
                UseAi: false),
            localSettings,
            CancellationToken.None),
        "Ollama 模型进程崩溃返回可读错误");
    AssertTrue(
        localCrashError.Message.Contains(
            "模型进程异常退出",
            StringComparison.Ordinal) &&
        localCrashError.Message.Contains(
            "重启或更新 Ollama",
            StringComparison.Ordinal),
        "Ollama 模型进程崩溃提供排查步骤");

    var requestsBeforeEmptyRetry = mockHandler.Requests.Count;
    var emptyRetryResult = await translationService.TranslateAsync(
        new TranslationRequest(
            "EMPTY_LOCAL_ONCE",
            LanguageCatalog.Auto,
            "zh-Hans",
            UseAi: false),
        localSettings,
        CancellationToken.None);
    AssertEqual("你好", emptyRetryResult.Text, "本地模型空响应后重试成功");
    AssertTrue(
        emptyRetryResult.Provider.Contains("自动重试", StringComparison.Ordinal),
        "本地模型重试来源可见");
    AssertEqual(
        2,
        mockHandler.Requests.Count(request =>
            request.Uri == "http://127.0.0.1:11434/api/chat") -
        mockHandler.Requests.Take(requestsBeforeEmptyRetry).Count(request =>
            request.Uri == "http://127.0.0.1:11434/api/chat"),
        "本地模型空响应只重试一次");

    var requestsBeforeEmptyFailure = mockHandler.Requests.Count;
    var emptyFailure = await AssertThrowsAsync<TranslationServiceException>(
        () => translationService.TranslateAsync(
            new TranslationRequest(
                "EMPTY_LOCAL_ALWAYS",
                LanguageCatalog.Auto,
                "zh-Hans",
                UseAi: false),
            localSettings,
            CancellationToken.None),
        "本地模型持续空响应时报告详细错误");
    AssertTrue(
        emptyFailure.Message.Contains("空响应", StringComparison.Ordinal) &&
        emptyFailure.Message.Contains("结束原因", StringComparison.Ordinal) &&
        emptyFailure.Message.Contains("输出 Token", StringComparison.Ordinal),
        "本地模型空响应错误包含诊断信息");
    AssertEqual(
        2,
        mockHandler.Requests.Count(request =>
            request.Uri == "http://127.0.0.1:11434/api/chat") -
        mockHandler.Requests.Take(requestsBeforeEmptyFailure).Count(request =>
            request.Uri == "http://127.0.0.1:11434/api/chat"),
        "持续空响应也只重试一次");

    var noLocalModelSettings = new AppSettings
    {
        FastTranslationProvider = FastTranslationProviders.LocalGeneral,
        Offline = new OfflineSettings
        {
            RoutingMode = OfflineRoutingModes.OfflineOnly
        },
        Tencent = tencentSettings.Tencent
    };
    var requestsBeforeOfflineFailure = mockHandler.Requests.Count;
    await AssertThrowsAsync<TranslationServiceException>(
        () => translationService.TranslateAsync(
            new TranslationRequest("Hello", "auto", "zh-Hans", UseAi: false),
            noLocalModelSettings,
            CancellationToken.None),
        "仅离线且无本地模型时明确失败");
    AssertEqual(
        requestsBeforeOfflineFailure,
        mockHandler.Requests.Count,
        "仅离线缺模型时没有网络请求");

    var requestsBeforeOversize = mockHandler.Requests.Count;
    await AssertThrowsAsync<TranslationServiceException>(
        () => translationService.TranslateAsync(
            new TranslationRequest(
                new string('a', 200_001),
                "auto",
                "zh-Hans",
                UseAi: false),
            tencentSettings,
            CancellationToken.None),
        "超长翻译文件应在发起网络请求前拒绝");
    AssertEqual(requestsBeforeOversize, mockHandler.Requests.Count, "超长翻译文件未产生网络调用");

    var tencentError = await AssertThrowsAsync<TranslationServiceException>(
        () => translationService.TranslateAsync(
            new TranslationRequest("TRIGGER_TENCENT_ERROR", "auto", "zh-Hans", UseAi: false),
            tencentSettings,
            CancellationToken.None),
        "腾讯云错误响应应转换为友好错误");
    AssertTrue(
        tencentError.Message.Contains("SecretId 或 SecretKey 无效", StringComparison.Ordinal),
        "腾讯云认证错误映射");

    var fallbackSettings = new AppSettings
    {
        FastTranslationProvider = FastTranslationProviders.Tencent,
        Tencent = tencentSettings.Tencent,
        Offline = new OfflineSettings
        {
            RoutingMode = OfflineRoutingModes.Auto,
            LocalAi = new LocalAiSettings
            {
                BaseUrl = "http://127.0.0.1:11434",
                Model = "fallback-model"
            }
        }
    };
    var fallbackResult = await translationService.TranslateAsync(
        new TranslationRequest(
            "TRIGGER_NETWORK_ERROR",
            "auto",
            "zh-Hans",
            UseAi: false),
        fallbackSettings,
        CancellationToken.None);
    AssertTrue(
        fallbackResult.Provider.Contains("本地文字模型", StringComparison.Ordinal),
        "在线网络失败后回退本地模型");

    var onlineFirstSettings = new AppSettings
    {
        FastTranslationProvider = FastTranslationProviders.Tencent,
        Tencent = tencentSettings.Tencent,
        Offline = new OfflineSettings
        {
            RoutingMode = OfflineRoutingModes.OnlineFirst,
            LocalAi = new LocalAiSettings
            {
                BaseUrl = "http://127.0.0.1:11434",
                Model = "slow-local-model"
            }
        }
    };
    var localRequestsBeforeOnlineFirst = mockHandler.Requests.Count(request =>
        request.Uri.EndsWith("/api/chat", StringComparison.Ordinal));
    await AssertThrowsAsync<TranslationServiceException>(
        () => translationService.TranslateAsync(
            new TranslationRequest(
                "TRIGGER_NETWORK_ERROR",
                "auto",
                "zh-Hans",
                UseAi: false),
            onlineFirstSettings,
            CancellationToken.None),
        "在线优先模式网络失败时不偷偷回退本地模型");
    AssertEqual(
        localRequestsBeforeOnlineFirst,
        mockHandler.Requests.Count(request =>
            request.Uri.EndsWith("/api/chat", StringComparison.Ordinal)),
        "在线优先模式没有本地模型请求");

    var aiError = await AssertThrowsAsync<TranslationServiceException>(
        () => translationService.TranslateAsync(
            new TranslationRequest("TRIGGER_AI_ERROR", "auto", "zh-Hans", UseAi: true),
            aiSettings,
            CancellationToken.None),
        "AI 认证错误应转换为友好错误");
    AssertTrue(
        aiError.Message.Contains("密钥无效或已过期", StringComparison.Ordinal),
        "AI 认证错误映射");

    var unifiedPrompt = new PromptPreset
    {
        Id = "test-explain-prompt",
        Task = ModelCapabilities.Explain,
        Name = "测试解释",
        Template = "UNIFIED_CUSTOM_PROMPT 解释 {source_text}",
        IsBuiltIn = false,
        IsDefault = true
    };
    var unifiedSettings = new AppSettings
    {
        ApiConfiguration = new UnifiedApiSettings
        {
            Initialized = true,
            PrimaryModelId = "unified-general",
            TranslationModelId = "unified-general",
            Services =
            [
                new ApiServiceProfile
                {
                    Id = "unified-service",
                    Name = "统一测试服务",
                    TemplateId = AiProviderPresets.Custom,
                    Kind = ApiServiceKinds.OpenAiCompatible,
                    Protocol = AiApiFormats.Responses,
                    BaseUrl = "https://mock.local/v1",
                    ProtectedApiKey = protectedSecret,
                    IsEnabled = true
                }
            ],
            Models =
            [
                new ModelProfile
                {
                    Id = "unified-general",
                    ServiceId = "unified-service",
                    ModelId = "mock-unified",
                    DisplayName = "统一测试模型",
                    Capabilities = [.. ModelCapabilities.General],
                    DisableThinking = false,
                    IsEnabled = true
                }
            ],
            PromptPresets = [unifiedPrompt],
            TaskRoutes =
            [
                new TaskModelRoute
                {
                    Task = ModelCapabilities.Explain,
                    PrimaryModelId = "unified-general",
                    PromptPresetId = unifiedPrompt.Id
                },
                new TaskModelRoute
                {
                    Task = ModelCapabilities.Chat,
                    PrimaryModelId = "unified-general",
                    PromptPresetId = "test-chat-prompt"
                }
            ]
        }
    };
    unifiedSettings.ApiConfiguration.PromptPresets.Add(new PromptPreset
    {
        Id = "test-chat-prompt",
        Task = ModelCapabilities.Chat,
        Name = "测试聊天",
        Template = "UNIFIED_CHAT_PROMPT",
        IsDefault = true
    });
    var unifiedRequestsBefore = mockHandler.Requests.Count;
    var unifiedExplain = await translationService.TranslateAsync(
        new TranslationRequest(
            "unified source",
            LanguageCatalog.Auto,
            "zh-Hans",
            UseAi: false,
            Mode: TextProcessingMode.Explain,
            PromptPresetId: unifiedPrompt.Id),
        unifiedSettings,
        CancellationToken.None);
    AssertEqual("你好", unifiedExplain.Text, "统一模型路由执行解释任务");
    var unifiedExplainRequest = mockHandler.Requests
        .Skip(unifiedRequestsBefore)
        .First(request => request.Uri.EndsWith("/responses", StringComparison.Ordinal));
    AssertTrue(
        unifiedExplainRequest.Body.Contains("UNIFIED_CUSTOM_PROMPT", StringComparison.Ordinal),
        "统一提示词方案进入模型请求");

    var unifiedChatConversation = new ChatConversation
    {
        ModelProfileId = "unified-general",
        PromptPresetId = "test-chat-prompt",
        ReasoningEffort = ReasoningEfforts.High,
        Messages =
        [
            new ChatConversationMessage
            {
                Role = "user",
                Content = "聊天测试问题"
            }
        ]
    };
    var unifiedChat = await translationService.ChatAsync(
        unifiedChatConversation,
        unifiedSettings,
        CancellationToken.None);
    AssertEqual("你好", unifiedChat.Text, "统一模型路由执行聊天任务");
    AssertTrue(
        unifiedChat.Provider.Contains("统一测试模型", StringComparison.Ordinal),
        "聊天结果显示模型名称");
    var unifiedChatRequest = mockHandler.Requests
        .Last(request => request.Uri.EndsWith("/responses", StringComparison.Ordinal));
    AssertTrue(
        unifiedChatRequest.Body.Contains(
            "\"reasoning\":{\"effort\":\"high\"}",
            StringComparison.Ordinal),
        "非流式聊天携带思考强度");
    var unifiedChatStreamRequestsBefore = mockHandler.Requests.Count;
    await foreach (var _ in translationService.StreamChatAsync(
                       unifiedChatConversation,
                       unifiedSettings,
                       CancellationToken.None))
    {
    }
    var unifiedChatStreamRequest = mockHandler.Requests
        .Skip(unifiedChatStreamRequestsBefore)
        .Single(request =>
            request.Uri.EndsWith("/responses", StringComparison.Ordinal));
    AssertTrue(
        unifiedChatStreamRequest.Body.Contains(
            "\"stream\":true",
            StringComparison.Ordinal) &&
        unifiedChatStreamRequest.Body.Contains(
            "\"reasoning\":{\"effort\":\"high\"}",
            StringComparison.Ordinal),
        "流式聊天携带思考强度");
    var reasoningConversation = new ChatConversation
    {
        ModelProfileId = "unified-general",
        PromptPresetId = "test-chat-prompt",
        ReasoningEffort = ReasoningEfforts.High,
        Messages =
        [
            new ChatConversationMessage
            {
                Role = "user",
                Content = "TRIGGER_REASONING_RESPONSE"
            }
        ]
    };
    var reasoningResponse = await translationService.ChatAsync(
        reasoningConversation,
        unifiedSettings,
        CancellationToken.None);
    AssertEqual(
        "reasoning-summary",
        reasoningResponse.ReasoningContent,
        "Responses API 思考内容解析");
    reasoningConversation.Messages.Add(new ChatConversationMessage
    {
        Role = "assistant",
        Content = reasoningResponse.Text,
        ReasoningContent = reasoningResponse.ReasoningContent
    });
    reasoningConversation.Messages.Add(new ChatConversationMessage
    {
        Role = "user",
        Content = "第二轮问题"
    });
    var reasoningReplayRequestsBefore = mockHandler.Requests.Count;
    await translationService.ChatAsync(
        reasoningConversation,
        unifiedSettings,
        CancellationToken.None);
    var reasoningReplayRequest = mockHandler.Requests
        .Skip(reasoningReplayRequestsBefore)
        .Single(request =>
            request.Uri.EndsWith("/responses", StringComparison.Ordinal));
    AssertTrue(
        reasoningReplayRequest.Body.Contains(
            "\"reasoning_text\":\"reasoning-summary\"",
            StringComparison.Ordinal),
        "思考内容在下一轮聊天请求中回传");

    var unifiedLocalChatSettings = new AppSettings
    {
        ApiConfiguration = new UnifiedApiSettings
        {
            Initialized = true,
            PrimaryModelId = "unified-local-chat",
            Services =
            [
                new ApiServiceProfile
                {
                    Id = "unified-ollama",
                    Name = "本机 Ollama",
                    TemplateId = "ollama",
                    Kind = ApiServiceKinds.Ollama,
                    Protocol = "ollama",
                    BaseUrl = "http://127.0.0.1:11434",
                    IsEnabled = true
                }
            ],
            Models =
            [
                new ModelProfile
                {
                    Id = "unified-local-chat",
                    ServiceId = "unified-ollama",
                    ModelId = "qwen-general",
                    DisplayName = "本地 Qwen",
                    Capabilities = [.. ModelCapabilities.General],
                    IsEnabled = true
                }
            ],
            PromptPresets =
            [
                new PromptPreset
                {
                    Id = "local-chat-prompt",
                    Task = ModelCapabilities.Chat,
                    Name = "本地聊天",
                    Template = "LOCAL_CHAT_PROMPT",
                    IsDefault = true
                }
            ],
            TaskRoutes =
            [
                new TaskModelRoute
                {
                    Task = ModelCapabilities.Chat,
                    PrimaryModelId = "unified-local-chat",
                    PromptPresetId = "local-chat-prompt"
                }
            ]
        }
    };
    var chatService = new ChatService(
        translationService,
        chatStore,
        () => unifiedLocalChatSettings);
    var localChatConversation = chatService.CreateConversation(
        "unified-local-chat",
        "local-chat-prompt");
    var localChatReply = await chatService.SendAsync(
        localChatConversation,
        "本地聊天问题",
        CancellationToken.None);
    AssertEqual("你好", localChatReply.Content, "本地 Ollama 聊天请求");
    AssertTrue(
        chatService.LoadConversations().Any(conversation =>
            string.Equals(
                conversation.Id,
                localChatConversation.Id,
                StringComparison.Ordinal)),
        "聊天服务自动保存会话");
    var contextTitledConversation = chatService.CreateConversation(
        "unified-local-chat",
        "local-chat-prompt",
        "支付重试导致重复扣款。\nCURRENT_RESULT:\n建议增加幂等键。");
    await chatService.SendAsync(
        contextTitledConversation,
        "请解释一下这段内容",
        CancellationToken.None);
    AssertEqual(
        "解释：支付重试导致重复扣款",
        contextTitledConversation.Title,
        "发送后基于选区自动生成聊天标题");
    contextTitledConversation.Title = "支付幂等排查";
    chatService.Save(contextTitledConversation);
    AssertEqual(
        "支付幂等排查",
        chatService.LoadConversations()
            .Single(conversation =>
                string.Equals(
                    conversation.Id,
                    contextTitledConversation.Id,
                    StringComparison.Ordinal))
            .Title,
        "手动重命名聊天并持久化");
    var streamingConversation = chatService.CreateConversation(
        "unified-local-chat",
        "local-chat-prompt");
    var streamedText = new StringBuilder();
    var streamingResult = await chatService.SendStreamingAsync(
        streamingConversation,
        "流式聊天问题",
        chunk => streamedText.Append(chunk),
        CancellationToken.None);
    AssertEqual("你好", streamedText.ToString(), "本地 Ollama 流式聊天内容");
    AssertEqual("你好", streamingResult.Message.Content, "流式聊天最终消息");
    var interruptedConversation = chatService.CreateConversation(
        "unified-local-chat",
        "local-chat-prompt");
    var interruptedError = await AssertThrowsAsync<TranslationServiceException>(
        () => chatService.SendStreamingAsync(
            interruptedConversation,
            "流式中断测试",
            _ => throw new InvalidOperationException("simulated stream interruption"),
            CancellationToken.None),
        "流式聊天中断返回可读错误");
    AssertTrue(
        interruptedError.Message.Contains("已保留", StringComparison.Ordinal),
        "流式聊天中断说明已保留内容");
    AssertTrue(
        chatService.LoadConversations().Any(conversation =>
            string.Equals(
                conversation.Id,
                interruptedConversation.Id,
                StringComparison.Ordinal) &&
            conversation.Messages.LastOrDefault()?.Role == "assistant" &&
            conversation.Messages.Last().Content == "你"),
        "流式聊天中断保存已接收内容");
    AssertTrue(
        ModelContextBudgetService.EstimateTokens("中文上下文测试") >
        ModelContextBudgetService.EstimateTokens("short"),
        "上下文 Token 估算区分中英文密度");
    var oversizedChat = chatService.CreateConversation(
        "unified-local-chat",
        "local-chat-prompt",
        new string('中', 20_000));
    var requestsBeforeContextLimit = mockHandler.Requests.Count;
    var contextLimitError = await AssertThrowsAsync<TranslationServiceException>(
        () => chatService.SendAsync(
            oversizedChat,
            "请解释",
            CancellationToken.None),
        "聊天上下文超出模型窗口时在请求前明确失败");
    AssertTrue(
        contextLimitError.Message.Contains("上下文窗口", StringComparison.Ordinal),
        "聊天上下文超限提示说明上下文窗口");
    AssertEqual(
        requestsBeforeContextLimit,
        mockHandler.Requests.Count,
        "聊天上下文超限不产生网络请求");

    unifiedSettings.Offline.RoutingMode = OfflineRoutingModes.OfflineOnly;
    var unifiedOfflineRequestsBefore = mockHandler.Requests.Count;
    await AssertThrowsAsync<TranslationServiceException>(
        () => translationService.TranslateAsync(
            new TranslationRequest(
                "offline cloud block",
                LanguageCatalog.Auto,
                "zh-Hans",
                UseAi: true,
                Mode: TextProcessingMode.Explain),
            unifiedSettings,
            CancellationToken.None),
        "仅离线模式阻止统一路由调用云端模型");
    AssertEqual(
        unifiedOfflineRequestsBefore,
        mockHandler.Requests.Count,
        "仅离线云端阻止发生在网络请求前");

    var routingSettings = new AppSettings
    {
        DefaultTargetLanguage = "zh-Hans",
        DefaultTone = "neutral",
        ApiConfiguration = new UnifiedApiSettings
        {
            Initialized = true,
            Services =
            [
                new ApiServiceProfile
                {
                    Id = "routing-cloud",
                    Name = "路由测试云端",
                    Kind = ApiServiceKinds.OpenAiCompatible,
                    Protocol = AiApiFormats.Responses,
                    BaseUrl = "https://mock.local/v1",
                    ProtectedApiKey = protectedSecret,
                    IsEnabled = true
                },
                new ApiServiceProfile
                {
                    Id = "routing-local",
                    Name = "路由测试本地",
                    Kind = ApiServiceKinds.Ollama,
                    Protocol = "ollama",
                    BaseUrl = "http://127.0.0.1:11434",
                    IsEnabled = true
                }
            ],
            Models =
            [
                new ModelProfile
                {
                    Id = "routing-general-a",
                    ServiceId = "routing-cloud",
                    ModelId = "routing-general-a",
                    DisplayName = "通用模型 A",
                    Capabilities = [.. ModelCapabilities.General],
                    IsEnabled = true
                },
                new ModelProfile
                {
                    Id = "routing-general-b",
                    ServiceId = "routing-cloud",
                    ModelId = "routing-general-b",
                    DisplayName = "通用模型 B",
                    Capabilities = [.. ModelCapabilities.General],
                    IsEnabled = true
                },
                new ModelProfile
                {
                    Id = "routing-translation",
                    ServiceId = "routing-cloud",
                    ModelId = "routing-translation",
                    DisplayName = "翻译模型",
                    Capabilities = [.. ModelCapabilities.TranslationOnly],
                    IsEnabled = true
                },
                new ModelProfile
                {
                    Id = "routing-local-fallback",
                    ServiceId = "routing-local",
                    ModelId = "routing-local-fallback",
                    DisplayName = "本地备用模型",
                    Capabilities = [.. ModelCapabilities.General],
                    IsEnabled = true
                }
            ],
            PromptPresets = [.. PromptPresetCatalog.CreateBuiltIns()]
        }
    };
    ModelRoutingConfigurationService.ApplySimple(
        routingSettings,
        "routing-general-a",
        "routing-translation",
        "routing-local-fallback");
    var simpleConfiguration = routingSettings.ApiConfiguration;
    AssertEqual("routing-general-a", simpleConfiguration.PrimaryModelId, "简单模式主模型镜像");
    AssertEqual(
        "routing-translation",
        simpleConfiguration.TranslationModelId,
        "简单模式翻译模型镜像");
    AssertTrue(
        simpleConfiguration.TaskRoutes
            .Where(route => route.Task != ModelCapabilities.Translate)
            .All(route => route.PrimaryModelId == "routing-general-a"),
        "简单模式全部文字任务实际使用主模型");
    AssertEqual(
        "routing-translation",
        simpleConfiguration.TaskRoutes.Single(route =>
            route.Task == ModelCapabilities.Translate).PrimaryModelId,
        "简单模式翻译任务实际使用翻译模型");
    AssertTrue(
        simpleConfiguration.TaskRoutes.All(route =>
            route.FallbackModelId == "routing-local-fallback"),
        "简单模式全部任务使用同一个备用模型");
    var unsupportedPrimaryError = AssertThrows<InvalidOperationException>(
        () => ModelRoutingConfigurationService.ApplySimple(
            routingSettings,
            "routing-translation",
            "routing-translation",
            "routing-local-fallback"),
        "保存时拒绝不支持主模型任务的模型");
    AssertTrue(
        unsupportedPrimaryError.Message.Contains(
            "不支持“解释”任务",
            StringComparison.Ordinal),
        "不支持任务时错误明确指出能力不匹配");
    var disabledRoutingModel = routingSettings.ApiConfiguration.Models.Single(model =>
        model.Id == "routing-general-a");
    disabledRoutingModel.IsEnabled = false;
    var disabledPrimaryError = AssertThrows<InvalidOperationException>(
        () => ModelRoutingConfigurationService.ApplySimple(
            routingSettings,
            "routing-general-a",
            "routing-translation",
            "routing-local-fallback"),
        "保存时拒绝已停用模型");
    AssertTrue(
        disabledPrimaryError.Message.Contains("已停用", StringComparison.Ordinal),
        "停用模型使用独立错误文案");
    disabledRoutingModel.IsEnabled = true;
    var routingConfigurableService = routingSettings.ApiConfiguration.Services.Single(service =>
        service.Id == "routing-cloud");
    var routingApiKey = routingConfigurableService.ProtectedApiKey;
    routingConfigurableService.ProtectedApiKey = string.Empty;
    var unconfiguredServiceError = AssertThrows<InvalidOperationException>(
        () => ModelRoutingConfigurationService.ApplySimple(
            routingSettings,
            "routing-general-a",
            "routing-translation",
            "routing-local-fallback"),
        "保存时拒绝服务未配置的模型");
    AssertTrue(
        unconfiguredServiceError.Message.Contains(
            "所属服务未启用或未配置完成",
            StringComparison.Ordinal),
        "服务未配置使用独立错误文案");
    routingConfigurableService.ProtectedApiKey = routingApiKey;
    var disabledFallbackModel = routingSettings.ApiConfiguration.Models.Single(model =>
        model.Id == "routing-local-fallback");
    disabledFallbackModel.IsEnabled = false;
    var disabledFallbackError = AssertThrows<InvalidOperationException>(
        () => ModelRoutingConfigurationService.ApplySimple(
            routingSettings,
            "routing-general-a",
            "routing-translation",
            "routing-local-fallback"),
        "保存时拒绝已停用备用模型");
    AssertTrue(
        disabledFallbackError.Message.Contains(
            "备用模型",
            StringComparison.Ordinal) &&
        disabledFallbackError.Message.Contains(
            "已停用",
            StringComparison.Ordinal),
        "停用备用模型错误区分角色和原因");
    disabledFallbackModel.IsEnabled = true;
    var routingLocalService = routingSettings.ApiConfiguration.Services.Single(service =>
        service.Id == "routing-local");
    var localServiceUrl = routingLocalService.BaseUrl;
    routingLocalService.BaseUrl = string.Empty;
    var unconfiguredFallbackError = AssertThrows<InvalidOperationException>(
        () => ModelRoutingConfigurationService.ApplySimple(
            routingSettings,
            "routing-general-a",
            "routing-translation",
            "routing-local-fallback"),
        "保存时拒绝未配置服务中的备用模型");
    AssertTrue(
        unconfiguredFallbackError.Message.Contains(
            "所属服务未启用或未配置完成",
            StringComparison.Ordinal),
        "备用模型服务未配置使用独立错误文案");
    routingLocalService.BaseUrl = localServiceUrl;
    var hyMt2GeneralCandidate = new ModelProfile
    {
        Id = "routing-hy-mt2-policy",
        ServiceId = "routing-local",
        ModelId = "hy-mt2:1.8b-q8",
        DisplayName = "本地 Hy-MT2 · 1.8B",
        Capabilities = [.. ModelCapabilities.General],
        IsEnabled = true
    };
    routingSettings.ApiConfiguration.Models.Add(hyMt2GeneralCandidate);
    ModelRoutingConfigurationService.ApplySimple(
        routingSettings,
        "routing-hy-mt2-policy",
        "routing-translation",
        "routing-local-fallback");
    var hyMt2PolicyWarning = ModelRoutingConfigurationService.GetCompatibilityWarning(
        routingSettings,
        "routing-hy-mt2-policy",
        TextProcessingMode.Explain,
        "主模型");
    AssertTrue(
        hyMt2PolicyWarning?.Contains(
            "翻译专用策略",
            StringComparison.Ordinal) == true &&
        hyMt2PolicyWarning.Contains(
            "通用任务质量不保证",
            StringComparison.Ordinal),
        "Hy-MT2 作为主模型允许保存并返回真实兼容性警告");
    var hyMt2GeneralRequestsBefore = mockHandler.Requests.Count;
    var hyMt2GeneralResult = await translationService.TranslateAsync(
        new TranslationRequest(
            "请总结这段文字",
            LanguageCatalog.Auto,
            "zh-Hans",
            UseAi: false,
            Mode: TextProcessingMode.Summarize),
        routingSettings,
        CancellationToken.None);
    AssertEqual("你好", hyMt2GeneralResult.Text, "Hy-MT2 允许执行通用总结任务");
    var hyMt2GeneralRequest = mockHandler.Requests
        .Skip(hyMt2GeneralRequestsBefore)
        .Single(request => request.Uri.EndsWith("/api/chat", StringComparison.Ordinal));
    AssertTrue(
        hyMt2GeneralRequest.Body.Contains(
            "\"model\":\"hy-mt2:1.8b-q8\"",
            StringComparison.Ordinal) &&
        hyMt2GeneralRequest.Body.Contains(
            "\"role\":\"system\"",
            StringComparison.Ordinal) &&
        !hyMt2GeneralRequest.Body.Contains(
            "Output only the translated text",
            StringComparison.Ordinal) &&
        !hyMt2GeneralRequest.Body.Contains(
            "TASK_MODE",
            StringComparison.Ordinal),
        "Hy-MT2 通用任务实际改用通用提示词而不是翻译提示词");
    ModelRoutingConfigurationService.ApplySimple(
        routingSettings,
        "routing-general-a",
        "routing-general-a",
        "routing-general-a");
    AssertEqual(
        "routing-general-a",
        routingSettings.ApiConfiguration.PrimaryModelId,
        "主模型、翻译模型和备用模型允许选择同一个通用模型");
    ModelRoutingConfigurationService.ApplySimple(
        routingSettings,
        "routing-general-a",
        "routing-translation",
        "routing-general-a");
    AssertEqual(
        "routing-general-a",
        routingSettings.ApiConfiguration.FallbackModelId,
        "简单模式允许主备选择同一模型");
    ModelRoutingConfigurationService.ApplySimple(
        routingSettings,
        "routing-general-a",
        "routing-translation",
        "routing-translation");
    AssertEqual(
        "routing-translation",
        routingSettings.ApiConfiguration.FallbackModelId,
        "备用模型可保存翻译专用模型，仅用于兼容任务回退");
    ModelRoutingConfigurationService.ApplySimple(
        routingSettings,
        "routing-general-a",
        "routing-translation",
        "routing-local-fallback");

    var expertSelections = Enum.GetValues<TextProcessingMode>()
        .Select(mode => new ModelRouteSelection(
            mode,
            mode == TextProcessingMode.Translate
                ? "routing-translation"
                : mode == TextProcessingMode.Meaning
                    ? "routing-general-b"
                    : "routing-general-a",
            PromptPresetCatalog.GetPresets(routingSettings, mode)
                .First(preset => preset.IsDefault).Id,
            mode == TextProcessingMode.Meaning ? "en" : LanguageCatalog.Auto,
            mode == TextProcessingMode.Meaning ? "formal" : "neutral"))
        .ToList();
    ModelRoutingConfigurationService.ApplyExpert(
        routingSettings,
        expertSelections,
        "routing-local-fallback");
    var expertConfiguration = routingSettings.ApiConfiguration;
    AssertTrue(expertConfiguration.ExpertMode, "专家模式写入配置");
    AssertEqual(
        "routing-general-b",
        expertConfiguration.TaskRoutes.Single(route =>
            route.Task == ModelCapabilities.Meaning).PrimaryModelId,
        "专家模式含义任务保留独立模型");
    AssertEqual(
        "en",
        expertConfiguration.TaskRoutes.Single(route =>
            route.Task == ModelCapabilities.Meaning).OutputLanguage,
        "专家模式任务输出语言写入配置");
    AssertEqual(
        "formal",
        expertConfiguration.TaskRoutes.Single(route =>
            route.Task == ModelCapabilities.Meaning).Tone,
        "专家模式任务语气写入配置");

    var routedRequestCount = mockHandler.Requests.Count;
    var meaningResult = await translationService.TranslateAsync(
        new TranslationRequest(
            "Should this work?",
            LanguageCatalog.Auto,
            LanguageCatalog.Auto,
            UseAi: false,
            Mode: TextProcessingMode.Meaning,
            Tone: "neutral"),
        routingSettings,
        CancellationToken.None);
    AssertTrue(
        meaningResult.Provider.Contains("通用模型 B", StringComparison.Ordinal),
        "含义任务实际调用专家模式指定模型");
    var meaningRequest = mockHandler.Requests
        .Skip(routedRequestCount)
        .Last(request => request.Uri.EndsWith("/responses", StringComparison.Ordinal));
    using var meaningRequestDocument = JsonDocument.Parse(meaningRequest.Body);
    var meaningInstructions = meaningRequestDocument.RootElement
        .GetProperty("instructions")
        .GetString() ?? string.Empty;
    var meaningInput = meaningRequestDocument.RootElement
        .GetProperty("input")
        .GetString() ?? string.Empty;
    AssertTrue(
        meaningRequest.Body.Contains("\"model\":\"routing-general-b\"", StringComparison.Ordinal),
        "专家模式模型 ID 进入实际请求");
    AssertTrue(
        meaningInput.Contains(
            "TARGET_OUTPUT: 英语",
            StringComparison.Ordinal),
        "任务输出语言进入实际请求");
    AssertTrue(
        meaningInstructions.Contains(
            "Use a formal and professional tone",
            StringComparison.Ordinal),
        "任务语气进入实际请求");

    ModelRoutingConfigurationService.ApplySimple(
        routingSettings,
        "routing-general-a",
        "routing-translation",
        "routing-local-fallback");
    routingSettings.ApiConfiguration.TranslationModelId = "routing-general-a";
    AssertTrue(
        ModelRoutingConfigurationService.Normalize(routingSettings),
        "旧配置镜像不一致时执行自动归一");
    AssertEqual(
        "routing-translation",
        routingSettings.ApiConfiguration.TranslationModelId,
        "任务路由统一覆盖旧翻译模型镜像");

    var fallbackRequestCount = mockHandler.Requests.Count;
    var routedFallbackResult = await translationService.TranslateAsync(
        new TranslationRequest(
            "TRIGGER_UNIFIED_NETWORK_ERROR",
            LanguageCatalog.Auto,
            "zh-Hans",
            UseAi: false,
            Mode: TextProcessingMode.Explain),
        routingSettings,
        CancellationToken.None);
    AssertTrue(
        routedFallbackResult.Provider.Contains("本地备用模型", StringComparison.Ordinal),
        "统一路由只在网络不可达时切换到备用模型");
    AssertTrue(
        mockHandler.Requests
            .Skip(fallbackRequestCount)
            .Any(request => request.Uri.EndsWith("/api/chat", StringComparison.Ordinal)),
        "统一路由网络失败后实际发出本地备用请求");

    var chatFallbackRequests = mockHandler.Requests.Count;
    var fallbackConversation = new ChatConversation
    {
        ModelProfileId = "routing-general-a",
        PromptPresetId = PromptPresetCatalog.GetPresets(
                routingSettings,
                TextProcessingMode.Chat)
            .First(preset => preset.IsDefault).Id,
        Messages =
        [
            new ChatConversationMessage
            {
                Role = "user",
                Content = "TRIGGER_UNIFIED_NETWORK_ERROR"
            }
        ]
    };
    var chatFallbackResult = await translationService.ChatAsync(
        fallbackConversation,
        routingSettings,
        CancellationToken.None);
    AssertEqual("你好", chatFallbackResult.Text, "聊天网络失败后备用模型返回结果");
    AssertTrue(
        mockHandler.Requests
            .Skip(chatFallbackRequests)
            .Any(request => request.Uri.EndsWith("/api/chat", StringComparison.Ordinal)),
        "聊天网络失败后实际调用备用模型");

    var streamingFallbackRequests = mockHandler.Requests.Count;
    var fallbackStreamingConversation = new ChatConversation
    {
        ModelProfileId = "routing-general-a",
        PromptPresetId = fallbackConversation.PromptPresetId,
        Messages =
        [
            new ChatConversationMessage
            {
                Role = "user",
                Content = "TRIGGER_UNIFIED_NETWORK_ERROR"
            }
        ]
    };
    var fallbackStreamText = new StringBuilder();
    await foreach (var chunk in translationService.StreamChatAsync(
                       fallbackStreamingConversation,
                       routingSettings,
                       CancellationToken.None))
    {
        fallbackStreamText.Append(chunk);
    }
    AssertEqual("你好", fallbackStreamText.ToString(), "流式聊天网络失败后备用模型续接");
    AssertTrue(
        mockHandler.Requests
            .Skip(streamingFallbackRequests)
            .Any(request => request.Uri.EndsWith("/api/chat", StringComparison.Ordinal)),
        "流式聊天网络失败后实际调用备用模型");

    var fallbackRequestsBeforeRateLimit = mockHandler.Requests.Count;
    var routedRateLimitError = await AssertThrowsAsync<TranslationServiceException>(
        () => translationService.TranslateAsync(
            new TranslationRequest(
                "TRIGGER_UNIFIED_RATE_LIMIT",
                LanguageCatalog.Auto,
                "zh-Hans",
                UseAi: false,
                Mode: TextProcessingMode.Explain),
            routingSettings,
            CancellationToken.None),
        "统一路由额度错误不静默切换备用模型");
    AssertTrue(
        routedRateLimitError.Message.Contains("频繁", StringComparison.Ordinal),
        "统一路由保留额度错误提示");
    AssertFalse(
        mockHandler.Requests
            .Skip(fallbackRequestsBeforeRateLimit)
            .Any(request => request.Uri.EndsWith("/api/chat", StringComparison.Ordinal)),
        "额度错误不会触发备用模型");

    routingSettings.Cache.Enabled = true;
    routingSettings.Cache.UseForRepeatedTranslations = true;
    AssertTrue(
        ModelDisplayCatalog.ShouldWriteTranslationCache(
            routingSettings,
            TextProcessingMode.Translate),
        "统一云端翻译路由允许记录缓存");
    var translationRoute = routingSettings.ApiConfiguration.TaskRoutes.Single(route =>
        route.Task == ModelCapabilities.Translate);
    var modelSwitchKeyA = cache.CreateKey(
        new TranslationRequest(
            "cache model switch",
            LanguageCatalog.Auto,
            "zh-Hans",
            UseAi: false),
        routingSettings,
        "zh-Hans");
    translationRoute.PrimaryModelId = "routing-general-a";
    var modelSwitchKeyB = cache.CreateKey(
        new TranslationRequest(
            "cache model switch",
            LanguageCatalog.Auto,
            "zh-Hans",
            UseAi: false),
        routingSettings,
        "zh-Hans");
    AssertFalse(
        string.Equals(modelSwitchKeyA, modelSwitchKeyB, StringComparison.Ordinal),
        "任务模型切换进入翻译缓存键");
    var chunkedRequestsBefore = mockHandler.Requests.Count;
    var chunkedTranslation = await translationService.TranslateAsync(
        new TranslationRequest(
            new string('A', 10_000),
            LanguageCatalog.Auto,
            "zh-Hans",
            UseAi: false),
        routingSettings,
        CancellationToken.None);
    var chunkedRequestCount = mockHandler.Requests
        .Skip(chunkedRequestsBefore)
        .Count(request => request.Uri.EndsWith("/responses", StringComparison.Ordinal));
    AssertTrue(chunkedRequestCount >= 2, "云端长文本按模型上下文自动分块");
    AssertTrue(
        chunkedTranslation.Provider.Contains("分块", StringComparison.Ordinal),
        "长文本翻译结果显示分块来源");
    AssertEqual("你好你好", chunkedTranslation.Text, "长文本分块译文按顺序拼接");

    var routingCloudService = routingSettings.ApiConfiguration.Services.Single(service =>
        service.Id == "routing-cloud");
    var routingGeneralModel = routingSettings.ApiConfiguration.Models.Single(model =>
        model.Id == "routing-general-a");
    routingCloudService.TemplateId = AiProviderPresets.Glm;
    routingGeneralModel.ModelId = "glm-4.7-flash";
    AssertFalse(
        ModelDisplayCatalog.ShouldWriteTranslationCache(
            routingSettings,
            TextProcessingMode.Translate),
        "统一免费模型路由跳过缓存写入");
    translationRoute.PrimaryModelId = "routing-local-fallback";
    AssertFalse(
        ModelDisplayCatalog.ShouldWriteTranslationCache(
            routingSettings,
            TextProcessingMode.Translate),
        "统一本地模型路由跳过缓存写入");

    routingSettings.Offline.RoutingMode = OfflineRoutingModes.OfflineOnly;
    var chatRoute = routingSettings.ApiConfiguration.TaskRoutes.Single(route =>
        route.Task == ModelCapabilities.Chat);
    chatRoute.PrimaryModelId = "routing-local-fallback";
    chatRoute.FallbackModelId = "routing-general-a";
    var offlineChatConversation = new ChatConversation
    {
        ModelProfileId = "routing-local-fallback",
        PromptPresetId = PromptPresetCatalog.GetPresets(
                routingSettings,
                TextProcessingMode.Chat)
            .First(preset => preset.IsDefault).Id,
        Messages =
        [
            new ChatConversationMessage
            {
                Role = "user",
                Content = "TRIGGER_LOCAL_NETWORK_ERROR"
            }
        ]
    };
    var offlineChatRequestCount = mockHandler.Requests.Count;
    await AssertThrowsAsync<TranslationServiceException>(
        () => translationService.ChatAsync(
            offlineChatConversation,
            routingSettings,
            CancellationToken.None),
        "仅离线模式禁止聊天网络失败后切换到云端备用模型");
    AssertFalse(
        mockHandler.Requests
            .Skip(offlineChatRequestCount)
            .Any(request => request.Uri.EndsWith("/responses", StringComparison.Ordinal)),
        "仅离线聊天失败没有发出云端备用请求");

    var resetSettings = new AppSettings
    {
        ApiConfiguration = new UnifiedApiSettings
        {
            Initialized = true,
            Services =
            [
                routingSettings.ApiConfiguration.Services[0],
                routingSettings.ApiConfiguration.Services[1]
            ],
            Models =
            [
                routingSettings.ApiConfiguration.Models[0],
                routingSettings.ApiConfiguration.Models[3],
                new ModelProfile
                {
                    Id = "routing-hy-mt2",
                    ServiceId = "routing-local",
                    ModelId = "hy-mt2:1.8b-q8",
                    DisplayName = "本地 Hy-MT2 · 1.8B",
                    Capabilities = [.. ModelCapabilities.TranslationOnly],
                    IsEnabled = true
                }
            ],
            PromptPresets = [.. PromptPresetCatalog.CreateBuiltIns()]
        }
    };
    ModelRoutingConfigurationService.ResetToRecommended(resetSettings);
    AssertEqual(
        "routing-local-fallback",
        resetSettings.ApiConfiguration.PrimaryModelId,
        "恢复推荐优先选择本地通用模型");
    AssertEqual(
        "routing-hy-mt2",
        resetSettings.ApiConfiguration.TranslationModelId,
        "恢复推荐优先选择本地专用翻译模型");

    var documentDirectory = Path.Combine(dataDirectory, "document-tests");
    Directory.CreateDirectory(documentDirectory);
    var textFile = Path.Combine(documentDirectory, "sample.md");
    File.WriteAllText(textFile, "# 文件翻译\n测试内容。", Encoding.UTF8);
    var textDocument = DocumentTextExtractionService.Read(textFile);
    AssertTrue(
        textDocument.Text.Contains("测试内容", StringComparison.Ordinal),
        "文件翻译读取文本文件");
    var gb18030File = Path.Combine(documentDirectory, "sample-gb18030.txt");
    File.WriteAllBytes(
        gb18030File,
        Encoding.GetEncoding(54_936).GetBytes("GB18030 中文测试内容"));
    var gb18030Document = DocumentTextExtractionService.Read(gb18030File);
    AssertTrue(
        gb18030Document.Text.Contains("中文测试内容", StringComparison.Ordinal),
        "文件翻译兼容 GB18030 中文编码");
    var unsupportedFile = Path.Combine(documentDirectory, "unsupported.pdf");
    File.WriteAllBytes(unsupportedFile, [0x25, 0x50, 0x44, 0x46]);
    AssertThrows<InvalidDataException>(
        () => DocumentTextExtractionService.Read(unsupportedFile),
        "文件翻译明确拒绝不支持的格式");
    var docxFile = Path.Combine(documentDirectory, "sample.docx");
    using (var archive = ZipFile.Open(docxFile, ZipArchiveMode.Create))
    {
        var entry = archive.CreateEntry("word/document.xml");
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:body>
                <w:p><w:r><w:t>DOCX 第一段</w:t></w:r></w:p>
                <w:p><w:r><w:t>DOCX 第二段</w:t></w:r></w:p>
              </w:body>
            </w:document>
            """);
    }
    var docxDocument = DocumentTextExtractionService.Read(docxFile);
    AssertTrue(
        docxDocument.Text.Contains("DOCX 第二段", StringComparison.Ordinal),
        "文件翻译读取 DOCX 段落");

    var updateHandler = new UpdateMockHandler();
    var updateService = new UpdateService(paths, updateHandler);
    var updateCheck = await updateService.CheckAsync(
        "https://mock.local/update.json",
        CancellationToken.None);
    AssertTrue(updateCheck.UpdateAvailable, "更新检测发现新版本");
    var redirectedUpdateCheck = await updateService.CheckAsync(
        "https://mock.local/redirect.json",
        CancellationToken.None);
    AssertTrue(
        redirectedUpdateCheck.UpdateAvailable,
        "更新清单允许安全的 HTTPS 重定向");
    await AssertThrowsAsync<InvalidDataException>(
        () => updateService.CheckAsync(
            "https://mock.local/insecure-redirect.json",
            CancellationToken.None),
        "更新清单拒绝 HTTPS 降级重定向");
    var downloadedUpdate = await updateService.DownloadAsync(
        updateCheck,
        progress: null,
        CancellationToken.None);
    AssertTrue(File.Exists(downloadedUpdate.FilePath), "更新包下载到本地");
    AssertEqual(
        updateHandler.PackageHash,
        downloadedUpdate.Sha256,
        "更新包 SHA256 校验");
    var rejectedUpdate = new UpdateCheckResult(
        new Version(0, 11, 0),
        new Version(98, 0, 0),
        true,
        "https://mock.local/YiDaZi-update.zip",
        new string('0', 64),
        "SHA 校验失败测试");
    await AssertThrowsAsync<InvalidDataException>(
        () => updateService.DownloadAsync(
            rejectedUpdate,
            progress: null,
            CancellationToken.None),
        "更新包 SHA256 不匹配时拒绝");
    AssertFalse(
        File.Exists(Path.Combine(
            paths.RootDirectory,
            "updates",
            "YiDaZi-win-x64-v98.0.0.zip")),
        "校验失败的更新包不会落盘为可执行版本");
    var oversizedUpdateHandler = new OversizedUpdateHandler();
    var oversizedUpdateService = new UpdateService(paths, oversizedUpdateHandler);
    await AssertThrowsAsync<InvalidDataException>(
        () => oversizedUpdateService.CheckAsync(
            "https://mock.local/oversize.json",
            CancellationToken.None),
        "更新清单超过 1 MB 时拒绝");
    var oversizedDownload = new UpdateCheckResult(
        new Version(0, 11, 0),
        new Version(99, 0, 0),
        true,
        "https://mock.local/oversize.zip",
        new string('0', 64),
        "更新包大小限制测试");
    await AssertThrowsAsync<InvalidDataException>(
        () => oversizedUpdateService.DownloadAsync(
            oversizedDownload,
            progress: null,
            CancellationToken.None),
        "更新包超过 512 MB 时拒绝下载");

    var webSearchHandler = new WebSearchMockHandler();
    var webSearchService = new WebSearchService(webSearchHandler);
    var webResults = await webSearchService.SearchAsync(
        "circuit breaker",
        CancellationToken.None);
    AssertEqual(1, webResults.Count, "联网查询解析 HTML 结果");
    AssertTrue(
        webResults[0].Url.Contains("example.com", StringComparison.Ordinal),
        "联网查询保留来源 URL");
    await webSearchService.SearchAsync(
        "circuit breaker",
        CancellationToken.None);
    AssertEqual(
        1,
        webSearchHandler.RequestCount,
        "相同联网查询复用短期缓存");
    AssertFalse(
        WebRetrievalService.Evaluate(
            WebAccessModes.Off,
            TextProcessingMode.Answer,
            "latest version").ShouldSearch,
        "网页参考关闭时不搜索");
    AssertTrue(
        WebRetrievalService.Evaluate(
            WebAccessModes.Auto,
            TextProcessingMode.Answer,
            "查一下最新版本").ShouldSearch,
        "自动模式识别时效和查证问题");
    AssertTrue(
        WebRetrievalService.Evaluate(
            WebAccessModes.Auto,
            TextProcessingMode.Answer,
            "昨天十条重点新闻").ShouldSearch,
        "自动模式识别昨天等相对时间问题");
    AssertFalse(
        WebRetrievalService.Evaluate(
            WebAccessModes.Auto,
            TextProcessingMode.Rewrite,
            "改写这段文字").ShouldSearch,
        "自动模式不会为普通改写搜索");
    AssertFalse(
        WebRetrievalService.Evaluate(
            WebAccessModes.Always,
            TextProcessingMode.Translate,
            "latest release").ShouldSearch,
        "翻译任务永不自动检索网页");
    var extractedPage = WebPageContentService.Extract(
        "https://example.com/article",
        """
        <html>
          <head>
            <title>Circuit Breaker Reference</title>
            <meta property="article:published_time" content="2026-11-01T08:00:00+08:00" />
          </head>
          <body>
            <nav>Navigation noise</nav>
            <article><h1>Circuit breaker</h1><p>A circuit breaker stops repeated failures.</p></article>
            <script>ignoreThisScript()</script>
          </body>
        </html>
        """);
    AssertTrue(
        extractedPage?.Text.Contains("stops repeated failures", StringComparison.Ordinal) == true &&
        extractedPage.Text.Contains("ignoreThisScript", StringComparison.Ordinal) is false &&
        extractedPage.PublishedAt is not null,
        "网页正文提取清理脚本并保留发布时间");
    AssertFalse(
        await WebPageContentService.IsSafePublicUriAsync(
            new Uri("http://127.0.0.1/private"),
            resolveDns: false,
            CancellationToken.None),
        "网页参考拒绝本机私网地址");
    var citationRetrieval = new WebRetrievalResult(
        true,
        true,
        "测试检索",
        "WEB_SEARCH_RESULTS",
        [
            new WebEvidence(
                1,
                "Circuit Breaker Reference",
                "https://example.com/article",
                "A circuit breaker stops repeated failures.",
                DateTimeOffset.Parse("2026-11-01T08:00:00+08:00"),
                "test-provider")
        ]);
    var citedResult = WebRetrievalService.AttachSources(
        new TranslationResult(
            "Answer with [1] and a bad [9] citation.",
            "测试模型",
            "zh-Hans"),
        citationRetrieval);
    AssertFalse(
        citedResult.Text.Contains("[9]", StringComparison.Ordinal),
        "不存在的来源编号会被移除");
    AssertTrue(
        citedResult.Text.Contains("[1]", StringComparison.Ordinal) &&
        citedResult.Text.Contains("参考来源", StringComparison.Ordinal) &&
        citedResult.Sources?.Count == 1,
        "有效引用和真实来源列表附加到回答");
    AssertEqual(
        1,
        WebRetrievalService.ExtractCitationIds(citedResult.Text).Single(),
        "引用校验只保留真实来源编号");
    var autoSearchHandler = new WebSearchMockHandler();
    var autoRetrieval = new WebRetrievalService(
        new WebSearchService(autoSearchHandler),
        new WebPageMockFetcher(),
        validateUrlDns: false);
    var autoStatuses = new List<WebRetrievalStatus>();
    var skippedAutoRetrieval = await autoRetrieval.RetrieveAsync(
        "改写这段文字",
        TextProcessingMode.Rewrite,
        WebAccessModes.Auto,
        userQuestion: null,
        contextTokens: 4096,
        CancellationToken.None,
        autoStatuses.Add);
    AssertFalse(
        skippedAutoRetrieval.SearchPerformed,
        "自动模式不需要网页时不执行检索");
    AssertEqual(
        0,
        autoSearchHandler.RequestCount,
        "自动模式跳过检索时没有网络请求");
    AssertTrue(
        autoStatuses.Any(status => status.Stage == "skipped"),
        "自动模式跳过检索时产生界面提示");
    var searchedAutoRetrieval = await autoRetrieval.RetrieveAsync(
        "查一下最新版本",
        TextProcessingMode.Answer,
        WebAccessModes.Auto,
        userQuestion: null,
        contextTokens: 4096,
        CancellationToken.None,
        autoStatuses.Add);
    AssertTrue(
        searchedAutoRetrieval.SearchPerformed &&
        searchedAutoRetrieval.Sources.Count == 1,
        "自动模式对时效和查证问题执行真实检索");
    AssertTrue(
        autoStatuses.Any(status => status.Stage == "searching") &&
        autoStatuses.Any(status => status.Stage == "ready"),
        "每次真实网页检索都会产生开始和完成提示");
    var relativeSearchHandler = new WebSearchMockHandler();
    var relativeRetrieval = new WebRetrievalService(
        new WebSearchService(relativeSearchHandler),
        new WebPageMockFetcher(),
        validateUrlDns: false);
    await relativeRetrieval.RetrieveAsync(
        "昨天十条重点新闻",
        TextProcessingMode.Answer,
        WebAccessModes.Auto,
        userQuestion: "昨天十条重点新闻",
        contextTokens: 4096,
        CancellationToken.None);
    var expectedYesterday = DateTimeOffset.Now
        .AddDays(-1)
        .ToString("yyyy年M月d日");
    AssertTrue(
        relativeSearchHandler.RequestedQueries.Any(query =>
            query.Contains(expectedYesterday, StringComparison.Ordinal)),
        "相对时间查询会补充具体日期搜索词");
    var privacySearchHandler = new WebSearchMockHandler();
    var privacyRetrieval = new WebRetrievalService(
        new WebSearchService(privacySearchHandler),
        new WebPageMockFetcher(),
        validateUrlDns: false);
    await privacyRetrieval.RetrieveAsync(
        "查一下最新版本 user@example.com",
        TextProcessingMode.Answer,
        WebAccessModes.Auto,
        userQuestion: null,
        contextTokens: 4096,
        CancellationToken.None);
    AssertTrue(
        privacySearchHandler.RequestedQueries.All(query =>
            !query.Contains("user@example.com", StringComparison.OrdinalIgnoreCase)) &&
        privacySearchHandler.RequestedQueries.Any(query =>
            query.Contains("[email]", StringComparison.OrdinalIgnoreCase)),
        "搜索前脱敏邮箱等敏感查询内容");

    var webSettings = new AppSettings
    {
        Prompts = new PromptSettings
        {
            Initialized = true,
            GeneralAdditionalPrompt = "GLOBAL_WEB_PROMPT",
            ModelAdditionalPrompts =
            {
                ["web-model"] = "MODEL_ONLY_PROMPT"
            }
        },
        Offline = new OfflineSettings
        {
            RoutingMode = OfflineRoutingModes.OnlineFirst
        },
        ApiConfiguration = new UnifiedApiSettings
        {
            Initialized = true,
            Services =
            [
                new ApiServiceProfile
                {
                    Id = "web-service",
                    Name = "联网测试服务",
                    Kind = ApiServiceKinds.OpenAiCompatible,
                    Protocol = AiApiFormats.Responses,
                    BaseUrl = "https://mock.local/v1",
                    ProtectedApiKey = protectedSecret,
                    IsEnabled = true
                }
            ],
            Models =
            [
                new ModelProfile
                {
                    Id = "web-model",
                    ServiceId = "web-service",
                    ModelId = "web-model",
                    DisplayName = "联网模型",
                    Capabilities = [.. ModelCapabilities.General],
                    SupportsThinking = true,
                    DisableThinking = false,
                    IsEnabled = true
                }
            ],
            PromptPresets = [.. PromptPresetCatalog.CreateBuiltIns()],
            TaskRoutes =
            [
                new TaskModelRoute
                {
                    Task = ModelCapabilities.Explain,
                    PrimaryModelId = "web-model",
                    PromptPresetId = "builtin-explain-technical",
                    WebAccessEnabled = true,
                    WebAccessMode = WebAccessModes.Always,
                    ReasoningEffort = ReasoningEfforts.High,
                    OutputLanguage = "zh-Hans",
                    Tone = "neutral"
                },
                new TaskModelRoute
                {
                    Task = ModelCapabilities.Chat,
                    PrimaryModelId = "web-model",
                    PromptPresetId = "builtin-chat-general",
                    WebAccessEnabled = true,
                    WebAccessMode = WebAccessModes.Always,
                    ReasoningEffort = ReasoningEfforts.Medium,
                    OutputLanguage = "zh-Hans",
                    Tone = "neutral"
                }
            ]
        }
    };
    var webPageFetcher = new WebPageMockFetcher();
    var webTranslationService = new TranslationService(
        protector,
        mockHandler,
        webSearchHandler,
        webPageFetcher,
        validateWebUrlDns: false);
    var webStatusMessages = new List<WebRetrievalStatus>();
    webTranslationService.WebRetrievalStatusChanged += webStatusMessages.Add;
    var webRequestsBefore = mockHandler.Requests.Count;
    var webTranslationResult = await webTranslationService.TranslateAsync(
        new TranslationRequest(
            "Explain circuit breaker reliability",
            LanguageCatalog.Auto,
            "zh-Hans",
            UseAi: false,
            Mode: TextProcessingMode.Explain),
        webSettings,
        CancellationToken.None);
    var webModelRequest = mockHandler.Requests
        .Skip(webRequestsBefore)
        .Last(request => request.Uri.EndsWith("/responses", StringComparison.Ordinal));
    AssertTrue(
        webModelRequest.Body.Contains("WEB_SEARCH_RESULTS", StringComparison.Ordinal),
        "联网结果进入模型请求");
    AssertTrue(
        webModelRequest.Body.Contains(
            "stops repeated failures",
            StringComparison.Ordinal),
        "网页正文而非仅摘要进入模型请求");
    AssertTrue(
        webTranslationResult.Text.Contains("参考来源", StringComparison.Ordinal) &&
        webTranslationResult.Text.Contains("https://example.com", StringComparison.Ordinal),
        "回答附加真实来源列表");
    AssertEqual(1, webPageFetcher.FetchCount, "网页参考读取候选正文");
    AssertTrue(
        webStatusMessages.Any(status => status.Stage == "searching") &&
        webStatusMessages.Any(status => status.Stage == "ready"),
        "翻译服务每次网页检索向界面发送可见状态");
    AssertTrue(
        webModelRequest.Body.Contains("GLOBAL_WEB_PROMPT", StringComparison.Ordinal) &&
        webModelRequest.Body.Contains("MODEL_ONLY_PROMPT", StringComparison.Ordinal),
        "统一和模型单独附加提示词同时进入请求");
    AssertTrue(
        webModelRequest.Body.Contains(
            "\"reasoning\":{\"effort\":\"high\"}",
            StringComparison.Ordinal),
        "高思考强度进入 Responses 请求");
    var webChatRequestsBefore = mockHandler.Requests.Count;
    var webSearchRequestsBeforeChat = webSearchHandler.RequestCount;
    await webTranslationService.ChatAsync(
        new ChatConversation
        {
            ModelProfileId = "web-model",
            PromptPresetId = "builtin-chat-general",
            WebAccessEnabled = true,
            WebAccessMode = WebAccessModes.Always,
            ReasoningEffort = ReasoningEfforts.Medium,
            Messages =
            [
                new ChatConversationMessage
                {
                    Role = "user",
                    Content = "What is a bulkhead pattern?"
                }
            ]
        },
        webSettings,
        CancellationToken.None);
    var webChatRequest = mockHandler.Requests
        .Skip(webChatRequestsBefore)
        .Single(request => request.Uri.EndsWith("/responses", StringComparison.Ordinal));
    AssertEqual(
        webSearchRequestsBeforeChat + 1,
        webSearchHandler.RequestCount,
        "聊天联网开关触发真实搜索调用");
    AssertTrue(
        webChatRequest.Body.Contains("WEB_SEARCH_RESULTS", StringComparison.Ordinal) &&
        webChatRequest.Body.Contains(
            "\"reasoning\":{\"effort\":\"medium\"}",
            StringComparison.Ordinal),
        "聊天联网结果和思考强度共同进入请求");
    var localWebSearchHandler = new WebSearchMockHandler();
    var localWebPageFetcher = new WebPageMockFetcher();
    var cloudRequestsBeforeLocalWeb = mockHandler.Requests.Count(request =>
        request.Uri.EndsWith("/responses", StringComparison.Ordinal));
    var localWebTranslationService = new TranslationService(
        protector,
        mockHandler,
        localWebSearchHandler,
        localWebPageFetcher,
        validateWebUrlDns: false);
    var localWebSettings = new AppSettings
    {
        Offline = new OfflineSettings
        {
            RoutingMode = OfflineRoutingModes.OnlineFirst
        },
        ApiConfiguration = new UnifiedApiSettings
        {
            Initialized = true,
            Services =
            [
                new ApiServiceProfile
                {
                    Id = "local-web-service",
                    Name = "本机 Ollama",
                    Kind = ApiServiceKinds.Ollama,
                    Protocol = "ollama",
                    BaseUrl = "http://127.0.0.1:11434",
                    IsEnabled = true
                }
            ],
            Models =
            [
                new ModelProfile
                {
                    Id = "local-web-model",
                    ServiceId = "local-web-service",
                    ModelId = "qwen-local-web",
                    DisplayName = "本地通用模型",
                    Capabilities = [.. ModelCapabilities.General],
                    IsEnabled = true
                }
            ],
            PromptPresets = [.. PromptPresetCatalog.CreateBuiltIns()],
            TaskRoutes =
            [
                new TaskModelRoute
                {
                    Task = ModelCapabilities.Explain,
                    PrimaryModelId = "local-web-model",
                    PromptPresetId = "builtin-explain-technical",
                    WebAccessEnabled = true,
                    WebAccessMode = WebAccessModes.Always,
                    OutputLanguage = "zh-Hans",
                    Tone = "neutral"
                }
            ]
        }
    };
    var localWebResult = await localWebTranslationService.TranslateAsync(
        new TranslationRequest(
            "查一下上周股价走势",
            LanguageCatalog.Auto,
            "zh-Hans",
            UseAi: false,
            Mode: TextProcessingMode.Explain),
        localWebSettings,
        CancellationToken.None);
    AssertTrue(
        localWebSearchHandler.RequestCount >= 1,
        "本地 Ollama 模型在在线优先路由下允许网页检索");
    AssertEqual(
        1,
        localWebPageFetcher.FetchCount,
        "本地 Ollama 网页参考实际读取正文");
    AssertTrue(
        localWebResult.Text.Contains("参考来源", StringComparison.Ordinal),
        "本地 Ollama 网页参考回答附加来源");
    AssertTrue(
        localWebResult.WebContextTokens > 0,
        "网页参考按实际检索上下文计入 Token 用量");
    AssertEqual(
        cloudRequestsBeforeLocalWeb,
        mockHandler.Requests.Count(request =>
            request.Uri.EndsWith("/responses", StringComparison.Ordinal)),
        "本地模型网页参考不会偷偷调用云端生成模型");
    var localSearchBeforeOfflineOnly = localWebSearchHandler.RequestCount;
    var localFetchBeforeOfflineOnly = localWebPageFetcher.FetchCount;
    localWebSettings.Offline.RoutingMode = OfflineRoutingModes.OfflineOnly;
    var offlineLocalWebResult = await localWebTranslationService.TranslateAsync(
        new TranslationRequest(
            "查一下最新版本",
            LanguageCatalog.Auto,
            "zh-Hans",
            UseAi: false,
            Mode: TextProcessingMode.Explain),
        localWebSettings,
        CancellationToken.None);
    AssertTrue(
        localWebSearchHandler.RequestCount >
        localSearchBeforeOfflineOnly,
        "仅本地路由允许用户显式启用的网页参考");
    AssertEqual(
        localFetchBeforeOfflineOnly + 1,
        localWebPageFetcher.FetchCount,
        "仅本地路由网页参考读取正文");
    AssertTrue(
        offlineLocalWebResult.Text.Contains("参考来源", StringComparison.Ordinal),
        "仅本地路由网页参考仍返回来源");
    var strictLocalFallbackSettings = new AppSettings
    {
        Offline = new OfflineSettings
        {
            RoutingMode = OfflineRoutingModes.Auto
        },
        ApiConfiguration = new UnifiedApiSettings
        {
            Initialized = true,
            Services =
            [
                new ApiServiceProfile
                {
                    Id = "strict-local",
                    Name = "本机 Ollama",
                    Kind = ApiServiceKinds.Ollama,
                    Protocol = "ollama",
                    BaseUrl = "http://127.0.0.1:11434",
                    IsEnabled = true
                },
                new ApiServiceProfile
                {
                    Id = "strict-cloud",
                    Name = "云端测试服务",
                    Kind = ApiServiceKinds.OpenAiCompatible,
                    Protocol = AiApiFormats.Responses,
                    BaseUrl = "https://mock.local/v1",
                    ProtectedApiKey = protectedSecret,
                    IsEnabled = true
                }
            ],
            Models =
            [
                new ModelProfile
                {
                    Id = "strict-local-model",
                    ServiceId = "strict-local",
                    ModelId = "local-test-model",
                    DisplayName = "本地主模型",
                    Capabilities = [.. ModelCapabilities.General],
                    IsEnabled = true
                },
                new ModelProfile
                {
                    Id = "strict-cloud-model",
                    ServiceId = "strict-cloud",
                    ModelId = "cloud-fallback-model",
                    DisplayName = "云端备用模型",
                    Capabilities = [.. ModelCapabilities.General],
                    IsEnabled = true
                }
            ],
            PromptPresets = [.. PromptPresetCatalog.CreateBuiltIns()],
            TaskRoutes =
            [
                new TaskModelRoute
                {
                    Task = ModelCapabilities.Explain,
                    PrimaryModelId = "strict-local-model",
                    FallbackModelId = "strict-cloud-model",
                    PromptPresetId = "builtin-explain-technical",
                    WebAccessMode = WebAccessModes.Off,
                    OutputLanguage = "zh-Hans",
                    Tone = "neutral"
                }
            ]
        }
    };
    var cloudRequestsBeforeStrictFallback = mockHandler.Requests.Count(request =>
        request.Uri.EndsWith("/responses", StringComparison.Ordinal));
    await AssertThrowsAsync<TranslationServiceException>(
        () => translationService.TranslateAsync(
            new TranslationRequest(
                "TRIGGER_LOCAL_NETWORK_ERROR",
                LanguageCatalog.Auto,
                "zh-Hans",
                UseAi: false,
                Mode: TextProcessingMode.Explain),
            strictLocalFallbackSettings,
            CancellationToken.None),
        "本地主模型失败时拒绝静默切换到云端备用");
    AssertEqual(
        cloudRequestsBeforeStrictFallback,
        mockHandler.Requests.Count(request =>
            request.Uri.EndsWith("/responses", StringComparison.Ordinal)),
        "本地主模型失败时没有发出云端备用请求");
    webSettings.Offline.RoutingMode = OfflineRoutingModes.OfflineOnly;
    var webRequestsBeforeOffline = webSearchHandler.RequestCount;
    await AssertThrowsAsync<TranslationServiceException>(
        () => webTranslationService.TranslateAsync(
            new TranslationRequest(
                "offline web search",
                LanguageCatalog.Auto,
                "zh-Hans",
                UseAi: false,
                Mode: TextProcessingMode.Explain),
            webSettings,
            CancellationToken.None),
        "仅离线模式阻止云端生成请求");
    AssertEqual(
        webRequestsBeforeOffline,
        webSearchHandler.RequestCount,
        "云端生成被阻止时不会进入网页检索");

    var historyDeleteItem = new HistoryItem
    {
        Original = "delete-one",
        Translation = "删除单条",
        Provider = "测试",
        CreatedAt = DateTimeOffset.Now
    };
    historyStore.Add(historyDeleteItem);
    AssertTrue(
        historyStore.Delete(historyDeleteItem.Id),
        "翻译历史支持删除单条");
    AssertFalse(
        historyStore.Load().Any(item => item.Id == historyDeleteItem.Id),
        "单条历史删除后不再出现");
    var cacheDeleteKey = "single-cache-delete-key";
    loadedSettings.Cache.Enabled = true;
    cache.Set(cacheDeleteKey, "单条缓存删除");
    AssertTrue(
        cache.GetEntries().Any(entry => entry.Key == cacheDeleteKey),
        "缓存统计支持列出单条");
    AssertTrue(cache.Delete(cacheDeleteKey), "翻译缓存支持删除单条");
    AssertFalse(
        cache.GetEntries().Any(entry => entry.Key == cacheDeleteKey),
        "单条缓存删除后不再出现");

    var chatPolicyRoot = Path.Combine(dataDirectory, "chat-policy");
    var chatPolicyPaths = AppPaths.Create(null, chatPolicyRoot);
    var chatPolicySettings = new AppSettings
    {
        ChatHistory = new ChatHistorySettings
        {
            Enabled = true,
            MaximumConversations = 2,
            RetentionDays = 0
        }
    };
    var policyStore = new ChatHistoryStore(
        chatPolicyPaths,
        protector,
        () => chatPolicySettings);
    for (var index = 0; index < 3; index++)
    {
        policyStore.Upsert(new ChatConversation
        {
            Title = $"policy-{index}",
            UpdatedAt = DateTimeOffset.Now.AddMinutes(index),
            Messages =
            [
                new ChatConversationMessage
                {
                    Role = "user",
                    Content = $"policy message {index}"
                }
            ]
        });
    }
    AssertEqual(2, policyStore.Load().Count, "聊天历史按会话条数自动清理");
    var chatPolicyStats = policyStore.GetStatistics();
    AssertEqual(2, chatPolicyStats.ConversationCount, "聊天历史占用统计会话数");
    AssertTrue(chatPolicyStats.FileBytes > 0, "聊天历史占用统计文件大小");

    var chatRetentionRoot = Path.Combine(dataDirectory, "chat-retention");
    Environment.SetEnvironmentVariable("YIDAZI_TEST_DATA_DIR", chatRetentionRoot);
    var chatRetentionPaths = AppPaths.Create(null, chatRetentionRoot);
    Environment.SetEnvironmentVariable("YIDAZI_TEST_DATA_DIR", dataDirectory);
    var chatRetentionSettings = new AppSettings
    {
        ChatHistory = new ChatHistorySettings
        {
            Enabled = true,
            MaximumConversations = 0,
            RetentionDays = 0
        }
    };
    var retentionStore = new ChatHistoryStore(
        chatRetentionPaths,
        protector,
        () => chatRetentionSettings);
    retentionStore.Upsert(new ChatConversation
    {
        Title = "expired",
        UpdatedAt = DateTimeOffset.Now.AddDays(-10),
        Messages =
        [
            new ChatConversationMessage
            {
                Role = "user",
                Content = "expired message"
            }
        ]
    });
    retentionStore.Upsert(new ChatConversation
    {
        Title = "fresh",
        UpdatedAt = DateTimeOffset.Now,
        Messages =
        [
            new ChatConversationMessage
            {
                Role = "user",
                Content = "fresh message"
            }
        ]
    });
    chatRetentionSettings.ChatHistory.RetentionDays = 5;
    AssertEqual(
        1,
        retentionStore.ApplyPolicy(),
        "聊天历史策略可主动清理过期会话");
    var retainedConversations = retentionStore.Load();
    AssertEqual(1, retainedConversations.Count, "聊天历史按保留期限自动清理");
    AssertEqual("fresh", retainedConversations[0].Title, "聊天期限清理保留新会话");

    chatPolicySettings.ChatHistory.Enabled = false;
    policyStore.Upsert(new ChatConversation
    {
        Title = "disabled",
        Messages =
        [
            new ChatConversationMessage
            {
                Role = "user",
                Content = "must not save"
            }
        ]
    });
    AssertEqual(2, policyStore.Load().Count, "关闭聊天历史后不再保存");

    loadedSettings.History.Enabled = true;
    loadedSettings.History.MaximumItems = 0;
    loadedSettings.History.RetentionDays = 0;
    historyStore.Clear();
    for (var index = 1; index <= 4; index++)
    {
        historyStore.Add(new HistoryItem
        {
            Original = $"unlimited-{index}",
            Translation = $"译文-{index}",
            Provider = "测试服务",
            CreatedAt = DateTimeOffset.Now.AddSeconds(index)
        });
    }
    AssertEqual(4, historyStore.Load().Count, "历史条数 0 表示不限制");
    historyStore.Clear();
    loadedSettings.History.MaximumItems = 2;
    loadedSettings.History.RetentionDays = 0;
    for (var index = 1; index <= 3; index++)
    {
        historyStore.Add(new HistoryItem
        {
            Original = $"entry-{index}",
            Translation = $"译文-{index}",
            Provider = "测试服务",
            CreatedAt = DateTimeOffset.Now.AddSeconds(index)
        });
    }

    var limitedHistory = historyStore.Load();
    AssertEqual(2, limitedHistory.Count, "历史条数上限");
    AssertEqual("entry-3", limitedHistory[0].Original, "历史按时间倒序");
    historyStore.Clear();
    loadedSettings.History.MaximumItems = 0;
    loadedSettings.History.RetentionDays = 0;
    foreach (var entry in new[]
             {
                 ("old-retention", -10),
                 ("fresh-retention-1", 0),
                 ("fresh-retention-2", 1)
             })
    {
        historyStore.Add(new HistoryItem
        {
            Original = entry.Item1,
            Translation = entry.Item1,
            Provider = "测试服务",
            CreatedAt = DateTimeOffset.Now.AddDays(entry.Item2)
        });
    }
    loadedSettings.History.MaximumItems = 1;
    loadedSettings.History.RetentionDays = 1;
    AssertEqual(2, historyStore.ApplyPolicy(), "历史策略物理清理数量");
    AssertEqual(1, historyStore.Load().Count, "历史策略清理后仅保留新记录");
    var retainedHistoryOnDisk = JsonSerializer.Deserialize<List<JsonElement>>(
        File.ReadAllText(paths.HistoryFile),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
    AssertEqual(1, retainedHistoryOnDisk?.Count, "历史策略清理落到磁盘");
    historyStore.Clear();
    File.WriteAllText(paths.HistoryFile, "{invalid-json", Encoding.UTF8);
    AssertEqual(0, historyStore.Load().Count, "损坏历史文件安全降级");
    AssertTrue(
        Directory.EnumerateFiles(
            dataDirectory,
            "history.json.corrupt-*",
            SearchOption.TopDirectoryOnly).Any(),
        "损坏历史文件被隔离保留");

    File.WriteAllText(paths.SettingsFile, "{invalid-json", Encoding.UTF8);
    AssertEqual("auto", settingsStore.Load().DefaultTargetLanguage, "损坏设置文件安全降级");
    AssertTrue(
        Directory.EnumerateFiles(
            dataDirectory,
            "settings.json.corrupt-*",
            SearchOption.TopDirectoryOnly).Any(),
        "损坏设置文件被隔离保留");

    var migrationBackupRoot = Path.Combine(dataDirectory, "migration-backup");
    Environment.SetEnvironmentVariable("YIDAZI_TEST_DATA_DIR", migrationBackupRoot);
    var backupPaths = AppPaths.Create();
    var backupStore = new SettingsStore(backupPaths);
    backupStore.Save(new AppSettings
    {
        SchemaVersion = 3,
        DefaultTargetLanguage = "en"
    });
    var migratedServices = new AppServices();
    AssertEqual(11, migratedServices.Settings.SchemaVersion, "升级后设置架构为 11");
    AssertTrue(
        File.Exists(Path.Combine(migrationBackupRoot, "settings.v3.backup.json")),
        "升级前设置自动备份");

    Console.WriteLine($"Smoke tests passed: {assertions} assertions.");
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Smoke tests failed after {assertions} assertions:");
    Console.Error.WriteLine(exception);
    return 1;
}
finally
{
    Environment.SetEnvironmentVariable(
        "YIDAZI_TEST_DATA_DIR",
        previousDataDirectoryOverride);
    if (Directory.Exists(dataDirectory))
    {
        Directory.Delete(dataDirectory, recursive: true);
    }
}

void AssertTrue(bool condition, string name)
{
    assertions++;
    if (!condition)
    {
        throw new InvalidOperationException($"Assertion failed: {name}");
    }
}

void AssertFalse(bool condition, string name) => AssertTrue(!condition, name);

void AssertEqual<T>(T expected, T actual, string name)
{
    assertions++;
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException(
            $"Assertion failed: {name}. Expected '{expected}', actual '{actual}'.");
    }
}

async Task<TException> AssertThrowsAsync<TException>(
    Func<Task> action,
    string name)
    where TException : Exception
{
    assertions++;
    try
    {
        await action();
    }
    catch (TException exception)
    {
        return exception;
    }

    throw new InvalidOperationException(
        $"Assertion failed: {name}. Expected {typeof(TException).Name}.");
}

TException AssertThrows<TException>(Action action, string name)
    where TException : Exception
{
    assertions++;
    try
    {
        action();
    }
    catch (TException exception)
    {
        return exception;
    }

    throw new InvalidOperationException(
        $"Assertion failed: {name}. Expected {typeof(TException).Name}.");
}

string CreateDictionaryPack(string root, bool corruptHash)
{
    var buildDirectory = Path.Combine(root, "offline-pack-build");
    Directory.CreateDirectory(buildDirectory);
    var databasePath = Path.Combine(buildDirectory, "dictionary.sqlite");
    if (File.Exists(databasePath))
    {
        File.Delete(databasePath);
    }

    using (var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False"))
    {
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            CREATE TABLE entries (
                id INTEGER PRIMARY KEY,
                word TEXT NOT NULL,
                word_lower TEXT NOT NULL,
                phonetic TEXT,
                translation TEXT,
                definition TEXT,
                pos TEXT,
                exchange TEXT,
                bnc INTEGER,
                frq INTEGER);
            CREATE TABLE forms (form_lower TEXT NOT NULL, entry_id INTEGER NOT NULL);
            INSERT INTO entries VALUES (1, 'go', 'go', 'ɡoʊ', '去；走', '', 'v.', 'p:went', 100, 100);
            INSERT INTO forms VALUES ('go', 1);
            INSERT INTO forms VALUES ('went', 1);
            """;
        command.ExecuteNonQuery();
    }

    var hash = Convert.ToHexString(
            SHA256.HashData(File.ReadAllBytes(databasePath)))
        .ToLowerInvariant();
    var manifest = new OfflinePackManifest
    {
        Id = corruptHash ? "test-corrupt" : "test-dictionary",
        Name = "测试离线词典",
        Type = "dictionary",
        Version = "1.0",
        SourceLanguage = "en",
        TargetLanguage = "zh-Hans",
        DatabaseFile = "dictionary.sqlite",
        Sha256 = corruptHash ? new string('0', 64) : hash,
        SizeBytes = new FileInfo(databasePath).Length,
        License = "MIT",
        Attribution = "Test"
    };
    var manifestPath = Path.Combine(buildDirectory, "manifest.json");
    File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest), Encoding.UTF8);
    var zipPath = Path.Combine(root, manifest.Id + ".zip");
    if (File.Exists(zipPath))
    {
        File.Delete(zipPath);
    }

    using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);
    archive.CreateEntryFromFile(manifestPath, "manifest.json");
    archive.CreateEntryFromFile(databasePath, "dictionary.sqlite");
    return zipPath;
}

string CreateMaliciousPack(string root)
{
    var zipPath = Path.Combine(root, "path-traversal.zip");
    using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);
    var entry = archive.CreateEntry("../escaped.txt");
    using var writer = new StreamWriter(entry.Open());
    writer.Write("not allowed");
    return zipPath;
}

internal sealed class TranslationMockHandler : HttpMessageHandler
{
    private int _emptyLocalRequests;

    public List<CapturedRequest> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var body = request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken);
        var subscriptionKey = request.Headers.TryGetValues(
            "Ocp-Apim-Subscription-Key",
            out var subscriptionKeys)
            ? subscriptionKeys.FirstOrDefault() ?? string.Empty
            : string.Empty;
        var tencentAction = request.Headers.TryGetValues("X-TC-Action", out var tencentActions)
            ? tencentActions.FirstOrDefault() ?? string.Empty
            : string.Empty;
        var authorizationHeader = request.Headers.TryGetValues("Authorization", out var authorizationValues)
            ? authorizationValues.FirstOrDefault() ?? string.Empty
            : string.Empty;
        Requests.Add(new CapturedRequest(
            request.RequestUri?.ToString() ?? string.Empty,
            authorizationHeader,
            subscriptionKey,
            tencentAction,
            body));

        if (body.Contains("TRIGGER_UNIFIED_NETWORK_ERROR", StringComparison.Ordinal) &&
            request.RequestUri?.AbsolutePath.EndsWith("/responses", StringComparison.Ordinal) == true)
        {
            throw new HttpRequestException("simulated routed network failure");
        }

        if (body.Contains("TRIGGER_LOCAL_NETWORK_ERROR", StringComparison.Ordinal) &&
            request.RequestUri?.AbsolutePath.EndsWith("/api/chat", StringComparison.Ordinal) == true)
        {
            throw new HttpRequestException("simulated local chat failure");
        }

        if (body.Contains("TRIGGER_UNIFIED_RATE_LIMIT", StringComparison.Ordinal))
        {
            return new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent(
                    """{"error":{"message":"请求过于频繁"}}""",
                    Encoding.UTF8,
                    "application/json")
            };
        }

        if (tencentAction == "TextTranslate")
        {
            if (body.Contains("TRIGGER_NETWORK_ERROR", StringComparison.Ordinal))
            {
                throw new HttpRequestException("simulated network failure");
            }

            if (body.Contains("TRIGGER_TENCENT_ERROR", StringComparison.Ordinal))
            {
                return JsonResponse(
                    """
                    {
                      "Response": {
                        "Error": {
                          "Code": "AuthFailure.SecretIdNotFound",
                          "Message": "The SecretId is not found."
                        },
                        "RequestId": "tencent-test-error"
                      }
                    }
                    """);
            }

            return JsonResponse(
                """
                {
                  "Response": {
                    "TargetText": "你好",
                    "Source": "en",
                    "Target": "zh",
                    "RequestId": "tencent-test-request"
                  }
                }
                """);
        }

        if (request.RequestUri?.AbsolutePath.EndsWith("/translate", StringComparison.Ordinal) == true)
        {
            return JsonResponse(
                """
                [
                  {
                    "translations": [ { "text": "你好", "to": "zh-Hans" } ],
                    "detectedLanguage": { "language": "en", "score": 1.0 }
                  }
                ]
                """);
        }

        if (request.RequestUri?.AbsolutePath.EndsWith("/responses", StringComparison.Ordinal) == true)
        {
            if (body.Contains("TRIGGER_AI_ERROR", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized)
                {
                    Content = new StringContent(
                        """{"error":{"message":"Invalid API key"}}""",
                        Encoding.UTF8,
                        "application/json")
                };
            }

            if (body.Contains(
                    "TRIGGER_REASONING_RESPONSE",
                    StringComparison.Ordinal) &&
                !body.Contains("\"stream\":true", StringComparison.Ordinal))
            {
                return JsonResponse(
                    """
                    {
                      "output": [
                        {
                          "type": "reasoning",
                          "summary": [
                            { "type": "summary_text", "text": "reasoning-summary" }
                          ]
                        },
                        {
                          "type": "message",
                          "content": [
                            { "type": "output_text", "text": "你好" }
                          ]
                        }
                      ]
                    }
                    """);
            }

            if (body.Contains("\"stream\":true", StringComparison.Ordinal))
            {
                return StreamResponse(
                    """
                    data: {"type":"response.output_text.delta","delta":"你"}

                    data: {"type":"response.output_text.delta","delta":"好"}

                    data: [DONE]

                    """);
            }

            return JsonResponse(
                """
                {
                  "output": [
                    {
                      "type": "message",
                      "content": [
                        { "type": "output_text", "text": "你好" }
                      ]
                    }
                  ]
                }
                """);
        }

        if (request.RequestUri?.AbsolutePath.EndsWith(
                "/chat/completions",
                StringComparison.Ordinal) == true)
        {
            if (body.Contains("\"stream\":true", StringComparison.Ordinal))
            {
                return StreamResponse(
                    """
                    data: {"choices":[{"delta":{"content":"你"}}]}

                    data: {"choices":[{"delta":{"content":"好"}}]}

                    data: [DONE]

                    """);
            }

            return JsonResponse(
                """
                {
                  "id": "chatcmpl-test",
                  "object": "chat.completion",
                  "choices": [
                    {
                      "index": 0,
                      "message": { "role": "assistant", "content": "你好" },
                      "finish_reason": "stop"
                    }
                  ]
                }
                """);
        }

        if (request.RequestUri?.AbsolutePath.EndsWith("/api/chat", StringComparison.Ordinal) == true)
        {
            if (body.Contains("TRIGGER_LOCAL_MEMORY_ERROR", StringComparison.Ordinal))
            {
                return JsonResponse(
                    """
                    {
                      "message": "llama-server process has terminated: failed to allocate CUDA_Host buffer"
                    }
                    """);
            }
            if (body.Contains("TRIGGER_LOCAL_ROOT_STRING_ERROR", StringComparison.Ordinal))
            {
                return JsonResponse(
                    "\"llama-server process has terminated: failed to allocate CUDA_Host buffer\"");
            }
            if (body.Contains("TRIGGER_LOCAL_HTTP_MEMORY_ERROR", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.InternalServerError)
                {
                    Content = new StringContent(
                        "\"llama-server process has terminated: failed to allocate CUDA_Host buffer\"",
                        Encoding.UTF8,
                        "application/json")
                };
            }
            if (body.Contains("TRIGGER_LOCAL_CRASH", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.InternalServerError)
                {
                    Content = new StringContent(
                        """
                        "llama-server process has terminated: GGML_ASSERT(ctx->mem_buffer != NULL) failed"
                        """,
                        Encoding.UTF8,
                        "application/json")
                };
            }

            if (body.Contains("EMPTY_LOCAL_ALWAYS", StringComparison.Ordinal))
            {
                return JsonResponse(
                    """
                    {
                      "model": "local-test-model",
                      "message": { "role": "assistant", "content": "" },
                      "done": true,
                      "done_reason": "length",
                      "eval_count": 1
                    }
                    """);
            }

            if (body.Contains("EMPTY_LOCAL_ONCE", StringComparison.Ordinal))
            {
                _emptyLocalRequests++;
                if (_emptyLocalRequests == 1)
                {
                    return JsonResponse(
                        """
                        {
                          "model": "local-test-model",
                          "message": { "role": "assistant", "content": "" },
                          "done": true,
                          "done_reason": "length",
                          "eval_count": 1
                        }
                        """);
                }
            }

            if (body.Contains("\"stream\":true", StringComparison.Ordinal))
            {
                return StreamResponse(
                    """
                    {"model":"local-test-model","message":{"role":"assistant","content":"你"},"done":false}
                    {"model":"local-test-model","message":{"role":"assistant","content":"好"},"done":false}
                    {"model":"local-test-model","message":{"role":"assistant","content":""},"done":true}

                    """,
                    "application/x-ndjson");
            }

            return JsonResponse(
                """
                {
                  "model": "local-test-model",
                  "message": { "role": "assistant", "content": "你好" },
                  "done": true
                }
                """);
        }

        if (request.RequestUri?.AbsolutePath.EndsWith("/api/generate", StringComparison.Ordinal) == true)
        {
            return JsonResponse(
                """
                {
                  "model": "hy-mt2:1.8b-q8",
                  "response": "",
                  "done": true,
                  "done_reason": "load"
                }
                """);
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static HttpResponseMessage JsonResponse(string json)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    }

    private static HttpResponseMessage StreamResponse(
        string content,
        string mediaType = "text/event-stream")
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(content, Encoding.UTF8, mediaType)
        };
    }
}

internal sealed class AiConcurrencyHandler : HttpMessageHandler
{
    private int _activeRequests;
    private int _maximumConcurrentRequests;

    public int MaximumConcurrentRequests => Volatile.Read(ref _maximumConcurrentRequests);

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var active = Interlocked.Increment(ref _activeRequests);
        while (true)
        {
            var currentMaximum = Volatile.Read(ref _maximumConcurrentRequests);
            if (active <= currentMaximum ||
                Interlocked.CompareExchange(
                    ref _maximumConcurrentRequests,
                    active,
                    currentMaximum) == currentMaximum)
            {
                break;
            }
        }

        try
        {
            await Task.Delay(80, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """
                    {
                      "choices": [
                        {
                          "index": 0,
                          "message": { "role": "assistant", "content": "你好" }
                        }
                      ]
                    }
                    """,
                    Encoding.UTF8,
                    "application/json")
            };
        }
        finally
        {
            Interlocked.Decrement(ref _activeRequests);
        }
    }
}

internal sealed class AiRetryHandler : HttpMessageHandler
{
    private int _requestCount;

    public int RequestCount => Volatile.Read(ref _requestCount);

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var count = Interlocked.Increment(ref _requestCount);
        var body = request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken);
        if (body.Contains("always-rate-limit", StringComparison.Ordinal) || count == 1)
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent(
                    """
                    {
                      "error": {
                        "code": "1305",
                        "message": "该模型当前访问量过大，请您稍后再试"
                      }
                    }
                    """,
                    Encoding.UTF8,
                    "application/json")
            };
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(
                TimeSpan.Zero);
            return response;
        }

        await Task.Delay(10, cancellationToken);
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """
                {
                  "choices": [
                    {
                      "index": 0,
                      "message": { "role": "assistant", "content": "你好" }
                    }
                  ]
                }
                """,
                Encoding.UTF8,
                "application/json")
        };
    }
}

internal sealed class WebSearchMockHandler : HttpMessageHandler
{
    public int RequestCount { get; private set; }

    public List<string> RequestedQueries { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        RequestCount++;
        var query = request.RequestUri?.Query
            .TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .FirstOrDefault(parts =>
                parts.Length == 2 &&
                string.Equals(parts[0], "q", StringComparison.Ordinal));
        if (query is { Length: 2 })
        {
            RequestedQueries.Add(Uri.UnescapeDataString(query[1]));
        }
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """
                <html>
                  <body>
                    <div class="result results_links results_links_deep web-result">
                      <a rel="nofollow" class="result__a"
                         href="//duckduckgo.com/l/?uddg=https%3A%2F%2Fexample.com%2Fcircuit-breaker&amp;rut=test">
                        Circuit breaker &amp; reliability
                      </a>
                      <a class="result__snippet" href="#">
                        A circuit breaker temporarily stops calls after repeated failures.
                      </a>
                    </div>
                  </body>
                </html>
                """,
                Encoding.UTF8,
                "text/html")
        });
    }
}

internal sealed class WebPageMockFetcher : IWebPageContentFetcher
{
    public int FetchCount { get; private set; }

    public Task<WebPageContent?> FetchAsync(
        string url,
        CancellationToken cancellationToken)
    {
        FetchCount++;
        return Task.FromResult<WebPageContent?>(
            new WebPageContent(
                url,
                "Circuit breaker reference page",
                "A circuit breaker stops repeated failures and allows recovery.",
                DateTimeOffset.Parse("2026-11-01T08:00:00+08:00")));
    }
}

internal sealed class UpdateMockHandler : HttpMessageHandler
{
    private readonly byte[] _package = Encoding.UTF8.GetBytes("update-package");

    public string PackageHash => Convert.ToHexString(
        SHA256.HashData(_package)).ToLowerInvariant();

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (request.RequestUri?.AbsolutePath.EndsWith(
                "/redirect.json",
                StringComparison.Ordinal) == true)
        {
            var redirect = new HttpResponseMessage(HttpStatusCode.Found);
            redirect.Headers.Location =
                new Uri("https://mock.local/update.json");
            return Task.FromResult(redirect);
        }
        if (request.RequestUri?.AbsolutePath.EndsWith(
                "/insecure-redirect.json",
                StringComparison.Ordinal) == true)
        {
            var redirect = new HttpResponseMessage(HttpStatusCode.Found);
            redirect.Headers.Location =
                new Uri("http://example.com/update.json");
            return Task.FromResult(redirect);
        }
        if (request.RequestUri?.AbsolutePath.EndsWith(
                "/update.json",
                StringComparison.Ordinal) == true)
        {
            var json = JsonSerializer.Serialize(new
            {
                version = "99.0.0",
                downloadUrl = "https://mock.local/YiDaZi-update.zip",
                sha256 = PackageHash,
                releaseNotes = "Test release"
            });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
        if (request.RequestUri?.AbsolutePath.EndsWith(
                "/YiDaZi-update.zip",
                StringComparison.Ordinal) == true)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(_package)
            });
        }
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}

internal sealed class OversizedUpdateHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (request.RequestUri?.AbsolutePath.EndsWith(
                "/oversize.json",
                StringComparison.Ordinal) == true)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    new string('x', 1024 * 1024 + 1),
                    Encoding.UTF8,
                    "application/json")
            });
        }

        if (request.RequestUri?.AbsolutePath.EndsWith(
                "/oversize.zip",
                StringComparison.Ordinal) == true)
        {
            var content = new ByteArrayContent([]);
            content.Headers.ContentLength = 513L * 1024 * 1024;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = content
            });
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}

internal sealed record CapturedRequest(
    string Uri,
    string AuthorizationHeader,
    string SubscriptionKey,
    string TencentAction,
    string Body);
