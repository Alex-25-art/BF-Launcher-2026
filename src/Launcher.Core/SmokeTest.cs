using System.Security.Cryptography;
using System.Text;

namespace Launcher.Core;

/// <summary>Быстрый smoke-тест ядра настроек на копии конфигов реальной сборки (оригинальные файлы не трогает).</summary>
public static class SmokeTestService
{
    private static readonly string[] CopyFiles =
    {
        @"Battlefield_4_Server\!StartServer.bat",
        @"Battlefield_4_Server\Instance\Admin\Startup.txt",
        @"Battlefield_4_Server\Scripts\Win32Game.cfg",
        @"Xampp\htdocs\bf4.gos.ea.com\Battlefield\4\config\pc\server.xml",
        @"Battlefield_3_Server\_StartServer.bat",
        @"Battlefield_3_Server\Instance\Admin\Startup.txt",
        @"Battlefield_3_Server\Scripts\Win32Game.cfg",
        @"Xampp\htdocs\easo\editorial\Battlefield\3\config\pc\server.xml",
        @"Battlefield_BFH_Server\!StartServer.bat",
        @"Battlefield_BFH_Server\Instance\Admin\startup.txt",
        @"Battlefield_BFH_Server\Scripts\Win32Game.cfg",
        @"Xampp\htdocs\bf4.gos.ea.com\Battlefield\Havana\config\pc\server.xml",
        @"Battlefield_bc2_Server\BFBC2.bat",
        @"Battlefield_bc2_Server\Instance\ServerOptions.ini",
        @"Battlefield_bc2_Server\Instance\AdminScripts\Startup.txt",
        @"Battlefield_bc2_Server\dist\linux\async\startup-00.fbrb",
        @"Battlefield_bc2_Server\dist\linux\async\Orig\startup-00.fbrb",
        @"Battlefield_bc2_Server\dist\linux\async\X2\startup-00.fbrb",
        @"Battlefield_bc2_Server\dist\linux\async\X5\startup-00.fbrb",
        @"BFBC2-EMU\config.ini",
    };

    private static readonly string[] CopyFiles2025 =
    {
        @"Battlefield_3_Server\_StartServer.bat",
        @"Battlefield_3_Server\_StartServer2.bat",
        @"Battlefield_3_Server\_StartServer3.bat",
        @"Battlefield_3_Server\_StartServer4.bat",
        @"Battlefield_3_Server\Instance\Admin\Startup.txt",
        @"Battlefield_3_Server\Instance\Admin\MapList.txt",
        @"Battlefield_3_Server\Instance2\Admin\Startup.txt",
        @"Battlefield_3_Server\Instance2\Admin\MapList.txt",
        @"Battlefield_3_Server\Instance3\Admin\Startup.txt",
        @"Battlefield_3_Server\Instance3\Admin\MapList.txt",
        @"Battlefield_3_Server\Instance4\Admin\Startup.txt",
        @"Battlefield_3_Server\Instance4\Admin\MapList.txt",
        @"Battlefield_3_Server\Scripts\Win32Game.cfg",
        @"Xampp\htdocs\easo\editorial\Battlefield\3\config\pc\server.xml",
        @"Redirector\ServerIP.txt",
        @"Redirector\config.ini",
        @"Client-Files\BF-Launcher\Settings.ini",
    };

    private static readonly string[] TestIds = { "bf4-1", "bf3-1", "bfh-1", "bc2-1" };
    private const string Language = "ru_RU";

