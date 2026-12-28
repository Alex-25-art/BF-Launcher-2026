using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Launcher.Core;

Console.OutputEncoding = Encoding.UTF8;
var baseDir = Path.Combine(Path.GetTempPath(), "bf-botstest-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(baseDir);
int pass = 0, fail = 0;
void Check(string name, bool cond, string detail = "")
{
    if (cond) { pass++; Console.WriteLine("PASS " + name); }
    else { fail++; Console.WriteLine("FAIL " + name + (detail.Length > 0 ? " — " + detail : "")); }
}

try
{
    // ---------- BC2 Phoenix ----------
    var root = Path.Combine(baseDir, "root");
    var bc2Mod = Path.Combine(root, "Bots", "Project-Phoenix-BC2-3.1.1");
    Directory.CreateDirectory(bc2Mod);
    Directory.CreateDirectory(Path.Combine(root, "Battlefield_bc2_Server", "Instance", "AdminScripts"));
    Directory.CreateDirectory(Path.Combine(root, "Battlefield_bc2_Server", "Instance"));
    File.WriteAllText(Path.Combine(root, "Battlefield_bc2_Server", "Instance", "AdminScripts", "Startup.txt"), "vars.hardCore false\r\n");
    File.WriteAllText(Path.Combine(root, "Battlefield_bc2_Server", "Instance", "ServerOptions.ini"), "Name = Test\r\nServerDescription = d\r\nNumGameClientSlots = 32\r\nGameModID = BC2\r\nRemoteAdminPassword = pass1234\r\n");
    var phoenixSrc = @"C:\BF-Portable2026\Bots\Project-Phoenix-BC2-3.1.1\phoenix.ini";
    File.Copy(phoenixSrc, Path.Combine(bc2Mod, "phoenix.ini"));
    var defBc2 = new ServiceDefinition { Id = "bc2-bots", GameKey = "bc2", InstanceFolder = "Instance", IsBotServer = true, BotMod = new BotModInfo { Folder = bc2Mod, Id = "phoenix-bc2", Name = "Project Phoenix", Version = "3.1.1", GameKey = "bc2" } };
    var loadBc2 = BotSettingsService.Load(root, defBc2);
    Check("bc2 available", loadBc2.Ok && loadBc2.Available, loadBc2.Message);
    Check("bc2 values default read", loadBc2.Values["FillTeamsTo"] == "0" && loadBc2.Values["RespawnDelay"] == "6" && loadBc2.Values["Difficulty"] == "2" && loadBc2.Values["Vehicles"] == "2" && loadBc2.Values["BotDamage"] == "1.2", string.Join(",", loadBc2.Values.Select(kv => kv.Key + "=" + kv.Value)));
    Check("bc2 16 fields", BotSettingsService.FieldsFor("bc2").Count == 16, BotSettingsService.FieldsFor("bc2").Count.ToString());
    var vBc2 = new Dictionary<string, string>(loadBc2.Values);
    vBc2["Difficulty"] = "3";
    vBc2["Grenades"] = "0";
    vBc2["BotDamage"] = "2";
    vBc2["Vehicles"] = "1";
    vBc2["RushObjectives"] = "0";
    var changed = new List<string>();
    BotSettingsService.Save(root, defBc2, vBc2, changed, "ru_RU");
    var phoenixText = File.ReadAllText(Path.Combine(bc2Mod, "phoenix.ini"));
    Check("bc2 save changed one file", changed.Count == 1 && changed[0].EndsWith("phoenix.ini"), string.Join(",", changed));
    Check("bc2 backup created", File.Exists(Path.Combine(bc2Mod, "phoenix.ini.launcher-bak")));
var bc2Backup = BotSettingsService.LoadBackupValues(root, defBc2);
Check("bc2 backup values loaded", bc2Backup is not null && bc2Backup["Difficulty"] == loadBc2.Values["Difficulty"] && bc2Backup["Grenades"] == loadBc2.Values["Grenades"] && bc2Backup["BotDamage"] == loadBc2.Values["BotDamage"], bc2Backup is null ? "null" : string.Join(",", bc2Backup.Where(kv => kv.Key is "Difficulty" or "Grenades" or "BotDamage").Select(kv => kv.Key + "=" + kv.Value)));
Check("bc2 has backup", BotSettingsService.HasBackup(root, defBc2));
    Check("bc2 difficulty written as 3", phoenixText.Contains("Difficulty=3"));
    Check("bc2 grenades 0", phoenixText.Contains("Grenades=0"));
    Check("bc2 botdamage 2", phoenixText.Contains("BotDamage=2") && !phoenixText.Contains("BotDamage=1.2"));
    Check("bc2 comments kept", phoenixText.Contains("; 1 = easy, 2 = normal, 3 = hard (reaction time, turn speed, aim spread)."));
    Check("bc2 rounds untouched", phoenixText.Contains("BotsPerTeam=15"));
    var reload = BotSettingsService.Load(root, defBc2);
    Check("bc2 reload", reload.Values["Difficulty"] == "3" && reload.Values["Grenades"] == "0" && reload.Values["BotDamage"] == "2" && reload.Values["Vehicles"] == "1" && reload.Values["RushObjectives"] == "0");
    changed.Clear();
    BotSettingsService.Save(root, defBc2, vBc2, changed, "ru_RU");
    Check("bc2 save same -> no changes", changed.Count == 0);
    // out of range clamped
    vBc2["BotDamage"] = "99";
    vBc2["Difficulty"] = "7";
    changed.Clear();
    BotSettingsService.Save(root, defBc2, vBc2, changed, "ru_RU");
    var clamp = BotSettingsService.Load(root, defBc2);
    Check("bc2 clamped/invalid -> range/default", clamp.Values["BotDamage"] == "4" && clamp.Values["Difficulty"] == "2", clamp.Values["BotDamage"] + "/" + clamp.Values["Difficulty"]);

    // ServerSettings round-trip for BC2 bot server
    var ss = ServerSettingsService.Load(root, defBc2, "ru_RU");
    Check("srvset bc2 bot load ok", ss.Ok && ss.Data is not null, ss.Message);
    Check("srvset bc2 has BotValues", ss.Data!.BotValues is not null && ss.Data.BotValues["Difficulty"] == "2", ss.Data.BotValues?.Count.ToString() ?? "null");
    ss.Data.Name = "BC2 bots";
    ss.Data.BotCount = 20;
    ss.Data.BotValues!["Revive"] = "0";
    ss.Data.BotValues!["RespawnDelay"] = "10";
    var saveRes = ServerSettingsService.Save(root, defBc2, ss.Data, "ru_RU");
    Check("srvset bc2 save ok", saveRes.Ok, saveRes.Message);
    var afterSave = File.ReadAllText(Path.Combine(bc2Mod, "phoenix.ini"));
    Check("srvset wrote bots per team 10", afterSave.Contains("BotsPerTeam=10"));
    Check("srvset wrote Revive=0", afterSave.Contains("Revive=0"));
    Check("srvset wrote RespawnDelay=10", afterSave.Contains("RespawnDelay=10"));
    Check("srvset snapshot has phoenix candidate", ServerSettingsService.CollectCandidateFiles(root, defBc2).Any(f => f.EndsWith("phoenix.ini")));

    // ---------- BF3 AltBotMod ----------
    var bf3Dir = Path.Combine(root, "BotMod");
    var bf3ModSrc = @"C:\BF-Portable2026\Bots\Battlefield-3-BotsAltBotMod\files\BotMod\enhanced.ini";
    if (!File.Exists(bf3ModSrc)) bf3ModSrc = @"C:\BF-Portable2026\BotMod\enhanced.ini";
    Directory.CreateDirectory(bf3Dir);
    File.Copy(bf3ModSrc, Path.Combine(bf3Dir, "enhanced.ini"));
    File.WriteAllText(Path.Combine(bf3Dir, "botcount.txt"), "35\n");
    Directory.CreateDirectory(Path.Combine(root, "Battlefield_3_Server", "Instance", "Admin"));
    File.WriteAllText(Path.Combine(root, "Battlefield_3_Server", "Instance", "Admin", "Startup.txt"), "vars.serverName \"BF3 bots\"\r\nvars.serverDescription \"\"\r\nvars.maxPlayers 64\r\nadmin.password \"pass1234\"\r\nvars.hud true\r\n");
    Directory.CreateDirectory(Path.Combine(root, "Battlefield_3_Server", "Scripts"));
    File.WriteAllText(Path.Combine(root, "Battlefield_3_Server", "Scripts", "Win32Game.cfg"), "");
    var defBf3 = new ServiceDefinition { Id = "bf3-bots", GameKey = "bf3", InstanceFolder = "Instance", IsBotServer = true, Ports = new[] { 25300 }, RconPorts = new[] { 47900 }, RconPort = 47900, RconPassword = "pass1234", RconHost = "127.0.0.1" };
    var loadBf3 = BotSettingsService.Load(root, defBf3);
    Check("bf3 available", loadBf3.Ok && loadBf3.Available, loadBf3.Message);
    Check("bf3 fields 21", BotSettingsService.FieldsFor("bf3").Count == 21, BotSettingsService.FieldsFor("bf3").Count.ToString());
    Check("bf3 values from global", loadBf3.Values["Difficulty"] == "elite" && loadBf3.Values["Aggression"] == "2" && loadBf3.Values["ArmoredVehicles"] == "1" && loadBf3.Values["BotDamage"] == "1.5", string.Join(",", loadBf3.Values.Select(kv => kv.Key + "=" + kv.Value)));
    var vBf3 = new Dictionary<string, string>(loadBf3.Values);
    vBf3["Difficulty"] = "hard";
    vBf3["Jets"] = "0";
    vBf3["Aggression"] = "0";
    changed.Clear();
    BotSettingsService.Save(root, defBf3, vBf3, changed, "ru_RU");
    var instPath = Path.Combine(bf3Dir, "enhanced_25300.ini");
    Check("bf3 instance ini created", File.Exists(instPath), string.Join(",", changed));
    var instText = File.Exists(instPath) ? File.ReadAllText(instPath) : "";
    Check("bf3 instance ini has overrides", instText.Contains("Difficulty=hard") && instText.Contains("Jets=0") && instText.Contains("Aggression=0"), instText);
    Check("bf3 instance ini no unchanged keys", !instText.Contains("ArmoredVehicles"), instText);
    var cmdPath = Path.Combine(root, "Battlefield_3_Server", "BotMod_25300.cmd");
    Check("bf3 cmd ehreload written", File.Exists(cmdPath) && File.ReadAllText(cmdPath).Contains("ehreload"));
    var loadBf3b = BotSettingsService.Load(root, defBf3);
    Check("bf3 reload effective", loadBf3b.Values["Difficulty"] == "hard" && loadBf3b.Values["Jets"] == "0" && loadBf3b.Values["Aggression"] == "0" && loadBf3b.Values["ArmoredVehicles"] == "1");
    File.Delete(cmdPath);
    vBf3["Difficulty"] = "elite";
    changed.Clear();
    BotSettingsService.Save(root, defBf3, vBf3, changed, "ru_RU");
    instText = File.ReadAllText(instPath);
    Check("bf3 back to global removes override", !instText.Contains("Difficulty=") && instText.Contains("Jets=0"));
    Check("bf3 cmd written when other overrides changed", File.Exists(cmdPath) && File.ReadAllText(cmdPath).Contains("ehreload"));
    loadBf3b = BotSettingsService.Load(root, defBf3);
    Check("bf3 reload after revert", loadBf3b.Values["Difficulty"] == "elite" && loadBf3b.Values["Jets"] == "0");
    File.Delete(cmdPath);
    vBf3["Jets"] = "1";
    vBf3["Aggression"] = "2";
    changed.Clear();
    BotSettingsService.Save(root, defBf3, vBf3, changed, "ru_RU");
    instText = File.ReadAllText(instPath);
    Check("bf3 all overrides removed", !instText.Contains("Jets=") && !instText.Contains("Aggression=") && !instText.Contains("Difficulty="), instText);
    Check("bf3 no cmd when nothing differs from global", !File.Exists(cmdPath));

// BF3: .launcher-bak restore and stale-override warning
vBf3["Jets"] = "0";
changed.Clear();
BotSettingsService.Save(root, defBf3, vBf3, changed, "ru_RU");
Check("bf3 override written again", File.ReadAllText(instPath).Contains("Jets=0"), string.Join(",", changed));
Check("bf3 instance backup created", BotSettingsService.HasBackup(root, defBf3) && File.Exists(instPath + ".launcher-bak"));
Check("bf3 override fresh after save", !BotSettingsService.Load(root, defBf3).OverrideStale);
var bf3GlobalPath = Path.Combine(bf3Dir, "enhanced.ini");
File.AppendAllText(bf3GlobalPath, "\r\n; changed by test\r\n");
Check("bf3 override stale after global change", BotSettingsService.Load(root, defBf3).OverrideStale);
var bf3BackupVals = BotSettingsService.LoadBackupValues(root, defBf3);
Check("bf3 backup values loaded", bf3BackupVals is not null && bf3BackupVals["Jets"] == "0" && bf3BackupVals["Difficulty"] == "hard" && bf3BackupVals["Aggression"] == "0" && bf3BackupVals["ArmoredVehicles"] == "1", bf3BackupVals is null ? "null" : string.Join(",", bf3BackupVals.Where(kv => kv.Key is "Jets" or "Difficulty" or "Aggression" or "ArmoredVehicles").Select(kv => kv.Key + "=" + kv.Value)));
changed.Clear();
BotSettingsService.Save(root, defBf3, bf3BackupVals!, changed, "ru_RU");
var bf3AfterRestore = File.ReadAllText(instPath);
Check("bf3 backup restore applied", bf3AfterRestore.Contains("Difficulty=hard") && bf3AfterRestore.Contains("Jets=0") && bf3AfterRestore.Contains("Aggression=0"), bf3AfterRestore);
Check("bf3 override fresh after restore save", !BotSettingsService.Load(root, defBf3).OverrideStale);
if (File.Exists(cmdPath)) File.Delete(cmdPath);

    // ---------- BFH Thugbot ----------
    var bfhSrv = Path.Combine(root, "Battlefield_BFH_Server");
    Directory.CreateDirectory(Path.Combine(bfhSrv, "Instance", "Admin"));
    File.WriteAllText(Path.Combine(bfhSrv, "Instance", "Admin", "Startup.txt"), "vars.serverName \"BFH bots\"\r\nvars.serverDescription \"\"\r\nvars.maxPlayers 64\r\nadmin.password \"pass1234\"\r\nvars.preset Normal\r\n");
    File.Copy(@"C:\BF-Portable2026\Battlefield_BFH_Server\Thugbot.ini", Path.Combine(bfhSrv, "Thugbot.ini"));
    var defBfh = new ServiceDefinition { Id = "bfh-bots", GameKey = "bfh", InstanceFolder = "Instance", IsBotServer = true };
    var loadBfh = BotSettingsService.Load(root, defBfh);
    Check("bfh available", loadBfh.Ok && loadBfh.Available, loadBfh.Message);
    Check("bfh values", loadBfh.Values["Difficulty"] == "hard" && loadBfh.Values["Aggression"] == "2" && loadBfh.Values["Vehicles"] == "0" && loadBfh.Values["DefendShare"] == "0.15", string.Join(",", loadBfh.Values.Select(kv => kv.Key + "=" + kv.Value)));
    var vBfh = new Dictionary<string, string>(loadBfh.Values);
    vBfh["Difficulty"] = "veteran";
    vBfh["Vehicles"] = "1";
    changed.Clear();
    BotSettingsService.Save(root, defBfh, vBfh, changed, "ru_RU");
    var thText = File.ReadAllText(Path.Combine(bfhSrv, "Thugbot.ini"));
    Check("bfh thugbot.ini updated", thText.Contains("Difficulty=veteran") && thText.Contains("Vehicles=1"), thText);
    Check("bfh backup", File.Exists(Path.Combine(bfhSrv, "Thugbot.ini.launcher-bak")));
    Check("bfh cmd ini written", File.Exists(Path.Combine(bfhSrv, "Thugbot_cmd.txt")) && File.ReadAllText(Path.Combine(bfhSrv, "Thugbot_cmd.txt")).Trim() == "ini");
    var loadBfh2 = BotSettingsService.Load(root, defBfh);
    Check("bfh reload", loadBfh2.Values["Difficulty"] == "veteran" && loadBfh2.Values["Vehicles"] == "1" && loadBfh2.Values["Aggression"] == "2");
    Directory.CreateDirectory(Path.Combine(bfhSrv, "Scripts"));
    File.WriteAllText(Path.Combine(bfhSrv, "Scripts", "Win32Game.cfg"), "");
    var defPwd = new ServiceDefinition { Id = "bfh-pwd", GameKey = "bfh", InstanceFolder = "Instance" };
    var cp = ServerSettingsService.ChangeAdminPassword(root, defPwd, "newpass99", "ru_RU");
    var cpLoaded = ServerSettingsService.Load(root, defPwd, "ru_RU");
    Check("srvset change admin password ok", cp.Ok && cpLoaded.Ok && cpLoaded.Data?.AdminPassword == "newpass99", cp.Message + " / " + (cpLoaded.Data?.AdminPassword ?? "null"));
    Check("srvset startup has new password", File.ReadAllText(Path.Combine(bfhSrv, "Instance", "Admin", "Startup.txt")).Contains("admin.password \"newpass99\""));
    var cpBad = ServerSettingsService.ChangeAdminPassword(root, defPwd, "x", "ru_RU");
    Check("srvset change admin password invalid", !cpBad.Ok && cpBad.Message.Contains("Пароль"), cpBad.Message);
    var cpSame = ServerSettingsService.ChangeAdminPassword(root, defPwd, "newpass99", "ru_RU");
    Check("srvset change admin password same", !cpSame.Ok && cpSame.Message.Contains("совпадает"), cpSame.Message);

    // ---------- MapCatalog / MapList ----------
    Check("catalog bf4 name", MapCatalog.MapName("bf4", "MP_Siege") == "Siege of Shanghai");
    Check("catalog bf4 mode", MapCatalog.ModeName("bf4", "ConquestLarge0") == "Conquest Large");
    Check("catalog bf3 name", MapCatalog.MapName("bf3", "MP_003") == "Teheran Highway");
    Check("catalog bfh name", MapCatalog.MapName("bfh", "MP_Hills") == "Hollywood Heights");
    Check("catalog bfh mode", MapCatalog.ModeName("bfh", "Hostage0") == "Rescue");
    Check("catalog bc2 name", MapCatalog.MapName("bc2", "MP_006") == "Arica Harbor");
    Check("catalog unknown", MapCatalog.MapName("bf4", "XP99") == "XP99");
    Check("catalog bf4 maps", MapCatalog.Maps("bf4").Count == 10);
    Check("catalog bf3 maps", MapCatalog.Maps("bf3").Count == 29, MapCatalog.Maps("bf3").Count.ToString());
    Check("catalog bfh maps", MapCatalog.Maps("bfh").Count == 27, MapCatalog.Maps("bfh").Count.ToString());
    Check("catalog bc2 maps", MapCatalog.Maps("bc2").Any(m => m.Code == "NAM_MP_007SDM" && m.Mode == "SQDM"));

    var bf4ml = "MP_Siege ConquestLarge0 2\nMP_Flooded RushLarge0 1\n";
    var e4 = MapListService.ParseEntries("bf4", bf4ml);
    Check("maplist bf4 parse", e4.Count == 2 && e4[0].Map == "MP_Siege" && e4[0].Mode == "ConquestLarge0" && e4[0].Rounds == 2 && e4[1].Rounds == 1);
    Check("maplist bf4 format", MapListService.FormatEntries("bf4", e4) == "MP_Siege ConquestLarge0 2\nMP_Flooded RushLarge0 1");
    Check("maplist bfh format", MapListService.FormatEntries("bfh", new[] { new MapListEntry { Map = "MP_Hills", Mode = "Hostage0", Rounds = 1 } }) == "MP_Hills Hostage0 1");
    var bc2text = File.ReadAllText(@"C:\BF-Portable2026\Battlefield_bc2_Server\Instance\maplist.txt");
    var ec2 = MapListService.ParseEntries("bc2", bc2text);
    Check("maplist bc2 parse", ec2.Count == 11 && ec2.All(e => e.Mode == "CONQUEST") && ec2[0].Map == "MP_001", ec2.Count.ToString());
    var bc2fmt = MapListService.FormatEntries("bc2", ec2);
    Check("maplist bc2 format roundtrip", MapListService.ParseEntries("bc2", bc2fmt).Count == 11 && bc2fmt.StartsWith("CONQUEST\nLevels/MP_001 1"));
    var rushList = new[] { new MapListEntry { Map = "MP_002", Mode = "RUSH", Rounds = 2 }, new MapListEntry { Map = "MP_004", Mode = "RUSH", Rounds = 1 } };
    Check("maplist bc2 rush mode line", MapListService.FormatEntries("bc2", rushList) == "RUSH\nLevels/MP_002 2\nLevels/MP_004 1");

    // ---------- RconControlService.ParsePlayers ----------
    var words = new[] { "OK", "7", "name", "guid", "teamId", "squadId", "kills", "deaths", "score", "ping", "type",
        "PlayerOne", "abc123", "1", "1", "10", "3", "1234", "42", "player",
        "Bot ][ RU", "def456", "2", "2", "5", "8", "777", "0", "player" };
    // 7 fields per player: name, teamId, squadId, kills, deaths, score, ping  -> rebuild with exactly 7
    var w2 = new List<string> { "OK", "9", "name", "guid", "teamId", "squadId", "kills", "deaths", "score", "ping", "type", "2" };
    w2.AddRange(new[] { "PlayerOne", "abc", "1", "2", "10", "3", "1234", "42", "player" });
    w2.AddRange(new[] { "Bot][RU", "def", "2", "0", "5", "8", "777", "0", "player" });
    var pl = RconControlService.ParsePlayers(w2.ToArray());
    Check("rcon players parsed", pl.Count == 2 && pl[0].Name == "PlayerOne" && pl[0].TeamId == 1 && pl[0].SquadId == 2 && pl[0].Kills == 10 && pl[0].Deaths == 3 && pl[0].Score == 1234 && pl[0].Ping == 42 && pl[0].Kind == "player", pl.Count.ToString());
    Check("rcon players second", pl.Count > 1 && pl[1].Name == "Bot][RU" && pl[1].TeamId == 2 && pl[1].Kills == 5);
    Check("rcon players empty", RconControlService.ParsePlayers(new[] { "OK", "1", "name" }).Count == 0);

    // ---------- fake RCON server: RefreshAsync + PlayMapAsync ----------
    var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    var port = ((IPEndPoint)listener.LocalEndpoint).Port;
    var serverTask = FakeRconAsync(listener, "pass1234");
    var defR = new ServiceDefinition { Id = "bf4-bots", GameKey = "bf4", RconHost = "127.0.0.1", RconPort = port, RconPassword = "pass1234" };
    var snap = await RconControlService.RefreshAsync(defR, "ru_RU");
    Check("rcon refresh ok", snap.Ok, snap.Message);
    Check("rcon status parsed", snap.Status is not null && snap.Status.ServerName == "BF4 Bots" && snap.Status.Map == "MP_Siege" && snap.Status.Mode == "ConquestLarge0" && snap.Status.Players == 2 && snap.Status.MaxPlayers == 64 && snap.Status.RoundsPlayed == 0 && snap.Status.RoundTime == 754, snap.Status?.Map ?? "null");
    Check("rcon rotation parsed", snap.Rotation.Count == 2 && snap.Rotation[0].Map == "MP_Siege" && snap.Rotation[0].Rounds == 2 && snap.Rotation[1].Map == "MP_Flooded", string.Join(";", snap.Rotation.Select(r => r.Map + "/" + r.Rounds)));
    Check("rcon indices", snap.CurrentIndex == 0 && snap.NextIndex == 1, snap.CurrentIndex + "/" + snap.NextIndex);
    Check("rcon players", snap.Players.Count == 2 && snap.Players[0].Name == "PlayerOne", snap.Players.Count.ToString());

    var listener2 = new TcpListener(IPAddress.Loopback, 0);
    listener2.Start();
    var port2 = ((IPEndPoint)listener2.LocalEndpoint).Port;
    var received = new ConcurrentQueue<string[]>();
    var serverTask2 = FakeRconAsync(listener2, "pass1234", received);
    defR = new ServiceDefinition { Id = "bf4-bots", GameKey = "bf4", RconHost = "127.0.0.1", RconPort = port2, RconPassword = "pass1234" };
    var mr = await RconControlService.PlayMapAsync(defR, "MP_Flooded", "RushLarge0", true, "ru_RU");
    Check("rcon play map ok", mr.Ok && mr.Message.Contains("Flood Zone"), mr.Message);
    var nr = await RconControlService.PlayMapAsync(defR, "MP_Siege", "ConquestLarge0", false, "ru_RU");
    Check("rcon play next ok", nr.Ok && nr.Message.Contains("Siege of Shanghai"), nr.Message);
    var rr = await RconControlService.RunNextRoundAsync(defR, "ru_RU");
    Check("rcon run next ok", rr.Ok, rr.Message);
    var rrr = await RconControlService.RestartRoundAsync(defR, "ru_RU");
    Check("rcon restart round ok", rrr.Ok, rrr.Message);
var er = await RconControlService.EndRoundAsync(defR, "ru_RU");
Check("rcon end round ok", er.Ok, er.Message);
var endWords = LastCommand(received, "mapList.endRound");
Check("rcon end round sends winner team", endWords.Length == 2 && endWords[1] == "1", string.Join(",", endWords));

    var listener3 = new TcpListener(IPAddress.Loopback, 0);
    listener3.Start();
    var port3 = ((IPEndPoint)listener3.LocalEndpoint).Port;
    var quirkMode = 0;
    var quirkEnded = false;
    var quirkCustom = (Func<string[], List<string>?>)(w =>
    {
        if (w.Length == 0) return null;
        if (w[0] == "serverInfo")
        {
            if (quirkMode == 1 || quirkEnded)
                return new List<string> { "OK", "BF4 Bots", "34", "64", "ConquestLarge0", "MP_Siege", "0", "2", "0", "0", "", "true", "false", "false", "654", "141", "127.0.0.1:47800" };
            return new List<string> { "OK", "BF4 Bots", "34", "64", "ConquestLarge0", "MP_Siege", "0", "2", "2", "800", "798", "0", "", "true", "false", "false", "654", "141", "127.0.0.1:47800" };
        }
        if (w[0] == "mapList.endRound")
        {
            if (quirkMode != 1) quirkEnded = true;
            return new List<string> { "UnableToEndRound" };
        }
        return null;
    });
    _ = FakeRconAsync(listener3, "pass1234", null, quirkCustom);
    var defQuirk = new ServiceDefinition { Id = "bf4-quirk", GameKey = "bf4", RconHost = "127.0.0.1", RconPort = port3, RconPassword = "pass1234" };
    var quirkOk = await RconControlService.EndRoundAsync(defQuirk, "ru_RU");
    Check("rcon end round quirk confirmed by tickets", quirkOk.Ok && quirkOk.Message.Contains("Раунд завершён"), quirkOk.Message);
    quirkMode = 1;
    quirkEnded = false;
    var quirkWarm = await RconControlService.EndRoundAsync(defQuirk, "ru_RU");
    Check("rcon end round warmup message", !quirkWarm.Ok && quirkWarm.Message.Contains("прогреве"), quirkWarm.Message);

    static string[] LastCommand(ConcurrentQueue<string[]> queue, string command) =>
        queue.Reverse().FirstOrDefault(w => w.Length > 0 && w[0] == command) ?? Array.Empty<string>();

    received.Clear();
    var say = await RconControlService.SayAsync(defR, "Hello world all!", "ru_RU");
    var sayWords = LastCommand(received, "admin.say");
    Check("rcon say ok", say.Ok && say.Message.Contains("Hello world all!"), say.Message);
    Check("rcon say single message word", sayWords.Length == 3 && sayWords[1] == "Hello world all!" && sayWords[2] == "all", string.Join("|", sayWords));
    var sayEmpty = await RconControlService.SayAsync(defR, "   ", "ru_RU");
    Check("rcon say empty rejected", !sayEmpty.Ok && sayEmpty.Message.Contains("объявления"), sayEmpty.Message);

    received.Clear();
    var kick = await RconControlService.KickAsync(defR, "PlayerOne", "", "ru_RU");
    var kickWords = LastCommand(received, "admin.kickPlayer");
    Check("rcon kick ok", kick.Ok && kick.Message.Contains("PlayerOne"), kick.Message);
    Check("rcon kick words", kickWords.Length == 3 && kickWords[1] == "PlayerOne" && kickWords[2].Length > 0, string.Join("|", kickWords));

    received.Clear();
    var ban = await RconControlService.BanAsync(defR, "PlayerOne", "", "ru_RU");
    var banWords = LastCommand(received, "banList.add");
    var banSave = LastCommand(received, "banList.save");
    Check("rcon ban ok", ban.Ok && ban.Message.Contains("PlayerOne"), ban.Message);
    Check("rcon ban add words", banWords.Length == 5 && banWords[1] == "name" && banWords[2] == "PlayerOne" && banWords[3] == "perm", string.Join("|", banWords));
    Check("rcon ban save sent", banSave.Length == 1, string.Join("|", banSave));

    received.Clear();
    var kill = await RconControlService.KillAsync(defR, "PlayerOne", "ru_RU");
    var killWords = LastCommand(received, "admin.killPlayer");
    Check("rcon kill ok", kill.Ok && kill.Message.Contains("PlayerOne"), kill.Message);
    Check("rcon kill words", killWords.Length == 2 && killWords[1] == "PlayerOne", string.Join("|", killWords));
    var emptyPlayer = await RconControlService.KillAsync(defR, " ", "ru_RU");
    Check("rcon player empty rejected", !emptyPlayer.Ok && emptyPlayer.Message.Contains("ник"), emptyPlayer.Message);

    received.Clear();
    var reloadMl = await RconControlService.ReloadMapListAsync(defR, "ru_RU");
    Check("rcon maplist load ok", reloadMl.Ok && LastCommand(received, "mapList.load").Length == 1, reloadMl.Message);
    var saveMl = await RconControlService.SaveMapListAsync(defR, "ru_RU");
    Check("rcon maplist save ok", saveMl.Ok && LastCommand(received, "mapList.save").Length == 1, saveMl.Message);

    received.Clear();
    var applyIdx = await RconControlService.ApplyIndexAsync(defR, 1, "MP_Flooded", "RushLarge0", false, "ru_RU");
    var setIdx = LastCommand(received, "mapList.setNextMapIndex");
    Check("rcon apply index next ok", applyIdx.Ok && applyIdx.Message.Contains("Flood Zone") && setIdx.Length == 2 && setIdx[1] == "1", applyIdx.Message);
    Check("rcon apply index no run when next", LastCommand(received, "mapList.runNextRound").Length == 0);
    var applyNow = await RconControlService.ApplyIndexAsync(defR, 0, "MP_Siege", "ConquestLarge0", true, "ru_RU");
    Check("rcon apply index now ok", applyNow.Ok && LastCommand(received, "mapList.runNextRound").Length == 1 && LastCommand(received, "mapList.setNextMapIndex").Length >= 2 && LastCommand(received, "mapList.setNextMapIndex")[1] == "0", applyNow.Message);

    received.Clear();
    var pwd = await RconControlService.ChangePasswordAsync(defR, "newpass99", "ru_RU");
    var pwdWords = LastCommand(received, "admin.password");
    Check("rcon change password ok", pwd.Ok && pwdWords.Length == 2 && pwdWords[1] == "newpass99", pwd.Message + " / " + string.Join("|", pwdWords));
    var pwdBad = await RconControlService.ChangePasswordAsync(defR, "x", "ru_RU");
    Check("rcon change password invalid", !pwdBad.Ok && pwdBad.Message.Contains("Пароль"), pwdBad.Message);

    var oldLogin = await RconControlService.RestartRoundAsync(new ServiceDefinition { Id = "bf4-old", GameKey = "bf4", RconHost = "127.0.0.1", RconPort = port2, RconPassword = "pass1234" }, "ru_RU");
    Check("rcon old password rejected after change", !oldLogin.Ok, oldLogin.Message);
    var newLogin = await RconControlService.RestartRoundAsync(new ServiceDefinition { Id = "bf4-new", GameKey = "bf4", RconHost = "127.0.0.1", RconPort = port2, RconPassword = "newpass99" }, "ru_RU");
    Check("rcon new password accepted after change", newLogin.Ok, newLogin.Message);

    var badDef = new ServiceDefinition { Id = "x", GameKey = "bc2", RconPort = 0 };
    var bad = await RconControlService.RefreshAsync(badDef, "ru_RU");
    Check("rcon unsupported", !bad.Ok && bad.Message.Contains("RCON недоступен"), bad.Message);
    var dead = await RconControlService.RefreshAsync(new ServiceDefinition { Id = "y", GameKey = "bf4", RconHost = "127.0.0.1", RconPort = 1, RconPassword = "p" }, "ru_RU");
    Check("rcon connect fail", !dead.Ok && dead.Message.Contains("Ошибка RCON"), dead.Message);

    // ---------- LogLevels ----------
    Check("loglevel launcher info", LogLevels.ClassifyLauncherLine("12:00:00  Сервер запущен") == LogLevelKind.Info);
    Check("loglevel launcher error ru", LogLevels.ClassifyLauncherLine("12:00:00  Не удалось запустить сервер: ошибка") == LogLevelKind.Error);
    Check("loglevel launcher error en", LogLevels.ClassifyLauncherLine("12:00:00  Failed to copy the log") == LogLevelKind.Error);
    Check("loglevel launcher warn", LogLevels.ClassifyLauncherLine("12:00:00  Предупреждение: файл не найден") == LogLevelKind.Warn);
    Check("loglevel server colon", LogLevels.ClassifyServerLine("[12:00:00] Server: Warning: something", LogLevelKind.Info) == LogLevelKind.Warn);
    Check("loglevel server error", LogLevels.ClassifyServerLine("[12:00:00] Error: boom", LogLevelKind.Info) == LogLevelKind.Error);
    Check("loglevel server inherit", LogLevels.ClassifyServerLine("    continuation line", LogLevelKind.Warn) == LogLevelKind.Warn);
    Check("loglevel filter matches", LogLevels.Matches(LogLevelKind.Warn, "warn") && !LogLevels.Matches(LogLevelKind.Info, "error") && LogLevels.Matches(LogLevelKind.Error, "all"));

    // ---------- ToastWindowEffects ----------
    Check("toast style click-through bits", ToastWindowEffects.WithPassThrough(0) == ToastWindowEffects.PassThroughExStyle);
    Check("toast style preserves existing bits", ToastWindowEffects.WithPassThrough(0x100) == (0x100 | ToastWindowEffects.PassThroughExStyle));
    Check("toast style detects pass-through", ToastWindowEffects.IsPassThrough(ToastWindowEffects.PassThroughExStyle) && !ToastWindowEffects.IsPassThrough(0));
    Check("toast style no handle", !ToastWindowEffects.ApplyNoActivate(IntPtr.Zero));
    Check("toast nchittest transparent", ToastWindowEffects.HitTestSubclassProc(IntPtr.Zero, ToastWindowEffects.WmNcHitTest, IntPtr.Zero, IntPtr.Zero, UIntPtr.Zero, UIntPtr.Zero) == new IntPtr(ToastWindowEffects.HtTransparent));
    Check("toast nchittest no handle", !ToastWindowEffects.InstallHitTestBypass(IntPtr.Zero, ToastWindowEffects.HitTestSubclassProc, UIntPtr.Zero));

    // ---------- Port conflict status ----------
    var conflictSt = new ServiceStatus { Id = "bf4-1", State = ServiceState.Conflict, ConflictServiceId = "bf4-bots", ConflictServiceLabel = "Battlefield 4 (bots)", ConflictPort = 25100, Pid = 20192 };
    Check("conflict status recognized", ServiceManager.IsSameGameConflict(conflictSt));
    Check("conflict requires conflict id", !ServiceManager.IsSameGameConflict(new ServiceStatus { Id = "bf4-1", State = ServiceState.Conflict }));
    Check("error is not conflict", !ServiceManager.IsSameGameConflict(new ServiceStatus { Id = "bf4-1", State = ServiceState.Error, ConflictServiceId = "bf4-bots" }));
    Check("null is not conflict", !ServiceManager.IsSameGameConflict(null));
    var conflictKeys = new[] { "state.conflict", "conflict.dialog_title", "conflict.dialog_text", "conflict.confirm_button", "status.port_conflict_same_game", "log.conflict_switch" };
    foreach (var language in Localization.Languages)
        Check("i18n conflict keys " + language.Code, conflictKeys.All(k => Localization.HasTranslation(language.Code, k)));
    var conflictText = Localization.F("ru_RU", "conflict.dialog_text", 25100, "Battlefield 4 (bots)", "Battlefield 4 Server 1");
    Check("conflict text has port and labels", conflictText.Contains("25100") && conflictText.Contains("Battlefield 4 (bots)") && conflictText.Contains("Battlefield 4 Server 1"), conflictText);
    var conflictDetail = Localization.F("ru_RU", "status.port_conflict_same_game", 25100, "Battlefield 4 (bots)", 20192);
    Check("conflict detail has owner and pid", conflictDetail.Contains("25100") && conflictDetail.Contains("Battlefield 4 (bots)") && conflictDetail.Contains("20192"), conflictDetail);

    // ---------- Launch presets ----------
    var presetProfile = new Profile
    {
        Id = "test",
        Title = "Test",
        Root = root,
        Services = new List<ServiceDefinition>
        {
            new() { Id = "mysql", Label = "MySQL", Order = 10, AutoStart = true, Required = true },
            new() { Id = "bf4-1", Label = "Battlefield 4 Server 1", GameKey = "bf4", Order = 41, Selectable = true },
            new() { Id = "bf4-bots", Label = "Battlefield 4 (боты)", GameKey = "bf4", Order = 97, IsBotServer = true },
            new() { Id = "bf3-bots", Label = "Battlefield 3 (боты)", GameKey = "bf3", Order = 96, IsBotServer = true },
        },
    };
    var presetSettings = new LauncherSettings { Language = "ru_RU" };
    Check("preset defaults created", LaunchPresetService.EnsureDefaults(presetProfile, presetSettings, "ru_RU"));
    Check("preset defaults count/order", presetSettings.LaunchPresets is { Count: 4 } &&
        presetSettings.LaunchPresets[0].Id == LaunchPresetService.DefaultBf4BotsId &&
        presetSettings.LaunchPresets[0].Name == "BF4 — боты" &&
        presetSettings.LaunchPresets[1].Id == LaunchPresetService.DefaultBf3BotsId &&
        presetSettings.LaunchPresets[2].Id == LaunchPresetService.DefaultBattlelogId &&
        presetSettings.LaunchPresets[2].ServiceIds.Count == 0 &&
        presetSettings.LaunchPresets[3].Id == LaunchPresetService.DefaultBf4NormalId &&
        presetSettings.SelectedPresetId == LaunchPresetService.DefaultBf4BotsId,
        string.Join(",", presetSettings.LaunchPresets?.Select(p => p.Id) ?? Array.Empty<string>()));
    Check("preset defaults not recreated", !LaunchPresetService.EnsureDefaults(presetProfile, presetSettings, "ru_RU"));
    Check("preset find by id/name", LaunchPresetService.Find(presetSettings, "preset-bf3-bots")?.Name == "BF3 — боты" &&
        LaunchPresetService.Find(presetSettings, "bf4 — без ботов")?.Id == LaunchPresetService.DefaultBf4NormalId);
    Check("preset selected fallback", LaunchPresetService.Selected(new LauncherSettings
    {
        LaunchPresets = presetSettings.LaunchPresets,
        SelectedPresetId = "missing",
    })?.Id == LaunchPresetService.DefaultBf4BotsId);
    var clonedPreset = LaunchPresetService.Clone(presetSettings.LaunchPresets![0]);
    clonedPreset.ServiceIds.Add("bf4-1");
    Check("preset clone is deep", presetSettings.LaunchPresets[0].ServiceIds.Count == 1 && clonedPreset.ServiceIds.Count == 2);
    var validPreset = new LaunchPreset { Id = "p-test", Name = "Мой пресет", ServiceIds = new List<string> { "bf4-bots" }, OpenBattlelog = true };
    Check("preset validates ok", LaunchPresetService.Validate(presetProfile, validPreset, presetSettings.LaunchPresets!.Append(validPreset), "ru_RU") == "");
    var noName = LaunchPresetService.Validate(presetProfile, new LaunchPreset { Id = "p", Name = "  " }, presetSettings.LaunchPresets!, "ru_RU");
    Check("preset validates name required", noName.Contains("название"), noName);
    var dupName = LaunchPresetService.Validate(presetProfile, new LaunchPreset { Id = "p2", Name = "bf4 — боты" }, presetSettings.LaunchPresets!, "ru_RU");
    Check("preset validates duplicate name", dupName.Contains("уже есть"), dupName);
    var unknownSvc = LaunchPresetService.Validate(presetProfile, new LaunchPreset { Id = "p3", Name = "X", ServiceIds = new List<string> { "nope" } }, presetSettings.LaunchPresets!, "ru_RU");
    Check("preset validates unknown service", unknownSvc.Contains("nope"), unknownSvc);
    var conflictPreset = LaunchPresetService.Validate(presetProfile, new LaunchPreset { Id = "p4", Name = "X2", ServiceIds = new List<string> { "bf4-bots", "bf4-1" } }, presetSettings.LaunchPresets!, "ru_RU");
    Check("preset validates same-game conflict", conflictPreset.Contains("Нельзя одновременно"), conflictPreset);
    var emptyPreset = LaunchPresetService.Validate(presetProfile, new LaunchPreset { Id = "p5", Name = "X3", ServiceIds = new List<string>(), OpenBattlelog = false }, presetSettings.LaunchPresets!, "ru_RU");
    Check("preset validates empty", emptyPreset.Contains("хотя бы один сервер"), emptyPreset);
    var presetKeys = new[]
    {
        "preset.label", "preset.start", "preset.stop", "preset.edit", "preset.tip_start", "preset.tip_stop", "preset.tip_edit",
        "preset.none", "preset.editor_title", "preset.editor_intro", "preset.picker_label", "preset.name_label", "preset.services_label",
        "preset.stand_hint", "preset.open_battlelog", "preset.add", "preset.delete", "preset.new_name", "preset.err_name_required",
        "preset.err_name_duplicate", "preset.err_unknown_service", "preset.err_conflict", "preset.err_empty", "preset.err_last",
        "preset.saved", "preset.default.bf4_bots", "preset.default.bf3_bots", "preset.default.battlelog", "preset.default.bf4_normal",
        "log.header.start_preset", "log.header.stop_preset", "notify.preset_started", "notify.preset_stopped",
        "msg.preset_started", "msg.preset_partial", "msg.preset_stand_failed", "msg.preset_stopped",
        "nav.portal_short", "nav.bots_short", "nav.rcon_short", "nav.diag_short",
        "svc.settings_tip", "settings.auto_start_launch",
    };
    foreach (var language in Localization.Languages)
        Check("i18n preset keys " + language.Code, presetKeys.All(k => Localization.HasTranslation(language.Code, k)));

    // ---------- BotMod package and settings folders ----------
    var foldersRoot = Path.Combine(baseDir, "mod-folders");
    var sharedBotMod = Path.Combine(foldersRoot, "BotMod");
    var modBfhSrv = Path.Combine(foldersRoot, "Battlefield_BFH_Server");
    var bc2ModDir = Path.Combine(foldersRoot, "Bots", "Project-Phoenix-BC2-3.1.1");
    var bf3ModDir = Path.Combine(foldersRoot, "Bots", "Battlefield-3-BotsAltBotMod");
    var bf4ModDir = Path.Combine(foldersRoot, "Bots", "BF4-BotMod-betaSanDiegoLAN");
    Directory.CreateDirectory(sharedBotMod);
    Directory.CreateDirectory(modBfhSrv);
    Directory.CreateDirectory(bc2ModDir);
    Directory.CreateDirectory(bf3ModDir);
    Directory.CreateDirectory(bf4ModDir);
    var defBf3Folder = new ServiceDefinition { Id = "bf3-bots", GameKey = "bf3", IsBotServer = true, BotMod = new BotModInfo { Id = "altbotmod-bf3", GameKey = "bf3", Folder = bf3ModDir } };
    var defBf4Folder = new ServiceDefinition { Id = "bf4-bots", GameKey = "bf4", IsBotServer = true, BotMod = new BotModInfo { Id = "battl4bots-bf4", GameKey = "bf4", Folder = bf4ModDir } };
    var defBfhFolder = new ServiceDefinition { Id = "bfh-bots", GameKey = "bfh", IsBotServer = true, BotMod = new BotModInfo { Id = "thugbot-bfh", GameKey = "bfh", Folder = Path.Combine(foldersRoot, "Bots", "Battlefield-Hardline-Bots") } };
    var defBc2Folder = new ServiceDefinition { Id = "bc2-bots", GameKey = "bc2", IsBotServer = true, BotMod = new BotModInfo { Id = "phoenix-bc2", GameKey = "bc2", Folder = bc2ModDir } };
    Check("mod files dir returns package folder", BotModCatalog.ModFilesDir(defBf3Folder.BotMod) == bf3ModDir && BotModCatalog.ModFilesDir(defBf4Folder.BotMod) == bf4ModDir);
    Check("mod files dir missing -> empty", BotModCatalog.ModFilesDir(null) == "" && BotModCatalog.ModFilesDir(new BotModInfo { Folder = Path.Combine(foldersRoot, "missing") }) == "");
    Check("mod settings bf3 shared BotMod", BotModCatalog.ConfigDir(foldersRoot, defBf3Folder) == sharedBotMod);
    Check("mod settings bf4 shared BotMod", BotModCatalog.ConfigDir(foldersRoot, defBf4Folder) == sharedBotMod);
    Check("mod settings bc2 own folder", BotModCatalog.ConfigDir(foldersRoot, defBc2Folder) == bc2ModDir);
    Check("mod settings bfh server folder", BotModCatalog.ConfigDir(foldersRoot, defBfhFolder) == modBfhSrv);
    Check("mod package folders distinct", BotModCatalog.ModFilesDir(defBf3Folder.BotMod) != BotModCatalog.ModFilesDir(defBc2Folder.BotMod) && BotModCatalog.ModFilesDir(defBf3Folder.BotMod) != BotModCatalog.ModFilesDir(defBf4Folder.BotMod));
    var modFolderKeys = new[]
    {
        "bots.mod_files_button", "bots.mod_files_tip", "bots.mod_files_missing",
        "bots.mod_folder_button", "bots.mod_folder_tip", "bots.mod_folder_missing",
    };
    foreach (var language in Localization.Languages)
        Check("i18n bot mod folder keys " + language.Code, modFolderKeys.All(k => Localization.HasTranslation(language.Code, k)));
    var clientVersionKeys = new[] { "clients.versions_title", "clients.versions_note", "clients.versions_remind" };
    foreach (var language in Localization.Languages)
        Check("i18n client version keys " + language.Code, clientVersionKeys.All(k => Localization.HasTranslation(language.Code, k)));
    var ruVersionsNote = Localization.T("ru_RU", "clients.versions_note");
    Check("client version note has cutoff and warning", ruVersionsNote.Contains("10 декабря 2026") && ruVersionsNote.Contains("несовместимы") && ruVersionsNote.Contains("BC2") && ruVersionsNote.Contains("MOHW"), ruVersionsNote);
    var liveProfile2026 = ProfileCatalog.Detect(@"C:\BF-Portable2026", new LauncherSettings { RootPath = @"C:\BF-Portable2026", ProfileId = "2026", Language = "ru_RU" });
    Check("2026 profile has no client service", liveProfile2026 is not null && !liveProfile2026.Services.Any(s => string.Equals(s.Id, "client", StringComparison.OrdinalIgnoreCase)), liveProfile2026 is null ? "null" : string.Join(",", liveProfile2026.Services.Select(s => s.Id)));
    var liveProfile2025 = ProfileCatalog.Detect(@"C:\BF-Portable2025", new LauncherSettings { RootPath = @"C:\BF-Portable2025", ProfileId = "2025", Language = "ru_RU" });
    Check("2025 profile keeps BF Launcher client service", liveProfile2025 is not null && liveProfile2025.Services.Any(s => string.Equals(s.Id, "client", StringComparison.OrdinalIgnoreCase)), liveProfile2025 is null ? "null" : string.Join(",", liveProfile2025.Services.Select(s => s.Id)));
    foreach (var language in Localization.Languages)
        Check("i18n removed client service keys " + language.Code, !Localization.HasTranslation(language.Code, "svc.client.label") && !Localization.HasTranslation(language.Code, "svc.client.desc"));

    // real server if running (optional)
    var realDef = new ServiceDefinition { Id = "bc2-real", GameKey = "bc2", RconHost = "127.0.0.1", RconPort = 47403, RconPassword = "" };
}
finally
{
    try { Directory.Delete(baseDir, true); } catch { }
}
Console.WriteLine($"TOTAL pass={pass} fail={fail}");
return fail == 0 ? 0 : 1;

static async Task FakeRconAsync(TcpListener listener, string password, ConcurrentQueue<string[]>? received = null, Func<string[], List<string>?>? custom = null)
{
    var currentPassword = password;
    while (true)
    {
        TcpClient client;
        try { client = await listener.AcceptTcpClientAsync(); } catch { return; }
        _ = Task.Run(async () =>
        {
            using var c = client;
            var stream = c.GetStream();
            try
            {
                while (true)
                {
                    var words = await ReadPacketAsync(stream);
                    if (words is null || words.Count == 0) return;
                    var cmd = words[0];
                    if (received is not null && cmd != "login.hashed") received.Enqueue(words.ToArray());
                    List<string> reply;
                    var customReply = custom is null ? null : custom(words.ToArray());
                    if (customReply is not null)
                    {
                        reply = customReply;
                    }
                    else if (cmd == "login.hashed" && words.Count == 1)
                    {
                        reply = new List<string> { "OK", "0102030405060708090A0B0C0D0E0F10" };
                    }
                    else if (cmd == "login.hashed")
                    {
                        var salt = Convert.FromHexString("0102030405060708090A0B0C0D0E0F10");
                        var pw = Encoding.UTF8.GetBytes(currentPassword);
                        var combined = salt.Concat(pw).ToArray();
                        var expected = Convert.ToHexString(MD5.HashData(combined));
                        reply = new List<string> { string.Equals(words[1], expected, StringComparison.OrdinalIgnoreCase) ? "OK" : "InvalidPasswordHash" };
                    }
                    else if (cmd == "admin.password")
                    {
                        if (words.Count >= 2 && words[1].Length >= 4) { currentPassword = words[1]; reply = new List<string> { "OK" }; }
                        else reply = new List<string> { "InvalidArguments" };
                    }
                    else if (cmd == "serverInfo")
                    {
                        reply = new List<string> { "OK", "BF4 Bots", "2", "64", "ConquestLarge0", "MP_Siege", "0", "2", "2", "100", "50", "200", "true", "true", "true", "true", "123", "754" };
                    }
                    else if (cmd == "admin.listPlayers" || cmd == "listPlayers")
                    {
                        reply = new List<string> { "OK", "9", "name", "guid", "teamId", "squadId", "kills", "deaths", "score", "ping", "type", "2",
                            "PlayerOne", "abc", "1", "2", "10", "3", "1234", "42", "player",
                            "Bot][RU", "def", "2", "0", "5", "8", "777", "0", "player" };
                    }
                    else if (cmd == "mapList.list")
                    {
                        reply = new List<string> { "OK", "2", "3", "MP_Siege", "ConquestLarge0", "2", "MP_Flooded", "RushLarge0", "1" };
                    }
                    else if (cmd == "mapList.getMapIndices")
                    {
                        reply = new List<string> { "OK", "0", "1" };
                    }
                    else
                    {
                        reply = new List<string> { "OK" };
                    }
                    await WritePacketAsync(stream, reply);
                }
            }
            catch
            {
            }
        });
    }
}

static async Task<List<string>?> ReadPacketAsync(NetworkStream stream)
{
    var header = new byte[12];
    await stream.ReadExactlyAsync(header);
    var size = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4, 4));
    var count = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8, 4));
    var body = new byte[(int)size - 12];
    await stream.ReadExactlyAsync(body);
    var words = new List<string>();
    var off = 0;
    for (var i = 0; i < count; i++)
    {
        var len = (int)BinaryPrimitives.ReadUInt32LittleEndian(body.AsSpan(off, 4));
        off += 4;
        words.Add(Encoding.UTF8.GetString(body, off, len));
        off += len + 1;
    }
    return words;
}

static async Task WritePacketAsync(NetworkStream stream, List<string> words)
{
    var body = new MemoryStream();
    var buf = new byte[4];
    foreach (var w in words)
    {
        var b = Encoding.UTF8.GetBytes(w);
        BinaryPrimitives.WriteUInt32LittleEndian(buf, (uint)b.Length);
        body.Write(buf);
        body.Write(b);
        body.WriteByte(0);
    }
    var bodyBytes = body.ToArray();
    var header = new byte[12];
    BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0, 4), 1);
    BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4, 4), (uint)(bodyBytes.Length + 12));
    BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8, 4), (uint)words.Count);
    await stream.WriteAsync(header);
    await stream.WriteAsync(bodyBytes);
    await stream.FlushAsync();
}
