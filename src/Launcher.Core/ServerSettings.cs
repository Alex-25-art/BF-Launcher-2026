using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;

namespace Launcher.Core;

public sealed class ServerSettingsData
{
    public string GameKey { get; set; } = "";
    public string GameTitle { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int MaxPlayers { get; set; } = 64;
    public int MaxPlayersLimit { get; set; } = 64;
    public bool MaxPlayersFixed { get; set; }
    public bool Hardcore { get; set; }
    public bool Commander { get; set; }
    public bool Spectators { get; set; }
    public bool Hacker { get; set; }
    public bool Vietnam { get; set; }
    public int TickRate { get; set; } = 60;
    public int XpMultiplier { get; set; } = 1;
    public int Bc2XpMode { get; set; }
    public bool AllUnlock { get; set; }
    public bool UnlimitedAmmo { get; set; }
    public bool UnlimitedMags { get; set; }
    public int BotCount { get; set; }
    public Dictionary<string, string>? BotValues { get; set; }
    public string AdminPassword { get; set; } = "";
    public bool SupportsTickRate => GameKey is "bf4" or "bfh";
    public bool SupportsCommander => GameKey == "bf4";
    public bool SupportsSpectators => GameKey is "bf4" or "bfh";
    public bool SupportsHacker => GameKey == "bfh";
    public bool SupportsVietnam => GameKey == "bc2";
    public bool SupportsUnlimitedAmmo => GameKey is "bf4" or "bf3" or "bfh";
    public bool SupportsXpMultiplier => GameKey is "bf4" or "bf3" or "bfh";
    public bool SupportsBc2Xp => GameKey == "bc2";

    /// <summary>Копирует игровые правила (не имя/описание) на другой сервер той же игры.</summary>
    public void CopyRulesFrom(ServerSettingsData src)
    {
        MaxPlayers = src.MaxPlayers;
        MaxPlayersFixed = src.MaxPlayersFixed;
        Hardcore = src.Hardcore;
        Commander = src.Commander;
        Spectators = src.Spectators;
        Hacker = src.Hacker;
        Vietnam = src.Vietnam;
        TickRate = src.TickRate;
        XpMultiplier = src.XpMultiplier;
        Bc2XpMode = src.Bc2XpMode;
        AllUnlock = src.AllUnlock;
        UnlimitedAmmo = src.UnlimitedAmmo;
        UnlimitedMags = src.UnlimitedMags;
        BotCount = src.BotCount;
        AdminPassword = src.AdminPassword;
    }
}

public sealed class ServerSettingsImportResult
{
    public bool Ok { get; init; }
    public string Message { get; init; } = "";
    public ServerSettingsData? Data { get; init; }
}

public sealed class ServerSettingsLoadResult
{
    public bool Ok { get; init; }
    public string Message { get; init; } = "";
    public ServerSettingsData? Data { get; init; }
}

public static class ServerSettingsService
{
    private const string BackupSuffix = ".launcher-bak";

    private static readonly (string Key, string Value)[] HardcoreBf4 =
    {
        ("vars.preset", "HARDCORE true"),
        ("vars.friendlyFire", "true"),
        ("vars.killCam", "false"),
        ("vars.miniMap", "false"),
        ("vars.3dSpotting", "false"),
        ("vars.miniMapSpotting", "false"),
        ("vars.3pCam", "false"),
        ("vars.nameTag", "false"),
        ("vars.regenerateHealth", "false"),
        ("vars.onlySquadLeaderSpawn", "true"),
        ("vars.soldierHealth", "60"),
        ("vars.hud", "false"),
        ("vars.hitIndicatorsEnabled", "false"),
    };

    private static readonly (string Key, string Value)[] NormalBf4 =
    {
        ("vars.preset", "NORMAL true"),
        ("vars.friendlyFire", "false"),
        ("vars.killCam", "true"),
        ("vars.miniMap", "true"),
        ("vars.3dSpotting", "true"),
        ("vars.miniMapSpotting", "true"),
        ("vars.3pCam", "true"),
        ("vars.nameTag", "true"),
        ("vars.regenerateHealth", "true"),
        ("vars.onlySquadLeaderSpawn", "false"),
        ("vars.soldierHealth", "100"),
        ("vars.hud", "true"),
        ("vars.hitIndicatorsEnabled", "true"),
    };

    private static readonly (string Key, string Value)[] HardcoreBf3 =
    {
        ("vars.friendlyFire", "true"),
        ("vars.regenerateHealth", "false"),
        ("vars.killCam", "false"),
        ("vars.hud", "false"),
        ("vars.crossHair", "false"),
        ("vars.3dSpotting", "false"),
        ("vars.nameTag", "false"),
        ("vars.3pCam", "false"),
        ("vars.soldierHealth", "60"),
        ("vars.onlySquadLeaderSpawn", "true"),
    };

    private static readonly (string Key, string Value)[] NormalBf3 =
    {
        ("vars.friendlyFire", "false"),
        ("vars.regenerateHealth", "true"),
        ("vars.killCam", "true"),
        ("vars.hud", "true"),
        ("vars.crossHair", "true"),
        ("vars.3dSpotting", "true"),
        ("vars.nameTag", "true"),
        ("vars.3pCam", "true"),
        ("vars.soldierHealth", "100"),
        ("vars.onlySquadLeaderSpawn", "false"),
    };

    private static readonly (string Key, string Value)[] HardcoreBc2 =
    {
        ("vars.hardCore", "true"),
        ("vars.friendlyFire", "true"),
        ("vars.teamBalance", "true"),
        ("vars.killCam", "false"),
        ("vars.miniMap", "false"),
        ("vars.crossHair", "false"),
        ("vars.3dSpotting", "false"),
        ("vars.miniMapSpotting", "false"),
        ("vars.thirdPersonVehicleCameras", "false"),
    };

    private static readonly (string Key, string Value)[] NormalBc2 =
    {
        ("vars.hardCore", "false"),
        ("vars.friendlyFire", "false"),
        ("vars.teamBalance", "true"),
        ("vars.killCam", "true"),
        ("vars.miniMap", "true"),
        ("vars.crossHair", "true"),
        ("vars.3dSpotting", "true"),
        ("vars.miniMapSpotting", "true"),
        ("vars.thirdPersonVehicleCameras", "true"),
    };

