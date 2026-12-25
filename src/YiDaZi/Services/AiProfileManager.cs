using YiDaZi.Models;

namespace YiDaZi.Services;

public static class AiProfileManager
{
    public static void EnsureActiveProfile(AppSettings settings)
    {
        settings.Ai ??= new AiTranslatorSettings();
        settings.AiProfiles ??= [];

        if (settings.AiProfiles.Count == 0)
        {
            if (settings.AiProfilesInitialized)
            {
                settings.ActiveAiProfileId = string.Empty;
                settings.Ai = CreateEmpty();
                return;
            }

            var initial = Clone(settings.Ai);
            initial.Id = CreateId();
            initial.Name = CreateName(initial);
            settings.AiProfiles.Add(initial);
            settings.ActiveAiProfileId = initial.Id;
            settings.Ai = Clone(initial);
            settings.AiProfilesInitialized = true;
            return;
        }

        var active = settings.AiProfiles.FirstOrDefault(profile =>
                         string.Equals(
                             profile.Id,
                             settings.ActiveAiProfileId,
                             StringComparison.Ordinal))
                     ?? settings.AiProfiles[0];
        if (string.IsNullOrWhiteSpace(active.Id))
        {
            active.Id = CreateId();
        }

        if (string.IsNullOrWhiteSpace(active.Name))
        {
            active.Name = CreateName(active);
        }

        settings.ActiveAiProfileId = active.Id;
        settings.Ai = Clone(active);
        settings.AiProfilesInitialized = true;
    }

    public static void CaptureActiveProfile(AppSettings settings)
    {
        if (settings.AiProfiles is null)
        {
            settings.AiProfiles = [];
        }

        if (settings.AiProfiles.Count == 0)
        {
            return;
        }

        var profiles = settings.AiProfiles;
        var active = profiles.FirstOrDefault(profile =>
            string.Equals(
                profile.Id,
                settings.ActiveAiProfileId,
                StringComparison.Ordinal));
        if (active is null)
        {
            return;
        }

        var snapshot = Clone(settings.Ai);
        snapshot.Id = active.Id;
        snapshot.Name = CreateName(snapshot);
        var index = profiles.IndexOf(active);
        profiles[index] = snapshot;
        settings.Ai = Clone(snapshot);
    }

    public static bool ActivateProfile(AppSettings settings, string profileId)
    {
        CaptureActiveProfile(settings);
        var target = settings.AiProfiles.FirstOrDefault(profile =>
            string.Equals(profile.Id, profileId, StringComparison.Ordinal));
        if (target is null)
        {
            return false;
        }

        settings.ActiveAiProfileId = target.Id;
        settings.Ai = Clone(target);
        return true;
    }

    public static AiTranslatorSettings CreateFromActive(AppSettings settings)
    {
        CaptureActiveProfile(settings);
        var created = Clone(settings.Ai);
        created.Id = CreateId();
        created.Name = CreateName(created);
        created.ProtectedApiKey = string.Empty;
        settings.AiProfiles.Add(created);
        settings.ActiveAiProfileId = created.Id;
        settings.Ai = Clone(created);
        return created;
    }

    public static bool DeleteActiveProfile(AppSettings settings)
    {
        CaptureActiveProfile(settings);
        if (settings.AiProfiles.Count <= 1)
        {
            // Deleting the final profile intentionally leaves no selected model.
        }

        settings.AiProfiles.RemoveAll(profile =>
            string.Equals(
                profile.Id,
                settings.ActiveAiProfileId,
                StringComparison.Ordinal));
        if (settings.AiProfiles.Count == 0)
        {
            settings.ActiveAiProfileId = string.Empty;
            settings.Ai = CreateEmpty();
            settings.AiProfilesInitialized = true;
            return true;
        }

        var successor = settings.AiProfiles[0];
        settings.ActiveAiProfileId = successor.Id;
        settings.Ai = Clone(successor);
        settings.AiProfilesInitialized = true;
        return true;
    }

    public static AiTranslatorSettings? GetActiveProfile(AppSettings settings)
    {
        return settings.AiProfiles.FirstOrDefault(profile =>
            string.Equals(
                profile.Id,
                settings.ActiveAiProfileId,
                StringComparison.Ordinal));
    }

    private static AiTranslatorSettings Clone(AiTranslatorSettings source)
    {
        return new AiTranslatorSettings
        {
            Id = source.Id,
            Name = source.Name,
            ProviderPreset = source.ProviderPreset,
            ApiFormat = source.ApiFormat,
            BaseUrl = source.BaseUrl,
            Model = source.Model,
            ProtectedApiKey = source.ProtectedApiKey,
            DisableThinking = source.DisableThinking,
            SupportsThinking = source.SupportsThinking,
            AdditionalPrompt = source.AdditionalPrompt
        };
    }

    private static string CreateName(AiTranslatorSettings settings)
    {
        return string.IsNullOrWhiteSpace(settings.Model)
            ? "未命名模型"
            : settings.Model.Trim();
    }

    private static AiTranslatorSettings CreateEmpty()
    {
        return new AiTranslatorSettings
        {
            ProviderPreset = AiProviderPresets.Custom,
            ApiFormat = AiApiFormats.Responses,
            BaseUrl = string.Empty,
            Model = string.Empty,
            ProtectedApiKey = string.Empty,
            DisableThinking = true,
            AdditionalPrompt = string.Empty
        };
    }

    private static string CreateId()
    {
        return Guid.NewGuid().ToString("N");
    }
}
