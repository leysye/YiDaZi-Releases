using System.IO;
using System.Text;
using System.Text.Json;
using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed class ChatHistoryStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _chatFile;
    private readonly SecretProtector _protector;
    private readonly Func<AppSettings> _settingsAccessor;
    private readonly object _syncRoot = new();

    public ChatHistoryStore(
        AppPaths paths,
        SecretProtector protector,
        Func<AppSettings>? settingsAccessor = null)
    {
        _chatFile = Path.Combine(paths.RootDirectory, "chat-history.json");
        _protector = protector;
        _settingsAccessor = settingsAccessor ?? (() => new AppSettings());
    }

    public string ChatFile => _chatFile;

    public IReadOnlyList<ChatConversation> Load()
    {
        lock (_syncRoot)
        {
            var persisted = ReadPersisted();
            var settings = _settingsAccessor().ChatHistory;
            var migratedLegacyTitles = false;
            foreach (var conversation in persisted.Where(conversation =>
                         string.IsNullOrWhiteSpace(conversation.ProtectedTitle) &&
                         !string.IsNullOrWhiteSpace(conversation.Title)))
            {
                conversation.ProtectedTitle = _protector.Protect(conversation.Title);
                conversation.Title = string.Empty;
                migratedLegacyTitles = true;
            }
            var cutoff = settings.RetentionDays > 0
                ? DateTimeOffset.Now.AddDays(-settings.RetentionDays)
                : DateTimeOffset.MinValue;
            var removedExpired = persisted.RemoveAll(conversation =>
                conversation.UpdatedAt < cutoff);
            var beforeLimit = persisted.Count;
            var ordered = persisted
                .OrderByDescending(conversation => conversation.UpdatedAt)
                .ToList();
            if (settings.MaximumConversations > 0 &&
                ordered.Count > settings.MaximumConversations)
            {
                ordered.RemoveRange(
                    settings.MaximumConversations,
                    ordered.Count - settings.MaximumConversations);
            }
            var trimmedByLimit = beforeLimit != ordered.Count;
            if (migratedLegacyTitles || removedExpired > 0 || trimmedByLimit)
            {
                WritePersisted(ordered);
            }

            return ordered
                .Select(ToConversation)
                .Where(conversation => conversation.Messages.Count > 0)
                .OrderByDescending(conversation => conversation.UpdatedAt)
                .ToList();
        }
    }

    public void Upsert(ChatConversation conversation)
    {
        var settings = _settingsAccessor().ChatHistory;
        if (!settings.Enabled)
        {
            return;
        }

        lock (_syncRoot)
        {
            var conversations = ReadPersisted();
            var index = conversations.FindIndex(item =>
                string.Equals(item.Id, conversation.Id, StringComparison.Ordinal));
            var stored = ToStored(conversation);
            if (index >= 0)
            {
                conversations[index] = stored;
            }
            else
            {
                conversations.Add(stored);
            }

            var cutoff = settings.RetentionDays > 0
                ? DateTimeOffset.Now.AddDays(-settings.RetentionDays)
                : DateTimeOffset.MinValue;
            conversations.RemoveAll(item => item.UpdatedAt < cutoff);
            conversations = conversations
                .OrderByDescending(item => item.UpdatedAt)
                .ToList();
            if (settings.MaximumConversations > 0 &&
                conversations.Count > settings.MaximumConversations)
            {
                conversations.RemoveRange(
                    settings.MaximumConversations,
                    conversations.Count - settings.MaximumConversations);
            }

            WritePersisted(conversations);
        }
    }

    public void Delete(string conversationId)
    {
        lock (_syncRoot)
        {
            var conversations = ReadPersisted();
            conversations.RemoveAll(item =>
                string.Equals(item.Id, conversationId, StringComparison.Ordinal));
            WritePersisted(conversations);
        }
    }

    public void Clear()
    {
        lock (_syncRoot)
        {
            if (File.Exists(_chatFile))
            {
                File.Delete(_chatFile);
            }
        }
    }

    public ChatHistoryStatistics GetStatistics()
    {
        lock (_syncRoot)
        {
            var conversations = ReadPersisted();
            return new ChatHistoryStatistics(
                conversations.Count,
                File.Exists(_chatFile) ? new FileInfo(_chatFile).Length : 0,
                conversations.Count == 0
                    ? null
                    : conversations.Min(conversation => conversation.UpdatedAt),
                conversations.Count == 0
                    ? null
                    : conversations.Max(conversation => conversation.UpdatedAt));
        }
    }

    public int ApplyPolicy()
    {
        lock (_syncRoot)
        {
            var settings = _settingsAccessor().ChatHistory;
            var conversations = ReadPersisted();
            var originalCount = conversations.Count;
            var cutoff = settings.RetentionDays > 0
                ? DateTimeOffset.Now.AddDays(-settings.RetentionDays)
                : DateTimeOffset.MinValue;
            conversations.RemoveAll(conversation =>
                conversation.UpdatedAt < cutoff);
            conversations = conversations
                .OrderByDescending(conversation => conversation.UpdatedAt)
                .ToList();
            if (settings.MaximumConversations > 0 &&
                conversations.Count > settings.MaximumConversations)
            {
                conversations.RemoveRange(
                    settings.MaximumConversations,
                    conversations.Count - settings.MaximumConversations);
            }

            var removed = originalCount - conversations.Count;
            if (removed > 0)
            {
                WritePersisted(conversations);
            }
            return removed;
        }
    }

    private List<StoredConversation> ReadPersisted()
    {
        if (!File.Exists(_chatFile))
        {
            return [];
        }

        try
        {
            var json = File.ReadAllText(_chatFile, Encoding.UTF8);
            return JsonSerializer.Deserialize<List<StoredConversation>>(json, JsonOptions)
                   ?? [];
        }
        catch (JsonException)
        {
            LocalFileRecovery.Quarantine(_chatFile);
            return [];
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private void WritePersisted(List<StoredConversation> conversations)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_chatFile) ?? ".");
        var temporaryFile = _chatFile + ".tmp";
        try
        {
            File.WriteAllText(
                temporaryFile,
                JsonSerializer.Serialize(conversations, JsonOptions),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temporaryFile, _chatFile, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryFile))
            {
                File.Delete(temporaryFile);
            }
        }
    }

    private StoredConversation ToStored(ChatConversation conversation)
    {
        var webAccessMode = WebAccessModes.Normalize(conversation.WebAccessMode);
        if (!WebAccessModes.IsEnabled(webAccessMode) &&
            conversation.WebAccessEnabled)
        {
            webAccessMode = WebAccessModes.Always;
        }
        return new StoredConversation
        {
            Id = conversation.Id,
            Title = string.Empty,
            ProtectedTitle = _protector.Protect(conversation.Title),
            ModelProfileId = conversation.ModelProfileId,
            PromptPresetId = conversation.PromptPresetId,
            ProtectedContextText = _protector.Protect(conversation.ContextText),
            WebAccessEnabled = WebAccessModes.IsEnabled(webAccessMode),
            WebAccessMode = webAccessMode,
            ReasoningEffort = ReasoningEfforts.Normalize(conversation.ReasoningEffort),
            CreatedAt = conversation.CreatedAt,
            UpdatedAt = conversation.UpdatedAt,
            Messages = conversation.Messages.Select(message => new StoredMessage
            {
                Id = message.Id,
                Role = message.Role,
                CreatedAt = message.CreatedAt,
                ProtectedContent = _protector.Protect(message.Content),
                ProtectedReasoningContent =
                    _protector.Protect(message.ReasoningContent)
            }).ToList()
        };
    }

    private ChatConversation ToConversation(StoredConversation stored)
    {
        var webAccessMode = WebAccessModes.Normalize(stored.WebAccessMode);
        if (!WebAccessModes.IsEnabled(webAccessMode) && stored.WebAccessEnabled)
        {
            webAccessMode = WebAccessModes.Always;
        }
        var conversation = new ChatConversation
        {
            Id = stored.Id,
            Title = string.IsNullOrWhiteSpace(stored.ProtectedTitle)
                ? stored.Title
                : _protector.Unprotect(stored.ProtectedTitle),
            ModelProfileId = stored.ModelProfileId,
            PromptPresetId = stored.PromptPresetId,
            ContextText = _protector.Unprotect(stored.ProtectedContextText),
            WebAccessEnabled = WebAccessModes.IsEnabled(webAccessMode),
            WebAccessMode = webAccessMode,
            ReasoningEffort = ReasoningEfforts.Normalize(stored.ReasoningEffort),
            CreatedAt = stored.CreatedAt,
            UpdatedAt = stored.UpdatedAt,
            Messages = stored.Messages
                .Select(message => new ChatConversationMessage
                {
                    Id = message.Id,
                    Role = message.Role,
                    CreatedAt = message.CreatedAt,
                    Content = _protector.Unprotect(message.ProtectedContent),
                    ReasoningContent =
                        _protector.Unprotect(message.ProtectedReasoningContent)
                })
                .Where(message => !string.IsNullOrWhiteSpace(message.Content))
                .ToList()
        };
        ChatTitleGenerator.ApplyIfAutomatic(conversation);
        return conversation;
    }

    private sealed class StoredConversation
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string ProtectedTitle { get; set; } = string.Empty;
        public string ModelProfileId { get; set; } = string.Empty;
        public string PromptPresetId { get; set; } = string.Empty;
        public string ProtectedContextText { get; set; } = string.Empty;
        public bool WebAccessEnabled { get; set; }
        public string WebAccessMode { get; set; } = WebAccessModes.Off;
        public string ReasoningEffort { get; set; } = ReasoningEfforts.Off;
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset UpdatedAt { get; set; }
        public List<StoredMessage> Messages { get; set; } = [];
    }

    private sealed class StoredMessage
    {
        public string Id { get; set; } = string.Empty;
        public string Role { get; set; } = "user";
        public string ProtectedContent { get; set; } = string.Empty;
        public string ProtectedReasoningContent { get; set; } = string.Empty;
        public DateTimeOffset CreatedAt { get; set; }
    }
}

public sealed record ChatHistoryStatistics(
    int ConversationCount,
    long FileBytes,
    DateTimeOffset? OldestUpdatedAt,
    DateTimeOffset? NewestUpdatedAt);
