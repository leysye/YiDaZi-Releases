using YiDaZi.Models;

namespace YiDaZi.Services;

public static class UnifiedApiMigrationService
{
    public static bool Apply(AppSettings settings)
    {
        settings.ApiConfiguration ??= new UnifiedApiSettings();
        var configuration = settings.ApiConfiguration;
        if (configuration.Initialized)
        {
            var changed = PromptPresetCatalog.EnsureBuiltIns(configuration);
            changed |= RepairPrimaryAndRoutes(settings);
            changed |= ModelRoutingConfigurationService.Normalize(settings);
            return changed;
        }

        configuration.Services ??= [];
        configuration.Models ??= [];
        configuration.TaskRoutes ??= [];
        configuration.PromptPresets ??= [];

        var cloudModels = AddCloudServicesAndModels(settings, configuration);
        var tencentModel = AddTencentService(settings, configuration);
        var microsoftModel = AddMicrosoftService(settings, configuration);
        var (localGeneralModel, hyMt2Fast, hyMt2Quality) =
            AddOllamaService(settings, configuration);

        configuration.PrimaryModelId =
            cloudModels.FirstOrDefault()?.Id ??
            localGeneralModel?.Id ??
            hyMt2Fast?.Id ??
            tencentModel?.Id ??
            microsoftModel?.Id ??
            string.Empty;

        configuration.TranslationModelId = ResolveLegacyTranslationModel(
            settings,
            cloudModels,
            localGeneralModel,
            hyMt2Fast,
            hyMt2Quality,
            tencentModel,
            microsoftModel);
        configuration.FallbackModelId =
            localGeneralModel?.Id ??
            hyMt2Fast?.Id ??
            string.Empty;

        PromptPresetCatalog.EnsureBuiltIns(configuration);
        var generalModelId = ResolveLegacyTextModel(
                                 settings,
                                 cloudModels,
                                 localGeneralModel,
                                 configuration.FallbackModelId)
                             ?.Id
                             ?? configuration.PrimaryModelId;
        if (!string.IsNullOrWhiteSpace(generalModelId))
        {
            configuration.PrimaryModelId = generalModelId;
        }
        AddDefaultRoutes(settings, configuration, generalModelId);
        configuration.Initialized = true;
        ModelRoutingConfigurationService.Normalize(settings);
        return true;
    }

    private static bool RepairPrimaryAndRoutes(AppSettings settings)
    {
        var configuration = settings.ApiConfiguration;
        var changed = false;
        if (settings.Offline.RoutingMode == OfflineRoutingModes.OfflineOnly)
        {
            var localGeneral = configuration.Models.FirstOrDefault(model =>
                model.IsEnabled &&
                model.Supports(ModelCapabilities.Chat) &&
                configuration.Services.Any(service =>
                    string.Equals(service.Id, model.ServiceId, StringComparison.Ordinal) &&
                    service.Kind == ApiServiceKinds.Ollama &&
                    service.IsEnabled));
            if (localGeneral is not null &&
                !string.Equals(
                    configuration.PrimaryModelId,
                    localGeneral.Id,
                    StringComparison.Ordinal))
            {
                configuration.PrimaryModelId = localGeneral.Id;
                changed = true;
            }
        }

        foreach (var mode in Enum.GetValues<TextProcessingMode>())
        {
            var task = ModelCapabilities.FromMode(mode);
            var route = configuration.TaskRoutes.FirstOrDefault(item =>
                string.Equals(item.Task, task, StringComparison.OrdinalIgnoreCase));
            if (route is not null)
            {
                continue;
            }
            var modelId = mode == TextProcessingMode.Translate
                ? configuration.TranslationModelId
                : configuration.PrimaryModelId;
            var preset = PromptPresetCatalog.GetPresets(settings, mode)
                .FirstOrDefault(item => item.IsDefault);
            configuration.TaskRoutes.Add(new TaskModelRoute
            {
                Task = task,
                PrimaryModelId = modelId,
                FallbackModelId = mode == TextProcessingMode.Translate
                    ? configuration.FallbackModelId
                    : string.Empty,
                PromptPresetId = preset?.Id ?? string.Empty,
                OutputLanguage = settings.DefaultTargetLanguage,
                Tone = settings.DefaultTone
            });
            changed = true;
        }

        return changed;
    }

