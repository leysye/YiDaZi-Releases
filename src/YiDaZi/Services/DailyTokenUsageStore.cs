using System.Text;
using System.Text.Json;

namespace YiDaZi.Services;

public enum TokenUsageScope
{
    AutoSelection,
    Workspace
}

public sealed record DailyTokenUsage(
    DateOnly Date,
    long AutoSelectionTokens,
    int AutoSelectionRequests,
    long WorkspaceTokens,
    int WorkspaceRequests)
{
    public long TokensFor(TokenUsageScope scope)
    {
        return scope == TokenUsageScope.AutoSelection
            ? AutoSelectionTokens
            : WorkspaceTokens;
    }

    public int RequestsFor(TokenUsageScope scope)
    {
        return scope == TokenUsageScope.AutoSelection
            ? AutoSelectionRequests
            : WorkspaceRequests;
    }
}

public sealed record TokenBudgetReservation(
    Guid Id,
    DateOnly Date,
    TokenUsageScope Scope,
    int EstimatedTokens);

public sealed class DailyTokenUsageStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _usageFile;
    private readonly object _syncRoot = new();
    private readonly Dictionary<Guid, TokenBudgetReservation> _pending = [];

    public DailyTokenUsageStore(AppPaths paths)
    {
        _usageFile = Path.Combine(paths.RootDirectory, "daily-token-usage.json");
    }

    public string UsageFile => _usageFile;

    public DailyTokenUsage GetToday()
    {
        lock (_syncRoot)
        {
            return ReadToday();
        }
    }

    public bool TryReserve(
        TokenUsageScope scope,
        int estimatedTokens,
        int dailyLimit,
        out TokenBudgetReservation? reservation)
    {
        var estimate = Math.Max(1, estimatedTokens);
        lock (_syncRoot)
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            var current = ReadToday(today);
            var pendingTokens = _pending.Values
                .Where(item => item.Date == today && item.Scope == scope)
                .Sum(item => (long)item.EstimatedTokens);
            if (dailyLimit > 0 &&
                current.TokensFor(scope) + pendingTokens + estimate > dailyLimit)
            {
                reservation = null;
                return false;
            }

            reservation = new TokenBudgetReservation(
                Guid.NewGuid(),
                today,
                scope,
                estimate);
            _pending[reservation.Id] = reservation;
            return true;
        }
    }

    public void Complete(TokenBudgetReservation reservation, int actualTokens)
    {
        lock (_syncRoot)
        {
            if (!_pending.Remove(reservation.Id))
            {
                return;
            }
            if (reservation.Date != DateOnly.FromDateTime(DateTime.Now))
            {
                return;
            }

            var current = ReadToday(reservation.Date);
            var tokens = Math.Max(1, actualTokens);
            var updated = reservation.Scope switch
            {
                TokenUsageScope.AutoSelection => current with
                {
                    AutoSelectionTokens = current.AutoSelectionTokens + tokens,
                    AutoSelectionRequests = current.AutoSelectionRequests + 1
                },
                TokenUsageScope.Workspace => current with
                {
                    WorkspaceTokens = current.WorkspaceTokens + tokens,
                    WorkspaceRequests = current.WorkspaceRequests + 1
                },
                _ => current
            };
            try
            {
                Write(updated);
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException)
            {
                StartupTrace.Write($"Token usage write failed: {exception.GetType().Name}");
            }
        }
    }

    public void Refund(TokenBudgetReservation? reservation)
    {
        if (reservation is null)
        {
            return;
        }
        lock (_syncRoot)
        {
            _pending.Remove(reservation.Id);
        }
    }

    public static int EstimateRequestTokens(string text, int extraTokens = 0)
    {
        return Math.Max(1, ModelContextBudgetService.EstimateTokens(text) + 512 + Math.Max(0, extraTokens));
    }

    public static int EstimateCompletedTokens(string source, string result)
    {
        return Math.Max(
            1,
            ModelContextBudgetService.EstimateTokens(source) +
            ModelContextBudgetService.EstimateTokens(result) +
            512);
    }

    private DailyTokenUsage ReadToday()
    {
        return ReadToday(DateOnly.FromDateTime(DateTime.Now));
    }

    private DailyTokenUsage ReadToday(DateOnly today)
    {
        if (!File.Exists(_usageFile))
        {
            return new DailyTokenUsage(today, 0, 0, 0, 0);
        }

        try
        {
            var json = File.ReadAllText(_usageFile, Encoding.UTF8);
            var stored = JsonSerializer.Deserialize<DailyTokenUsage>(json, JsonOptions);
            return stored is null || stored.Date != today
                ? new DailyTokenUsage(today, 0, 0, 0, 0)
                : stored;
        }
        catch (JsonException)
        {
            LocalFileRecovery.Quarantine(_usageFile);
            return new DailyTokenUsage(today, 0, 0, 0, 0);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            return new DailyTokenUsage(today, 0, 0, 0, 0);
        }
    }

    private void Write(DailyTokenUsage usage)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_usageFile) ?? ".");
        var temporaryFile = _usageFile + ".tmp";
        try
        {
            File.WriteAllText(
                temporaryFile,
                JsonSerializer.Serialize(usage, JsonOptions),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temporaryFile, _usageFile, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryFile))
            {
                File.Delete(temporaryFile);
            }
        }
    }
}
