using System.Globalization;
using YiDaZi.Models;

namespace YiDaZi.Services;

public static class ModelDisplayCatalog
{
    public static string GetFriendlyModelName(string? modelId, bool isCloud = false)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            return "未配置";
        }

        var normalized = modelId.Trim();
        var lower = normalized.ToLowerInvariant();
        var friendly = lower switch
        {
            "hy-mt2:1.8b" or "hy-mt2:1.8b-q8" => "Hy-MT2 · 1.8B",
            "hy-mt2:7b" or "hy-mt2:7b-q4" => "Hy-MT2 · 7B",
            "qwen3.5:9b" => "Qwen3.5 9B",
            "glm4:9b" => "GLM4 9B",
            _ => PrettifyModelId(normalized)
        };
        return isCloud ? $"云端 {friendly}" : $"本地 {friendly}";
    }

    public static string GetTranslationModelDisplay(AppSettings settings)
    {
        var unifiedRoute = UnifiedModelRouteResolver.Resolve(
            settings,
            TextProcessingMode.Translate);
        if (unifiedRoute is not null)
        {
            return unifiedRoute.Model.DisplayName;
        }

        return settings.FastTranslationProvider switch
        {
            FastTranslationProviders.Auto => GetAutomaticTranslationModelDisplay(settings),
            FastTranslationProviders.LocalHyMt2 =>
                GetFriendlyModelName(settings.Offline.HyMt2.ResolveModel()),
            FastTranslationProviders.LocalGeneral =>
                GetFriendlyModelName(settings.Offline.LocalAi.Model),
            FastTranslationProviders.Ai =>
                GetFriendlyModelName(settings.Ai.Model, isCloud: true),
            FastTranslationProviders.Tencent => "腾讯云机器翻译 TMT",
            FastTranslationProviders.Microsoft => "微软 Translator",
            _ => "未配置"
        };
    }

    public static string GetTranslationModelTooltip(AppSettings settings)
    {
        return settings.FastTranslationProvider switch
        {
            FastTranslationProviders.LocalHyMt2 =>
                $"模型 ID：{settings.Offline.HyMt2.ResolveModel()}",
            FastTranslationProviders.LocalGeneral =>
                $"Ollama 模型 ID：{settings.Offline.LocalAi.Model}",
            FastTranslationProviders.Ai =>
                $"模型 ID：{settings.Ai.Model}",
            FastTranslationProviders.Auto =>
                $"自动选择：{GetAutomaticTranslationModelDisplay(settings)}",
            _ => "当前翻译服务不含本地模型 ID"
        };
    }

    public static string GetLocalTextModelDisplay(AppSettings settings)
    {
        return GetFriendlyModelName(settings.Offline.LocalAi.Model);
    }

    public static string GetCloudTextModelDisplay(AppSettings settings)
    {
        return string.IsNullOrWhiteSpace(settings.Ai.Model)
            ? "未配置"
            : settings.Ai.Model.Trim();
    }

    public static string GetTextTaskModelDisplay(AppSettings settings)
    {
        var unifiedRoute = UnifiedModelRouteResolver.Resolve(
            settings,
            TextProcessingMode.Explain);
        if (unifiedRoute is not null)
        {
            return unifiedRoute.Model.DisplayName;
        }

        return settings.TextTaskModelMode switch
        {
            TextTaskModelModes.Disabled => "已停用",
            TextTaskModelModes.Local => GetLocalTextModelDisplay(settings),
            TextTaskModelModes.Cloud => IsCloudTextModelAvailable(settings)
                ? GetCloudTextModelDisplay(settings)
                : $"{GetCloudTextModelDisplay(settings)}（已禁用）",
            _ when settings.Offline.RoutingMode == OfflineRoutingModes.OfflineOnly =>
                IsLocalTextModelAvailable(settings)
                    ? GetLocalTextModelDisplay(settings)
                    : "本地文字模型未配置",
            _ when IsCloudTextModelAvailable(settings) =>
                GetCloudTextModelDisplay(settings),
            _ when IsLocalTextModelAvailable(settings) =>
                GetLocalTextModelDisplay(settings),
            _ => "未配置"
        };
    }

    public static string GetTaskModelDisplay(
        AppSettings settings,
        TextProcessingMode mode)
    {
        var unifiedRoute = UnifiedModelRouteResolver.Resolve(settings, mode);
        return unifiedRoute?.Model.DisplayName ??
               (mode == TextProcessingMode.Translate
                   ? GetTranslationModelDisplay(settings)
                   : GetTextTaskModelDisplay(settings));
    }

    public static bool IsCloudTextModelAvailable(AppSettings settings)
    {
        return settings.Ai.IsConfigured &&
               settings.Offline.RoutingMode != OfflineRoutingModes.OfflineOnly;
    }

    public static bool IsLocalTextModelAvailable(AppSettings settings)
    {
        return settings.Offline.LocalAi.IsConfigured;
    }

    public static bool IsTextTaskAvailable(AppSettings settings)
    {
        if (settings.ApiConfiguration.Initialized)
        {
            var route = UnifiedModelRouteResolver.Resolve(
                settings,
                TextProcessingMode.Explain);
            return route is not null && route.Service.IsConfigured;
        }

        return settings.TextTaskModelMode switch
        {
            TextTaskModelModes.Disabled => false,
            TextTaskModelModes.Local => IsLocalTextModelAvailable(settings),
            TextTaskModelModes.Cloud => IsCloudTextModelAvailable(settings),
            _ => IsCloudTextModelAvailable(settings) || IsLocalTextModelAvailable(settings)
        };
    }

    public static bool IsTranslationModelAvailable(AppSettings settings)
    {
        if (settings.ApiConfiguration.Initialized)
        {
            var route = UnifiedModelRouteResolver.Resolve(
                settings,
                TextProcessingMode.Translate);
            return route is not null && route.Service.IsConfigured;
        }

        var offlineOnly = settings.Offline.RoutingMode == OfflineRoutingModes.OfflineOnly;
        return settings.FastTranslationProvider switch
        {
            FastTranslationProviders.LocalHyMt2 =>
                settings.Offline.HyMt2.IsConfigured(settings.Offline.LocalAi.BaseUrl),
            FastTranslationProviders.LocalGeneral =>
                settings.Offline.LocalAi.IsConfigured,
            FastTranslationProviders.Ai =>
                !offlineOnly && settings.Ai.IsConfigured,
            FastTranslationProviders.Tencent =>
                !offlineOnly && settings.Tencent.HasCredentials,
            FastTranslationProviders.Microsoft =>
                !offlineOnly && settings.Microsoft.HasApiKey,
            _ => (!offlineOnly && settings.Ai.IsConfigured) ||
                 settings.Offline.LocalAi.IsConfigured ||
                 settings.Offline.HyMt2.IsConfigured(settings.Offline.LocalAi.BaseUrl)
        };
    }

    public static bool ShouldUseLocalTextModel(AppSettings settings)
    {
        if (settings.ApiConfiguration.Initialized)
        {
            var route = UnifiedModelRouteResolver.Resolve(
                settings,
                TextProcessingMode.Explain);
            return route?.Service.Kind == ApiServiceKinds.Ollama;
        }

        return settings.TextTaskModelMode switch
        {
            TextTaskModelModes.Local => true,
            TextTaskModelModes.Cloud => false,
            TextTaskModelModes.Disabled => false,
            _ => settings.Offline.RoutingMode == OfflineRoutingModes.OfflineOnly ||
                 !IsCloudTextModelAvailable(settings)
        };
    }

    public static bool IsFreeCloudModel(AppSettings settings)
    {
        return settings.Ai.IsConfigured &&
               string.Equals(
                   settings.Ai.ProviderPreset,
                   AiProviderPresets.Glm,
                   StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsLocalTranslationModel(AppSettings settings)
    {
        return settings.FastTranslationProvider is
            FastTranslationProviders.LocalHyMt2 or
            FastTranslationProviders.LocalGeneral;
    }

    public static bool IsLocalRoute(ResolvedModelRoute? route)
    {
        return route?.Service.Kind == ApiServiceKinds.Ollama;
    }

    public static bool ShouldUseTranslationCache(
        AppSettings settings,
        TextProcessingMode mode)
    {
        return settings.Cache.UseForRepeatedTranslations &&
               ShouldWriteTranslationCache(settings, mode);
    }

    public static bool ShouldWriteTranslationCache(
        AppSettings settings,
        TextProcessingMode mode)
    {
        if (!settings.Cache.Enabled)
        {
            return false;
        }

        if (settings.ApiConfiguration.Initialized)
        {
            var route = UnifiedModelRouteResolver.Resolve(settings, mode);
            if (route is null)
            {
                return false;
            }

            if (route.Service.Kind == ApiServiceKinds.Ollama)
            {
                return false;
            }

            return !IsKnownFreeModel(route);
        }

        if (mode == TextProcessingMode.Translate)
        {
            if (IsLocalTranslationModel(settings))
            {
                return false;
            }

            if (settings.FastTranslationProvider == FastTranslationProviders.Auto &&
                IsCloudTextModelAvailable(settings) &&
                IsFreeCloudModel(settings))
            {
                return false;
            }

            return settings.FastTranslationProvider != FastTranslationProviders.Ai ||
                   !IsFreeCloudModel(settings);
        }

        if (ShouldUseLocalTextModel(settings))
        {
            return false;
        }

        return !IsFreeCloudModel(settings);
    }

    private static bool IsKnownFreeModel(ResolvedModelRoute route)
    {
        return string.Equals(
                   route.Service.TemplateId,
                   AiProviderPresets.Glm,
                   StringComparison.OrdinalIgnoreCase) &&
               route.Model.ModelId.Contains(
                   "glm-4.7-flash",
                   StringComparison.OrdinalIgnoreCase);
    }

    public static string GetRoutingDisplay(AppSettings settings)
    {
        return settings.Offline.RoutingMode switch
        {
            OfflineRoutingModes.OfflineOnly => "仅本地，不发送到云端",
            OfflineRoutingModes.Auto => "自动：在线优先，失败后可转本地",
            _ => "在线优先"
        };
    }

    private static string PrettifyModelId(string modelId)
    {
        var separator = modelId.LastIndexOf(':');
        var source = separator > 0 ? modelId[..separator] : modelId;
        var tag = separator > 0 ? modelId[(separator + 1)..] : string.Empty;
        if (source.Contains("qwen", StringComparison.OrdinalIgnoreCase))
        {
            source = ReplaceFirst(source, "qwen", "Qwen");
        }
        else if (source.Contains("glm", StringComparison.OrdinalIgnoreCase))
        {
            source = ReplaceFirst(source, "glm", "GLM");
        }

        if (!string.IsNullOrWhiteSpace(tag))
        {
            source += " " + tag.ToUpper(CultureInfo.InvariantCulture);
        }

        return source;
    }

    private static string ReplaceFirst(string value, string search, string replacement)
    {
        var index = value.IndexOf(search, StringComparison.OrdinalIgnoreCase);
        return index < 0
            ? value
            : value[..index] + replacement + value[(index + search.Length)..];
    }

    private static string GetAutomaticTranslationModelDisplay(AppSettings settings)
    {
        if (settings.Offline.RoutingMode == OfflineRoutingModes.OfflineOnly)
        {
            if (settings.Offline.LocalAi.IsConfigured)
            {
                return GetFriendlyModelName(settings.Offline.LocalAi.Model);
            }

            if (settings.Offline.HyMt2.IsConfigured(settings.Offline.LocalAi.BaseUrl))
            {
                return GetFriendlyModelName(settings.Offline.HyMt2.ResolveModel());
            }

            return "无可用本地模型";
        }

        if (settings.Ai.IsConfigured)
        {
            return GetFriendlyModelName(settings.Ai.Model, isCloud: true);
        }

        if (settings.Tencent.HasCredentials)
        {
            return "腾讯云机器翻译 TMT";
        }

        if (settings.Microsoft.HasApiKey)
        {
            return "微软 Translator";
        }

        if (settings.Offline.LocalAi.IsConfigured)
        {
            return GetFriendlyModelName(settings.Offline.LocalAi.Model);
        }

        if (settings.Offline.HyMt2.IsConfigured(settings.Offline.LocalAi.BaseUrl))
        {
            return GetFriendlyModelName(settings.Offline.HyMt2.ResolveModel());
        }

        return "无可用翻译模型";
    }
}
