using YiDaZi.Models;

namespace YiDaZi.Services;

public static class SettingsMigrationService
{
    public static bool Apply(AppSettings settings)
    {
        var changed = false;
        settings.Prompts ??= new PromptSettings();
        settings.Screenshots ??= new ScreenshotSettings();
        settings.Offline ??= new OfflineSettings();
        settings.ApplicationStartup ??= new ApplicationStartupSettings();
        settings.ApiConfiguration ??= new UnifiedApiSettings();
        settings.ChatHistory ??= new ChatHistorySettings();
        settings.Updates ??= new UpdateSettings();
        settings.Prompts.ModelAdditionalPrompts ??=
            new Dictionary<string, string>(StringComparer.Ordinal);
        if (!settings.Prompts.Initialized)
        {
            settings.Prompts.GeneralAdditionalPrompt =
                settings.Ai?.AdditionalPrompt?.Trim() ?? string.Empty;
            settings.Prompts.HyMt2AdditionalPrompt = string.Empty;
            settings.Prompts.Initialized = true;
            changed = true;
        }

        if (string.IsNullOrWhiteSpace(settings.DefaultTone))
        {
            settings.DefaultTone = "neutral";
            changed = true;
        }

        if (string.IsNullOrWhiteSpace(settings.TextTaskModelMode))
        {
            settings.TextTaskModelMode = TextTaskModelModes.Auto;
            changed = true;
        }

        settings.SelectionToolbar ??= new SelectionToolbarSettings();
        var normalizedSelectionActions = SelectionActionCatalog.Normalize(
            settings.SelectionToolbar.Actions);
        if (!settings.SelectionToolbar.Actions.SequenceEqual(
                normalizedSelectionActions,
                StringComparer.OrdinalIgnoreCase))
        {
            settings.SelectionToolbar.Actions = normalizedSelectionActions.ToList();
            changed = true;
        }

        if (settings.Screenshots.MiddleDragThresholdPixels is < 6 or > 8)
        {
            settings.Screenshots.MiddleDragThresholdPixels = 8;
            changed = true;
        }

        if (settings.Screenshots.MinimumSelectionPixels < 8)
        {
            settings.Screenshots.MinimumSelectionPixels = 12;
            changed = true;
        }

        var normalizedMiddleMode = MiddleCaptureModes.Normalize(
            settings.Screenshots.MiddleButtonTriggerMode);
        if (!string.Equals(
                settings.Screenshots.MiddleButtonTriggerMode,
                normalizedMiddleMode,
                StringComparison.Ordinal))
        {
            settings.Screenshots.MiddleButtonTriggerMode = normalizedMiddleMode;
            changed = true;
        }

        if (settings.SchemaVersion < 2)
        {
            settings.SchemaVersion = 2;
            changed = true;
        }

        if (settings.SchemaVersion < 3)
        {
            settings.SchemaVersion = 3;
            changed = true;
        }

        if (UnifiedApiMigrationService.Apply(settings))
        {
            changed = true;
        }

        foreach (var route in settings.ApiConfiguration.TaskRoutes)
        {
            var normalizedEffort = ReasoningEfforts.Normalize(route.ReasoningEffort);
            if (!string.Equals(
                    route.ReasoningEffort,
                    normalizedEffort,
                    StringComparison.Ordinal))
            {
                route.ReasoningEffort = normalizedEffort;
                changed = true;
            }
        }

        if (settings.SchemaVersion < 4)
        {
            settings.SchemaVersion = 4;
            changed = true;
        }

        if (settings.SchemaVersion < 5)
        {
            settings.SchemaVersion = 5;
            changed = true;
        }

        if (settings.SchemaVersion < 6)
        {
            settings.SchemaVersion = 6;
            changed = true;
        }

        if (settings.SchemaVersion < 7)
        {
            settings.SchemaVersion = 7;
            changed = true;
        }

        if (settings.SchemaVersion < 8)
        {
            settings.SchemaVersion = 8;
            changed = true;
        }

        if (settings.SchemaVersion < 9)
        {
            settings.SelectionToolbar.AutoTranslateDailyTokenLimit =
                settings.SelectionToolbar.AutoTranslateDailyCharacterLimit;
            if (settings.WorkspaceDailyTokenLimit < 0)
            {
                settings.WorkspaceDailyTokenLimit = 0;
            }
            settings.SchemaVersion = 9;
            changed = true;
        }

        if (settings.SchemaVersion < 10)
        {
            foreach (var route in settings.ApiConfiguration.TaskRoutes)
            {
                var mode = WebAccessModes.Normalize(route.WebAccessMode);
                if (!WebAccessModes.IsEnabled(mode) && route.WebAccessEnabled)
                {
                    mode = WebAccessModes.Always;
                }
                route.WebAccessMode = mode;
                route.WebAccessEnabled = WebAccessModes.IsEnabled(mode);
            }
            settings.SchemaVersion = 10;
            changed = true;
        }

        if (settings.SchemaVersion < 11)
        {
            foreach (var model in settings.ApiConfiguration.Models.Where(model =>
                         HyMt2PromptBuilder.IsTencentHyMt2Model(model.ModelId)))
            {
                if (!model.Capabilities.SequenceEqual(
                        ModelCapabilities.General,
                        StringComparer.OrdinalIgnoreCase))
                {
                    model.Capabilities = [.. ModelCapabilities.General];
                    changed = true;
                }
                if (model.SupportsThinking)
                {
                    model.SupportsThinking = false;
                    changed = true;
                }
            }
            settings.SchemaVersion = 11;
            changed = true;
        }

        return changed;
    }
}