    private const string BfhServerXmlTemplate = """
<?xml version="1.0" encoding="utf-8"?>
<server signature="...">
  <BattlelogReporting active="true" />
  <disablePunkbuster active="false" />
  <LiveServerProxy enabled="true">
    <ServerQueryProvider enabled="true" snapshotRefreshFrequency="3.0" />
    <MetricsProvider enabled="true" snapshotRefreshFrequency="10.0f" keyConflictDetection="true" gzipCompression="true">
      <Url>https://contact.battlelog.com</Url>
    </MetricsProvider>
    <LiveScoreboardProvider enabled="true" snapshotRefreshFrequency="3.0">
      <Url>https://keeper.battlelog.com</Url>
    </LiveScoreboardProvider>
  </LiveServerProxy>
  <LogTransmitter>
    <Enabled>true</Enabled>
    <Url>https://contact.battlelog.com</Url>
  </LogTransmitter>
  <HighFrequencyUpdate active="true" />
  <FastReplicationStates active="true" />
  <ServerStallSmoothing active="true" />
  <CommanderKillswitchEnabled active="false" />
  <schedule start="2019/09/04-09:41:33" end="2035/12/31-23:59:59" licenses="">
    <config>
      <ScoreMultiplier>1</ScoreMultiplier>
      <Licenses />
    </config>
  </schedule>
  <schedule start="2019/09/04-09:41:33" end="2035/12/31-23:59:59" licenses="">
    <config>
      <ScoreMultiplier>1</ScoreMultiplier>
      <Licenses />
    </config>
  </schedule>
  <schedule start="2019/09/04-09:41:33" end="2035/12/31-23:59:59" licenses="">
    <config>
      <ScoreMultiplier>1</ScoreMultiplier>
      <Licenses />
    </config>
  </schedule>
  <schedule start="2019/09/04-09:41:33" end="2035/12/31-23:59:59" licenses="">
    <config>
      <ScoreMultiplier>1</ScoreMultiplier>
      <Licenses />
    </config>
  </schedule>
  <schedule start="2019/09/04-09:41:33" end="2035/12/31-23:59:59" licenses="">
    <config>
      <ScoreMultiplier>1</ScoreMultiplier>
      <Licenses />
    </config>
  </schedule>
  <schedule start="2019/09/04-09:41:33" end="2035/12/31-23:59:59" licenses="">
    <config>
      <ScoreMultiplier>1</ScoreMultiplier>
      <Licenses />
    </config>
  </schedule>
  <schedule start="2019/09/04-09:41:33" end="2035/12/31-23:59:59" licenses="">
    <config>
      <ScoreMultiplier>1</ScoreMultiplier>
      <Licenses />
    </config>
  </schedule>
  <schedule start="2019/09/04-09:41:33" end="2035/12/31-23:59:59" licenses="">
    <config>
      <ScoreMultiplier>1</ScoreMultiplier>
      <Licenses />
    </config>
  </schedule>
  <schedule start="2019/09/04-09:41:33" end="2035/12/31-23:59:59" licenses="">
    <config>
      <ScoreMultiplier>1</ScoreMultiplier>
      <Licenses />
    </config>
  </schedule>
  <schedule start="2019/09/04-09:41:33" end="2035/12/31-23:59:59" licenses="">
    <config>
      <ScoreMultiplier>1</ScoreMultiplier>
      <Licenses />
    </config>
  </schedule>
</server>
""";

    private sealed class SettingsException : Exception
    {
        public SettingsException(string message) : base(message) { }
    }

