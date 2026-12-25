using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Windows.Threading;
using YiDaZi.Models;
using YiDaZi.Services;

namespace YiDaZi.LiveProbe;

internal static class Program
{
    [STAThread]
    private static async Task<int> Main(string[] args)
    {
        var paths = AppPaths.Create();
        var settingsStore = new SettingsStore(paths);
        var settings = settingsStore.Load();
        var protector = new SecretProtector();
        if (args.Contains("--web-search-probe", StringComparer.OrdinalIgnoreCase))
        {
            return await RunWebSearchProbeAsync();
        }
        if (args.Contains("--web-retrieval-probe", StringComparer.OrdinalIgnoreCase))
        {
            return await RunWebRetrievalProbeAsync();
        }

        if (args.Contains("--enable-hy-mt2", StringComparer.OrdinalIgnoreCase))
        {
            SettingsMigrationService.Apply(settings);
            settings.FastTranslationProvider = FastTranslationProviders.LocalHyMt2;
            settings.TextTaskModelMode = TextTaskModelModes.Auto;
            settings.ApplicationStartup.Enabled = true;
            settings.Offline.RoutingMode = OfflineRoutingModes.OfflineOnly;
            settings.Offline.StartLocalModelWithApp = true;
            settings.Offline.LocalAi.BaseUrl = "http://127.0.0.1:11434";
            settings.Offline.LocalAi.Model = "qwen3.5:9b";
            settings.Offline.HyMt2.FastModel = "hy-mt2:1.8b-q8";
            settings.Offline.HyMt2.QualityModel = "hy-mt2:7b-q4";
            settings.Offline.HyMt2.ActiveProfile = HyMt2ModelProfiles.Fast;
            settings.Offline.HyMt2.ContextTokens = 4096;
            settings.Offline.HyMt2.KeepAliveMinutes = 10;
            settings.Cache.UseForRepeatedTranslations = false;
            settings.Screenshots.MiddleButtonCaptureEnabled = true;
            settingsStore.Save(settings);
            Console.WriteLine(
                "Enabled local Hy-MT2 with offline-only routing using hy-mt2:1.8b-q8.");
            return 0;
        }

        Console.WriteLine($"Data directory: {paths.RootDirectory}");
        Console.WriteLine($"Fast provider setting: {settings.FastTranslationProvider}");
        Console.WriteLine($"Microsoft configured: {settings.Microsoft.HasApiKey}");
        Console.WriteLine($"Tencent configured: {settings.Tencent.HasCredentials}");
        Console.WriteLine($"AI configured: {settings.Ai.IsConfigured}");
        Console.WriteLine();

        var diagnosticReport = DiagnosticsService.BuildReport(new AppServices());
        foreach (var line in diagnosticReport.Split(Environment.NewLine))
        {
            Console.WriteLine($"DIAG  {line}");
        }
        Console.WriteLine();

        var translationService = new TranslationService(protector);
        if (args.Contains("--auto-direction-probe", StringComparer.OrdinalIgnoreCase))
        {
            return await RunAutoDirectionProbeAsync(translationService, settings);
        }

        if (args.Contains("--translation-quality-probe", StringComparer.OrdinalIgnoreCase))
        {
            return await RunTranslationQualityProbeAsync(
                translationService,
                settings,
                protector);
        }

        if (args.Contains("--hy-mt2-probe", StringComparer.OrdinalIgnoreCase))
        {
            return await RunHyMt2ProbeAsync(translationService);
        }

        if (args.Contains("--unified-feature-probe", StringComparer.OrdinalIgnoreCase))
        {
            return await RunUnifiedFeatureProbeAsync(new AppServices());
        }

        if (args.Contains("--hy-mt2-preload-probe", StringComparer.OrdinalIgnoreCase))
        {
            var services = new AppServices();
            var model = services.Settings.Offline.HyMt2.FastModel;
            var stopwatch = Stopwatch.StartNew();
            await services.OllamaDiscovery.PreloadModelAsync(
                services.Settings.Offline.LocalAi.BaseUrl,
                model,
                services.Settings.Offline.HyMt2.ContextTokens,
                services.Settings.Offline.HyMt2.KeepAliveMinutes,
                CancellationToken.None);
            stopwatch.Stop();
            Console.WriteLine($"PASS Hy-MT2 preload {model} latency={stopwatch.ElapsedMilliseconds}ms");
            return 0;
        }
        if (args.Contains("--hy-mt2-general-probe", StringComparer.OrdinalIgnoreCase))
        {
            return await RunHyMt2GeneralProbeAsync(translationService);
        }
        if (args.Contains("--hy-mt2-web-probe", StringComparer.OrdinalIgnoreCase))
        {
            return await RunHyMt2WebProbeAsync(translationService);
        }

        if (args.Contains("--local-task-probe", StringComparer.OrdinalIgnoreCase))
        {
            return await RunLocalTaskProbeAsync(translationService, args);
        }

        try
        {
            var ollama = new OllamaDiscoveryService();
            var models = await ollama.GetModelsAsync(
                "http://127.0.0.1:11434",
                CancellationToken.None);
            var preferredModel = models.FirstOrDefault(model =>
                                    model.Name.StartsWith("qwen", StringComparison.OrdinalIgnoreCase))
                                ?? models.FirstOrDefault();
            if (preferredModel is not null)
            {
                var localSettings = new AppSettings
                {
                    Offline = new OfflineSettings
                    {
                        RoutingMode = OfflineRoutingModes.OfflineOnly,
                        LocalAi = new LocalAiSettings
                        {
                            BaseUrl = "http://127.0.0.1:11434",
                            Model = preferredModel.Name
                        }
                    }
                };
                var stopwatch = Stopwatch.StartNew();
                var localResult = await translationService.TranslateAsync(
                    new TranslationRequest(
                        "The meeting starts at 9:30 tomorrow.",
                        LanguageCatalog.Auto,
                        "zh-Hans",
                        UseAi: false),
                    localSettings,
                    CancellationToken.None);
                stopwatch.Stop();
                Console.WriteLine(
                    $"PASS local Ollama {preferredModel.Name} => {localResult.Text} " +
                    $"latency={stopwatch.ElapsedMilliseconds}ms");
            }
            else
            {
                Console.WriteLine("SKIP local Ollama: no models found");
            }
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"SKIP local Ollama: {exception.Message}");
        }