    public static List<string> Run(string sourceRoot, out bool ok)
    {
        var lines = new List<string>();
        var result = true;
        var tempRoot = Path.Combine(Path.GetTempPath(), "bf-launcher-selftest-" + Guid.NewGuid().ToString("N"));
        void Pass(string text) => lines.Add("[PASS] " + text);
        void Fail(string text) { lines.Add("[FAIL] " + text); result = false; }

        if (ProfileCatalog.DetectId(sourceRoot) == "2025")
        {
            ok = Run2025(sourceRoot, lines, Pass, Fail);
            return lines;
        }

        try
        {
            Directory.CreateDirectory(tempRoot);
            var copied = 0;
            foreach (var rel in CopyFiles)
            {
                var src = Path.Combine(sourceRoot, rel);
                if (!File.Exists(src)) continue;
                var dst = Path.Combine(tempRoot, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(src, dst, overwrite: true);
                copied++;
            }
            Directory.CreateDirectory(Path.Combine(tempRoot, "Xampp", "htdocs"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "Battlefield_4_Server"));
            lines.Add("Временная копия: " + tempRoot + " (файлов: " + copied + ")");

            var settings = new LauncherSettings { RootPath = tempRoot, Language = Language };
            var profile = ProfileCatalog.Detect(tempRoot, settings);
            if (profile is null)
            {
                Fail("профиль 2026 не распознан на копии");
            }
            else
            {
                foreach (var id in TestIds)
                {
                    var def = profile.Services.FirstOrDefault(s => s.Id == id);
                    if (def is null || string.IsNullOrEmpty(def.GameKey))
                    {
                        Fail(id + ": сервер не найден в профиле (проверьте наличие батника в исходной сборке)");
                        continue;
                    }
                    try
                    {
                        RunOne(tempRoot, def, Pass, Fail);
                    }
                    catch (Exception ex)
                    {
                        Fail(id + ": исключение — " + ex.Message);
                    }
                }

                // экспорт/импорт
                var exportData = new ServerSettingsData
                {
                    GameKey = "bf4", GameTitle = "Battlefield 4", Name = "Export Тест", Description = "desc",
                    Hardcore = true, TickRate = 120, XpMultiplier = 2, AllUnlock = true, AdminPassword = "Pass1234",
                };
                var json = ServerSettingsService.ExportToJson(exportData);
                var imported = ServerSettingsService.ImportFromJson(json, "bf4");
                if (imported.Ok && imported.Data is not null && imported.Data.Name == exportData.Name && imported.Data.Hardcore && imported.Data.TickRate == 120)
                    Pass("экспорт/импорт JSON");
                else
                    Fail("экспорт/импорт JSON: " + imported.Message);
            }
        }
        catch (Exception ex)
        {
            Fail("общая ошибка: " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
        }
        ok = result;
        return lines;
    }

    private static bool Run2025(string sourceRoot, List<string> lines, Action<string> pass, Action<string> fail)
    {
        var ok = true;
        void Pass(string text) => pass(text);
        void Fail(string text) { fail(text); ok = false; }
        var tempRoot = Path.Combine(Path.GetTempPath(), "bf-launcher-selftest2025-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempRoot);
            var copied = 0;
            foreach (var rel in CopyFiles2025)
            {
                var src = Path.Combine(sourceRoot, rel);
                if (!File.Exists(src)) continue;
                var dst = Path.Combine(tempRoot, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(src, dst, overwrite: true);
                copied++;
            }
            Directory.CreateDirectory(Path.Combine(tempRoot, "Xampp", "htdocs"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "BF3-EMU", "conf"));
            File.WriteAllText(Path.Combine(tempRoot, "BF3-EMU", "BlazeServer3.exe"), "");
            Directory.CreateDirectory(Path.Combine(tempRoot, "Redirector"));
            File.WriteAllText(Path.Combine(tempRoot, "Redirector", "gosredirector.ea.com.exe"), "");
            Directory.CreateDirectory(Path.Combine(tempRoot, "Battlefield_3_Server"));
            File.WriteAllText(Path.Combine(tempRoot, "Battlefield_3_Server", "bf3_server_Final.exe"), "");
            lines.Add("Временная копия (2025): " + tempRoot + " (файлов: " + copied + ")");

            var settings = new LauncherSettings
            {
                RootPath = tempRoot,
                Language = Language,
                DnsDomain = "lan.test",
                DnsIp = "192.168.1.50",
            };
            var profile = ProfileCatalog.Detect(tempRoot, settings);
            if (profile is null || profile.Id != "2025")
            {
                Fail("профиль 2025 не распознан на копии");
                return ok;
            }
            Pass("профиль 2025 распознан: " + profile.Title);

            var byId = profile.Services.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var id in new[] { "dns", "redirector", "mysql", "apache", "blaze3", "client" })
            {
                if (byId.ContainsKey(id)) Pass("служба " + id + " присутствует");
                else Fail("служба " + id + " отсутствует в профиле 2025");
            }

            var orderedIds = new[] { "dns", "redirector", "mysql", "apache", "blaze3" };
            var orderValues = orderedIds.Select(id => byId.TryGetValue(id, out var d) ? d.Order : -1).ToList();
            var orderOk = orderValues.All(v => v > 0) && orderValues.Zip(orderValues.Skip(1), (a, b) => a < b).All(x => x);
            if (orderOk) Pass("порядок служб стенда: DNS → Redirector → MySQL → Apache → BlazeServer3");
            else Fail("порядок служб стенда нарушен");

            var dns = byId.TryGetValue("dns", out var dnsDef) ? dnsDef : null;
            if (dns is not null && dns.RequiresInput && dns.InputLines.SequenceEqual(new[] { "lan.test", "192.168.1.50" }))
                Pass("LAN DNS получает домен и IP из настроек");
            else
                Fail("LAN DNS: неверные параметры запуска");

            var noDns = ProfileCatalog.Detect(tempRoot, new LauncherSettings { RootPath = tempRoot, Language = Language });
            var dnsNoInput = noDns?.Services.FirstOrDefault(s => s.Id == "dns");
            if (dnsNoInput is not null && dnsNoInput.RequiresInput && dnsNoInput.InputLines.Length == 0)
                Pass("LAN DNS без настроек требует домен и IP");
            else
                Fail("LAN DNS: отсутствие настроек не обнаружено");

            var bf3Servers = profile.Services.Where(s => s.GameKey == "bf3").OrderBy(s => s.Order).ToList();
            if (bf3Servers.Count == 0)
            {
                Fail("BF3-серверы не найдены (_StartServer*.bat с GAMEPORT/REMOTEADMINPORT)");
            }
            else
            {
                Pass("BF3-серверы: " + bf3Servers.Count + " (" + string.Join(", ", bf3Servers.Select(s => s.Id)) + ")");
                foreach (var s in bf3Servers)
                {
                    if (s.RconPort > 0 && !string.IsNullOrEmpty(s.RconPassword) && !string.IsNullOrEmpty(s.InstanceFolder) && File.Exists(s.Executable))
                        Pass(s.Id + ": " + s.Label + " · порт " + (s.Ports.FirstOrDefault()) + " · RCON " + s.RconHost + ":" + s.RconPort + " · " + s.InstanceFolder);
                    else
                        Fail(s.Id + ": не разобраны параметры сервера (RCON, пароль, инстанс или exe)");
                }
                var blaze3 = byId.TryGetValue("blaze3", out var b3) ? b3 : null;
                var client = byId.TryGetValue("client", out var cl) ? cl : null;
                if (blaze3 is not null && client is not null && bf3Servers.All(s => s.Order > blaze3.Order && s.Order < client.Order))
                    Pass("BF3-серверы запускаются после BlazeServer3 и до клиента");
                else
                    Fail("порядок BF3-серверов относительно BlazeServer3/клиента нарушен");

                foreach (var def in bf3Servers)
                {
                    try { RunOne(tempRoot, def, Pass, Fail); }
                    catch (Exception ex) { Fail(def.Id + ": исключение — " + ex.Message); }
                }

                var first = bf3Servers[0];
                var mapPath = MapListService.MapListPath(tempRoot, first);
                if (mapPath is not null && File.Exists(mapPath))
                {
                    var map = MapListService.Load(tempRoot, first, Language);
                    if (map.Ok && map.Text.Trim().Length > 0) Pass(first.Id + ": MapList.txt читается (" + File.ReadLines(mapPath).Count() + " строк)");
                    else Fail(first.Id + ": MapList.txt не читается — " + map.Message);
                }
                else
                {
                    Fail(first.Id + ": MapList.txt не найден в исходной сборке 2025");
                }
            }

            var clientSource = Path.Combine(tempRoot, "Client-Files", "BF3");
            Directory.CreateDirectory(clientSource);
            File.WriteAllText(Path.Combine(clientSource, "dummy.txt"), "selftest");
            var resolvedSource = ClientFilesService.SourceDir(tempRoot, "bf3");
            if (string.Equals(Path.GetFullPath(resolvedSource), Path.GetFullPath(clientSource), StringComparison.OrdinalIgnoreCase))
                Pass("клиентские файлы 2025: Client-Files\\BF3");
            else
                Fail("клиентские файлы 2025: выбрана неверная папка " + resolvedSource);
            var targetDir = Path.Combine(tempRoot, "game-target");
            Directory.CreateDirectory(targetDir);
            var copyResult = ClientFilesService.Copy(tempRoot, "bf3", targetDir, Language);
            if (copyResult.Ok && File.Exists(Path.Combine(targetDir, "dummy.txt")))
                Pass("копирование клиентских файлов 2025 работает");
            else
                Fail("копирование клиентских файлов 2025: " + copyResult.Message);
        }
        catch (Exception ex)
        {
            Fail("общая ошибка: " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
        }
        return ok;
    }

    private static void RunOne(string root, ServiceDefinition def, Action<string> pass, Action<string> fail)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(Language, key) : Localization.F(Language, key, args);

        var load = ServerSettingsService.Load(root, def, Language);
        if (!load.Ok || load.Data is null)
        {
            fail(def.Id + ": загрузка — " + load.Message);
            return;
        }
        var original = load.Data;
        var files = ServerSettingsService.CollectCandidateFiles(root, def).Where(File.Exists).ToList();
        var originalBytes = files.ToDictionary(f => f, File.ReadAllBytes, StringComparer.OrdinalIgnoreCase);

        // 1. Сохранение без изменений ничего не пишет
        var unchanged = ServerSettingsService.Save(root, def, Clone(original), Language);
        if (!unchanged.Ok || unchanged.Message != T("srvset.no_changes"))
            fail(def.Id + ": сохранение без изменений — " + unchanged.Message);
        else if (files.Any(f => !File.ReadAllBytes(f).AsSpan().SequenceEqual(originalBytes[f])))
            fail(def.Id + ": сохранение без изменений изменило файлы");
        else
            pass(def.Id + ": сохранение без изменений идемпотентно");

        // 2. Изменение всех поддерживаемых параметров
        var snapshotsBefore = SettingsBackupService.List(root).Count(s => s.ServerId == def.Id);
        var changed = Clone(original);
        changed.Name = "ST " + def.Id;
        changed.Description = "selftest";
        changed.Hardcore = !original.Hardcore;
        if (changed.SupportsTickRate) changed.TickRate = original.TickRate >= 90 ? 60 : 120;
        if (changed.SupportsXpMultiplier) changed.XpMultiplier = 2;
        if (changed.SupportsBc2Xp) changed.Bc2XpMode = original.Bc2XpMode == 2 ? 5 : 2;
        changed.AllUnlock = !original.AllUnlock;
        if (changed.SupportsUnlimitedAmmo) { changed.UnlimitedAmmo = true; changed.UnlimitedMags = true; }
        if (changed.SupportsHacker) { changed.Hacker = false; }
        var newPassword = "SelfTest" + RandomNumberGenerator.GetInt32(1000, 9999);
        changed.AdminPassword = newPassword;

        var save = ServerSettingsService.Save(root, def, changed, Language);
        if (!save.Ok)
        {
            fail(def.Id + ": сохранение изменений — " + save.Message);
            return;
        }
        var load2 = ServerSettingsService.Load(root, def, Language);
        if (!load2.Ok || load2.Data is null)
        {
            fail(def.Id + ": повторная загрузка — " + load2.Message);
            return;
        }
        var got = load2.Data;
        var mismatches = new List<string>();
        if (got.Name != changed.Name) mismatches.Add("Name");
        if (got.Hardcore != changed.Hardcore) mismatches.Add("Hardcore");
        if (changed.SupportsTickRate && got.TickRate != changed.TickRate) mismatches.Add("TickRate");
        if (changed.SupportsXpMultiplier && got.XpMultiplier != 2) mismatches.Add("XpMultiplier");
        if (changed.SupportsBc2Xp && got.Bc2XpMode != changed.Bc2XpMode) mismatches.Add("Bc2XpMode");
        if (got.AllUnlock != changed.AllUnlock) mismatches.Add("AllUnlock");
        if (changed.SupportsUnlimitedAmmo && (!got.UnlimitedAmmo || !got.UnlimitedMags)) mismatches.Add("UnlimitedAmmo/Mags");
        if (got.AdminPassword != newPassword) mismatches.Add("AdminPassword");
        if (mismatches.Count > 0)
            fail(def.Id + ": после сохранения не совпали поля: " + string.Join(", ", mismatches));
        else
            pass(def.Id + ": сохранение и чтение всех параметров");

        var snapshotsAfter = SettingsBackupService.List(root).Count(s => s.ServerId == def.Id);
        if (snapshotsAfter != snapshotsBefore + 1)
            fail(def.Id + ": снимок истории не создан (" + snapshotsBefore + " → " + snapshotsAfter + ")");
        else
            pass(def.Id + ": снимок истории создан");

        // 3. Откат к снимку возвращает исходные байты
        var snapshot = SettingsBackupService.List(root).FirstOrDefault(s => s.ServerId == def.Id);
        if (snapshot is null)
        {
            fail(def.Id + ": снимок для отката не найден");
            return;
        }
        var restore = SettingsBackupService.Restore(root, snapshot.Id, Language);
        if (!restore.Ok)
        {
            fail(def.Id + ": откат — " + restore.Message);
            return;
        }
        var badFiles = files.Where(f => !File.ReadAllBytes(f).AsSpan().SequenceEqual(originalBytes[f])).Select(Path.GetFileName).ToList();
        if (badFiles.Count > 0)
            fail(def.Id + ": после отката отличаются файлы: " + string.Join(", ", badFiles));
        else
            pass(def.Id + ": откат из истории восстанавливает файлы побайтно");
    }

    private static ServerSettingsData Clone(ServerSettingsData d) => new()
    {
        GameKey = d.GameKey,
        GameTitle = d.GameTitle,
        Name = d.Name,
        Description = d.Description,
        MaxPlayers = d.MaxPlayers,
        MaxPlayersLimit = d.MaxPlayersLimit,
        Hardcore = d.Hardcore,
        Commander = d.Commander,
        Spectators = d.Spectators,
        Hacker = d.Hacker,
        Vietnam = d.Vietnam,
        TickRate = d.TickRate,
        XpMultiplier = d.XpMultiplier,
        Bc2XpMode = d.Bc2XpMode,
        AllUnlock = d.AllUnlock,
        UnlimitedAmmo = d.UnlimitedAmmo,
        UnlimitedMags = d.UnlimitedMags,
        AdminPassword = d.AdminPassword,
    };
}
