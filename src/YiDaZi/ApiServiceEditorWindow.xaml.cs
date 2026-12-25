using System.Windows;
using System.Windows.Controls;
using System.Net.Http.Headers;
using System.Text.Json;
using YiDaZi.Models;
using YiDaZi.Services;

namespace YiDaZi;

public partial class ApiServiceEditorWindow : Window
{
    private readonly AppServices _services;
    private readonly string? _editingServiceId;

    public ApiServiceEditorWindow(AppServices services, string? serviceId = null)
    {
        InitializeComponent();
        _services = services;
        _editingServiceId = serviceId;
        TemplateComboBox.ItemsSource = GetTemplates();
        TemplateComboBox.DisplayMemberPath = nameof(ServiceTemplate.Name);
        TemplateComboBox.SelectedIndex = 0;
        if (!string.IsNullOrWhiteSpace(serviceId))
        {
            LoadService(serviceId);
        }
    }

    private static IReadOnlyList<ServiceTemplate> GetTemplates()
    {
        return
        [
            new("DeepSeek", "deepseek", ApiServiceKinds.OpenAiCompatible, "chat-completions", "https://api.deepseek.com/v1", "deepseek-chat"),
            new("智谱 GLM", "glm", ApiServiceKinds.OpenAiCompatible, "responses", "https://open.bigmodel.cn/api/v1", "glm-4.7-flash"),
            new("Kimi", "kimi", ApiServiceKinds.OpenAiCompatible, "chat-completions", "https://api.moonshot.cn/v1", "kimi-k3.1-pro"),
            new("阿里云百炼 Qwen", "qwen", ApiServiceKinds.OpenAiCompatible, "chat-completions", "https://dashscope.aliyuncs.com/compatible-mode/v1", "qwen-plus"),
            new("本机 Ollama", "ollama", ApiServiceKinds.Ollama, "ollama", "http://127.0.0.1:11434", "qwen3.5:9b"),
            new("腾讯云机器翻译", "tencent-tmt", ApiServiceKinds.TencentTmt, "tencent-tmt", "https://tmt.tencentcloudapi.com", "tencent-tmt"),
            new("微软 Translator", "microsoft-translator", ApiServiceKinds.MicrosoftTranslator, "microsoft-translator", "https://api.cognitive.microsofttranslator.com", "microsoft-translator"),
            new("自定义 OpenAI 兼容服务", "custom", ApiServiceKinds.OpenAiCompatible, "chat-completions", string.Empty, string.Empty)
        ];
    }

    private ServiceTemplate CurrentTemplate =>
        TemplateComboBox.SelectedItem as ServiceTemplate ?? GetTemplates()[0];

    private void LoadService(string serviceId)
    {
        var configuration = _services.Settings.ApiConfiguration;
        var service = configuration.Services.FirstOrDefault(item =>
            string.Equals(item.Id, serviceId, StringComparison.Ordinal));
        if (service is null)
        {
            return;
        }

        TitleText.Text = "编辑 API 服务";
        var template = GetTemplates().FirstOrDefault(item =>
                           string.Equals(item.TemplateId, service.TemplateId, StringComparison.OrdinalIgnoreCase))
                       ?? GetTemplates().Last();
        TemplateComboBox.SelectedItem = template;
        ServiceNameTextBox.Text = service.Name;
        SelectProtocol(service.Protocol);
        BaseUrlTextBox.Text = service.BaseUrl;
        EnabledCheckBox.IsChecked = service.IsEnabled;
        RegionTextBox.Text = service.Region;
        ProjectIdTextBox.Text = service.ProjectId.ToString();
        MicrosoftRegionTextBox.Text = service.Region;
        var models = configuration.Models
            .Where(model => string.Equals(
                model.ServiceId,
                service.Id,
                StringComparison.Ordinal))
            .ToList();
        ModelIdsTextBox.Text = string.Join(
            Environment.NewLine,
            models.Select(model => model.ModelId));
        if (models.FirstOrDefault() is { } firstModel)
        {
            ContextTokensTextBox.Text = firstModel.ContextTokens.ToString();
            DisableThinkingCheckBox.IsChecked = firstModel.DisableThinking;
        }
        if (!string.IsNullOrWhiteSpace(service.ProtectedApiKey))
        {
            KeyHintText.Text = "已保存 API Key；留空保持不变。";
        }
        if (!string.IsNullOrWhiteSpace(service.ProtectedSecretId))
        {
            KeyHintText.Text = "已保存腾讯云凭据；留空保持不变。";
        }
    }

