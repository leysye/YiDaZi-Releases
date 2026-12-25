using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed record PromptExecutionPreview(
    string Provider,
    string Protocol,
    string Instructions,
    string UserMessage,
    string Note);

public static class PromptExecutionPreviewBuilder
{
    public static PromptExecutionPreview Build(
        AppSettings settings,
        TranslationRequest request,
        string? taskTemplateOverride)
    {
        var route = UnifiedModelRouteResolver.Resolve(
            settings,
            request.Mode,
            request.PromptPresetId);
        if (route is null)
        {
            return new PromptExecutionPreview(
                "未配置",
                "未执行",
                string.Empty,
                string.Empty,
                "当前任务没有可用的已配置模型。");
        }

        var targetLanguage = string.IsNullOrWhiteSpace(request.TargetLanguage) ||
                             string.Equals(
                                 request.TargetLanguage,
                                 LanguageCatalog.Auto,
                                 StringComparison.OrdinalIgnoreCase)
            ? LanguageCatalog.ResolveForTask(
                LanguageCatalog.Auto,
                request.Mode,
                request.Text)
            : request.TargetLanguage;
        request = request with
        {
            Text = "示例原文",
            TargetLanguage = targetLanguage,
            PromptPresetId = route.PromptPreset?.Id ?? request.PromptPresetId
        };

        var protocol = route.Service.Kind switch
        {
            ApiServiceKinds.Ollama => "Ollama Chat",
            ApiServiceKinds.OpenAiCompatible when string.Equals(
                route.Service.Protocol,
                AiApiFormats.Responses,
                StringComparison.OrdinalIgnoreCase) => "Responses API",
            ApiServiceKinds.OpenAiCompatible => "Chat Completions",
            _ => route.Service.Protocol
        };
        var presetTemplate = string.IsNullOrWhiteSpace(taskTemplateOverride)
            ? route.PromptPreset?.Template
            : taskTemplateOverride;
        var promptInstruction = string.IsNullOrWhiteSpace(presetTemplate)
            ? null
            : PromptPresetCatalog.ExpandTemplate(
                presetTemplate,
                request,
                request.Text);
        var generalAdditional = AdditionalPromptResolver.ResolveGeneral(
            settings,
            route.Model.Id);
        var isHyMt2 = HyMt2PromptBuilder.IsTencentHyMt2Model(
            route.Model.ModelId);

        string instructions;
        string userMessage;
        if (isHyMt2 && request.Mode == TextProcessingMode.Translate)
        {
            instructions =
                "Hy-MT2 翻译策略不使用 System 消息。" +
                Environment.NewLine +
                "提示词方案不会覆盖官方翻译规则；下方用户消息就是实际发送内容。";
            userMessage = HyMt2PromptBuilder.BuildUserPrompt(
                request,
                request.Text,
                settings.Prompts.HyMt2AdditionalPrompt);
        }
        else if (isHyMt2)
        {
            var additional = string.Join(
                Environment.NewLine,
                new[] { generalAdditional, promptInstruction }
                    .Where(value => !string.IsNullOrWhiteSpace(value)));
            instructions = HyMt2PromptBuilder.BuildGeneralTaskInstructions(
                request,
                additional);
            userMessage = HyMt2PromptBuilder.BuildGeneralTaskUserPrompt(
                request,
                request.Text);
        }
        else
        {
            instructions = GeneralTaskPromptBuilder.BuildInstructions(
                request,
                generalAdditional,
                promptInstruction);
            userMessage = GeneralTaskPromptBuilder.BuildSourceEnvelope(
                request,
                request.Text);
        }

        var webRequested = WebAccessModes.IsEnabled(
            route.Route?.WebAccessMode);
        var note = webRequested
            ? "当前任务已开启网页参考。预览不联网；正式执行时会在系统规则后追加检索证据和来源。"
            : "当前预览不执行网页检索。";
        return new PromptExecutionPreview(
            route.Model.DisplayName,
            protocol,
            instructions,
            userMessage,
            note);
    }
}
