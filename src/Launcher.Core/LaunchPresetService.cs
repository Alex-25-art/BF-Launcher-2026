namespace Launcher.Core;

public static class LaunchPresetService
{
    public const string DefaultBf4BotsId = "preset-bf4-bots";
    public const string DefaultBf3BotsId = "preset-bf3-bots";
    public const string DefaultBattlelogId = "preset-battlelog";
    public const string DefaultBf4NormalId = "preset-bf4-normal";

    public static List<ServiceDefinition> LaunchableServices(Profile profile) =>
        profile.Services
            .Where(s => s.Selectable || s.IsBotServer)
            .OrderBy(s => s.IsBotServer ? 0 : 1)
            .ThenBy(s => s.Order)
            .ToList();

    public static bool EnsureDefaults(Profile profile, LauncherSettings settings, string language)
    {
        if (settings.LaunchPresets is not null) return false;
        var list = new List<LaunchPreset>();
        var services = profile.Services;
        var bf4Bots = services.FirstOrDefault(s => s.IsBotServer && string.Equals(s.GameKey, "bf4", StringComparison.OrdinalIgnoreCase));
        if (bf4Bots is not null)
            list.Add(new LaunchPreset
            {
                Id = DefaultBf4BotsId,
                Name = Localization.T(language, "preset.default.bf4_bots"),
                ServiceIds = new List<string> { bf4Bots.Id },
                OpenBattlelog = true,
            });
        var bf3Bots = services.FirstOrDefault(s => s.IsBotServer && string.Equals(s.GameKey, "bf3", StringComparison.OrdinalIgnoreCase));
        if (bf3Bots is not null)
            list.Add(new LaunchPreset
            {
                Id = DefaultBf3BotsId,
                Name = Localization.T(language, "preset.default.bf3_bots"),
                ServiceIds = new List<string> { bf3Bots.Id },
                OpenBattlelog = true,
            });
        list.Add(new LaunchPreset
        {
            Id = DefaultBattlelogId,
            Name = Localization.T(language, "preset.default.battlelog"),
            ServiceIds = new List<string>(),
            OpenBattlelog = true,
        });
        var bf4Normal = services
            .Where(s => !s.IsBotServer && s.Selectable && string.Equals(s.GameKey, "bf4", StringComparison.OrdinalIgnoreCase))
            .OrderBy(s => s.Order)
            .FirstOrDefault();
        if (bf4Normal is not null)
            list.Add(new LaunchPreset
            {
                Id = DefaultBf4NormalId,
                Name = Localization.T(language, "preset.default.bf4_normal"),
                ServiceIds = new List<string> { bf4Normal.Id },
                OpenBattlelog = true,
            });
        settings.LaunchPresets = list;
        settings.SelectedPresetId = list.FirstOrDefault()?.Id;
        return true;
    }

    public static string NewId() => "preset-" + Guid.NewGuid().ToString("N").Substring(0, 8);

    public static LaunchPreset? Find(LauncherSettings settings, string? query)
    {
        if (string.IsNullOrWhiteSpace(query) || settings.LaunchPresets is null) return null;
        var q = query.Trim();
        return settings.LaunchPresets.FirstOrDefault(p => string.Equals(p.Id, q, StringComparison.OrdinalIgnoreCase))
            ?? settings.LaunchPresets.FirstOrDefault(p => string.Equals((p.Name ?? "").Trim(), q, StringComparison.OrdinalIgnoreCase));
    }

    public static LaunchPreset? Selected(LauncherSettings settings)
    {
        if (settings.LaunchPresets is null || settings.LaunchPresets.Count == 0) return null;
        return Find(settings, settings.SelectedPresetId) ?? settings.LaunchPresets[0];
    }

    public static LaunchPreset Clone(LaunchPreset preset) => new()
    {
        Id = preset.Id,
        Name = preset.Name,
        ServiceIds = (preset.ServiceIds ?? new List<string>()).ToList(),
        OpenBattlelog = preset.OpenBattlelog,
    };

    public static string Validate(Profile profile, LaunchPreset preset, IEnumerable<LaunchPreset> all, string language)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);
        var name = (preset?.Name ?? "").Trim();
        if (name.Length == 0) return T("preset.err_name_required");
        var id = (preset!.Id ?? "").Trim();
        if (all.Any(p => !ReferenceEquals(p, preset) &&
                         !string.Equals(p.Id ?? "", id, StringComparison.OrdinalIgnoreCase) &&
                         string.Equals((p.Name ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase)))
            return T("preset.err_name_duplicate");
        var ids = (preset.ServiceIds ?? new List<string>())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var defs = new List<ServiceDefinition>();
        foreach (var sid in ids)
        {
            var def = profile.Services.FirstOrDefault(s => string.Equals(s.Id, sid, StringComparison.OrdinalIgnoreCase));
            if (def is null || (!def.Selectable && !def.IsBotServer)) return T("preset.err_unknown_service", sid);
            defs.Add(def);
        }
        for (var i = 0; i < defs.Count; i++)
        {
            for (var j = i + 1; j < defs.Count; j++)
            {
                var a = defs[i];
                var b = defs[j];
                if (a.IsBotServer != b.IsBotServer &&
                    string.Equals(a.GameKey, b.GameKey, StringComparison.OrdinalIgnoreCase))
                    return T("preset.err_conflict", a.Label, b.Label);
            }
        }
        if (defs.Count == 0 && !preset.OpenBattlelog) return T("preset.err_empty");
        return "";
    }
}