    private void TemplateComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded && TemplateComboBox.SelectedItem is null)
        {
            return;
        }

        var template = CurrentTemplate;
        if (string.IsNullOrWhiteSpace(ServiceNameTextBox.Text) ||
            string.Equals(TitleText.Text, "添加 API 服务", StringComparison.Ordinal))
        {
            ServiceNameTextBox.Text = template.Name;
            BaseUrlTextBox.Text = template.BaseUrl;
            ModelIdsTextBox.Text = template.DefaultModel;
        }
        SelectProtocol(template.Protocol);
        ApiKeyPanel.Visibility = template.Kind is
            ApiServiceKinds.OpenAiCompatible or ApiServiceKinds.MicrosoftTranslator
            ? Visibility.Visible
            : Visibility.Collapsed;
        TencentPanel.Visibility = template.Kind == ApiServiceKinds.TencentTmt
            ? Visibility.Visible
            : Visibility.Collapsed;
        MicrosoftPanel.Visibility = template.Kind == ApiServiceKinds.MicrosoftTranslator
            ? Visibility.Visible
            : Visibility.Collapsed;
        ModelIdsTextBox.IsReadOnly = template.Kind is
            ApiServiceKinds.TencentTmt or ApiServiceKinds.MicrosoftTranslator;
        CapabilityText.Text = template.Kind is
            ApiServiceKinds.TencentTmt or ApiServiceKinds.MicrosoftTranslator
            ? "仅翻译"
            : template.Kind == ApiServiceKinds.Ollama
                ? "自动：Hy-MT2 默认用于翻译，也允许通用任务（质量警告）"
                : "通用：翻译、解释、总结、问答、聊天、润色、改写、扩写";
        ContextLimitText.Text = template.Kind == ApiServiceKinds.Ollama
            ? "Ollama 范围 1,024–32,768；Hy-MT2 翻译实际最高 8,192。"
            : "云端模型范围 1,024–262,144，应与服务商实际能力一致。";
    }

    private void SelectProtocol(string protocol)
    {
        foreach (var item in ProtocolComboBox.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(item.Tag?.ToString(), protocol, StringComparison.OrdinalIgnoreCase))
            {
                ProtocolComboBox.SelectedItem = item;
                break;
            }
        }

        if (CurrentTemplate.Kind == ApiServiceKinds.TencentTmt)
        {
            ProtocolComboBox.SelectedIndex = 0;
            ProtocolComboBox.IsEnabled = false;
        }
        else if (CurrentTemplate.Kind == ApiServiceKinds.MicrosoftTranslator)
        {
            ProtocolComboBox.SelectedIndex = 0;
            ProtocolComboBox.IsEnabled = false;
        }
        else
        {
            ProtocolComboBox.IsEnabled = true;
        }
    }

    private void TestConnection_Click(object sender, RoutedEventArgs e)
    {
        TestStatusText.Text = "正在测试连接…";
        _ = TestConnectionCoreAsync();
    }

    private async Task TestConnectionCoreAsync()
    {
        try
        {
            var scoped = BuildScopedSettings();
            var result = scoped.Kind switch
            {
                ApiServiceKinds.Ollama => await TestOllamaAsync(scoped),
                ApiServiceKinds.TencentTmt => await _services.TranslationService.TestTencentAsync(
                    scoped.Settings,
                    CancellationToken.None),
                ApiServiceKinds.MicrosoftTranslator =>
                    await _services.TranslationService.TestMicrosoftAsync(
                        scoped.Settings,
                        CancellationToken.None),
                _ => await _services.TranslationService.TestAiAsync(
                    scoped.Settings,
                    CancellationToken.None)
            };
            TestStatusText.Text = result is null
                ? "连接成功。"
                : $"连接成功：{result.Provider}";
            TestStatusText.Foreground = (System.Windows.Media.Brush)FindResource("AccentBrush");
        }
        catch (Exception exception)
        {
            TestStatusText.Text = $"测试失败：{exception.Message}";
            TestStatusText.Foreground = (System.Windows.Media.Brush)FindResource("DangerBrush");
        }
    }

    private async Task<TranslationResult?> TestOllamaAsync(ScopedServiceSettings scoped)
    {
        var models = await _services.OllamaDiscovery.GetModelsAsync(
            scoped.Settings.Offline.LocalAi.BaseUrl,
            CancellationToken.None);
        return new TranslationResult(
            $"{models.Count} 个模型",
            "本机 Ollama",
            LanguageCatalog.Auto);
    }

    private async void FetchModels_Click(object sender, RoutedEventArgs e)
    {
        FetchModelsButton.IsEnabled = false;
        TestStatusText.Text = "正在获取模型列表…";
        TestStatusText.Foreground = (System.Windows.Media.Brush)FindResource("TextSecondaryBrush");
        try
        {
            var template = CurrentTemplate;
            List<string> models;
            if (template.Kind == ApiServiceKinds.Ollama)
            {
                models = (await _services.OllamaDiscovery.GetModelsAsync(
                        BaseUrlTextBox.Text.Trim(),
                        CancellationToken.None))
                    .Select(model => model.Name)
                    .ToList();
            }
            else if (template.Kind == ApiServiceKinds.OpenAiCompatible)
            {
                models = await FetchOpenAiModelsAsync();
            }
            else
            {
                throw new InvalidOperationException("该专用翻译服务不支持获取模型列表。");
            }

            if (models.Count == 0)
            {
                throw new InvalidOperationException("服务没有返回可用模型。");
            }
            ModelIdsTextBox.Text = string.Join(Environment.NewLine, models);
            TestStatusText.Text = $"已获取 {models.Count} 个模型。";
            TestStatusText.Foreground = (System.Windows.Media.Brush)FindResource("AccentBrush");
        }
        catch (Exception exception)
        {
            TestStatusText.Text = $"获取模型失败：{exception.Message}";
            TestStatusText.Foreground = (System.Windows.Media.Brush)FindResource("DangerBrush");
        }
        finally
        {
            FetchModelsButton.IsEnabled = true;
        }
    }

    private async Task<List<string>> FetchOpenAiModelsAsync()
    {
        var apiKey = !string.IsNullOrWhiteSpace(ApiKeyPasswordBox.Password)
            ? ApiKeyPasswordBox.Password.Trim()
            : _services.SecretProtector.Unprotect(
                FindExistingService()?.ProtectedApiKey ?? string.Empty);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException("请先填写 API Key。");
        }

        var endpoint = EndpointPolicy.NormalizeAiEndpoint(
            BaseUrlTextBox.Text.Trim(),
            SelectedProtocol());
        var suffix = SelectedProtocol() == AiApiFormats.Responses
            ? "/responses"
            : "/chat/completions";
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
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"模型列表请求失败（HTTP {(int)response.StatusCode}）。");
        }

        using var document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("data", out var data) ||
            data.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("模型列表响应格式不受支持。");
        }

        return data.EnumerateArray()
            .Select(item => item.TryGetProperty("id", out var id) ? id.GetString() : null)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var configuration = _services.Settings.ApiConfiguration;
            var scoped = BuildScopedSettings();
            var service = string.IsNullOrWhiteSpace(_editingServiceId)
                ? null
                : configuration.Services.FirstOrDefault(item =>
                    string.Equals(item.Id, _editingServiceId, StringComparison.Ordinal));
            if (service is not null)
            {
                if (!string.Equals(
                        service.Kind,
                        scoped.Kind,
                        StringComparison.OrdinalIgnoreCase) &&
                    configuration.Models.Any(model =>
                        string.Equals(model.ServiceId, service.Id, StringComparison.Ordinal) &&
                        IsModelReferenced(configuration, model.Id)))
                {
                    throw new InvalidOperationException(
                        "该服务已有模型承担任务，不能直接更改服务类型。" +
                        "请先调整“模型与任务”，或新建另一种类型的服务。");
                }
                ValidateModelRemovals(configuration, service.Id);
            }
            if (service is null)
            {
                service = new ApiServiceProfile
                {
                    Id = $"service-{Guid.NewGuid():N}"
                };
                configuration.Services.Add(service);
            }

            ApplyFormToService(service);
            SaveModels(configuration, service);
            EnsureRoutingReferences(configuration, service);
            _services.SaveSettings();
            DialogResult = true;
        }
        catch (Exception exception)
        {
            TestStatusText.Text = exception.Message;
            TestStatusText.Foreground = (System.Windows.Media.Brush)FindResource("DangerBrush");
        }
    }

    private ScopedServiceSettings BuildScopedSettings()
    {
        var template = CurrentTemplate;
        var service = new ApiServiceProfile
        {
            Id = _editingServiceId ?? "preview",
            Name = ServiceNameTextBox.Text.Trim(),
            TemplateId = template.TemplateId,
            Kind = template.Kind,
            Protocol = SelectedProtocol(),
            BaseUrl = BaseUrlTextBox.Text.Trim(),
            ProtectedApiKey = ResolveProtectedApiKey(),
            ProtectedSecretId = ResolveProtectedSecretId(),
            ProtectedSecretKey = ResolveProtectedSecretKey(),
            Region = template.Kind == ApiServiceKinds.TencentTmt
                ? RegionTextBox.Text.Trim()
                : MicrosoftRegionTextBox.Text.Trim(),
            ProjectId = long.TryParse(ProjectIdTextBox.Text.Trim(), out var projectId)
                ? projectId
                : 0,
            IsEnabled = EnabledCheckBox.IsChecked == true
        };
        var models = ParseModels()
            .Select(modelId => new ModelProfile
            {
                Id = $"preview-{modelId}",
                ServiceId = service.Id,
                ModelId = modelId,
                DisplayName = ModelDisplayCatalog.GetFriendlyModelName(modelId),
                Capabilities =
                [
                    .. IsTranslationOnly(template.Kind, modelId)
                        ? ModelCapabilities.TranslationOnly
                        : ModelCapabilities.General
                ],
                DisableThinking = DisableThinkingCheckBox.IsChecked == true,
                ContextTokens = ParseContextTokens()
            })
            .ToList();
        ValidateServiceDraft(service, models);
        var settings = new AppSettings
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
                Name = service.Name,
                ProviderPreset = service.TemplateId,
                ApiFormat = service.Protocol,
                BaseUrl = service.BaseUrl,
                Model = models.FirstOrDefault()?.ModelId ?? string.Empty,
                ProtectedApiKey = service.ProtectedApiKey,
                DisableThinking = DisableThinkingCheckBox.IsChecked == true,
                SupportsThinking = service.Kind != ApiServiceKinds.Ollama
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
                    Model = models.FirstOrDefault()?.ModelId ?? string.Empty
                },
                HyMt2 = new HyMt2Settings()
            }
        };
        settings.ApiConfiguration.Services.Add(service);
        settings.ApiConfiguration.Models.AddRange(models);
        return new ScopedServiceSettings(service.Kind, settings);
    }

    private void ApplyFormToService(ApiServiceProfile service)
    {
        var template = CurrentTemplate;
        service.Name = ServiceNameTextBox.Text.Trim();
        service.TemplateId = template.TemplateId;
        service.Kind = template.Kind;
        service.Protocol = SelectedProtocol();
        service.BaseUrl = BaseUrlTextBox.Text.Trim();
        service.IsEnabled = EnabledCheckBox.IsChecked == true;
        service.Region = template.Kind == ApiServiceKinds.TencentTmt
            ? RegionTextBox.Text.Trim()
            : MicrosoftRegionTextBox.Text.Trim();
        service.ProjectId = long.TryParse(ProjectIdTextBox.Text.Trim(), out var projectId)
            ? projectId
            : 0;
        if (!string.IsNullOrWhiteSpace(ApiKeyPasswordBox.Password))
        {
            service.ProtectedApiKey = _services.SecretProtector.Protect(
                ApiKeyPasswordBox.Password.Trim());
        }
        if (!string.IsNullOrWhiteSpace(SecretIdTextBox.Text))
        {
            service.ProtectedSecretId = _services.SecretProtector.Protect(
                SecretIdTextBox.Text.Trim());
        }
        if (!string.IsNullOrWhiteSpace(SecretKeyPasswordBox.Password))
        {
            service.ProtectedSecretKey = _services.SecretProtector.Protect(
                SecretKeyPasswordBox.Password.Trim());
        }
    }

    private void SaveModels(UnifiedApiSettings configuration, ApiServiceProfile service)
    {
        var desired = ParseModels();
        var existing = configuration.Models
            .Where(model => string.Equals(
                model.ServiceId,
                service.Id,
                StringComparison.Ordinal))
            .ToList();
        for (var index = 0; index < desired.Count; index++)
        {
            var modelId = desired[index];
            var model = existing.FirstOrDefault(item =>
                            string.Equals(item.ModelId, modelId, StringComparison.OrdinalIgnoreCase))
                        ?? new ModelProfile
                        {
                            Id = $"model-{Guid.NewGuid():N}",
                            ServiceId = service.Id
                        };
            if (!configuration.Models.Contains(model))
            {
                configuration.Models.Add(model);
            }
            model.ModelId = modelId;
            model.DisplayName = ModelDisplayCatalog.GetFriendlyModelName(modelId);
            model.Capabilities = IsTranslationOnly(service.Kind, modelId)
                ? [.. ModelCapabilities.TranslationOnly]
                : [.. ModelCapabilities.General];
            model.IsEnabled = service.IsEnabled;
            model.DisableThinking = DisableThinkingCheckBox.IsChecked == true;
            model.ContextTokens = ParseContextTokens();
        }

        configuration.Models.RemoveAll(model =>
            string.Equals(model.ServiceId, service.Id, StringComparison.Ordinal) &&
            !desired.Contains(model.ModelId, StringComparer.OrdinalIgnoreCase));
    }

    private void ValidateServiceDraft(
        ApiServiceProfile service,
        IReadOnlyCollection<ModelProfile> models)
    {
        if (string.IsNullOrWhiteSpace(service.Name) ||
            string.IsNullOrWhiteSpace(service.BaseUrl) ||
            models.Count == 0)
        {
            throw new InvalidOperationException("服务名称、API 地址和模型 ID 不能为空。");
        }
        if (service.Kind == ApiServiceKinds.OpenAiCompatible)
        {
            EndpointPolicy.NormalizeAiEndpoint(service.BaseUrl, service.Protocol);
            if (string.IsNullOrWhiteSpace(service.ProtectedApiKey))
            {
                throw new InvalidOperationException("OpenAI 兼容服务需要 API Key。");
            }
        }
        else if (service.Kind == ApiServiceKinds.Ollama)
        {
            if (!Uri.TryCreate(service.BaseUrl, UriKind.Absolute, out var uri) ||
                !uri.IsLoopback ||
                (uri.Scheme != Uri.UriSchemeHttp &&
                 uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new InvalidOperationException(
                    "本机 Ollama 地址必须使用 localhost、127.0.0.1 或 [::1]。");
            }
        }
    }

    private void ValidateModelRemovals(
        UnifiedApiSettings configuration,
        string serviceId)
    {
        var desired = ParseModels();
        var referenced = configuration.Models
            .Where(model =>
                string.Equals(model.ServiceId, serviceId, StringComparison.Ordinal) &&
                !desired.Contains(model.ModelId, StringComparer.OrdinalIgnoreCase) &&
                IsModelReferenced(configuration, model.Id))
            .Select(model => model.DisplayName)
            .ToList();
        if (referenced.Count > 0)
        {
            throw new InvalidOperationException(
                $"以下模型仍被任务路由引用，不能从服务中删除：{string.Join("、", referenced)}。" +
                "请先在“模型与任务”中改用其他模型。");
        }
    }

    private static bool IsModelReferenced(UnifiedApiSettings configuration, string modelId)
    {
        return string.Equals(configuration.PrimaryModelId, modelId, StringComparison.Ordinal) ||
               string.Equals(configuration.TranslationModelId, modelId, StringComparison.Ordinal) ||
               string.Equals(configuration.FallbackModelId, modelId, StringComparison.Ordinal) ||
               configuration.TaskRoutes.Any(route =>
                   string.Equals(route.PrimaryModelId, modelId, StringComparison.Ordinal) ||
                   string.Equals(route.FallbackModelId, modelId, StringComparison.Ordinal));
    }

    private void EnsureRoutingReferences(
        UnifiedApiSettings configuration,
        ApiServiceProfile service)
    {
        var serviceModels = configuration.Models.Where(model =>
            string.Equals(model.ServiceId, service.Id, StringComparison.Ordinal) &&
            model.IsEnabled).ToList();
        var firstGeneral = serviceModels.FirstOrDefault(model =>
            model.Supports(ModelCapabilities.Chat));
        var firstTranslation = serviceModels.FirstOrDefault(model =>
            model.Supports(ModelCapabilities.Translate));
        if (firstGeneral is null && firstTranslation is null)
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(configuration.PrimaryModelId) && firstGeneral is not null)
        {
            configuration.PrimaryModelId = firstGeneral.Id;
        }
        if (string.IsNullOrWhiteSpace(configuration.TranslationModelId) &&
            firstTranslation is not null)
        {
            configuration.TranslationModelId = firstTranslation.Id;
        }

        var pseudoSettings = new AppSettings
        {
            ApiConfiguration = configuration
        };
        foreach (var mode in Enum.GetValues<TextProcessingMode>())
        {
            var task = ModelCapabilities.FromMode(mode);
            var route = configuration.TaskRoutes.FirstOrDefault(item =>
                string.Equals(item.Task, task, StringComparison.OrdinalIgnoreCase));
            if (route is not null && !string.IsNullOrWhiteSpace(route.PrimaryModelId))
            {
                continue;
            }

            var selected = mode == TextProcessingMode.Translate
                ? firstTranslation
                : firstGeneral;
            if (selected is null)
            {
                continue;
            }

            if (route is null)
            {
                route = new TaskModelRoute { Task = task };
                configuration.TaskRoutes.Add(route);
            }
            route.PrimaryModelId = selected.Id;
            route.PromptPresetId = PromptPresetCatalog.GetPresets(pseudoSettings, mode)
                .FirstOrDefault(preset => preset.IsDefault)?.Id ?? string.Empty;
        }
    }

    private string ResolveProtectedApiKey()
    {
        if (!string.IsNullOrWhiteSpace(ApiKeyPasswordBox.Password))
        {
            return _services.SecretProtector.Protect(ApiKeyPasswordBox.Password.Trim());
        }
        return FindExistingService()?.ProtectedApiKey ?? string.Empty;
    }

    private string ResolveProtectedSecretId()
    {
        if (!string.IsNullOrWhiteSpace(SecretIdTextBox.Text))
        {
            return _services.SecretProtector.Protect(SecretIdTextBox.Text.Trim());
        }
        return FindExistingService()?.ProtectedSecretId ?? string.Empty;
    }

    private string ResolveProtectedSecretKey()
    {
        if (!string.IsNullOrWhiteSpace(SecretKeyPasswordBox.Password))
        {
            return _services.SecretProtector.Protect(SecretKeyPasswordBox.Password.Trim());
        }
        return FindExistingService()?.ProtectedSecretKey ?? string.Empty;
    }

    private ApiServiceProfile? FindExistingService()
    {
        return string.IsNullOrWhiteSpace(_editingServiceId)
            ? null
            : _services.Settings.ApiConfiguration.Services.FirstOrDefault(service =>
                string.Equals(service.Id, _editingServiceId, StringComparison.Ordinal));
    }

    private string SelectedProtocol()
    {
        if (CurrentTemplate.Kind == ApiServiceKinds.TencentTmt)
        {
            return "tencent-tmt";
        }
        if (CurrentTemplate.Kind == ApiServiceKinds.MicrosoftTranslator)
        {
            return "microsoft-translator";
        }
        return (ProtocolComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString()
               ?? AiApiFormats.ChatCompletions;
    }

    private List<string> ParseModels()
    {
        return ModelIdsTextBox.Text
            .Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private int ParseContextTokens()
    {
        var maximum = CurrentTemplate.Kind == ApiServiceKinds.Ollama
            ? 32_768
            : 262_144;
        return int.TryParse(ContextTokensTextBox.Text.Trim(), out var value)
            ? Math.Clamp(value, 1_024, maximum)
            : 4_096;
    }

    private static bool IsTranslationOnly(string kind, string modelId)
    {
        return kind is ApiServiceKinds.TencentTmt or ApiServiceKinds.MicrosoftTranslator;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private sealed record ServiceTemplate(
        string Name,
        string TemplateId,
        string Kind,
        string Protocol,
        string BaseUrl,
        string DefaultModel);

    private sealed record ScopedServiceSettings(
        string Kind,
        AppSettings Settings);
}