    private static List<ModelProfile> AddCloudServicesAndModels(
        AppSettings settings,
        UnifiedApiSettings configuration)
    {
        var models = new List<ModelProfile>();
        IReadOnlyList<AiTranslatorSettings> profiles = settings.AiProfiles?.Count > 0
            ? settings.AiProfiles
            : settings.Ai?.IsConfigured == true
                ? [settings.Ai]
                : [];

        foreach (var profile in profiles.Where(profile =>
                     !string.IsNullOrWhiteSpace(profile.Model) ||
                     !string.IsNullOrWhiteSpace(profile.ProtectedApiKey)))
        {
            var profileId = string.IsNullOrWhiteSpace(profile.Id)
                ? Guid.NewGuid().ToString("N")
                : profile.Id;
            var serviceId = $"service-ai-{profileId}";
            var modelId = $"model-ai-{profileId}";
            if (configuration.Services.Any(service =>
                    string.Equals(service.Id, serviceId, StringComparison.Ordinal)))
            {
                continue;
            }

            configuration.Services.Add(new ApiServiceProfile
            {
                Id = serviceId,
                Name = string.IsNullOrWhiteSpace(profile.Model)
                    ? "未命名 API"
                    : profile.Model.Trim(),
                TemplateId = profile.ProviderPreset,
                Kind = ApiServiceKinds.OpenAiCompatible,
                Protocol = string.IsNullOrWhiteSpace(profile.ApiFormat)
                    ? AiApiFormats.Responses
                    : profile.ApiFormat,
                BaseUrl = profile.BaseUrl,
                ProtectedApiKey = profile.ProtectedApiKey,
                IsEnabled = true,
                LastTestMessage = profile.IsConfigured ? "已从旧配置迁移" : "等待配置"
            });
            var model = new ModelProfile
            {
                Id = modelId,
                ServiceId = serviceId,
                ModelId = profile.Model,
                DisplayName = ModelDisplayCatalog.GetFriendlyModelName(
                    profile.Model,
                    isCloud: true),
                Capabilities = [.. ModelCapabilities.General],
                IsEnabled = true,
                SupportsThinking = true,
                DisableThinking = profile.DisableThinking,
                ContextTokens = 32_768
            };
            configuration.Models.Add(model);
            models.Add(model);
        }

        return models;
    }

    private static ModelProfile? AddTencentService(
        AppSettings settings,
        UnifiedApiSettings configuration)
    {
        if (!settings.Tencent.HasCredentials)
        {
            return null;
        }

        const string serviceId = "service-tencent-tmt";
        const string modelId = "model-tencent-tmt";
        configuration.Services.Add(new ApiServiceProfile
        {
            Id = serviceId,
            Name = "腾讯云机器翻译",
            TemplateId = AiProviderPresets.Custom,
            Kind = ApiServiceKinds.TencentTmt,
            Protocol = "tencent-tmt",
            BaseUrl = "https://tmt.tencentcloudapi.com",
            ProtectedSecretId = settings.Tencent.ProtectedSecretId,
            ProtectedSecretKey = settings.Tencent.ProtectedSecretKey,
            Region = settings.Tencent.Region,
            ProjectId = settings.Tencent.ProjectId,
            IsEnabled = true,
            LastTestMessage = "已从旧配置迁移"
        });
        var model = new ModelProfile
        {
            Id = modelId,
            ServiceId = serviceId,
            ModelId = "tencent-tmt",
            DisplayName = "腾讯云机器翻译",
            Capabilities = [.. ModelCapabilities.TranslationOnly],
            IsEnabled = true,
            SupportsThinking = false,
            DisableThinking = true
        };
        configuration.Models.Add(model);
        return model;
    }

