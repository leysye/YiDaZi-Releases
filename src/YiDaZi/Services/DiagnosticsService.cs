using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Windows.Globalization;
using Windows.Media.Ocr;
using Windows.Media.SpeechSynthesis;
using YiDaZi.Models;

namespace YiDaZi.Services;

public static class DiagnosticsService
{
    public static string BuildReport(AppServices services)
    {
        var userFacingTaskNames = TextTaskCatalog.UserFacingTasks
            .Select(task => ModelCapabilities.FromMode(task.Mode))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var lines = new List<string>
        {
            "译搭子兼容性诊断",
            $"生成时间：{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}",
            $"应用版本：{Assembly.GetExecutingAssembly().GetName().Version}",
            string.Empty,
            "【系统】",
            $"操作系统：{RuntimeInformation.OSDescription}",
            $"OS 架构：{RuntimeInformation.OSArchitecture}",
            $"进程架构：{RuntimeInformation.ProcessArchitecture}",
            $".NET：{RuntimeInformation.FrameworkDescription}",
            $"管理员权限：{(IsElevated() ? "是" : "否")}",
            $"用户交互桌面：{(Environment.UserInteractive ? "是" : "否")}",
            string.Empty,
            "【显示器】"
        };

        var screens = System.Windows.Forms.Screen.AllScreens;
        lines.Add($"显示器数量：{screens.Length}");
        for (var index = 0; index < screens.Length; index++)
        {
            var screen = screens[index];
            var dpi = GetMonitorDpi(screen);
            lines.Add(
                $"{index + 1}. {screen.DeviceName} " +
                $"{(screen.Primary ? "[主屏]" : string.Empty)} " +
                $"范围 {screen.Bounds.Width}×{screen.Bounds.Height}, " +
                $"工作区 {screen.WorkingArea.Width}×{screen.WorkingArea.Height}, " +
                $"DPI {dpi} ({Math.Round(dpi / 96d * 100)}%)");
        }

        lines.Add(string.Empty);
        lines.Add("【OCR 语言包】");
        try
        {
            var languages = OcrEngine.AvailableRecognizerLanguages;
            if (languages.Count == 0)
            {
                lines.Add("未检测到可用的 Windows OCR 语言包");
            }
            else
            {
                lines.AddRange(languages.Select(language =>
                    $"- {language.DisplayName} ({language.LanguageTag})"));
            }
        }
        catch (Exception exception)
        {
            lines.Add($"读取 OCR 语言包失败：{exception.GetType().Name}");
        }

        lines.Add(string.Empty);
        lines.Add("【语音合成】");
        try
        {
            var voices = SpeechSynthesizer.AllVoices;
            lines.Add($"可用语音数量：{voices.Count}");
            lines.AddRange(voices.Take(12).Select(voice =>
                $"- {voice.DisplayName} ({voice.Language})"));
        }
        catch (Exception exception)
        {
            lines.Add($"读取语音列表失败：{exception.GetType().Name}");
        }

        lines.Add(string.Empty);
        lines.Add("【存储】");
        lines.Add($"主数据目录：{services.Paths.RootDirectory}");
        lines.Add($"数据目录配置：{services.Paths.DataRootSource}");
        lines.Add($"设置文件：{services.Paths.SettingsFile}");
        lines.Add($"历史文件：{services.HistoryStore.CurrentHistoryFile}");
        lines.Add($"每日 Token 用量：{services.TokenUsageStore.UsageFile}");
        lines.Add($"翻译缓存：{Path.Combine(services.Paths.RootDirectory, "translation-cache.json")}");
        lines.Add($"聊天历史：{services.ChatHistoryStore.ChatFile}");
        var cacheStatistics = services.TranslationCache.GetStatistics();
        lines.Add($"翻译缓存：{(services.Settings.Cache.Enabled ? "开启" : "关闭")}，{cacheStatistics.EntryCount:N0} 条，{cacheStatistics.FileBytes:N0} 字节");
        lines.Add($"缓存条数上限：{(services.Settings.Cache.MaximumEntries <= 0 ? "不限制" : services.Settings.Cache.MaximumEntries)}");
        lines.Add($"缓存保留天数：{(services.Settings.Cache.RetentionDays <= 0 ? "永久" : services.Settings.Cache.RetentionDays)}");
        lines.Add($"历史保存：{(services.Settings.History.Enabled ? "开启" : "关闭")}");
        lines.Add($"历史条数上限：{services.Settings.History.MaximumItems}");
        lines.Add($"历史保留天数：{(services.Settings.History.RetentionDays <= 0 ? "永久" : services.Settings.History.RetentionDays)}");
        var chatStatistics = services.ChatHistoryStore.GetStatistics();
        lines.Add($"聊天历史保存：{(services.Settings.ChatHistory.Enabled ? "开启" : "关闭")}");
        lines.Add($"聊天历史会话上限：{(services.Settings.ChatHistory.MaximumConversations <= 0 ? "不限制" : services.Settings.ChatHistory.MaximumConversations)}");
        lines.Add($"聊天历史保留天数：{(services.Settings.ChatHistory.RetentionDays <= 0 ? "永久" : services.Settings.ChatHistory.RetentionDays)}");
        lines.Add($"聊天历史占用：{chatStatistics.ConversationCount:N0} 个会话，{chatStatistics.FileBytes:N0} 字节");

        lines.Add(string.Empty);
        lines.Add("【翻译服务】");
        lines.Add($"当前翻译模型：{ModelDisplayCatalog.GetTranslationModelDisplay(services.Settings)}");
        lines.Add($"文字任务模型：{ModelDisplayCatalog.GetTextTaskModelDisplay(services.Settings)}");
        if (services.Settings.ApiConfiguration.Initialized)
        {
            var configuration = services.Settings.ApiConfiguration;
            lines.Add(
                $"统一路由模式：{(configuration.ExpertMode ? "专家模式" : "简单模式")}");
            lines.Add(
                $"API 服务：{configuration.Services.Count:N0} 个，" +
                $"已配置 {configuration.Services.Count(service => service.IsEnabled && service.IsConfigured):N0} 个");
            lines.Add(
                $"模型：{configuration.Models.Count(model => model.IsEnabled):N0} 个启用，" +
                $"任务路由 {configuration.TaskRoutes.Count(route => userFacingTaskNames.Contains(route.Task)):N0} 条");
        }
        else
        {
            lines.Add($"快速翻译选择（旧配置）：{services.Settings.FastTranslationProvider}");
            lines.Add($"文字任务模式（旧配置）：{services.Settings.TextTaskModelMode}");
            lines.Add($"腾讯云凭据：{(services.Settings.Tencent.HasCredentials ? "已配置" : "未配置")}");
            lines.Add($"微软凭据：{(services.Settings.Microsoft.HasApiKey ? "已配置" : "未配置")}");
            lines.Add($"AI 服务：{(services.Settings.Ai.IsConfigured ? "已配置" : "未配置")}");
            lines.Add($"AI 预设：{services.Settings.Ai.ProviderPreset}");
            lines.Add($"AI 接口协议：{services.Settings.Ai.ApiFormat}");
            lines.Add(
                $"AI 模型：{(string.IsNullOrWhiteSpace(services.Settings.Ai.Model) ? "未配置" : services.Settings.Ai.Model)}");
        }
        lines.Add($"鼠标选区工具：{(services.Settings.SelectionToolbar.Enabled ? "开启" : "关闭")}");
        lines.Add($"自动翻译：{(services.Settings.SelectionToolbar.AutoTranslate ? "开启" : "关闭")}");
        lines.Add($"排除应用数：{(services.Settings.SelectionToolbar.ExcludedProcesses ?? []).Count}");
        var offlinePacks = services.OfflinePackManager.GetInstalledPacks();
        lines.Add($"离线包数量：{offlinePacks.Count}");
        lines.Add($"当前离线词典：{services.Settings.Offline.DictionaryPackId}");
        lines.Add($"离线路由：{services.Settings.Offline.RoutingMode}");
        lines.Add($"本地模型：{(services.Settings.Offline.LocalAi.IsConfigured ? services.Settings.Offline.LocalAi.Model : "未配置")}");
        lines.Add($"本地模型地址：{OllamaRuntimeCatalog.ResolveBaseUrl(services.Settings)}");
        var hyMt2Profile = HyMt2RuntimeCatalog.Resolve(services.Settings);
        lines.Add($"本地预加载模型：{hyMt2Profile.ModelId}");
        lines.Add($"本地预加载地址：{hyMt2Profile.BaseUrl}");
        lines.Add($"本地预加载上下文：{hyMt2Profile.ContextTokens} Token");
        lines.Add($"通用附加提示词：{(string.IsNullOrWhiteSpace(services.Settings.Prompts.GeneralAdditionalPrompt) ? "未配置" : "已配置")}");
        lines.Add($"Hy-MT2 附加要求：{(string.IsNullOrWhiteSpace(services.Settings.Prompts.HyMt2AdditionalPrompt) ? "未配置" : "已配置")}");
        lines.Add($"模型单独附加提示词：{services.Settings.Prompts.ModelAdditionalPrompts.Count:N0} 个");
        lines.Add($"重复翻译缓存命中：{(services.Settings.Cache.UseForRepeatedTranslations ? "开启" : "关闭")}");
        lines.Add($"中键拖动截图：{(services.Settings.Screenshots.MiddleButtonCaptureEnabled ? "开启" : "关闭")}");
        lines.Add($"应用开机自启动：{(services.Settings.ApplicationStartup.Enabled ? "开启" : "关闭")}");
        lines.Add($"随应用启动 Ollama：{(services.Settings.Offline.StartLocalModelWithApp ? "开启" : "关闭")}");
        lines.Add($"随应用预加载本地模型：{(services.Settings.Offline.HyMt2.PreloadWithApp ? "开启" : "关闭")}");
        var userFacingRoutes = services.Settings.ApiConfiguration.TaskRoutes
            .Where(route => userFacingTaskNames.Contains(route.Task))
            .ToList();
        lines.Add($"任务网页参考：关闭 {userFacingRoutes.Count(route => !WebAccessModes.IsEnabled(route.WebAccessMode)):N0} 条，自动 {userFacingRoutes.Count(route => WebAccessModes.Normalize(route.WebAccessMode) == WebAccessModes.Auto):N0} 条，必须 {userFacingRoutes.Count(route => WebAccessModes.Normalize(route.WebAccessMode) == WebAccessModes.Always):N0} 条");
        lines.Add($"非关闭思考强度：{userFacingRoutes.Count(route => ReasoningEfforts.Normalize(route.ReasoningEffort) != ReasoningEfforts.Off):N0} 条");
        lines.Add($"更新清单：{(string.IsNullOrWhiteSpace(services.Settings.Updates.ManifestUrl) ? "未配置" : "已配置")}");
        lines.Add($"启动检查更新：{(services.Settings.Updates.CheckOnStartup ? "开启" : "关闭")}");
        lines.Add($"默认语气：{services.Settings.DefaultTone}");

        var usage = services.TokenUsageStore.GetToday();
        lines.Add($"自动划词每日 Token 上限：{(services.Settings.SelectionToolbar.AutoTranslateDailyTokenLimit <= 0 ? "不限制" : services.Settings.SelectionToolbar.AutoTranslateDailyTokenLimit.ToString("N0"))}");
        lines.Add($"自动划词本机模型计入额度：{(services.Settings.SelectionToolbar.AutoTranslateIncludeLocalModelsInTokenLimit ? "是" : "否")}");
        lines.Add($"今日自动划词：{usage.AutoSelectionTokens:N0} 预计 Token / {usage.AutoSelectionRequests:N0} 次请求");
        lines.Add($"文字工作台每日 Token 上限：{(services.Settings.WorkspaceDailyTokenLimit <= 0 ? "不限制" : services.Settings.WorkspaceDailyTokenLimit.ToString("N0"))}");
        lines.Add($"文字工作台本机模型计入额度：{(services.Settings.WorkspaceIncludeLocalModelsInTokenLimit ? "是" : "否")}");
        lines.Add($"今日文字工作台：{usage.WorkspaceTokens:N0} 预计 Token / {usage.WorkspaceRequests:N0} 次请求");
        lines.Add(string.Empty);
        lines.Add("诊断内容不包含 API 密钥、翻译原文或译文。");
        return string.Join(Environment.NewLine, lines);
    }

    private static bool IsElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    private static uint GetMonitorDpi(System.Windows.Forms.Screen screen)
    {
        var center = new NativePoint
        {
            X = screen.Bounds.Left + screen.Bounds.Width / 2,
            Y = screen.Bounds.Top + screen.Bounds.Height / 2
        };
        var monitor = MonitorFromPoint(center, 2);
        if (monitor == IntPtr.Zero)
        {
            return 96;
        }

        try
        {
            return GetDpiForMonitor(monitor, 0, out var dpiX, out _) == 0
                ? dpiX
                : 96;
        }
        catch (DllNotFoundException)
        {
            return 96;
        }
        catch (EntryPointNotFoundException)
        {
            return 96;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(
        IntPtr monitor,
        int dpiType,
        out uint dpiX,
        out uint dpiY);
}
