using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Launcher.Core;

public enum BotFieldKind
{
    Bool,
    Int,
    Double,
    Choice,
}

public sealed class BotSettingField
{
    public string Key { get; init; } = "";
    public string GroupKey { get; init; } = "";
    public string LabelKey { get; init; } = "";
    public string HintKey { get; init; } = "";
    public string Section { get; init; } = "";
    public BotFieldKind Kind { get; init; }
    public double Min { get; init; }
    public double Max { get; init; }
    public double Step { get; init; } = 1;
    public string Default { get; init; } = "";
    public string[] Choices { get; init; } = Array.Empty<string>();
    public string[] ChoiceLabelKeys { get; init; } = Array.Empty<string>();
}

public sealed class BotSettingsLoadResult
{
    public bool Ok { get; init; }
    public bool Available { get; init; }
    public string Message { get; init; } = "";
    public string IniPath { get; init; } = "";
    public string ApplyHintKey { get; init; } = "";
    public bool OverrideStale { get; init; }
    public Dictionary<string, string> Values { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

public static class BotSettingsService
{
    private const string BackupSuffix = ".launcher-bak";
    private const string GlobalHashPrefix = "# launcher-global-sha256: ";

    private static BotSettingField BoolField(string key, string group, string label, string section, string def = "1", string hint = "") => new()
    {
        Key = key,
        GroupKey = "botset.group." + group,
        LabelKey = "botset.f." + label,
        HintKey = hint.Length > 0 ? "botset.h." + hint : "",
        Section = section,
        Kind = BotFieldKind.Bool,
        Min = 0,
        Max = 1,
        Step = 1,
        Default = def,
    };

    private static BotSettingField IntField(string key, string group, string label, string section, int min, int max, int def, int step = 1, string hint = "") => new()
    {
        Key = key,
        GroupKey = "botset.group." + group,
        LabelKey = "botset.f." + label,
        HintKey = hint.Length > 0 ? "botset.h." + hint : "",
        Section = section,
        Kind = BotFieldKind.Int,
        Min = min,
        Max = max,
        Step = step,
        Default = def.ToString(CultureInfo.InvariantCulture),
    };

    private static BotSettingField DoubleField(string key, string group, string label, string section, double min, double max, double def, double step = 0.05, string hint = "") => new()
    {
        Key = key,
        GroupKey = "botset.group." + group,
        LabelKey = "botset.f." + label,
        HintKey = hint.Length > 0 ? "botset.h." + hint : "",
        Section = section,
        Kind = BotFieldKind.Double,
        Min = min,
        Max = max,
        Step = step,
        Default = def.ToString("0.###", CultureInfo.InvariantCulture),
    };

    private static BotSettingField ChoiceField(string key, string group, string label, string section, string def, (string Value, string LabelKey)[] choices, string hint = "") => new()
    {
        Key = key,
        GroupKey = "botset.group." + group,
        LabelKey = "botset.f." + label,
        HintKey = hint.Length > 0 ? "botset.h." + hint : "",
        Section = section,
        Kind = BotFieldKind.Choice,
        Min = 0,
        Max = choices.Length - 1,
        Step = 1,
        Default = def,
        Choices = choices.Select(c => c.Value).ToArray(),
        ChoiceLabelKeys = choices.Select(c => c.LabelKey).ToArray(),
    };

    private static readonly (string Value, string LabelKey)[] Bc2Difficulty =
    {
        ("1", "botset.opt.easy"),
        ("2", "botset.opt.normal"),
        ("3", "botset.opt.hard"),
    };

    private static readonly (string Value, string LabelKey)[] Levels =
    {
        ("easy", "botset.opt.easy"),
        ("normal", "botset.opt.normal"),
        ("hard", "botset.opt.hard"),
        ("veteran", "botset.opt.veteran"),
        ("elite", "botset.opt.elite"),
    };

    private static readonly (string Value, string LabelKey)[] AggressionChoices =
    {
        ("0", "botset.opt.aggr0"),
        ("1", "botset.opt.aggr1"),
        ("2", "botset.opt.aggr2"),
    };

    private static readonly (string Value, string LabelKey)[] Bc2VehicleChoices =
    {
        ("0", "botset.opt.veh0"),
        ("1", "botset.opt.veh1"),
        ("2", "botset.opt.veh2"),
    };

    private static readonly (string Value, string LabelKey)[] Bc2ChatChoices =
    {
        ("0", "botset.opt.chat0"),
        ("1", "botset.opt.chat1"),
        ("2", "botset.opt.chat2"),
    };

    private static readonly List<BotSettingField> Bc2Fields = new()
    {
        IntField("FillTeamsTo", "bots", "fill_teams", "Bots", 0, 32, 0),
        IntField("RespawnDelay", "bots", "respawn_delay", "Bots", 1, 30, 6),
        ChoiceField("Difficulty", "bots", "difficulty", "Bots", "2", Bc2Difficulty),
        DoubleField("AimError", "bots", "aim_error", "Bots", 0.1, 3, 1.0),
        BoolField("Grenades", "bots", "grenades", "Bots", "1"),
        BoolField("UnlockAll", "behaviour", "unlock_all", "Behaviour", "1"),
        BoolField("Equipment", "behaviour", "equipment", "Behaviour", "1"),
        BoolField("Revive", "behaviour", "revive", "Behaviour", "1"),
        IntField("GroupSize", "behaviour", "group_size", "Behaviour", 1, 16, 4),
        ChoiceField("Vehicles", "behaviour", "vehicles", "Behaviour", "2", Bc2VehicleChoices),
        BoolField("Helicopters", "behaviour", "helicopters", "Behaviour", "1"),
        DoubleField("BotDamage", "behaviour", "bot_damage", "Behaviour", 0.25, 4, 1.2),
        ChoiceField("BotChat", "behaviour", "bot_chat", "Behaviour", "1", Bc2ChatChoices),
        BoolField("Learning", "behaviour", "learning", "Behaviour", "1"),
        BoolField("RushObjectives", "behaviour", "rush_objectives", "Behaviour", "1"),
        BoolField("KeepBotPlayers", "experimental", "keep_players", "Experimental", "1"),
    };

    private static readonly List<BotSettingField> Bf3Fields = new()
    {
        ChoiceField("Difficulty", "combat", "difficulty", "AltBotMod", "elite", Levels),
        BoolField("RandomDifficulty", "combat", "random_difficulty", "AltBotMod", "0"),
        ChoiceField("Aggression", "combat", "aggression", "AltBotMod", "2", AggressionChoices),
        DoubleField("BotDamage", "combat", "bot_damage", "AltBotMod", 0.25, 4, 1.5),
        DoubleField("BotTicketCost", "combat", "bot_ticket_cost", "AltBotMod", 0, 2, 0.5),
        BoolField("WeaponVariety", "combat", "weapon_variety", "CombatAI", "1"),
        BoolField("BotNames", "combat", "bot_names", "AltBotMod", "1"),
        BoolField("ClassSupport", "classes", "class_support", "CombatAI", "1"),
        BoolField("GadgetVariety", "classes", "gadget_variety", "AltBotMod", "1"),
        BoolField("LockOnAssist", "classes", "lock_on_assist", "AltBotMod", "1"),
        BoolField("LockOnLaunchers", "classes", "lock_on_launchers", "AltBotMod", "1"),
        BoolField("SavedRoutes", "movement", "saved_routes", "AltBotMod", "1"),
        BoolField("ObjectiveMesh", "movement", "objective_mesh", "AltBotMod", "1"),
        BoolField("Driving", "vehicles", "driving", "VehicleAI", "1"),
        BoolField("ArmoredVehicles", "vehicles", "armored", "VehicleAI", "1"),
        BoolField("Boats", "vehicles", "boats", "VehicleAI", "1"),
        BoolField("Jets", "vehicles", "jets", "AircraftAI", "1"),
        BoolField("Helicopters", "vehicles", "helicopters", "AircraftAI", "1"),
        BoolField("Learning", "learning", "learning", "CombatAI", "1"),
        BoolField("LearnFromPlayers", "learning", "learn_players", "CombatAI", "1"),
        BoolField("LiveMap", "learning", "live_map", "CombatAI", "1"),
    };

    private static readonly List<BotSettingField> BfhFields = new()
    {
        ChoiceField("Difficulty", "thugbot", "difficulty", "Thugbot", "hard", Levels),
        ChoiceField("Aggression", "thugbot", "aggression", "Thugbot", "2", AggressionChoices),
        DoubleField("DefendShare", "thugbot", "defend_share", "Thugbot", 0, 0.8, 0.15),
        BoolField("Combat", "thugbot", "combat", "Thugbot", "1"),
        BoolField("Peek", "thugbot", "peek", "Thugbot", "1"),
        BoolField("Vehicles", "thugbot", "vehicles", "Thugbot", "0"),
        BoolField("HeliFly", "thugbot", "heli_fly", "Thugbot", "1"),
        IntField("VehicleDamageToHumans", "thugbot", "vehicle_damage", "Thugbot", 0, 400, 100, 25),
        BoolField("AimLearn", "thugbot", "aim_learn", "Thugbot", "0"),
        DoubleField("AimLearnMaxSkill", "thugbot", "aim_learn_max", "Thugbot", 0, 1, 1, 0.25),
        BoolField("BotChat", "thugbot", "bot_chat2", "Thugbot", "1"),
        BoolField("BotBanter", "thugbot", "banter", "Thugbot", "1"),
    };

    public static bool Supports(string gameKey) => gameKey is "bc2" or "bf3" or "bfh";

    public static List<BotSettingField> FieldsFor(string gameKey) => gameKey switch
    {
        "bc2" => Bc2Fields,
        "bf3" => Bf3Fields,
        "bfh" => BfhFields,
        _ => new List<BotSettingField>(),
    };

    public static string PhoenixIniPath(string root, ServiceDefinition def)
    {
        var folder = !string.IsNullOrWhiteSpace(def.BotMod?.Folder) && Directory.Exists(def.BotMod!.Folder)
            ? def.BotMod!.Folder
            : Path.Combine(root, "Bots", "Project-Phoenix-BC2-3.1.1");
        return Path.Combine(folder, "phoenix.ini");
    }

    public static string ThugbotIniPath(string root) => Path.Combine(root, "Battlefield_BFH_Server", "Thugbot.ini");

    public static string Bf3GlobalIniPath(string root) => Path.Combine(root, "BotMod", "enhanced.ini");

    public static int Bf3GamePort(ServiceDefinition def) => def.Ports.Length > 0 ? def.Ports[0] : 0;

    public static string Bf3InstanceIniPath(string root, ServiceDefinition def) =>
        Path.Combine(root, "BotMod", "enhanced_" + Bf3GamePort(def).ToString(CultureInfo.InvariantCulture) + ".ini");

    private static string Bf3CmdPath(string root, ServiceDefinition def) =>
        Path.Combine(root, "Battlefield_3_Server", "BotMod_" + Bf3GamePort(def).ToString(CultureInfo.InvariantCulture) + ".cmd");

    public static List<string> CandidateFiles(string root, ServiceDefinition def)
    {
        var files = new List<string>();
        switch (def.GameKey)
        {
            case "bc2":
                files.Add(PhoenixIniPath(root, def));
                break;
            case "bf3":
                files.Add(Bf3GlobalIniPath(root));
                files.Add(Bf3InstanceIniPath(root, def));
                break;
            case "bfh":
                files.Add(ThugbotIniPath(root));
                break;
        }
        return files;
    }

    public static BotSettingsLoadResult Load(string root, ServiceDefinition def)
    {
        var game = def.GameKey;
        if (!Supports(game))
            return new BotSettingsLoadResult { Ok = true, Available = false };
        var fields = FieldsFor(game);
        if (game == "bc2")
        {
            var path = PhoenixIniPath(root, def);
            if (!File.Exists(path)) return Unavailable("botset.err_file_missing", path);
            var map = ParseIni(File.ReadAllLines(path, Encoding.UTF8));
            return new BotSettingsLoadResult
            {
                Ok = true,
                Available = true,
                IniPath = path,
                ApplyHintKey = "botset.hint_restart",
                Values = EffectiveValues(fields, map, null),
            };
        }
        if (game == "bf3")
        {
            var globalPath = Bf3GlobalIniPath(root);
            if (!File.Exists(globalPath)) return Unavailable("botset.err_file_missing", globalPath);
            var global = ParseIni(File.ReadAllLines(globalPath, Encoding.UTF8));
            var instancePath = Bf3InstanceIniPath(root, def);
            var instanceExists = File.Exists(instancePath);
            var instanceLines = instanceExists ? File.ReadAllLines(instancePath, Encoding.UTF8) : Array.Empty<string>();
            var instance = ParseIni(instanceLines);
            return new BotSettingsLoadResult
            {
                Ok = true,
                Available = true,
                IniPath = instancePath,
                ApplyHintKey = "botset.hint_bf3",
                Values = EffectiveValues(fields, global, instance),
                OverrideStale = instanceExists && IsBf3OverrideStale(globalPath, instancePath, instanceLines),
            };
        }
        var thugIni = ThugbotIniPath(root);
        Dictionary<string, string> thugMap;
        if (File.Exists(thugIni)) thugMap = ParseIni(File.ReadAllLines(thugIni, Encoding.UTF8));
        else
        {
            var template = ThugbotTemplatePath(root, def);
            if (!File.Exists(template)) return Unavailable("botset.err_file_missing", thugIni);
            thugMap = ParseIni(File.ReadAllLines(template, Encoding.UTF8));
        }
        return new BotSettingsLoadResult
        {
            Ok = true,
            Available = true,
            IniPath = thugIni,
            ApplyHintKey = "botset.hint_thugbot",
            Values = EffectiveValues(fields, thugMap, null),
        };
    }

    private static bool IsBf3OverrideStale(string globalPath, string instancePath, string[] instanceLines)
    {
        var stored = ReadGlobalHashMarker(instanceLines);
        if (stored.Length > 0)
        {
            try { return !string.Equals(stored, FileSha256(globalPath), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }
        try { return File.GetLastWriteTimeUtc(globalPath) > File.GetLastWriteTimeUtc(instancePath).AddSeconds(1); }
        catch { return false; }
    }

    public static string BackupFilePath(string root, ServiceDefinition def)
    {
        var path = def.GameKey switch
        {
            "bc2" => PhoenixIniPath(root, def),
            "bf3" => Bf3InstanceIniPath(root, def),
            "bfh" => ThugbotIniPath(root),
            _ => "",
        };
        return path.Length == 0 ? "" : path + BackupSuffix;
    }

    public static bool HasBackup(string root, ServiceDefinition def)
    {
        var path = BackupFilePath(root, def);
        return path.Length > 0 && File.Exists(path);
    }

    public static Dictionary<string, string>? LoadBackupValues(string root, ServiceDefinition def)
    {
        var game = def.GameKey;
        if (!Supports(game)) return null;
        var backup = BackupFilePath(root, def);
        if (backup.Length == 0 || !File.Exists(backup)) return null;
        try
        {
            var fields = FieldsFor(game);
            var map = ParseIni(File.ReadAllLines(backup, Encoding.UTF8));
            if (game == "bf3")
            {
                var globalPath = Bf3GlobalIniPath(root);
                var global = File.Exists(globalPath)
                    ? ParseIni(File.ReadAllLines(globalPath, Encoding.UTF8))
                    : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                return EffectiveValues(fields, global, map);
            }
            return EffectiveValues(fields, map, null);
        }
        catch
        {
            return null;
        }
    }

    private static string ThugbotTemplatePath(string root, ServiceDefinition def)
    {
        if (!string.IsNullOrWhiteSpace(def.BotMod?.Folder))
        {
            var p = Path.Combine(def.BotMod!.Folder, "Thugbot.ini");
            if (File.Exists(p)) return p;
        }
        return Path.Combine(root, "Bots", "Battlefield-Hardline-Bots", "Thugbot.ini");
    }

    private static BotSettingsLoadResult Unavailable(string messageKey, string path) => new()
    {
        Ok = true,
        Available = false,
        Message = messageKey,
        IniPath = path,
        Values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
    };

    private static Dictionary<string, string> EffectiveValues(List<BotSettingField> fields, Dictionary<string, string> baseMap, Dictionary<string, string>? overrides)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in fields)
        {
            string? raw = null;
            if (overrides is not null && overrides.TryGetValue(f.Key, out var ov) && Normalize(f, ov) is not null) raw = ov;
            else if (baseMap.TryGetValue(f.Key, out var bv) && Normalize(f, bv) is not null) raw = bv;
            var value = Normalize(f, raw) ?? Normalize(f, f.Default) ?? f.Default;
            result[f.Key] = value;
        }
        return result;
    }

    public static string? Normalize(BotSettingField field, string? raw)
    {
        var text = (raw ?? "").Trim();
        if (text.Length == 0) return null;
        switch (field.Kind)
        {
            case BotFieldKind.Bool:
                if (text is "1" || text.Equals("true", StringComparison.OrdinalIgnoreCase) || text.Equals("on", StringComparison.OrdinalIgnoreCase) || text.Equals("yes", StringComparison.OrdinalIgnoreCase)) return "1";
                if (text is "0" || text.Equals("false", StringComparison.OrdinalIgnoreCase) || text.Equals("off", StringComparison.OrdinalIgnoreCase) || text.Equals("no", StringComparison.OrdinalIgnoreCase)) return "0";
                return null;
            case BotFieldKind.Int:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i)) return null;
                var ci = Math.Clamp(i, (int)field.Min, (int)field.Max);
                return ci.ToString(CultureInfo.InvariantCulture);
            case BotFieldKind.Double:
                var normalized = text.Replace(',', '.');
                if (!double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return null;
                var cd = Math.Clamp(d, field.Min, field.Max);
                return cd.ToString("0.###", CultureInfo.InvariantCulture);
            case BotFieldKind.Choice:
                foreach (var c in field.Choices)
                    if (string.Equals(c, text, StringComparison.OrdinalIgnoreCase)) return c;
                return null;
        }
        return null;
    }

    public static void Save(string root, ServiceDefinition def, Dictionary<string, string> values, List<string> changed, string language)
    {
        var game = def.GameKey;
        var fields = FieldsFor(game);
        if (fields.Count == 0) return;
        if (game == "bc2")
        {
            var path = PhoenixIniPath(root, def);
            if (!File.Exists(path)) return;
            var file = IniText.Read(path);
            foreach (var f in fields)
            {
                if (!values.TryGetValue(f.Key, out var raw)) continue;
                var v = Normalize(f, raw) ?? Normalize(f, f.Default) ?? f.Default;
                file.Set(f.Key, v, f.Section);
            }
            SaveIniIfChanged(file, path, changed);
            return;
        }
        if (game == "bf3")
        {
            var globalPath = Bf3GlobalIniPath(root);
            if (!File.Exists(globalPath)) return;
            var global = ParseIni(File.ReadAllLines(globalPath, Encoding.UTF8));
            var globalEffective = EffectiveValues(fields, global, null);
            var instancePath = Bf3InstanceIniPath(root, def);
            var existed = File.Exists(instancePath);
            var file = existed
                ? IniText.Read(instancePath)
                : IniText.FromLines(new List<string>
                {
                    "# AltBotMod settings for the server on port " + Bf3GamePort(def).ToString(CultureInfo.InvariantCulture) + " only (they override enhanced.ini).",
                    "",
                });
            var anyValueChanged = false;
            foreach (var f in fields)
            {
                if (!values.TryGetValue(f.Key, out var raw)) continue;
                var v = Normalize(f, raw) ?? Normalize(f, f.Default) ?? f.Default;
                if (!string.Equals(v, globalEffective[f.Key], StringComparison.OrdinalIgnoreCase)) anyValueChanged = true;
                if (string.Equals(v, globalEffective[f.Key], StringComparison.OrdinalIgnoreCase)) file.Remove(f.Key);
                else file.Set(f.Key, v, f.Section);
            }
            WriteGlobalHashMarker(file, globalPath);
            if (existed || file.Lines.Any(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith('#') && !l.TrimStart().StartsWith("[")))
            {
                SaveIniIfChanged(file, instancePath, changed);
            }
            if (anyValueChanged)
            {
                var cmdPath = Bf3CmdPath(root, def);
                try
                {
                    var old = File.Exists(cmdPath) ? File.ReadAllText(cmdPath) : "";
                    var next = old.Length > 0 && !old.EndsWith('\n') ? old + "\r\n" : old;
                    next += "ehreload\r\n";
                    File.WriteAllText(cmdPath, next, new UTF8Encoding(false));
                    if (!changed.Contains(cmdPath, StringComparer.OrdinalIgnoreCase)) changed.Add(cmdPath);
                }
                catch
                {
                }
            }
            return;
        }
        if (game == "bfh")
        {
            var path = ThugbotIniPath(root);
            IniText file;
            if (File.Exists(path)) file = IniText.Read(path);
            else
            {
                var template = ThugbotTemplatePath(root, def);
                file = File.Exists(template) ? IniText.Read(template) : IniText.FromLines(new List<string> { "[Thugbot]" });
            }
            foreach (var f in fields)
            {
                if (!values.TryGetValue(f.Key, out var raw)) continue;
                var v = Normalize(f, raw) ?? Normalize(f, f.Default) ?? f.Default;
                file.Set(f.Key, v, f.Section);
            }
            var fileChanged = SaveIniIfChanged(file, path, changed);
            if (fileChanged)
            {
                var cmdPath = Path.Combine(root, "Battlefield_BFH_Server", "Thugbot_cmd.txt");
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(cmdPath)!);
                    const string cmd = "ini\r\n";
                    var old = File.Exists(cmdPath) ? File.ReadAllText(cmdPath) : "";
                    if (!string.Equals(old, cmd, StringComparison.Ordinal))
                    {
                        File.WriteAllText(cmdPath, cmd, new UTF8Encoding(false));
                        if (!changed.Contains(cmdPath, StringComparer.OrdinalIgnoreCase)) changed.Add(cmdPath);
                    }
                }
                catch
                {
                }
            }
        }
    }

    private static bool SaveIniIfChanged(IniText file, string path, List<string> changed)
    {
        var text = file.Build();
        if (string.Equals(text, file.OriginalText, StringComparison.Ordinal)) return false;
        if (File.Exists(path))
        {
            var backup = path + BackupSuffix;
            if (!File.Exists(backup)) File.Copy(path, backup, overwrite: false);
        }
        file.Write(path);
        if (!changed.Contains(path, StringComparer.OrdinalIgnoreCase)) changed.Add(path);
        return true;
    }

    private static string FileSha256(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
    }

    private static string ReadGlobalHashMarker(IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            var t = line.Trim();
            if (t.StartsWith(GlobalHashPrefix, StringComparison.OrdinalIgnoreCase))
                return t.Substring(GlobalHashPrefix.Length).Trim();
        }
        return "";
    }

    private static void WriteGlobalHashMarker(IniText file, string globalPath)
    {
        file.Lines.RemoveAll(l => l.Trim().StartsWith(GlobalHashPrefix, StringComparison.OrdinalIgnoreCase));
        string hash;
        try { hash = FileSha256(globalPath); }
        catch { return; }
        file.Lines.Insert(0, GlobalHashPrefix + hash);
    }

    private static Dictionary<string, string> ParseIni(IEnumerable<string> lines)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            var t = line.Trim();
            if (t.Length == 0 || t.StartsWith(';') || t.StartsWith('#') || t.StartsWith('[')) continue;
            var eq = t.IndexOf('=');
            if (eq <= 0) continue;
            var key = t.Substring(0, eq).Trim();
            if (key.Length > 0) map[key] = t.Substring(eq + 1).Trim();
        }
        return map;
    }

    private sealed class IniText
    {
        public List<string> Lines { get; } = new();
        public string NewLine { get; private set; } = "\n";
        public bool TrailingNewline { get; private set; }
        public bool Bom { get; private set; }
        public string OriginalText { get; private set; } = "";

        public static IniText Read(string path)
        {
            var result = new IniText();
            var bytes = File.ReadAllBytes(path);
            var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            result.Bom = bom;
            var start = bom ? 3 : 0;
            var text = new UTF8Encoding(false).GetString(bytes, start, bytes.Length - start);
            result.OriginalText = text;
            result.NewLine = text.Contains("\r\n") ? "\r\n" : "\n";
            result.TrailingNewline = text.EndsWith('\n');
            var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
            var parts = normalized.Split('\n').ToList();
            if (parts.Count > 0 && parts[parts.Count - 1].Length == 0) parts.RemoveAt(parts.Count - 1);
            result.Lines.AddRange(parts);
            return result;
        }

        public static IniText FromLines(List<string> lines)
        {
            var result = new IniText();
            result.Lines.AddRange(lines);
            result.OriginalText = "";
            return result;
        }

        private static bool TryKey(string line, out string key)
        {
            key = "";
            var t = line.Trim();
            if (t.Length == 0 || t.StartsWith('[') || t.StartsWith(';') || t.StartsWith('#')) return false;
            var eq = t.IndexOf('=');
            if (eq <= 0) return false;
            key = t.Substring(0, eq).Trim();
            return key.Length > 0;
        }

        public void Set(string key, string value, string section)
        {
            var first = -1;
            for (var i = 0; i < Lines.Count; i++)
            {
                if (!TryKey(Lines[i], out var k) || !string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) continue;
                if (first < 0)
                {
                    first = i;
                    Lines[i] = key + "=" + value;
                }
                else
                {
                    Lines.RemoveAt(i);
                    i--;
                }
            }
            if (first >= 0) return;
            var header = -1;
            if (!string.IsNullOrEmpty(section))
            {
                for (var i = 0; i < Lines.Count; i++)
                {
                    if (string.Equals(Lines[i].Trim(), "[" + section + "]", StringComparison.OrdinalIgnoreCase)) { header = i; break; }
                }
            }
            if (header < 0 && string.IsNullOrEmpty(section))
            {
                Lines.Add(key + "=" + value);
                return;
            }
            if (header < 0)
            {
                if (Lines.Count > 0 && Lines[Lines.Count - 1].Trim().Length > 0) Lines.Add("");
                Lines.Add("[" + section + "]");
                Lines.Add(key + "=" + value);
                return;
            }
            var next = Lines.Count;
            for (var i = header + 1; i < Lines.Count; i++)
            {
                if (Lines[i].TrimStart().StartsWith('[')) { next = i; break; }
            }
            var insertAt = next;
            for (var i = next - 1; i > header; i--)
            {
                if (Lines[i].Trim().Length > 0) { insertAt = i + 1; break; }
            }
            Lines.Insert(insertAt, key + "=" + value);
        }

        public void Remove(string key)
        {
            for (var i = Lines.Count - 1; i >= 0; i--)
            {
                if (TryKey(Lines[i], out var k) && string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) Lines.RemoveAt(i);
            }
        }

        public string Build() => string.Join(NewLine, Lines) + (TrailingNewline ? NewLine : "");

        public void Write(string path)
        {
            var text = Build();
            if (!text.EndsWith('\n')) text += NewLine;
            File.WriteAllText(path, text, new UTF8Encoding(Bom));
        }
    }
}
