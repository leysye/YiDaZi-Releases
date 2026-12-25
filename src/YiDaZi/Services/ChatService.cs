using YiDaZi.Models;
using System.Text;

namespace YiDaZi.Services;

public sealed record ChatStreamingResult(
    ChatConversationMessage Message,
    bool Cancelled);

public sealed class ChatService
{
    private readonly TranslationService _translationService;
    private readonly ChatHistoryStore _historyStore;
    private readonly Func<AppSettings> _settingsAccessor;

    public ChatService(
        TranslationService translationService,
        ChatHistoryStore historyStore,
        Func<AppSettings> settingsAccessor)
    {
        _translationService = translationService;
        _historyStore = historyStore;
        _settingsAccessor = settingsAccessor;
    }

    public IReadOnlyList<ChatConversation> LoadConversations()
    {
        return _historyStore.Load();
    }

    public ChatConversation CreateConversation(
        string? modelProfileId = null,
        string? promptPresetId = null,
        string? contextText = null)
    {
        var settings = _settingsAccessor();
        var route = UnifiedModelRouteResolver.ResolveById(
            settings,
            modelProfileId,
            TextProcessingMode.Chat,
            promptPresetId);
        var webAccessMode = WebAccessModes.Normalize(route?.Route?.WebAccessMode);
        if (!WebAccessModes.IsEnabled(webAccessMode) &&
            route?.Route?.WebAccessEnabled == true)
        {
            webAccessMode = WebAccessModes.Always;
        }
        return new ChatConversation
        {
            Title = string.IsNullOrWhiteSpace(contextText)
                ? ChatTitleGenerator.NewConversationTitle
                : ChatTitleGenerator.SelectionConversationTitle,
            ModelProfileId = route?.Model.Id ?? modelProfileId ?? string.Empty,
            PromptPresetId = route?.PromptPreset?.Id ?? promptPresetId ?? string.Empty,
            ContextText = contextText?.Trim() ?? string.Empty,
            WebAccessEnabled = WebAccessModes.IsEnabled(webAccessMode),
            WebAccessMode = webAccessMode,
            ReasoningEffort = ReasoningEfforts.Normalize(
                route?.Route?.ReasoningEffort)
        };
    }

    public async Task<ChatConversationMessage> SendAsync(
        ChatConversation conversation,
        string text,
        CancellationToken cancellationToken)
    {
        var content = text.Trim();
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new TranslationServiceException("请输入要发送的内容。");
        }

        var userMessage = new ChatConversationMessage
        {
            Role = "user",
            Content = content
        };
        conversation.Messages.Add(userMessage);
        conversation.UpdatedAt = DateTimeOffset.Now;
        ChatTitleGenerator.ApplyIfAutomatic(conversation);

        try
        {
            var result = await _translationService.ChatAsync(
                conversation,
                _settingsAccessor(),
                cancellationToken);
            var assistantMessage = new ChatConversationMessage
            {
                Role = "assistant",
                Content = result.Text,
                ReasoningContent = result.ReasoningContent
            };
            conversation.Messages.Add(assistantMessage);
            conversation.UpdatedAt = DateTimeOffset.Now;
            _historyStore.Upsert(conversation);
            return assistantMessage;
        }
        catch
        {
            conversation.Messages.Remove(userMessage);
            throw;
        }
    }

    public async Task<ChatStreamingResult> SendStreamingAsync(
        ChatConversation conversation,
        string text,
        Action<string> onDelta,
        CancellationToken cancellationToken)
    {
        var content = text.Trim();
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new TranslationServiceException("请输入要发送的内容。");
        }

        var userMessage = new ChatConversationMessage
        {
            Role = "user",
            Content = content
        };
        conversation.Messages.Add(userMessage);
        conversation.UpdatedAt = DateTimeOffset.Now;
        ChatTitleGenerator.ApplyIfAutomatic(conversation);

        var response = new StringBuilder();
        var reasoning = new StringBuilder();
        try
        {
            await foreach (var chunk in _translationService.StreamChatAsync(
                               conversation,
                               _settingsAccessor(),
                               cancellationToken,
                               reasoningDelta => reasoning.Append(reasoningDelta)))
            {
                response.Append(chunk);
                onDelta(chunk);
            }

            var assistantMessage = new ChatConversationMessage
            {
                Role = "assistant",
                Content = response.ToString(),
                ReasoningContent = reasoning.ToString()
            };
            conversation.Messages.Add(assistantMessage);
            conversation.UpdatedAt = DateTimeOffset.Now;
            _historyStore.Upsert(conversation);
            return new ChatStreamingResult(assistantMessage, Cancelled: false);
        }
        catch (OperationCanceledException) when (response.Length > 0)
        {
            var assistantMessage = new ChatConversationMessage
            {
                Role = "assistant",
                Content = response.ToString(),
                ReasoningContent = reasoning.ToString()
            };
            conversation.Messages.Add(assistantMessage);
            conversation.UpdatedAt = DateTimeOffset.Now;
            _historyStore.Upsert(conversation);
            return new ChatStreamingResult(assistantMessage, Cancelled: true);
        }
        catch (Exception exception) when (response.Length > 0)
        {
            var assistantMessage = new ChatConversationMessage
            {
                Role = "assistant",
                Content = response.ToString(),
                ReasoningContent = reasoning.ToString()
            };
            conversation.Messages.Add(assistantMessage);
            conversation.UpdatedAt = DateTimeOffset.Now;
            _historyStore.Upsert(conversation);
            throw new TranslationServiceException(
                "回复生成中断，已保留已接收内容。",
                exception);
        }
        catch
        {
            conversation.Messages.Remove(userMessage);
            throw;
        }
    }

    public void Save(ChatConversation conversation)
    {
        conversation.UpdatedAt = DateTimeOffset.Now;
        _historyStore.Upsert(conversation);
    }

    public void Delete(string conversationId)
    {
        _historyStore.Delete(conversationId);
    }

    public void Clear()
    {
        _historyStore.Clear();
    }
}