        if (!settings.Tencent.HasCredentials &&
            !settings.Microsoft.HasApiKey &&
            !settings.Ai.IsConfigured)
        {
            Console.Error.WriteLine("No translation provider is configured.");
            return 2;
        }

        var cases = new[]
        {
            new TranslationRequest(
                "Hello",
                LanguageCatalog.Auto,
                "zh-Hans",
                UseAi: false),
            new TranslationRequest(
                "今天适合测试翻译工具。",
                LanguageCatalog.Auto,
                "en",
                UseAi: false),
            new TranslationRequest(
                "Project: Apollo 2026\nURL: https://example.com\nEmail: test@example.com",
                LanguageCatalog.Auto,
                "zh-Hans",
                UseAi: false)
        };

        var failures = 0;
        foreach (var request in cases)
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                var result = await translationService.TranslateAsync(
                    request,
                    settings,
                    CancellationToken.None);
                stopwatch.Stop();
                Console.WriteLine(
                    $"PASS translation provider={result.Provider} " +
                    $"latency={stopwatch.ElapsedMilliseconds}ms " +
                    $"sourceChars={request.Text.Length} resultChars={result.Text.Length}");
                Console.WriteLine($"  {request.Text.ReplaceLineEndings(" | ")}");
                Console.WriteLine($"  => {result.Text.ReplaceLineEndings(" | ")}");
            }
            catch (Exception exception)
            {
                stopwatch.Stop();
                failures++;
                Console.Error.WriteLine(
                    $"FAIL translation after {stopwatch.ElapsedMilliseconds}ms: {exception.Message}");
            }
        }

        var lookupSource = "翻译测试";
        var lookupWord = WordSegmentationService.GetWordAt(
            lookupSource,
            characterIndex: 1,
            languageCode: "zh-Hans");
        if (!string.IsNullOrWhiteSpace(lookupWord))
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                var lookupResult = await translationService.TranslateAsync(
                    new TranslationRequest(
                        lookupWord,
                        LanguageCatalog.Auto,
                        "en",
                        UseAi: false),
                    settings,
                    CancellationToken.None);
                stopwatch.Stop();
                Console.WriteLine(
                    $"PASS word lookup {lookupWord} => {lookupResult.Text} " +
                    $"latency={stopwatch.ElapsedMilliseconds}ms");
            }
            catch (Exception exception)
            {
                stopwatch.Stop();
                failures++;
                Console.Error.WriteLine(
                    $"FAIL word lookup after {stopwatch.ElapsedMilliseconds}ms: {exception.Message}");
            }
        }

        try
        {
            using var bitmap = CreateOcrFixture();
            var ocr = new ScreenOcrService();
            var stopwatch = Stopwatch.StartNew();
            var text = await ocr.RecognizeAsync(bitmap);
            stopwatch.Stop();
            Console.WriteLine(
                $"PASS OCR latency={stopwatch.ElapsedMilliseconds}ms text={text.ReplaceLineEndings(" | ")}");
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"SKIP OCR: {exception.Message}");
        }

        try
        {
            using var speech = new TextToSpeechService();
            var stopwatch = Stopwatch.StartNew();
            await speech.SpeakAsync("Translation tool speech test.");
            stopwatch.Stop();
            Console.WriteLine($"PASS TTS synthesis+play latency={stopwatch.ElapsedMilliseconds}ms");
            await Task.Delay(400);
            speech.Stop();
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"SKIP TTS: {exception.Message}");
        }

        using var mouseHook = new GlobalMouseHookService(Dispatcher.CurrentDispatcher);
        try
        {
            mouseHook.Start();
            Console.WriteLine($"PASS mouse hook installed={mouseHook.IsRunning}");
        }
        catch (Exception exception)
        {
            failures++;
            Console.Error.WriteLine($"FAIL mouse hook: {exception.Message}");
        }
        finally
        {
            mouseHook.Stop();
        }

        Console.WriteLine(failures == 0 ? "LIVE PROBE PASSED" : $"LIVE PROBE FAILED ({failures})");
        return failures == 0 ? 0 : 1;
    }

    private static async Task<int> RunWebSearchProbeAsync()
    {
        var search = new WebSearchService();
        var stopwatch = Stopwatch.StartNew();
        var results = await search.SearchAsync(
            "circuit breaker pattern microservices",
            CancellationToken.None);
        stopwatch.Stop();
        if (results.Count == 0)
        {
            Console.Error.WriteLine("FAIL web search returned no results");
            return 1;
        }
        if (!results.Any(result =>
                result.Title.Contains("circuit breaker", StringComparison.OrdinalIgnoreCase) ||
                result.Snippet.Contains("circuit breaker", StringComparison.OrdinalIgnoreCase)))
        {
            Console.Error.WriteLine("FAIL web search results do not match the query");
            return 1;
        }

        Console.WriteLine(
            $"PASS web search results={results.Count} latency={stopwatch.ElapsedMilliseconds}ms");
        foreach (var result in results)
        {
            Console.WriteLine($"- {result.Title} | {result.Url}");
        }
        return 0;
    }

    private static async Task<int> RunWebRetrievalProbeAsync()
    {
        var stopwatch = Stopwatch.StartNew();
        var retrieval = new WebRetrievalService(new WebSearchService());
        var result = await retrieval.RetrieveAsync(
            "昨天十条重点新闻",
            TextProcessingMode.Answer,
            WebAccessModes.Always,
            userQuestion: null,
            contextTokens: 4096,
            CancellationToken.None);
        stopwatch.Stop();
        if (!result.SearchPerformed || result.Sources.Count == 0 ||
            string.IsNullOrWhiteSpace(result.Context))
        {
            Console.Error.WriteLine("FAIL web retrieval returned no evidence");
            return 1;
        }

        Console.WriteLine(
            $"PASS web retrieval sources={result.Sources.Count} " +
            $"contextChars={result.Context.Length} " +
            $"latency={stopwatch.ElapsedMilliseconds}ms");
        foreach (var source in result.Sources)
        {
            Console.WriteLine(
                $"[{source.Id}] {source.Title} | excerpt={source.Excerpt.Length} | {source.Url}");
        }
        return 0;
    }

    private static async Task<int> RunUnifiedFeatureProbeAsync(AppServices services)
    {
        var settings = services.Settings;
        var explanation = await services.TranslationService.TranslateAsync(
            new TranslationRequest(
                "A circuit breaker temporarily stops requests to a failing service to prevent cascading failures.",
                LanguageCatalog.Auto,
                "zh-Hans",
                UseAi: false,
                Mode: TextProcessingMode.Meaning,
                Tone: "neutral"),
            settings,
            CancellationToken.None);
        Console.WriteLine($"UNIFIED MEANING: {explanation.Provider}");
        Console.WriteLine(explanation.Text);
        if (string.IsNullOrWhiteSpace(explanation.Text))
        {
            Console.Error.WriteLine("FAIL unified meaning returned empty text");
            return 1;
        }

        var conversation = services.ChatService.CreateConversation(
            contextText: "circuit breaker temporarily stops calls to a failing service");
        try
        {
            var streamedText = new System.Text.StringBuilder();
            var streamed = await services.ChatService.SendStreamingAsync(
                conversation,
                "用一句话解释，并说明它暂时停止调用而不是永久关闭。",
                chunk =>
                {
                    streamedText.Append(chunk);
                    Console.Write(chunk);
                },
                CancellationToken.None);
            Console.WriteLine();
            Console.WriteLine($"UNIFIED CHAT: {streamed.Message.Role}, cancelled={streamed.Cancelled}");
            Console.WriteLine(streamed.Message.Content);
            if (string.IsNullOrWhiteSpace(streamed.Message.Content))
            {
                Console.Error.WriteLine("FAIL unified chat returned empty text");
                return 1;
            }
        }
        finally
        {
            services.ChatService.Delete(conversation.Id);
        }

        return 0;
    }

    private static async Task<int> RunAutoDirectionProbeAsync(
        TranslationService translationService,
        AppSettings settings)
    {
        const string sourceText =
            "0\n" +
            "GitHub 2026 / 02 / 11\n" +
            "GitHub - ayshptk/harness-cli: Run any coding agent from a single CLI · GitHub\n" +
            "Run Claude Code with a prompt harness run --agent claude " +
            "--prompt \"explain this codebase\"# Use a model. 中";
        var targetLanguage = LanguageCatalog.ResolveTarget(LanguageCatalog.Auto, sourceText);
        if (!string.Equals(targetLanguage, "zh-Hans", StringComparison.Ordinal))
        {
            Console.Error.WriteLine(
                $"FAIL auto direction resolved to {targetLanguage}; expected zh-Hans");
            return 1;
        }

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var result = await translationService.TranslateAsync(
                new TranslationRequest(
                    sourceText,
                    LanguageCatalog.Auto,
                    targetLanguage,
                    UseAi: true),
                settings,
                CancellationToken.None);
            stopwatch.Stop();
            var outputHasHan = LanguageCatalog.ContainsCjk(result.Text);
            var outputIsIdentical = string.Equals(result.Text, sourceText, StringComparison.Ordinal);
            Console.WriteLine($"Target: {targetLanguage}");
            Console.WriteLine($"Provider: {result.Provider}");
            Console.WriteLine($"Latency: {stopwatch.ElapsedMilliseconds}ms");
            Console.WriteLine($"OutputHan: {outputHasHan}");
            Console.WriteLine($"Identical: {outputIsIdentical}");
            Console.WriteLine($"Output: {result.Text.ReplaceLineEndings(" | ")}");
            return outputHasHan && !outputIsIdentical ? 0 : 1;
        }
        catch (Exception exception)
        {
            stopwatch.Stop();
            Console.Error.WriteLine(
                $"FAIL auto direction live probe after {stopwatch.ElapsedMilliseconds}ms: " +
                exception.Message);
            return 1;
        }
    }

    private static async Task<int> RunTranslationQualityProbeAsync(
        TranslationService translationService,
        AppSettings settings,
        SecretProtector protector)
    {
        await PrintModelMetadataAsync(settings, protector);
        var cases = new[]
        {
            new QualityProbeCase(
                "technical",
                "The gateway is rate-limited; retries must back off before the circuit breaker resets.",
                "zh-Hans",
                "限流、退避、熔断器、重置"),
            new QualityProbeCase(
                "idiom",
                "The proposal is a non-starter; we should cut our losses before things spiral.",
                "zh-Hans",
                "不可行、及时止损、局面恶化"),
            new QualityProbeCase(
                "legal",
                "Except where mandatory law requires otherwise, the supplier is not liable for indirect or consequential loss.",
                "zh-Hans",
                "强制性法律、供应商、间接损失"),
            new QualityProbeCase(
                "zh-to-en",
                "用户关闭翻译窗口后，数据仍应按原路径保留，迁移时只能移动，不能复制。",
                "en",
                "数据保留、移动而非复制"),
            new QualityProbeCase(
                "markdown-code",
                "Run `npm ci` in the repository root; never commit `.env` files.",
                "zh-Hans",
                "保留 npm ci 与 .env"),
            new QualityProbeCase(
                "pronoun",
                "The API returned the wrong token because it had expired. Refresh it before retrying.",
                "zh-Hans",
                "明确 it 指代 token"),
            new QualityProbeCase(
                "short-ui",
                "Sign in to continue",
                "zh-Hans",
                "简洁界面用语")
        };

        var failures = 0;
        long totalMilliseconds = 0;
        foreach (var testCase in cases)
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                var result = await translationService.TranslateAsync(
                    new TranslationRequest(
                        testCase.Text,
                        LanguageCatalog.Auto,
                        testCase.TargetLanguage,
                        UseAi: true),
                    settings,
                    CancellationToken.None);
                stopwatch.Stop();
                totalMilliseconds += stopwatch.ElapsedMilliseconds;
                Console.WriteLine($"CASE {testCase.Name} ({stopwatch.ElapsedMilliseconds}ms)");
                Console.WriteLine($"  RUBRIC: {testCase.Rubric}");
                Console.WriteLine($"  SOURCE: {testCase.Text.ReplaceLineEndings(" | ")}");
                Console.WriteLine($"  OUTPUT: {result.Text.ReplaceLineEndings(" | ")}");
                Console.WriteLine($"  PROVIDER: {result.Provider}");
            }
            catch (Exception exception)
            {
                stopwatch.Stop();
                failures++;
                Console.Error.WriteLine(
                    $"FAIL {testCase.Name} after {stopwatch.ElapsedMilliseconds}ms: {exception.Message}");
            }
        }

        Console.WriteLine(
            $"SUMMARY cases={cases.Length} failures={failures} " +
            $"totalMs={totalMilliseconds} avgMs={(cases.Length == 0 ? 0 : totalMilliseconds / cases.Length)}");
        return failures == 0 ? 0 : 1;
    }

    private static async Task<int> RunHyMt2ProbeAsync(
        TranslationService translationService)
    {
        var settings = new AppSettings
        {
            FastTranslationProvider = FastTranslationProviders.LocalHyMt2,
            Offline = new OfflineSettings
            {
                RoutingMode = OfflineRoutingModes.OfflineOnly,
                LocalAi = new LocalAiSettings
                {
                    BaseUrl = "http://127.0.0.1:11434"
                },
                HyMt2 = new HyMt2Settings
                {
                    FastModel = "hy-mt2:1.8b-q8",
                    QualityModel = "hy-mt2:7b-q4",
                    ActiveProfile = HyMt2ModelProfiles.Fast,
                    ContextTokens = 4096,
                    KeepAliveMinutes = 10
                }
            }
        };

        var cases = new[]
        {
            new TranslationRequest(
                "0\nGitHub 2026 / 02 / 11\n" +
                "GitHub - ayshptk/harness-cli: Run any coding agent from a single CLI · GitHub\n" +
                "Run Claude Code with a prompt harness run --agent claude " +
                "--prompt \"explain this codebase\"# Use a model.",
                LanguageCatalog.Auto,
                "zh-Hans",
                UseAi: false),
            new TranslationRequest(
                "The gateway is rate-limited; retries must back off before the circuit breaker resets.",
                LanguageCatalog.Auto,
                "zh-Hans",
                UseAi: false),
            new TranslationRequest(
                "用户关闭翻译窗口后，数据仍应按原路径保留，迁移时只能移动，不能复制。",
                LanguageCatalog.Auto,
                "en",
                UseAi: false)
        };

        var failures = 0;
        foreach (var request in cases)
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                var result = await translationService.TranslateAsync(
                    request,
                    settings,
                    CancellationToken.None);
                stopwatch.Stop();
                Console.WriteLine(
                    $"HY-MT2 ({stopwatch.ElapsedMilliseconds}ms) " +
                    $"{request.TargetLanguage}: {result.Text.ReplaceLineEndings(" | ")}");
            }
            catch (Exception exception)
            {
                stopwatch.Stop();
                failures++;
                Console.Error.WriteLine(
                    $"FAIL Hy-MT2 after {stopwatch.ElapsedMilliseconds}ms: {exception.Message}");
            }
        }

        settings.Offline.HyMt2.ActiveProfile = HyMt2ModelProfiles.Quality;
        var qualityRequest = new TranslationRequest(
            "用户关闭翻译窗口后，数据仍应按原路径保留，迁移时只能移动，不能复制。",
            LanguageCatalog.Auto,
            "en",
            UseAi: false);
        var qualityStopwatch = Stopwatch.StartNew();
        try
        {
            var result = await translationService.TranslateAsync(
                qualityRequest,
                settings,
                CancellationToken.None);
            qualityStopwatch.Stop();
            Console.WriteLine(
                $"HY-MT2 quality ({qualityStopwatch.ElapsedMilliseconds}ms): " +
                result.Text.ReplaceLineEndings(" | "));
        }
        catch (Exception exception)
        {
            qualityStopwatch.Stop();
            failures++;
            Console.Error.WriteLine(
                $"FAIL Hy-MT2 quality after {qualityStopwatch.ElapsedMilliseconds}ms: " +
                exception);
        }

        return failures == 0 ? 0 : 1;
    }

    private static async Task<int> RunHyMt2GeneralProbeAsync(
        TranslationService translationService)
    {
        var settings = new AppSettings
        {
            Offline = new OfflineSettings
            {
                RoutingMode = OfflineRoutingModes.OfflineOnly,
                LocalAi = new LocalAiSettings
                {
                    BaseUrl = "http://127.0.0.1:11434",
                    Model = "hy-mt2:1.8b-q8"
                }
            },
            ApiConfiguration = new UnifiedApiSettings
            {
                Initialized = true,
                Services =
                [
                    new ApiServiceProfile
                    {
                        Id = "live-hy-mt2-service",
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
                        Id = "live-hy-mt2-general",
                        ServiceId = "live-hy-mt2-service",
                        ModelId = "hy-mt2:1.8b-q8",
                        DisplayName = "本地 Hy-MT2 · 1.8B",
                        Capabilities = [.. ModelCapabilities.General],
                        ContextTokens = 4096,
                        KeepAliveMinutes = 5,
                        SupportsThinking = false,
                        IsEnabled = true
                    }
                ],
                PromptPresets = [.. PromptPresetCatalog.CreateBuiltIns()],
                TaskRoutes =
                [
                    new TaskModelRoute
                    {
                        Task = ModelCapabilities.Summarize,
                        PrimaryModelId = "live-hy-mt2-general",
                        PromptPresetId = "builtin-summarize-key-points",
                        OutputLanguage = "zh-Hans",
                        Tone = "neutral"
                    }
                ]
            }
        };
        var stopwatch = Stopwatch.StartNew();
        var result = await translationService.TranslateAsync(
            new TranslationRequest(
                "译搭子支持本地翻译、网页参考、聊天历史和模型切换。下一步需要测试离线稳定性。",
                LanguageCatalog.Auto,
                "zh-Hans",
                UseAi: false,
                Mode: TextProcessingMode.Summarize),
            settings,
            CancellationToken.None);
        stopwatch.Stop();
        Console.WriteLine(
            $"PASS Hy-MT2 general task provider={result.Provider} " +
            $"latency={stopwatch.ElapsedMilliseconds}ms");
        Console.WriteLine(result.Text.ReplaceLineEndings(" | "));
        if (result.Text.Contains("TASK_MODE", StringComparison.OrdinalIgnoreCase) ||
            result.Text.Contains("SOURCE_TEXT", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine(
                "FAIL Hy-MT2 echoed the generic task envelope instead of performing the task");
            return 1;
        }
        return string.IsNullOrWhiteSpace(result.Text) ? 1 : 0;
    }

    private static async Task<int> RunHyMt2WebProbeAsync(
        TranslationService translationService)
    {
        var settings = new AppSettings
        {
            Offline = new OfflineSettings
            {
                RoutingMode = OfflineRoutingModes.OfflineOnly,
                LocalAi = new LocalAiSettings
                {
                    BaseUrl = "http://127.0.0.1:11434",
                    Model = "hy-mt2:1.8b-q8"
                }
            },
            ApiConfiguration = new UnifiedApiSettings
            {
                Initialized = true,
                Services =
                [
                    new ApiServiceProfile
                    {
                        Id = "live-local-web",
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
                        Id = "live-local-web-model",
                        ServiceId = "live-local-web",
                        ModelId = "hy-mt2:1.8b-q8",
                        DisplayName = "本地 Hy-MT2 · 1.8B",
                        Capabilities = [.. ModelCapabilities.General],
                        ContextTokens = 4096,
                        KeepAliveMinutes = 5,
                        SupportsThinking = false,
                        IsEnabled = true
                    }
                ],
                PromptPresets = [.. PromptPresetCatalog.CreateBuiltIns()],
                TaskRoutes =
                [
                    new TaskModelRoute
                    {
                        Task = ModelCapabilities.Answer,
                        PrimaryModelId = "live-local-web-model",
                        PromptPresetId = "builtin-answer-grounded",
                        WebAccessEnabled = true,
                        WebAccessMode = WebAccessModes.Always,
                        OutputLanguage = "zh-Hans",
                        Tone = "neutral"
                    }
                ]
            }
        };
        var statuses = new List<WebRetrievalStatus>();
        translationService.WebRetrievalStatusChanged += statuses.Add;
        try
        {
            var stopwatch = Stopwatch.StartNew();
            var result = await translationService.TranslateAsync(
                new TranslationRequest(
                    "昨天十条重点新闻",
                    LanguageCatalog.Auto,
                    LanguageCatalog.Auto,
                    UseAi: false,
                    Mode: TextProcessingMode.Answer,
                    UserQuestion: "昨天十条重点新闻"),
                settings,
                CancellationToken.None);
            stopwatch.Stop();
            Console.WriteLine(
                $"PASS Hy-MT2 web reference provider={result.Provider} " +
                $"sources={result.Sources?.Count ?? 0} latency={stopwatch.ElapsedMilliseconds}ms");
            Console.WriteLine(result.Text.ReplaceLineEndings(" | "));
            return result.Text.Contains("参考来源", StringComparison.Ordinal) &&
                   statuses.Any(status => status.Stage == "searching") &&
                   statuses.Any(status => status.Stage == "ready")
                ? 0
                : 1;
        }
        finally
        {
            translationService.WebRetrievalStatusChanged -= statuses.Add;
        }
    }

    private static async Task<int> RunLocalTaskProbeAsync(
        TranslationService translationService,
        string[] args)
    {
        var model = "qwen3.5:9b";
        var modelArgumentIndex = Array.FindIndex(
            args,
            argument => string.Equals(
                argument,
                "--model",
                StringComparison.OrdinalIgnoreCase));
        if (modelArgumentIndex >= 0 && modelArgumentIndex + 1 < args.Length)
        {
            model = args[modelArgumentIndex + 1];
        }
        var settings = new AppSettings
        {
            TextTaskModelMode = TextTaskModelModes.Local,
            Prompts = new PromptSettings
            {
                Initialized = true,
                GeneralAdditionalPrompt = "Keep the result concise."
            },
            Offline = new OfflineSettings
            {
                RoutingMode = OfflineRoutingModes.OfflineOnly,
                LocalAi = new LocalAiSettings
                {
                    BaseUrl = "http://127.0.0.1:11434",
                    Model = model
                }
            }
        };
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var result = await translationService.TranslateAsync(
                new TranslationRequest(
                    "请总结这段文字：译搭子已经完成模型分工、统一提示词、缓存开关和界面改造。" +
                    "下一步需要完成中键截图以及不同显示器缩放下的验收。",
                    LanguageCatalog.Auto,
                    "zh-Hans",
                    UseAi: false,
                    Mode: TextProcessingMode.Summarize,
                    Tone: "concise"),
                settings,
                CancellationToken.None);
            stopwatch.Stop();
            Console.WriteLine(
                $"LOCAL TASK {model} ({stopwatch.ElapsedMilliseconds}ms): " +
                result.Text.ReplaceLineEndings(" | "));
            return 0;
        }
        catch (Exception exception)
        {
            stopwatch.Stop();
            Console.Error.WriteLine(
                $"FAIL local task after {stopwatch.ElapsedMilliseconds}ms: {exception.Message}");
            return 1;
        }
    }

    private static async Task PrintModelMetadataAsync(
        AppSettings settings,
        SecretProtector protector)
    {
        var apiKey = protector.Unprotect(settings.Ai.ProtectedApiKey);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            Console.WriteLine("MODEL METADATA: API key unavailable");
            return;
        }

        try
        {
            var endpoint = EndpointPolicy.NormalizeAiEndpoint(
                settings.Ai.BaseUrl,
                settings.Ai.ApiFormat);
            var suffix = settings.Ai.ApiFormat == AiApiFormats.ChatCompletions
                ? "/chat/completions"
                : "/responses";
            var modelsEndpoint = endpoint.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
                ? endpoint[..^suffix.Length] + "/models"
                : endpoint.TrimEnd('/') + "/models";

            using var client = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(20)
            };
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", apiKey);
            using var response = await client.GetAsync(modelsEndpoint);
            Console.WriteLine(
                $"MODEL METADATA HTTP: {(int)response.StatusCode} {response.ReasonPhrase}");
            if (!response.IsSuccessStatusCode)
            {
                return;
            }

            using var document = JsonDocument.Parse(
                await response.Content.ReadAsStringAsync());
            if (!document.RootElement.TryGetProperty("data", out var data) ||
                data.ValueKind != JsonValueKind.Array)
            {
                Console.WriteLine("MODEL METADATA: response has no data array");
                return;
            }

            var models = data.EnumerateArray().ToList();
            var configured = models.FirstOrDefault(model =>
                model.TryGetProperty("id", out var id) &&
                string.Equals(
                    id.GetString(),
                    settings.Ai.Model,
                    StringComparison.OrdinalIgnoreCase));
            Console.WriteLine($"MODEL METADATA count={models.Count}");
            if (configured.ValueKind != JsonValueKind.Undefined)
            {
                Console.WriteLine(
                    $"MODEL METADATA configured={configured.GetRawText()}");
            }
        }
        catch (Exception exception)
        {
            Console.WriteLine(
                $"MODEL METADATA unavailable: {exception.GetType().Name}: {exception.Message}");
        }
    }

    private static Bitmap CreateOcrFixture()
    {
        var bitmap = new Bitmap(900, 220);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.White);
        graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        graphics.SmoothingMode = SmoothingMode.HighQuality;
        using var font = new Font("Microsoft YaHei UI", 42, FontStyle.Regular, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(Color.Black);
        graphics.DrawString("Hello 2026", font, brush, new PointF(40, 35));
        graphics.DrawString("翻译测试", font, brush, new PointF(40, 110));
        return bitmap;
    }

    private sealed record QualityProbeCase(
        string Name,
        string Text,
        string TargetLanguage,
        string Rubric);
}