    private static ModelProfile? AddMicrosoftService(
        AppSettings settings,
        UnifiedApiSettings configuration)
    {
        if (!settings.Microsoft.HasApiKey)
        {
            return null;
        }

        const string serviceId = "service-microsoft-translator";
        const string modelId = "model-microsoft-translator";
        configuration.Services.Add(new ApiServiceProfile
        {
            Id = serviceId,
            Name = "微软 Translator",
            TemplateId = AiProviderPresets.Custom,
            Kind = ApiServiceKinds.MicrosoftTranslator,
            Protocol = "microsoft-translator",
            BaseUrl = "https://api.cognitive.microsofttranslator.com",
            ProtectedApiKey = settings.Microsoft.ProtectedApiKey,
            Region = settings.Microsoft.Region,
            IsEnabled = true,
            LastTestMessage = "已从旧配置迁移"
        });
        var model = new ModelProfile
        {
            Id = modelId,
            ServiceId = serviceId,
            ModelId = "microsoft-translator",
            DisplayName = "微软 Translator",
            Capabilities = [.. ModelCapabilities.TranslationOnly],
            IsEnabled = true,
            SupportsThinking = false,
            DisableThinking = true
        };
        configuration.Models.Add(model);
        return model;
    }

    private static (
        ModelProfile? General,
        ModelProfile? HyMt2Fast,
        ModelProfile? HyMt2Quality) AddOllamaService(
        AppSettings settings,
        UnifiedApiSettings configuration)
    {
        const string serviceId = "service-ollama-local";
        if (string.IsNullOrWhiteSpace(settings.Offline.LocalAi.BaseUrl))
        {
            return (null, null, null);
        }

        if (!configuration.Services.Any(service =>
                string.Equals(service.Id, serviceId, StringComparison.Ordinal)))
        {
            configuration.Services.Add(new ApiServiceProfile
            {
                Id = serviceId,
                Name = "本机 Ollama",
                TemplateId = "ollama",
                Kind = ApiServiceKinds.Ollama,
                Protocol = "ollama",
                BaseUrl = settings.Offline.LocalAi.BaseUrl,
                IsEnabled = true,
                LastTestMessage = "等待检测本机模型"
            });
        }

        ModelProfile? general = null;
        if (!string.IsNullOrWhiteSpace(settings.Offline.LocalAi.Model))
        {
            general = AddLocalModel(
                configuration,
                serviceId,
                "model-local-general",
                settings.Offline.LocalAi.Model,
                [.. ModelCapabilities.General],
                settings.Offline.LocalAi.DisableThinking,
                4_096,
                settings.Offline.HyMt2.KeepAliveMinutes);
        }

        var hyMt2Fast = AddLocalModel(
            configuration,
            serviceId,
            "model-hy-mt2-fast",
            settings.Offline.HyMt2.FastModel,
            [.. ModelCapabilities.General],
            true,
            settings.Offline.HyMt2.ContextTokens,
            settings.Offline.HyMt2.KeepAliveMinutes);
        var hyMt2Quality = AddLocalModel(
            configuration,
            serviceId,
            "model-hy-mt2-quality",
            settings.Offline.HyMt2.QualityModel,
            [.. ModelCapabilities.General],
            true,
            settings.Offline.HyMt2.ContextTokens,
            settings.Offline.HyMt2.KeepAliveMinutes);
        return (general, hyMt2Fast, hyMt2Quality);
    }

    private static ModelProfile AddLocalModel(
        UnifiedApiSettings configuration,
        string serviceId,
        string id,
        string modelId,
        List<string> capabilities,
        bool disableThinking,
        int contextTokens,
        int keepAliveMinutes)
    {
        var existing = configuration.Models.FirstOrDefault(model =>
            string.Equals(model.Id, id, StringComparison.Ordinal));
        if (existing is not null)
        {
            return existing;
        }

        var model = new ModelProfile
        {
            Id = id,
            ServiceId = serviceId,
            ModelId = modelId,
            DisplayName = ModelDisplayCatalog.GetFriendlyModelName(modelId),
            Capabilities = capabilities,
            IsEnabled = true,
            SupportsThinking = true,
            DisableThinking = disableThinking,
            ContextTokens = contextTokens,
            KeepAliveMinutes = keepAliveMinutes
        };
        configuration.Models.Add(model);
        return model;
    }