    public static ServerSettingsLoadResult Load(string root, ServiceDefinition def, string language)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);
        try
        {
            var game = GameDir(root, def.GameKey);
            if (string.IsNullOrEmpty(def.GameKey) || string.IsNullOrEmpty(def.InstanceFolder) || game.Length == 0 || !Directory.Exists(game))
                return new ServerSettingsLoadResult { Ok = false, Message = T("srvset.err_unsupported") };

            var isBf3Emu = def.GameKey == "bf3" && Directory.Exists(Path.Combine(root, "BF3-EMU"));
            var data = new ServerSettingsData
            {
                GameKey = def.GameKey,
                GameTitle = GameTitle(def.GameKey),
                MaxPlayersLimit = def.GameKey == "bc2" ? 32 : 64,
                MaxPlayersFixed = isBf3Emu,
            };

            switch (def.GameKey)
            {
                case "bf4":
                case "bf3":
                case "bfh":
                {
                    var startup = Path.Combine(game, def.InstanceFolder, "Admin", "Startup.txt");
                    if (!File.Exists(startup)) return Fail(T("srvset.err_file_missing", startup));
                    var sf = TextFile.Read(startup);
                    data.Name = ReadQuotedCommand(sf.Lines, "vars.serverName") ?? "";
                    data.Description = ReadQuotedCommand(sf.Lines, "vars.serverDescription") ?? "";
                    var maxPlayers = ReadIntCommand(sf.Lines, "vars.maxPlayers");
                    if (maxPlayers is int mp && mp > 0) data.MaxPlayers = mp;
                    else if (def.GameKey == "bf3")
                    {
                        var batPlayers = ReadBatVar(def.BatPath, "PLAYERS");
                        if (batPlayers is int bp && bp > 0) data.MaxPlayers = bp;
                    }

                    var cfgPath = Path.Combine(game, "Scripts", "Win32Game.cfg");
                    if (File.Exists(cfgPath))
                    {
                        var cf = TextFile.Read(cfgPath);
                        data.AllUnlock = ReadBoolCommand(cf.Lines, "-SyncedBFSettings.AllUnlocksUnlocked") == true;
                        data.UnlimitedAmmo = ReadBoolCommand(cf.Lines, "-Game.HasUnlimitedAmmo") == true;
                        data.UnlimitedMags = ReadBoolCommand(cf.Lines, "-Game.HasUnlimitedMags") == true;
                        if (data.SupportsTickRate)
                            data.TickRate = NormalizeTick(ReadIntCommand(cf.Lines, "-Server.OutgoingHighFrequency") ?? 60);
                    }

                    if (def.GameKey == "bf4")
                    {
                        data.Hardcore = (ReadCommandValue(sf.Lines, "vars.preset") ?? "").Contains("HARDCORE", StringComparison.OrdinalIgnoreCase);
                        data.Commander = ReadBoolCommand(sf.Lines, "vars.commander") == true;
                        data.Spectators = ReadBoolCommand(sf.Lines, "vars.alwaysAllowSpectators") == true;
                    }
                    else if (def.GameKey == "bfh")
                    {
                        data.Hardcore = (ReadCommandValue(sf.Lines, "vars.preset") ?? "").Contains("HARDCORE", StringComparison.OrdinalIgnoreCase);
                        data.Hacker = ReadBoolCommand(sf.Lines, "vars.hacker") == true;
                        data.Spectators = ReadBoolCommand(sf.Lines, "vars.alwaysAllowSpectators") == true;
                    }
                    else
                    {
                        var hud = ReadBoolCommand(sf.Lines, "vars.hud");
                        data.Hardcore = hud.HasValue && !hud.Value;
                    }

                    var xmlPath = ServerXmlPath(root, def.GameKey);
                    data.XpMultiplier = xmlPath is not null && File.Exists(xmlPath) ? NormalizeXp(ReadXmlScoreMultiplier(xmlPath)) : 1;
                    data.AdminPassword = ReadQuotedCommand(sf.Lines, "admin.password") ?? (def.RconPassword ?? "");

                    if (def.IsBotServer)
                    {
                        data.BotCount = ReadBotCount(root, def);
                        AttachBotSettings(root, def, data);
                    }
                    break;
                }

                case "bc2":
                {
                    var ini = Path.Combine(game, def.InstanceFolder, "ServerOptions.ini");
                    if (!File.Exists(ini)) return Fail(T("srvset.err_file_missing", ini));
                    var it = TextFile.Read(ini);
                    data.Name = ReadIni(it.Lines, "Name") ?? "";
                    data.Description = ReadIni(it.Lines, "ServerDescription") ?? "";
                    var slots = ReadIni(it.Lines, "NumGameClientSlots");
                    data.MaxPlayers = int.TryParse(slots, out var s) && s > 0 ? s : 32;
                    data.Vietnam = (ReadIni(it.Lines, "GameModID") ?? "").Contains("VIETNAM", StringComparison.OrdinalIgnoreCase);

                    var admin = Path.Combine(game, def.InstanceFolder, "AdminScripts", "Startup.txt");
                    if (File.Exists(admin))
                    {
                        var af = TextFile.Read(admin);
                        data.Hardcore = ReadBoolCommand(af.Lines, "vars.hardCore") == true;
                    }

                    var configIni = Path.Combine(root, "BFBC2-EMU", "config.ini");
                    if (File.Exists(configIni))
                    {
                        var ci = TextFile.Read(configIni);
                        data.AllUnlock = ReadBoolIni(ci.Lines, "all_stats_unlocked") == true;
                    }

                    data.Bc2XpMode = DetectBc2Xp(Path.Combine(game, "dist", "linux", "async"));
                    data.AdminPassword = ReadIni(it.Lines, "RemoteAdminPassword") ?? "";
                    if (def.IsBotServer)
                    {
                        data.BotCount = ReadBotCount(root, def);
                        AttachBotSettings(root, def, data);
                    }
                    break;
                }

                default:
                    return Fail(T("srvset.err_unsupported"));
            }

            data.MaxPlayers = data.MaxPlayersFixed ? 64 : Math.Clamp(data.MaxPlayers, 1, data.MaxPlayersLimit);
            return new ServerSettingsLoadResult { Ok = true, Data = data };
        }
        catch (Exception ex)
        {
            return Fail(T("srvset.load_failed", ex.Message));
        }
    }

    public static OperationResult Save(string root, ServiceDefinition def, ServerSettingsData data, string language)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);
        try
        {
            var game = GameDir(root, def.GameKey);
            if (string.IsNullOrEmpty(def.GameKey) || string.IsNullOrEmpty(def.InstanceFolder) || game.Length == 0 || !Directory.Exists(game))
                throw new SettingsException(T("srvset.err_unsupported"));

            data.Name = CleanText(data.Name);
            data.Description = CleanText(data.Description);
            if (string.IsNullOrWhiteSpace(data.Name)) throw new SettingsException(T("srvset.err_name_empty"));
            if (data.GameKey == "bf3" && Directory.Exists(Path.Combine(root, "BF3-EMU")))
            {
                data.MaxPlayersFixed = true;
                data.MaxPlayers = 64;
            }
            data.MaxPlayers = data.MaxPlayersFixed ? 64 : Math.Clamp(data.MaxPlayers, 1, data.MaxPlayersLimit);
            data.TickRate = NormalizeTick(data.TickRate);
            data.XpMultiplier = data.XpMultiplier > 1 ? 2 : 1;
            if (def.IsBotServer) data.BotCount = Math.Clamp(data.BotCount, 1, 128);
            if (data.Hardcore) data.Hacker = false;
            data.AdminPassword = (data.AdminPassword ?? "").Trim();
            if (data.AdminPassword.Length > 0 && !IsValidPassword(data.AdminPassword))
                throw new SettingsException(T("srvset.err_password"));

            var snapshotId = SettingsBackupService.CreateSnapshot(root, def, CollectCandidateFiles(root, def), "before-save");
            var changed = new List<string>();
            try
            {
                switch (data.GameKey)
                {
                    case "bf4":
                    case "bf3":
                    case "bfh":
                        SaveGameServer(root, def, data, game, changed, language);
                        break;
                    case "bc2":
                        SaveBc2(root, def, data, game, changed, language);
                        break;
                    default:
                        throw new SettingsException(T("srvset.err_unsupported"));
                }
                if (def.IsBotServer && data.BotValues is not null)
                    BotSettingsService.Save(root, def, data.BotValues, changed, language);
            }
            catch
            {
                SettingsBackupService.DeleteSnapshot(root, snapshotId);
                throw;
            }

            if (changed.Count == 0)
            {
                SettingsBackupService.DeleteSnapshot(root, snapshotId);
                return OperationResult.Success(T("srvset.no_changes"));
            }
            var names = string.Join(", ", changed.Select(Path.GetFileName));
            return OperationResult.Success(T("srvset.saved", names));
        }
        catch (SettingsException ex)
        {
            return OperationResult.Failure(ex.Message);
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(T("srvset.save_failed", ex.Message));
        }
    }

    private static void SaveGameServer(string root, ServiceDefinition def, ServerSettingsData data, string game, List<string> changed, string language)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);

        var startupPath = Path.Combine(game, def.InstanceFolder, "Admin", "Startup.txt");
        if (!File.Exists(startupPath)) throw new SettingsException(T("srvset.err_file_missing", startupPath));
        var sf = TextFile.Read(startupPath);
        var oldName = ReadQuotedCommand(sf.Lines, "vars.serverName") ?? "";
        var oldMessage = ReadQuotedCommand(sf.Lines, "vars.serverMessage");

        SetCommand(sf.Lines, "vars.serverName", Quote(data.Name));
        SetCommand(sf.Lines, "vars.serverDescription", Quote(data.Description));
        SetCommand(sf.Lines, "vars.maxPlayers", data.MaxPlayers.ToString(CultureInfo.InvariantCulture));
        if (!string.IsNullOrEmpty(oldName) && !string.Equals(oldName, data.Name, StringComparison.Ordinal) &&
            oldMessage is not null && string.Equals(oldMessage, "Welcome to " + oldName, StringComparison.Ordinal))
        {
            SetCommand(sf.Lines, "vars.serverMessage", Quote("Welcome to " + data.Name));
        }
        if (!string.IsNullOrEmpty(data.AdminPassword))
            SetCommand(sf.Lines, "admin.password", Quote(data.AdminPassword));

        if (data.GameKey == "bf3")
        {
            var hud = ReadBoolCommand(sf.Lines, "vars.hud");
            var currentHardcore = hud.HasValue && !hud.Value;
            if (currentHardcore != data.Hardcore)
                foreach (var pair in data.Hardcore ? HardcoreBf3 : NormalBf3)
                    SetCommand(sf.Lines, pair.Key, pair.Value);
        }
        else
        {
            var preset = ReadCommandValue(sf.Lines, "vars.preset") ?? "";
            var currentHardcore = preset.Contains("HARDCORE", StringComparison.OrdinalIgnoreCase);
            if (currentHardcore != data.Hardcore)
                foreach (var pair in data.Hardcore ? HardcoreBf4 : NormalBf4)
                    SetCommand(sf.Lines, pair.Key, pair.Value);

            if (data.GameKey == "bf4")
            {
                SetCommand(sf.Lines, "vars.commander", Bool(data.Commander));
            }
            else
            {
                SetCommand(sf.Lines, "vars.hacker", Bool(data.Hardcore ? false : data.Hacker));
            }

            SetCommand(sf.Lines, "vars.alwaysAllowSpectators", Bool(data.Spectators));
            SetCommand(sf.Lines, "vars.maxSpectators", data.Spectators ? "4" : "0");
        }

        SaveTextIfChanged(sf, startupPath, changed);

        if (!string.IsNullOrEmpty(def.BatPath) && File.Exists(def.BatPath))
        {
            var bat = TextFile.Read(def.BatPath);
            var batName = ReadBatVarString(bat.Lines, "SERVERNAME");
            var nameChanged = !string.Equals(oldName, data.Name, StringComparison.Ordinal);
            if (nameChanged || string.IsNullOrEmpty(batName) || string.Equals(batName, oldName, StringComparison.Ordinal))
                SetBatVar(bat.Lines, "SERVERNAME", data.Name);
            if (data.GameKey == "bf3") SetBatVar(bat.Lines, "PLAYERS", data.MaxPlayers.ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(data.AdminPassword)) SetBatVar(bat.Lines, "ADMINPASSWORD", data.AdminPassword);
            SaveTextIfChanged(bat, def.BatPath, changed);
        }

        var cfgPath = Path.Combine(game, "Scripts", "Win32Game.cfg");
        if (!File.Exists(cfgPath)) throw new SettingsException(T("srvset.err_file_missing", cfgPath));
        var cf = TextFile.Read(cfgPath);
        if (data.SupportsTickRate)
        {
            var rate = data.TickRate.ToString(CultureInfo.InvariantCulture);
            var hasRateLines = FindCommand(cf.Lines, "-Server.OutgoingHighFrequency") >= 0;
            if (hasRateLines || data.TickRate != 60)
            {
                SetCommand(cf.Lines, "-Server.OutgoingHighFrequencyRconCap", rate);
                SetCommand(cf.Lines, "-Server.OutgoingHighFrequency", rate);
                SetCommand(cf.Lines, "-Client.IncomingHighFrequency", rate);
            }
        }
        SetFlag(cf.Lines, "-Game.HasUnlimitedAmmo", data.UnlimitedAmmo);
        SetFlag(cf.Lines, "-Game.HasUnlimitedMags", data.UnlimitedMags);
        SetFlag(cf.Lines, "-SyncedBFSettings.AllUnlocksUnlocked", data.AllUnlock);
        SaveTextIfChanged(cf, cfgPath, changed);

        if (def.IsBotServer && def.GameKey is "bf3" or "bf4")
            WriteBotModBotCount(root, data.BotCount, changed);
        if (def.IsBotServer && def.GameKey == "bfh")
            WriteBotArguments(def, data.BotCount, changed);

        SaveXpSchedule(root, data, changed, language);
    }

    private static void WriteBotArguments(ServiceDefinition def, int botCount, List<string> changed)
    {
        // Для Hardline число ботов живёт в командной строке сервиса (PseudoPlayer.SpawnCount).
        // Обновляем аргументы через копию: профиль пересобирается каждый раз, но для сохранения
        // фиксируем файл-«донор»: здесь пишем в сам def.Arguments нельзя (init-only), поэтому
        // сохраняем в отдельный файл-маркер рядом с bat-файлом сервера.
        var marker = Path.Combine(Path.GetDirectoryName(def.Executable) ?? "", "instance_bots.txt");
        var text = botCount + "\n";
        var old = File.Exists(marker) ? File.ReadAllText(marker) : "";
        if (string.Equals(old, text, StringComparison.Ordinal)) return;
        if (!File.Exists(marker)) File.WriteAllText(marker, text);
        else File.WriteAllText(marker, text);
        if (!changed.Contains(marker, StringComparer.OrdinalIgnoreCase)) changed.Add(marker);
    }

    private static void SaveXpSchedule(string root, ServerSettingsData data, List<string> changed, string language)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);
        var xmlPath = ServerXmlPath(root, data.GameKey);
        if (string.IsNullOrEmpty(xmlPath)) return;

        var existed = File.Exists(xmlPath);
        if (!existed)
        {
            if (data.GameKey != "bfh") throw new SettingsException(T("srvset.err_file_missing", xmlPath));
            Directory.CreateDirectory(Path.GetDirectoryName(xmlPath)!);
            var template = BfhServerXmlTemplate.Replace("\r\n", "\n").Replace("\n", "\r\n");
            File.WriteAllText(xmlPath, template, new UTF8Encoding(false));
            changed.Add(xmlPath);
        }

        XmlDocument doc;
        try
        {
            doc = new XmlDocument { PreserveWhitespace = true };
            doc.Load(xmlPath);
        }
        catch (Exception ex)
        {
            throw new SettingsException(T("srvset.err_xml", ex.Message));
        }

        var nodes = doc.SelectNodes("server/schedule");
        if (nodes is null || nodes.Count == 0) throw new SettingsException(T("srvset.err_xml", "server/schedule"));

        var targets = new List<XmlElement>();
        if (data.GameKey == "bf3" && nodes.Count >= 3)
        {
            if (nodes[0] is XmlElement first) targets.Add(first);
            if (nodes[2] is XmlElement third) targets.Add(third);
        }
        else
        {
            foreach (XmlNode node in nodes) if (node is XmlElement el) targets.Add(el);
        }
        if (targets.Count == 0) throw new SettingsException(T("srvset.err_xml", "server/schedule"));

        var changedXml = !existed;
        var multiplier = data.XpMultiplier.ToString(CultureInfo.InvariantCulture);
        var now = DateTime.UtcNow;
        var start = now.AddDays(-1).ToString("yyyy'/'MM'/'dd-HH:mm:ss", CultureInfo.InvariantCulture);
        var end = now.AddYears(10).ToString("yyyy'/'MM'/'dd-HH:mm:ss", CultureInfo.InvariantCulture);
        foreach (var schedule in targets)
        {
            XmlNode? sm = schedule.SelectSingleNode("config/ScoreMultiplier");
            if (sm is null)
            {
                var cfg = schedule.SelectSingleNode("config");
                if (cfg is null)
                {
                    cfg = doc.CreateElement("config");
                    schedule.AppendChild(cfg);
                }
                var newSm = doc.CreateElement("ScoreMultiplier");
                newSm.InnerText = multiplier;
                cfg.AppendChild(newSm);
                changedXml = true;
            }
            else if (!string.Equals(sm.InnerText.Trim(), multiplier, StringComparison.Ordinal))
            {
                sm.InnerText = multiplier;
                changedXml = true;
            }

            if (data.XpMultiplier > 1)
            {
                var curStart = schedule.GetAttribute("start");
                var curEnd = schedule.GetAttribute("end");
                var stale = curEnd.Length == 0 || !TryParseScheduleDate(curEnd, out var curEndDate) || curEndDate < now;
                var needStart = curStart.Length == 0 || !TryParseScheduleDate(curStart, out _) || string.CompareOrdinal(curStart, start) != 0;
                if (stale && needStart && !string.Equals(curStart, start, StringComparison.Ordinal))
                {
                    schedule.SetAttribute("start", start);
                    changedXml = true;
                }
                if (stale && !string.Equals(curEnd, end, StringComparison.Ordinal))
                {
                    schedule.SetAttribute("end", end);
                    changedXml = true;
                }
            }
        }

        if (!changedXml) return;
        if (existed && !File.Exists(xmlPath + BackupSuffix)) File.Copy(xmlPath, xmlPath + BackupSuffix, overwrite: false);
        try
        {
            doc.Save(xmlPath);
        }
        catch (Exception ex)
        {
            throw new SettingsException(T("srvset.err_xml", ex.Message));
        }
        if (!changed.Contains(xmlPath, StringComparer.OrdinalIgnoreCase)) changed.Add(xmlPath);
    }

    private static void SaveBc2(string root, ServiceDefinition def, ServerSettingsData data, string game, List<string> changed, string language)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);

        var iniPath = Path.Combine(game, def.InstanceFolder, "ServerOptions.ini");
        if (!File.Exists(iniPath)) throw new SettingsException(T("srvset.err_file_missing", iniPath));
        var it = TextFile.Read(iniPath);
        SetIni(it.Lines, "Name", data.Name);
        SetIni(it.Lines, "ServerDescription", data.Description);
        SetIni(it.Lines, "NumGameClientSlots", data.MaxPlayers.ToString(CultureInfo.InvariantCulture));
        SetIni(it.Lines, "GameModID", data.Vietnam ? "VIETNAM" : "BC2");
        if (!string.IsNullOrEmpty(data.AdminPassword)) SetIni(it.Lines, "RemoteAdminPassword", data.AdminPassword);
        SaveTextIfChanged(it, iniPath, changed);

        var adminPath = Path.Combine(game, def.InstanceFolder, "AdminScripts", "Startup.txt");
        if (File.Exists(adminPath))
        {
            var af = TextFile.Read(adminPath);
            var currentHardcore = ReadBoolCommand(af.Lines, "vars.hardCore") == true;
            if (currentHardcore != data.Hardcore)
                foreach (var pair in data.Hardcore ? HardcoreBc2 : NormalBc2)
                    SetCommand(af.Lines, pair.Key, pair.Value);
            SaveTextIfChanged(af, adminPath, changed);
        }

        if (def.IsBotServer && def.GameKey == "bc2")
            WritePhoenixBotCount(root, def, data.BotCount, changed);

        var configIni = Path.Combine(root, "BFBC2-EMU", "config.ini");
        if (File.Exists(configIni))
        {
            var ci = TextFile.Read(configIni);
            var val = data.AllUnlock ? "true" : "false";
            SetIni(ci.Lines, "all_stats_unlocked", val, "emulator");
            SetIni(ci.Lines, "all_are_veteran", "true", "emulator");
            SetIni(ci.Lines, "premium_for_all", val, "emulator");
            SetIni(ci.Lines, "specact_for_all", val, "emulator");
            SetIni(ci.Lines, "vietnam_for_all", "true", "emulator");
            SaveTextIfChanged(ci, configIni, changed);
        }

        var asyncDir = Path.Combine(game, "dist", "linux", "async");
        var main = Path.Combine(asyncDir, "startup-00.fbrb");
        var currentMode = DetectBc2Xp(asyncDir);
        if (currentMode != data.Bc2XpMode)
        {
            var sub = data.Bc2XpMode == 2 ? "X2" : data.Bc2XpMode == 5 ? "X5" : "Orig";
            var source = Path.Combine(asyncDir, sub, "startup-00.fbrb");
            if (!File.Exists(source)) throw new SettingsException(T("srvset.err_bc2_xp_missing", source));
            if (File.Exists(main))
            {
                var backup = main + BackupSuffix;
                if (!File.Exists(backup)) File.Copy(main, backup, overwrite: false);
            }
            File.Copy(source, main, overwrite: true);
            if (!changed.Contains(main, StringComparer.OrdinalIgnoreCase)) changed.Add(main);
        }
    }

    private static string PhoenixIniPath(string root, ServiceDefinition def) =>
        !string.IsNullOrWhiteSpace(def.BotMod?.Folder)
            ? Path.Combine(def.BotMod!.Folder, "phoenix.ini")
            : Path.Combine(root, "Bots", "Project-Phoenix-BC2-3.1.1", "phoenix.ini");

    private static int ReadBotCount(string root, ServiceDefinition def)
    {
        var gameKey = def.GameKey;
        try
        {
            if (gameKey == "bf4" || gameKey == "bf3")
            {
                var botMod = Path.Combine(root, "BotMod", "botcount.txt");
                if (File.Exists(botMod) && int.TryParse(File.ReadAllText(botMod).Trim(), out var count) && count > 0) return count;
            }
            else if (gameKey == "bfh")
            {
                var marker = Path.Combine(root, "Battlefield_BFH_Server", "instance_bots.txt");
                if (File.Exists(marker) && int.TryParse(File.ReadAllText(marker).Trim(), out var count) && count > 0) return count;
            }
            else if (gameKey == "bc2")
            {
                var phoenix = PhoenixIniPath(root, def);
                if (File.Exists(phoenix))
                {
                    foreach (var line in File.ReadAllLines(phoenix))
                    {
                        var m = Regex.Match(line, @"^\s*BotsPerTeam\s*=\s*(\d+)");
                        if (m.Success && int.TryParse(m.Groups[1].Value, out var perTeam) && perTeam > 0) return Math.Clamp(perTeam * 2, 1, 128);
                    }
                }
            }
        }
        catch { }
        return 30;
    }

    private static void WriteBotModBotCount(string root, int botCount, List<string> changed)
    {
        var botMod = Path.Combine(root, "BotMod", "botcount.txt");
        if (!Directory.Exists(Path.GetDirectoryName(botMod))) return;
        var text = Math.Clamp(botCount, 1, 128).ToString(CultureInfo.InvariantCulture) + "\n";
        var old = File.Exists(botMod) ? File.ReadAllText(botMod) : "";
        if (string.Equals(old, text, StringComparison.Ordinal)) return;
        File.WriteAllText(botMod, text);
        if (!changed.Contains(botMod, StringComparer.OrdinalIgnoreCase)) changed.Add(botMod);
    }

    private static void WritePhoenixBotCount(string root, ServiceDefinition def, int botCount, List<string> changed)
    {
        var phoenix = PhoenixIniPath(root, def);
        if (!File.Exists(phoenix)) return;
        var perTeam = Math.Clamp((botCount + 1) / 2, 1, 64);
        var text = File.ReadAllText(phoenix);
        var next = Regex.Replace(text, @"(?m)^\s*BotsPerTeam\s*=\s*\d+", "BotsPerTeam=" + perTeam.ToString(CultureInfo.InvariantCulture));
        if (string.Equals(next, text, StringComparison.Ordinal)) return;
        File.WriteAllText(phoenix, next);
        if (!changed.Contains(phoenix, StringComparer.OrdinalIgnoreCase)) changed.Add(phoenix);
    }

    /// <summary>Файлы, которые меняются настройками сервера (для снимка истории перед сохранением).</summary>
    public static List<string> CollectCandidateFiles(string root, ServiceDefinition def)
    {
        var files = new List<string>();
        var game = GameDir(root, def.GameKey);
        if (string.IsNullOrEmpty(game) || string.IsNullOrEmpty(def.InstanceFolder)) return files;
        if (def.GameKey is "bf4" or "bf3" or "bfh")
        {
            files.Add(Path.Combine(game, def.InstanceFolder, "Admin", "Startup.txt"));
            if (!string.IsNullOrEmpty(def.BatPath)) files.Add(def.BatPath);
            files.Add(Path.Combine(game, "Scripts", "Win32Game.cfg"));
            var xml = ServerXmlPath(root, def.GameKey);
            if (!string.IsNullOrEmpty(xml)) files.Add(xml);
        }
        else if (def.GameKey == "bc2")
        {
            files.Add(Path.Combine(game, def.InstanceFolder, "ServerOptions.ini"));
            files.Add(Path.Combine(game, def.InstanceFolder, "AdminScripts", "Startup.txt"));
            files.Add(Path.Combine(root, "BFBC2-EMU", "config.ini"));
            files.Add(Path.Combine(game, "dist", "linux", "async", "startup-00.fbrb"));
        }
        if (def.IsBotServer)
            files.AddRange(BotSettingsService.CandidateFiles(root, def));
        return files;
    }

    private static void AttachBotSettings(string root, ServiceDefinition def, ServerSettingsData data)
    {
        if (!BotSettingsService.Supports(def.GameKey)) return;
        var loaded = BotSettingsService.Load(root, def);
        if (loaded.Ok && loaded.Available) data.BotValues = loaded.Values;
    }

    public static string GenerateAdminPassword(int length = 12)
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
        var bytes = RandomNumberGenerator.GetBytes(length);
        var sb = new StringBuilder(length);
        foreach (var b in bytes) sb.Append(chars[b % chars.Length]);
        return sb.ToString();
    }

    public static OperationResult ChangeAdminPassword(string root, ServiceDefinition def, string newPassword, string language)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);
        var pass = (newPassword ?? "").Trim();
        if (!IsValidPassword(pass)) return OperationResult.Failure(T("srvset.err_password"));
        var loaded = Load(root, def, language);
        if (!loaded.Ok || loaded.Data is null) return OperationResult.Failure(loaded.Message);
        if (string.Equals(loaded.Data.AdminPassword, pass, StringComparison.Ordinal))
            return OperationResult.Failure(T("rcon.err_password_same"));
        loaded.Data.AdminPassword = pass;
        return Save(root, def, loaded.Data, language);
    }

    public static bool IsValidPassword(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length is >= 4 and <= 32 && value.All(c => char.IsLetterOrDigit(c) || c is '_' or '-');

    private static readonly JsonSerializerOptions ExportJson = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string ExportToJson(ServerSettingsData data) => JsonSerializer.Serialize(data, ExportJson);

    public static ServerSettingsImportResult ImportFromJson(string json, string expectedGameKey)
    {
        try
        {
            var data = JsonSerializer.Deserialize<ServerSettingsData>(json ?? "", ExportJson);
            if (data is null) return new ServerSettingsImportResult { Ok = false, Message = "empty data" };
            data.GameKey = (data.GameKey ?? "").Trim().ToLowerInvariant();
            if (!string.Equals(data.GameKey, expectedGameKey, StringComparison.OrdinalIgnoreCase))
                return new ServerSettingsImportResult { Ok = false, Message = "game mismatch: " + data.GameKey };
            data.GameTitle = GameTitle(data.GameKey);
            data.MaxPlayersLimit = data.GameKey == "bc2" ? 32 : 64;
            data.MaxPlayers = Math.Clamp(data.MaxPlayers, 1, data.MaxPlayersLimit);
            data.Name = CleanText(data.Name);
            data.Description = CleanText(data.Description);
            data.AdminPassword = (data.AdminPassword ?? "").Trim();
            if (data.AdminPassword.Length > 0 && !IsValidPassword(data.AdminPassword))
                return new ServerSettingsImportResult { Ok = false, Message = "invalid admin password" };
            return new ServerSettingsImportResult { Ok = true, Data = data };
        }
        catch (Exception ex)
        {
            return new ServerSettingsImportResult { Ok = false, Message = ex.Message };
        }
    }

    private static ServerSettingsLoadResult Fail(string message) => new() { Ok = false, Message = message };

    private static string GameTitle(string gameKey) => gameKey switch
    {
        "bf4" => "Battlefield 4",
        "bf3" => "Battlefield 3",
        "bfh" => "BF Hardline",
        "bc2" => "Battlefield BC2",
        _ => gameKey,
    };

    private static string GameDirName(string gameKey) => gameKey switch
    {
        "bf4" => "Battlefield_4_Server",
        "bf3" => "Battlefield_3_Server",
        "bfh" => "Battlefield_BFH_Server",
        "bc2" => "Battlefield_bc2_Server",
        _ => "",
    };

    private static string GameDir(string root, string gameKey)
    {
        var name = GameDirName(gameKey);
        return name.Length == 0 ? "" : Path.Combine(root, name);
    }

    private static string? ServerXmlPath(string root, string gameKey) => gameKey switch
    {
        "bf4" => Path.Combine(root, "Xampp", "htdocs", "bf4.gos.ea.com", "Battlefield", "4", "config", "pc", "server.xml"),
        "bf3" => Path.Combine(root, "Xampp", "htdocs", "easo", "editorial", "Battlefield", "3", "config", "pc", "server.xml"),
        "bfh" => Path.Combine(root, "Xampp", "htdocs", "bf4.gos.ea.com", "Battlefield", "Havana", "config", "pc", "server.xml"),
        _ => null,
    };

    private static string CleanText(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        return value.Replace("\r", " ").Replace("\n", " ").Replace("\"", "'").Trim();
    }

    private static string Quote(string value) => "\"" + value + "\"";

    private static string Bool(bool value) => value ? "true" : "false";

    private static int NormalizeTick(int rate) => rate >= 90 ? 120 : 60;

    private static int NormalizeXp(double value) => value > 1 && value <= 2 ? 2 : 1;

    private static bool FilesEqual(string a, string b)
    {
        try
        {
            if (!File.Exists(a) || !File.Exists(b)) return false;
            var fa = new FileInfo(a);
            var fb = new FileInfo(b);
            if (fa.Length != fb.Length) return false;
            var ba = File.ReadAllBytes(a);
            var bb = File.ReadAllBytes(b);
            return ba.AsSpan().SequenceEqual(bb);
        }
        catch
        {
            return false;
        }
    }

    private static int DetectBc2Xp(string asyncDir)
    {
        var main = Path.Combine(asyncDir, "startup-00.fbrb");
        if (!File.Exists(main)) return 0;
        if (FilesEqual(main, Path.Combine(asyncDir, "X2", "startup-00.fbrb"))) return 2;
        if (FilesEqual(main, Path.Combine(asyncDir, "X5", "startup-00.fbrb"))) return 5;
        return 0;
    }

    private static bool TryParseScheduleDate(string? value, out DateTime date)
    {
        date = default;
        if (string.IsNullOrEmpty(value)) return false;
        var s = value.Trim().Replace('-', '/');
        return DateTime.TryParseExact(s, "yyyy/MM/dd/HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    private static double ReadXmlScoreMultiplier(string xmlPath)
    {
        try
        {
            var doc = new XmlDocument { PreserveWhitespace = true };
            doc.Load(xmlPath);
            var nodes = doc.SelectNodes("server/schedule");
            if (nodes is null || nodes.Count == 0) return 1;
            var sm = nodes[0]?.SelectSingleNode("config/ScoreMultiplier");
            var text = sm?.InnerText.Trim();
            if (!string.IsNullOrEmpty(text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) return value;
        }
        catch
        {
        }
        return 1;
    }

    private static int? ReadBatVar(string? batPath, string name)
    {
        try
        {
            if (string.IsNullOrEmpty(batPath) || !File.Exists(batPath)) return null;
            var rx = new Regex(@"^(?i)set\s+""?" + Regex.Escape(name) + @"=(.*?)""?$");
            foreach (var raw in File.ReadAllLines(batPath))
            {
                var m = rx.Match(raw.Trim());
                if (m.Success && int.TryParse(m.Groups[1].Value.Trim(), out var value)) return value;
            }
        }
        catch
        {
        }
        return null;
    }

    private static string? ReadBatVarString(List<string> lines, string name)
    {
        var rx = new Regex(@"^(?i)\s*set\s+""?" + Regex.Escape(name) + @"=(.*?)""?\s*$");
        foreach (var line in lines)
        {
            var m = rx.Match(line);
            if (m.Success) return m.Groups[1].Value;
        }
        return null;
    }

    private static void SetBatVar(List<string> lines, string name, string value)
    {
        var rx = new Regex(@"^(?i)(\s*set\s+)""?" + Regex.Escape(name) + @"=(.*?)""?\s*$");
        for (var i = 0; i < lines.Count; i++)
        {
            var m = rx.Match(lines[i]);
            if (!m.Success) continue;
            lines[i] = m.Groups[1].Value + name + "=" + value;
            return;
        }
        var newLine = "set " + name + "=" + value;
        var startIdx = lines.FindIndex(l => l.TrimStart().StartsWith("start ", StringComparison.OrdinalIgnoreCase));
        if (startIdx >= 0) lines.Insert(startIdx, newLine);
        else lines.Add(newLine);
    }

    private static bool IsCommandLine(string line, string key)
    {
        var t = line.TrimStart();
        if (!t.StartsWith(key, StringComparison.OrdinalIgnoreCase)) return false;
        if (t.Length == key.Length) return true;
        var c = t[key.Length];
        return c == ' ' || c == '\t';
    }

    private static int FindCommand(List<string> lines, string key)
    {
        for (var i = 0; i < lines.Count; i++)
            if (IsCommandLine(lines[i], key)) return i;
        return -1;
    }

    private static string? ReadCommandValue(List<string> lines, string key)
    {
        var idx = FindCommand(lines, key);
        if (idx < 0) return null;
        var t = lines[idx].TrimStart();
        return t.Substring(key.Length).Trim();
    }

    private static string? ReadQuotedCommand(List<string> lines, string key)
    {
        var rest = ReadCommandValue(lines, key);
        if (rest is null) return null;
        if (rest.Length >= 2 && rest[0] == '"')
        {
            var end = rest.IndexOf('"', 1);
            if (end > 0) return rest.Substring(1, end - 1);
        }
        return rest.Trim('"');
    }

    private static bool? ReadBoolCommand(List<string> lines, string key)
    {
        var rest = ReadCommandValue(lines, key);
        if (rest is null) return null;
        rest = rest.Trim('"').Trim();
        var token = rest.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        if (bool.TryParse(token, out var b)) return b;
        if (token == "1") return true;
        if (token == "0") return false;
        return null;
    }

    private static int? ReadIntCommand(List<string> lines, string key)
    {
        var rest = ReadCommandValue(lines, key);
        if (rest is null) return null;
        var token = rest.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        return int.TryParse(token, out var value) ? value : null;
    }

    private static void SetCommand(List<string> lines, string key, string value)
    {
        var newText = value.Length == 0 ? key : key + " " + value;
        var idx = FindCommand(lines, key);
        if (idx < 0)
        {
            lines.Add(newText);
            return;
        }
        for (var i = lines.Count - 1; i > idx; i--)
            if (IsCommandLine(lines[i], key)) lines.RemoveAt(i);
        if (string.Equals(lines[idx].Trim(), newText, StringComparison.Ordinal)) return;
        var indent = lines[idx].Substring(0, lines[idx].Length - lines[idx].TrimStart().Length);
        lines[idx] = indent + newText;
    }

    private static void RemoveCommand(List<string> lines, string key)
    {
        for (var i = lines.Count - 1; i >= 0; i--)
            if (IsCommandLine(lines[i], key)) lines.RemoveAt(i);
    }

    private static void SetFlag(List<string> lines, string key, bool on)
    {
        if (on)
        {
            SetCommand(lines, key, "true");
            return;
        }
        var value = ReadCommandValue(lines, key);
        if (value is null || string.Equals(value, "false", StringComparison.OrdinalIgnoreCase)) return;
        RemoveCommand(lines, key);
    }

    private static bool TryIniKey(string line, out string key)
    {
        key = "";
        var t = line.Trim();
        if (t.Length == 0 || t.StartsWith('[') || t.StartsWith(';') || t.StartsWith('#')) return false;
        var eq = t.IndexOf('=');
        if (eq <= 0) return false;
        key = t.Substring(0, eq).Trim();
        return key.Length > 0;
    }

    private static int FindIni(List<string> lines, string key)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            if (!TryIniKey(lines[i], out var k)) continue;
            if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }

    private static string? ReadIni(List<string> lines, string key)
    {
        var idx = FindIni(lines, key);
        if (idx < 0) return null;
        var line = lines[idx];
        var eq = line.IndexOf('=');
        return eq < 0 ? null : line.Substring(eq + 1).Trim();
    }

    private static bool? ReadBoolIni(List<string> lines, string key)
    {
        var val = ReadIni(lines, key);
        if (val is null) return null;
        if (bool.TryParse(val, out var b)) return b;
        if (val == "1") return true;
        if (val == "0") return false;
        return null;
    }

    private static void SetIni(List<string> lines, string key, string value, string? section = null)
    {
        var idx = FindIni(lines, key);
        if (idx >= 0)
        {
            ReplaceIniValue(lines, idx, value);
            for (var i = lines.Count - 1; i > idx; i--)
            {
                if (TryIniKey(lines[i], out var k) && string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
                    lines.RemoveAt(i);
            }
            return;
        }

        var newLine = section is null ? key + "=" + value : key + " = " + value;
        if (section is null)
        {
            lines.Add(newLine);
            return;
        }

        var header = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            if (string.Equals(lines[i].Trim(), "[" + section + "]", StringComparison.OrdinalIgnoreCase)) { header = i; break; }
        }
        if (header < 0)
        {
            if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length > 0) lines.Add("");
            lines.Add("[" + section + "]");
            lines.Add(newLine);
            return;
        }
        var next = lines.Count;
        for (var i = header + 1; i < lines.Count; i++)
        {
            if (lines[i].TrimStart().StartsWith('[')) { next = i; break; }
        }
        var insertAt = next;
        for (var i = next - 1; i > header; i--)
        {
            if (lines[i].Trim().Length > 0) { insertAt = i + 1; break; }
        }
        lines.Insert(insertAt, newLine);
    }

    private static void ReplaceIniValue(List<string> lines, int idx, string value)
    {
        var line = lines[idx];
        var eq = line.IndexOf('=');
        if (eq < 0) { lines[idx] = value; return; }
        var p = eq + 1;
        while (p < line.Length && (line[p] == ' ' || line[p] == '\t')) p++;
        var spacing = line.Substring(eq + 1, p - eq - 1);
        lines[idx] = line.Substring(0, eq + 1) + spacing + value;
    }

    private static void SaveTextIfChanged(TextFile file, string path, List<string> changed)
    {
        var text = file.Build();
        if (string.Equals(text, file.OriginalText, StringComparison.Ordinal)) return;
        var backup = path + BackupSuffix;
        if (!File.Exists(backup)) File.Copy(path, backup, overwrite: false);
        file.Write(path);
        if (!changed.Contains(path, StringComparer.OrdinalIgnoreCase)) changed.Add(path);
    }

    private sealed class TextFile
    {
        public List<string> Lines { get; } = new();
        public string NewLine { get; private set; } = "\r\n";
        public bool TrailingNewline { get; private set; }
        public bool Bom { get; private set; }
        public string OriginalText { get; private set; } = "";

        public static TextFile Read(string path)
        {
            var result = new TextFile();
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

        public string Build() => string.Join(NewLine, Lines) + (TrailingNewline ? NewLine : "");

        public void Write(string path) => File.WriteAllText(path, Build(), new UTF8Encoding(Bom));
    }
}
