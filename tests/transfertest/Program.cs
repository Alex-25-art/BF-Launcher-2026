using System.Text;
using System.Text.Json;
using Launcher.Core;

Console.OutputEncoding = Encoding.UTF8;
var baseDir = Path.Combine(Path.GetTempPath(), "bf-transfertest-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(baseDir);
int pass = 0, fail = 0;
void Check(string name, bool cond, string detail = "")
{
    if (cond) { pass++; Console.WriteLine("PASS " + name); }
    else { fail++; Console.WriteLine("FAIL " + name + (detail.Length > 0 ? " — " + detail : "")); }
}

try
{
    var src = new LauncherSettings
    {
        RootPath = @"D:\Games\BF",
        ProfileId = "2026",
        HostIp = "10.0.0.5",
        DnsDomain = "lan.test",
        DnsIp = "10.0.0.1",
        PortalUrl = "http://10.0.0.5/",
        Language = "en_US",
        AutoFixConfigs = false,
        AutoRestartServers = true,
        AutoStartOnLaunch = true,
        MinimizeToTray = false,
        AutoStartIds = new List<string> { "bf3-1", "bf4-bots", "bc2-emu" },
        LaunchPresets = new List<LaunchPreset>
        {
            new() { Id = "preset-bf4", Name = "BF4 — боты", ServiceIds = new List<string> { "bf4-bots" }, OpenBattlelog = true },
        },
        SelectedPresetId = "preset-bf4",
        ClientDirs = new Dictionary<string, string> { ["bf3"] = @"D:\Games\BF3", ["bf4"] = @"D:\Games\BF4" },
        BotMods = new Dictionary<string, string> { ["bf4"] = "battl4bots-bf4", ["bfh"] = "thugbot-bfh" },
    };

    var json = SettingsTransferService.ExportJson(src);
    using (var doc = JsonDocument.Parse(json))
    {
        var root = doc.RootElement;
        Check("format id", root.GetProperty("Format").GetString() == "bf-launcher-settings");
        Check("format version", root.GetProperty("FormatVersion").GetInt32() == 1);
        var st = root.GetProperty("Settings");
        Check("no RootPath in export", !st.TryGetProperty("RootPath", out _));
        Check("no ProfileId in export", !st.TryGetProperty("ProfileId", out _));
        Check("HostIp exported", st.GetProperty("HostIp").GetString() == "10.0.0.5");
        Check("BotMods exported", st.GetProperty("BotMods").GetProperty("bf4").GetString() == "battl4bots-bf4");
        Check("AutoStartIds exported", st.GetProperty("AutoStartIds").GetArrayLength() == 3);
        Check("LaunchPresets exported", st.GetProperty("LaunchPresets").GetArrayLength() == 1 &&
            st.GetProperty("LaunchPresets")[0].GetProperty("Id").GetString() == "preset-bf4" &&
            st.GetProperty("LaunchPresets")[0].GetProperty("ServiceIds")[0].GetString() == "bf4-bots");
        Check("SelectedPresetId exported", st.GetProperty("SelectedPresetId").GetString() == "preset-bf4");
    }

    var exportFile = Path.Combine(baseDir, "export.json");
    var er = SettingsTransferService.ExportToFile(src, exportFile, "ru_RU");
    Check("ExportToFile ok", er.Ok && File.Exists(exportFile), er.Message);
    Check("ExportToFile message", er.Message.Contains(exportFile), er.Message);

    var badDir = Path.Combine(baseDir, "no-such-dir-x");
    var er2 = SettingsTransferService.ExportToFile(src, Path.Combine(badDir, "x.json"), "ru_RU");
    Check("ExportToFile failure", !er2.Ok && er2.Message.Contains("Не удалось экспортировать"), er2.Message);

    var read = SettingsTransferService.ReadFile(exportFile, "ru_RU");
    Check("ReadFile ok", read.Ok && read.Data is not null, read.Message);
    var dst = new LauncherSettings { RootPath = @"C:\MyRoot", ProfileId = "2026" };
    var n = SettingsTransferService.Apply(dst, read.Data!);
    Check("Apply fields count", n == 14, n.ToString());
    Check("Apply HostIp", dst.HostIp == "10.0.0.5");
    Check("Apply Language normalized", dst.Language == "en_US", dst.Language);
    Check("Apply bools", dst.AutoFixConfigs == false && dst.AutoRestartServers && dst.AutoStartOnLaunch && !dst.MinimizeToTray);
    Check("Apply keeps RootPath", dst.RootPath == @"C:\MyRoot");
    Check("Apply AutoStartIds", string.Join(",", dst.AutoStartIds) == "bf3-1,bf4-bots,bc2-emu");
    Check("Apply ClientDirs", dst.ClientDirs.Count == 2 && dst.ClientDirs["bf4"] == @"D:\Games\BF4");
    Check("Apply BotMods", dst.BotMods.Count == 2 && dst.BotMods["bfh"] == "thugbot-bfh");
    Check("Apply LaunchPresets", dst.LaunchPresets is { Count: 1 } && dst.LaunchPresets[0].Id == "preset-bf4" &&
        dst.LaunchPresets[0].ServiceIds.SequenceEqual(new[] { "bf4-bots" }) && dst.LaunchPresets[0].OpenBattlelog);
    Check("Apply SelectedPresetId", dst.SelectedPresetId == "preset-bf4");

    var invalidFile = Path.Combine(baseDir, "invalid.json");
    File.WriteAllText(invalidFile, "{ \"hello\": 1 }");
    var ri = SettingsTransferService.ReadFile(invalidFile, "ru_RU");
    Check("invalid json object rejected", !ri.Ok && ri.Message == "Файл не является экспортом настроек лаунчера.", ri.Message);
    File.WriteAllText(invalidFile, "{ not json");
    ri = SettingsTransferService.ReadFile(invalidFile, "ru_RU");
    Check("broken json rejected", !ri.Ok && ri.Message.Contains("Не удалось импортировать"), ri.Message);
    File.WriteAllText(invalidFile, "{ \"Format\": \"bf-launcher-settings\" }");
    ri = SettingsTransferService.ReadFile(invalidFile, "ru_RU");
    Check("empty settings rejected", !ri.Ok && ri.Message == "В файле нет настроек.", ri.Message);
    File.WriteAllText(invalidFile, "{ \"Format\": \"bf-launcher-settings\", \"Settings\": { \"HostIp\": \"1.2.3.4\" } }");
    ri = SettingsTransferService.ReadFile(invalidFile, "en_US");
    Check("partial settings accepted", ri.Ok && ri.Data!.HostIp == "1.2.3.4");
    var partial = new LauncherSettings { HostIp = "9.9.9.9", DnsDomain = "keep" };
    var pn = SettingsTransferService.Apply(partial, ri.Data!);
    Check("partial apply only present", pn == 1 && partial.HostIp == "1.2.3.4" && partial.DnsDomain == "keep", pn.ToString());
    ri = SettingsTransferService.ReadFile(exportFile, "en_US");
    var invalidFile2 = Path.Combine(baseDir, "invalid2.json");
    File.WriteAllText(invalidFile2, "{ \"hello\": 1 }");
    Check("invalid message localized", SettingsTransferService.ReadFile(invalidFile2, "en_US").Message == "The file is not a launcher settings export.");

    var envPath = Path.Combine(baseDir, "settings.json");
    Environment.SetEnvironmentVariable("BF_LAUNCHER_SETTINGS", envPath);
    var a = new LauncherSettings { HostIp = "1.1.1.1", Language = "ru_RU" };
    SettingsStore.Save(a);
    Check("Save creates file", File.Exists(envPath));
    Check("no backup on first save", !File.Exists(Path.Combine(baseDir, "settings.backup.json")));
    SettingsStore.Save(a);
    Check("no backup when unchanged", !File.Exists(Path.Combine(baseDir, "settings.backup.json")));
    a.HostIp = "2.2.2.2";
    SettingsStore.Save(a);
    var bakPath = Path.Combine(baseDir, "settings.backup.json");
    Check("backup written on change", File.Exists(bakPath) && File.ReadAllText(bakPath).Contains("1.1.1.1"));
    a.HostIp = "3.3.3.3";
    SettingsStore.Save(a);
    Check("backup holds previous value", File.ReadAllText(bakPath).Contains("2.2.2.2"));
    var beforeImport = SettingsStore.BackupBeforeImport();
    Check("BackupBeforeImport returns path", beforeImport == Path.Combine(baseDir, "settings.before-import.json"), beforeImport);
    Check("before-import content", File.Exists(beforeImport) && File.ReadAllText(beforeImport).Contains("3.3.3.3"));
    var loaded = SettingsStore.Load();
    Check("Load reads saved", loaded.HostIp == "3.3.3.3");
    File.WriteAllText(envPath, "{ \"HostIp\": \"7.7.7.7\", \"AutoStartIds\": [\" bf4-bots \", \"bf4-bots\", \"\"], \"ClientDirs\": { \"BF4\": \" D:\\\\g \" }, \"BotMods\": { \"BF4\": \" m1 \" } }");
    loaded = SettingsStore.Load();
    Check("Load normalizes", loaded.HostIp == "7.7.7.7" && loaded.AutoStartIds.Count == 1 && loaded.ClientDirs["bf4"] == @"D:\g" && loaded.BotMods["bf4"] == "m1");
    File.WriteAllText(envPath, "{ \"LaunchPresets\": [ { \"Id\": \" p1 \", \"Name\": \" One \", \"ServiceIds\": [\" bf4-bots \", \"bf4-bots\", \"\"] }, { \"Id\": \"p2\", \"Name\": \"\", \"ServiceIds\": [] }, { \"Id\": \"p1\", \"Name\": \"dup\" } ], \"SelectedPresetId\": \" nope \" }");
    loaded = SettingsStore.Load();
    Check("Load normalizes presets", loaded.LaunchPresets is { Count: 2 } &&
        loaded.LaunchPresets[0].Id == "p1" && loaded.LaunchPresets[0].Name == "One" &&
        loaded.LaunchPresets[0].ServiceIds.SequenceEqual(new[] { "bf4-bots" }) &&
        loaded.LaunchPresets[1].Name == "p2" && loaded.SelectedPresetId == "p1",
        loaded.SelectedPresetId ?? "null");
    Environment.SetEnvironmentVariable("BF_LAUNCHER_SETTINGS", null);

    Check("IsNewerVersion 13.12.26 > beta", BotModCatalog.IsNewerVersion("13.12.26", "beta (SanDiegoLAN)"));
    Check("IsNewerVersion beta !> 13.12.26", !BotModCatalog.IsNewerVersion("beta (SanDiegoLAN)", "13.12.26"));
    Check("IsNewerVersion 2.0 > 1.9", BotModCatalog.IsNewerVersion("2.0", "1.9"));
    Check("IsNewerVersion 1.9 !> 2.0", !BotModCatalog.IsNewerVersion("1.9", "2.0"));
    Check("IsNewerVersion equal", !BotModCatalog.IsNewerVersion("1.2.3", "1.2.3"));
    Check("IsNewerVersion 1.2.3.0 equal", !BotModCatalog.IsNewerVersion("1.2.3.0", "1.2.3"));
    Check("IsNewerVersion 1.2.4 > 1.2.3", BotModCatalog.IsNewerVersion("1.2.4", "1.2.3"));
    Check("IsNewerVersion empty !>", !BotModCatalog.IsNewerVersion("", "1.0"));

    var liveRoot = @"C:\BF-Portable2026";
    if (Directory.Exists(Path.Combine(liveRoot, "Bots")))
    {
        var mods = BotModCatalog.ModsFor(liveRoot, "bf4");
        var beta = mods.FirstOrDefault(m => m.Id == "battl4bots-bf4");
        var fresh = mods.FirstOrDefault(m => m.Version.StartsWith("13.12.26"));
        if (beta is not null)
        {
            var candFromBeta = BotModCatalog.UpdateCandidates(liveRoot, "bf4", beta);
            Check("live: beta sees 13.12.26 as update", fresh is null || candFromBeta.Any(m => m.Id == fresh.Id), string.Join(",", candFromBeta.Select(m => m.Id)));
        }
        if (fresh is not null)
        {
            var candFromFresh = BotModCatalog.UpdateCandidates(liveRoot, "bf4", fresh);
            Check("live: 13.12.26 sees no update", !candFromFresh.Any(m => m.Id == "battl4bots-bf4"), string.Join(",", candFromFresh.Select(m => m.Id)));
        }
        var bc2 = BotModCatalog.ModsFor(liveRoot, "bc2");
        foreach (var m in bc2)
            Check("live: bc2 self has no candidate " + m.Id, !BotModCatalog.UpdateCandidates(liveRoot, "bc2", m).Any(c => c.Id == m.Id));
    }
    else
    {
        Console.WriteLine("SKIP live root checks: " + liveRoot);
    }
}
finally
{
    try { Directory.Delete(baseDir, true); } catch { }
}
Console.WriteLine($"TOTAL pass={pass} fail={fail}");
return fail == 0 ? 0 : 1;