    private static string ResolveLegacyTranslationModel(
        AppSettings settings,
        IReadOnlyList<ModelProfile> cloudModels,
        ModelProfile? localGeneral,
        ModelProfile? hyMt2Fast,
        ModelProfile? hyMt2Quality,
        ModelProfile? tencent,
        ModelProfile? microsoft)
    {
        return settings.FastTranslationProvider switch
        {
            FastTranslationProviders.LocalHyMt2 =>
                string.Equals(
                    settings.Offline.HyMt2.ActiveProfile,
                    HyMt2ModelProfiles.Quality,
                    StringComparison.OrdinalIgnoreCase)
                    ? hyMt2Quality?.Id ?? hyMt2Fast?.Id ?? string.Empty
                    : hyMt2Fast?.Id ?? hyMt2Quality?.Id ?? string.Empty,
            FastTranslationProviders.LocalGeneral => localGeneral?.Id ?? string.Empty,
            FastTranslationProviders.Ai => cloudModels.FirstOrDefault()?.Id ?? string.Empty,
            FastTranslationProviders.Tencent => tencent?.Id ?? string.Empty,
            FastTranslationProviders.Microsoft => microsoft?.Id ?? string.Empty,
            _ when settings.Offline.RoutingMode == OfflineRoutingModes.OfflineOnly =>
                localGeneral?.Id ?? hyMt2Fast?.Id ?? string.Empty,
            _ => cloudModels.FirstOrDefault()?.Id ??
                 localGeneral?.Id ??
                 hyMt2Fast?.Id ??
                 tencent?.Id ??
                 microsoft?.Id ??
                 string.Empty
        };
    }

    private static ModelProfile? ResolveLegacyTextModel(
        AppSettings settings,
        IReadOnlyList<ModelProfile> cloudModels,
        ModelProfile? localGeneral,
        string fallbackModelId)
    {
        if (settings.TextTaskModelMode == TextTaskModelModes.Disabled)
        {
            return null;
        }

        if (settings.TextTaskModelMode == TextTaskModelModes.Local ||
            settings.Offline.RoutingMode == OfflineRoutingModes.OfflineOnly)
        {
            return localGeneral;
        }

        if (settings.TextTaskModelMode == TextTaskModelModes.Cloud)
        {
            return cloudModels.FirstOrDefault();
        }

        return cloudModels.FirstOrDefault() ??
               localGeneral ??
               settings.ApiConfiguration.Models.FirstOrDefault(model =>
                   string.Equals(model.Id, fallbackModelId, StringComparison.Ordinal));
    }

    private static void AddDefaultRoutes(
        AppSettings settings,
        UnifiedApiSettings configuration,
        string generalModelId)
    {
        var disabled = settings.TextTaskModelMode == TextTaskModelModes.Disabled;
        foreach (var mode in Enum.GetValues<TextProcessingMode>())
        {
            var capability = ModelCapabilities.FromMode(mode);
            var isTranslation = mode == TextProcessingMode.Translate;
            if (disabled && !isTranslation)
            {
                continue;
            }

            var modelId = isTranslation
                ? configuration.TranslationModelId
                : generalModelId;
            var preset = PromptPresetCatalog.GetPresets(settings, mode)
                .FirstOrDefault(item => item.IsDefault);
            configuration.TaskRoutes.Add(new TaskModelRoute
            {
                Task = capability,
                PrimaryModelId = modelId,
                FallbackModelId = isTranslation
                    ? configuration.FallbackModelId
                    : string.Empty,
                PromptPresetId = preset?.Id ?? string.Empty,
                OutputLanguage = settings.DefaultTargetLanguage,
                Tone = settings.DefaultTone
            });
        }
    }
}
