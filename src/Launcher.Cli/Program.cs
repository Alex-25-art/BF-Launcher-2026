using System.Text;
using Launcher.Core;

namespace Launcher.Cli;

internal static class Program
{
    private static int Main(string[] args)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        LogMasker.SanitizeFile(AppPaths.LogFile);

        string? rootArg = null;
        var positional = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (a is "--root" or "-r") { if (i + 1 < args.Length) rootArg = args[++i]; continue; }
            if (a.StartsWith("--root=", StringComparison.Ordinal)) { rootArg = a.Substring("--root=".Length); continue; }
            if (a is "--version" or "-v") { Console.WriteLine(LauncherProduct.DisplayName + " " + AppVersion.Informational); return 0; }
            if (a is "-h" or "--help" or "/?") { PrintHelp(); return 0; }
            positional.Add(a);
        }

        var cmd = (positional.Count > 0 ? positional[0] : "detect").ToLowerInvariant();
        var settings = SettingsStore.Load();
        var root = string.IsNullOrWhiteSpace(rootArg) ? ProfileCatalog.GuessRoot(settings) : rootArg!;
        if (string.IsNullOrWhiteSpace(root))
        {
            Console.WriteLine("Не найдена папка сборки. Укажите --root <путь> или сохраните путь в настройках лаунчера.");
            return 2;
        }

        var profile = ProfileCatalog.Detect(root, settings);
        if (profile is null)
        {
            Console.WriteLine("Профиль не распознан для папки: " + root);
            Console.WriteLine("Ожидается профиль: " + LauncherProduct.ExpectedProfileId + ". Ожидаемые признаки: 2026 (Xampp\\htdocs + Battlefield_4_Server) или 2025 (BF3-EMU / Redirector).");
            return 2;
        }

        switch (cmd)
        {
            case "detect":
                PrintProfile(profile);
                return 0;

            case "status":
            {
                var manager = CreateManager(profile, settings);
                var statuses = manager.RefreshAsync().GetAwaiter().GetResult();
                PrintStatuses(statuses);
                return 0;
            }

            case "check":
                PrintChanges(new ConfigGenerator(profile.Root, settings).Check(), "Проверка конфигов (без изменений):");
                return 0;

            case "apply":
                PrintChanges(new ConfigGenerator(profile.Root, settings).Apply(), "Применение конфигов:");
                return 0;

            case "report":
            {
                var report = DiagnosticsService.RunAsync(profile, settings).GetAwaiter().GetResult();
                var text = DiagnosticsReportText.Build(report, profile, settings);
                if (positional.Count > 1)
                {
                    var file = Path.GetFullPath(positional[1]);
                    var dir = Path.GetDirectoryName(file);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(file, text, new UTF8Encoding(false));
                    Console.WriteLine("Отчёт сохранён: " + file);
                }
                else
                {
                    Console.Write(text);
                }
                return 0;
            }

            case "start":
            case "start-all":
            {
                var manager = CreateManager(profile, settings);
                var result = positional.Count > 1
                    ? manager.StartAsync(positional[1].ToLowerInvariant()).GetAwaiter().GetResult()
                    : manager.StartAllAsync().GetAwaiter().GetResult();
                Console.WriteLine((result.Ok ? "OK: " : "ОШИБКА: ") + result.Message);
                PrintStatuses(manager.RefreshAsync().GetAwaiter().GetResult());
                return result.Ok ? 0 : 1;
            }

            case "stop":
            case "stop-all":
            {
                var manager = CreateManager(profile, settings);
                OperationResult result;
                if (positional.Count > 1) result = manager.StopAsync(positional[1].ToLowerInvariant()).GetAwaiter().GetResult();
                else result = manager.StopAllAsync().GetAwaiter().GetResult();
                Console.WriteLine((result.Ok ? "OK: " : "ОШИБКА: ") + result.Message);
                return result.Ok ? 0 : 1;
            }

            case "restart":
            {
                if (positional.Count < 2) { Console.WriteLine("Укажите id службы: restart <id>"); return 2; }
                var manager = CreateManager(profile, settings);
                var result = manager.RestartAsync(positional[1].ToLowerInvariant()).GetAwaiter().GetResult();
                Console.WriteLine((result.Ok ? "OK: " : "ОШИБКА: ") + result.Message);
                PrintStatuses(manager.RefreshAsync().GetAwaiter().GetResult());
                return result.Ok ? 0 : 1;
            }

            case "start-stand":
            {
                var manager = CreateManager(profile, settings);
                var result = manager.StartStandAsync().GetAwaiter().GetResult();
                Console.WriteLine((result.Ok ? "OK: " : "ОШИБКА: ") + result.Message);
                PrintStatuses(manager.RefreshAsync().GetAwaiter().GetResult());
                return result.Ok ? 0 : 1;
            }

            case "start-servers":
            {
                var manager = CreateManager(profile, settings);
                var result = manager.StartSelectedServersAsync().GetAwaiter().GetResult();
                Console.WriteLine((result.Ok ? "OK: " : "ОШИБКА: ") + result.Message);
                PrintStatuses(manager.RefreshAsync().GetAwaiter().GetResult());
                return result.Ok ? 0 : 1;
            }

            case "stop-stand":
            {
                var manager = CreateManager(profile, settings);
                var result = manager.StopStandAsync().GetAwaiter().GetResult();
                Console.WriteLine((result.Ok ? "OK: " : "ОШИБКА: ") + result.Message);
                return result.Ok ? 0 : 1;
            }

            case "stop-servers":
            {
                var manager = CreateManager(profile, settings);
                var result = manager.StopServersAsync().GetAwaiter().GetResult();
                Console.WriteLine((result.Ok ? "OK: " : "ОШИБКА: ") + result.Message);
                return result.Ok ? 0 : 1;
            }

            case "presets":
            {
                if (LaunchPresetService.EnsureDefaults(profile, settings, settings.Language)) SettingsStore.Save(settings);
                var list = settings.LaunchPresets ?? new List<LaunchPreset>();
                if (list.Count == 0) { Console.WriteLine("Пресетов нет."); return 0; }
                var selectedId = LaunchPresetService.Selected(settings)?.Id ?? "";
                foreach (var p in list)
                {
                    var mark = string.Equals(p.Id, selectedId, StringComparison.OrdinalIgnoreCase) ? "*" : " ";
                    var names = (p.ServiceIds ?? new List<string>())
                        .Select(id => profile.Services.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase))?.Label ?? id)
                        .ToList();
                    var what = names.Count == 0 ? "только стенд" : string.Join(", ", names);
                    Console.WriteLine($"{mark} {p.Id,-24} {p.Name}  —  {what}" + (p.OpenBattlelog ? "  + Battlelog" : ""));
                }
                return 0;
            }

            case "preset-start":
            {
                if (positional.Count < 2) { Console.WriteLine("Укажите пресет: preset-start <id|название>"); return 2; }
                if (LaunchPresetService.EnsureDefaults(profile, settings, settings.Language)) SettingsStore.Save(settings);
                var preset = LaunchPresetService.Find(settings, string.Join(" ", positional.Skip(1)));
                if (preset is null) { Console.WriteLine("Пресет не найден: " + string.Join(" ", positional.Skip(1))); return 2; }
                var manager = CreateManager(profile, settings);
                var result = manager.StartPresetAsync(preset).GetAwaiter().GetResult();
                Console.WriteLine((result.Ok ? "OK: " : "ОШИБКА: ") + result.Message);
                PrintStatuses(manager.RefreshAsync().GetAwaiter().GetResult());
                return result.Ok ? 0 : 1;
            }

            case "preset-stop":
            {
                if (positional.Count < 2) { Console.WriteLine("Укажите пресет: preset-stop <id|название>"); return 2; }
                if (LaunchPresetService.EnsureDefaults(profile, settings, settings.Language)) SettingsStore.Save(settings);
                var preset = LaunchPresetService.Find(settings, string.Join(" ", positional.Skip(1)));
                if (preset is null) { Console.WriteLine("Пресет не найден: " + string.Join(" ", positional.Skip(1))); return 2; }
                var manager = CreateManager(profile, settings);
                var result = manager.StopPresetAsync(preset).GetAwaiter().GetResult();
                Console.WriteLine((result.Ok ? "OK: " : "ОШИБКА: ") + result.Message);
                PrintStatuses(manager.RefreshAsync().GetAwaiter().GetResult());
                return result.Ok ? 0 : 1;
            }

            case "settings-get":
            {
                if (!TryGetServer(profile, positional, 1, out var def)) return 2;
                var load = ServerSettingsService.Load(profile.Root, def!, settings.Language);
                if (!load.Ok || load.Data is null) { Console.WriteLine("ОШИБКА: " + load.Message); return 1; }
                Console.WriteLine(ServerSettingsService.ExportToJson(load.Data));
                return 0;
            }

            case "settings-export":
            {
                if (positional.Count < 3 || !TryGetServer(profile, positional, 1, out var def)) return 2;
                var load = ServerSettingsService.Load(profile.Root, def!, settings.Language);
                if (!load.Ok || load.Data is null) { Console.WriteLine("ОШИБКА: " + load.Message); return 1; }
                File.WriteAllText(positional[2], ServerSettingsService.ExportToJson(load.Data), new UTF8Encoding(false));
                Console.WriteLine("Экспортировано: " + positional[2]);
                return 0;
            }

            case "settings-import":
            {
                if (positional.Count < 3 || !TryGetServer(profile, positional, 1, out var def)) return 2;
                if (!File.Exists(positional[2])) { Console.WriteLine("Файл не найден: " + positional[2]); return 2; }
                var imported = ServerSettingsService.ImportFromJson(File.ReadAllText(positional[2]), def!.GameKey);
                if (!imported.Ok || imported.Data is null) { Console.WriteLine("ОШИБКА импорта: " + imported.Message); return 1; }
                var result = ServerSettingsService.Save(profile.Root, def, imported.Data, settings.Language);
                Console.WriteLine((result.Ok ? "OK: " : "ОШИБКА: ") + result.Message);
                return result.Ok ? 0 : 1;
            }

            case "rcon":
            {
                if (positional.Count < 3 || !TryGetServer(profile, positional, 1, out var def)) return 2;
                var command = string.Join(" ", positional.Skip(2));
                var result = FrostbiteRcon.QueryAsync(def!, command, settings.Language, 8000).GetAwaiter().GetResult();
                Console.WriteLine((result.Ok ? "OK: " : "ОШИБКА: ") + result.Message);
                return result.Ok ? 0 : 1;
            }

            case "backups":
            {
                var list = SettingsBackupService.List(profile.Root);
                if (list.Count == 0) { Console.WriteLine("Снимков истории пока нет."); return 0; }
                foreach (var b in list)
                    Console.WriteLine($"{b.Id}  {b.CreatedAt:dd.MM.yyyy HH:mm:ss}  {b.ServerId,-8}  {b.Reason,-14}  файлов: {b.Files.Count}");
                return 0;
            }

            case "restore-backup":
            {
                if (positional.Count < 2) { PrintHelp(); return 2; }
                var result = SettingsBackupService.Restore(profile.Root, positional[1], settings.Language);
                Console.WriteLine((result.Ok ? "OK: " : "ОШИБКА: ") + result.Message);
                return result.Ok ? 0 : 1;
            }

            case "clients-check":
            {
                if (positional.Count < 3) { PrintHelp(); return 2; }
                var check = ClientFilesService.Check(profile.Root, positional[1].ToLowerInvariant(), positional[2]);
                if (!check.SourceExists) { Console.WriteLine("Нет папки клиентских файлов: " + check.SourceDir); return 1; }
                Console.WriteLine($"Файлов: {check.Items.Count}, отсутствуют: {check.Missing}, устарели: {check.Outdated}");
                foreach (var item in check.Items.Where(i => !i.UpToDate))
                    Console.WriteLine($"  {(item.TargetExists ? "обновить" : "нет")}  {item.RelativePath}");
                return check.AllOk ? 0 : 1;
            }

            case "clients-copy":
            {
                if (positional.Count < 3) { PrintHelp(); return 2; }
                var result = ClientFilesService.Copy(profile.Root, positional[1].ToLowerInvariant(), positional[2], settings.Language);
                Console.WriteLine((result.Ok ? "OK: " : "ОШИБКА: ") + result.Message);
                return result.Ok ? 0 : 1;
            }

            case "selftest":
            {
                var lines = SmokeTestService.Run(profile.Root, out var ok);
                foreach (var line in lines) Console.WriteLine(line);
                Console.WriteLine(ok ? "ИТОГ: все проверки пройдены" : "ИТОГ: есть ошибки");
                return ok ? 0 : 1;
            }

            case "help":
                PrintHelp();
                return 0;

            default:
                PrintHelp();
                return 2;
        }
    }

    private static bool TryGetServer(Profile profile, List<string> positional, int index, out ServiceDefinition? def)
    {
        def = null;
        if (positional.Count <= index) { PrintHelp(); return false; }
        def = profile.Services.FirstOrDefault(s => string.Equals(s.Id, positional[index], StringComparison.OrdinalIgnoreCase));
        if (def is null)
        {
            Console.WriteLine("Служба не найдена: " + positional[index]);
            return false;
        }
        return true;
    }

    private static ServiceManager CreateManager(Profile profile, LauncherSettings settings)
    {
        var manager = new ServiceManager(profile, settings);
        manager.LogAdded += line => Console.WriteLine(line);
        return manager;
    }

    private static void PrintProfile(Profile profile)
    {
        Console.WriteLine("Профиль : " + profile.Title + " [" + profile.Id + "]");
        Console.WriteLine("Папка   : " + profile.Root);
        Console.WriteLine("Портал  : " + profile.PortalUrl);
        Console.WriteLine();
        Console.WriteLine("Службы (порядок запуска):");
        foreach (var s in profile.Services)
        {
            var exists = File.Exists(s.Executable) ? "ok" : "НЕТ";
            var ports = s.Ports.Length > 0 ? "порты " + string.Join("/", s.Ports) : s.RconPorts.Length > 0 ? "RCON " + string.Join("/", s.RconPorts) + " (готовность по процессу)" : "без портов";
            var rcon = s.RconPort > 0 ? "  RCON " + s.RconHost + ":" + s.RconPort : "";
            Console.WriteLine("  " + s.Order.ToString("00") + "  " + s.Id.PadRight(10) + "  " + s.Label.PadRight(30) + "  " + (ports + rcon).PadRight(46) + "  " + exists + "  " + (s.AutoStart ? "авто" : "вручную") + (s.Required ? ", обязательна" : "") + (s.Selectable ? ", выборочно" : ""));
        }
    }

    private static void PrintStatuses(IReadOnlyList<ServiceStatus> statuses)
    {
        Console.WriteLine();
        Console.WriteLine("Статусы:");
        foreach (var s in statuses)
        {
            Console.WriteLine("  " + s.Id.PadRight(10) + "  " + StateText(s.State).PadRight(14) + "  " + s.Detail + (s.Pid is int pid ? "  (PID " + pid + ")" : ""));
        }
    }

    private static string StateText(ServiceState state) => state switch
    {
        ServiceState.Running => "работает",
        ServiceState.Starting => "запускается",
        ServiceState.Stopped => "остановлен",
        ServiceState.Stopping => "останавливается",
        ServiceState.Missing => "нет файла",
        ServiceState.Conflict => "конфликт порта",
        ServiceState.Error => "ошибка",
        _ => "неизвестно",
    };

    private static void PrintChanges(IReadOnlyList<ConfigChange> changes, string header)
    {
        Console.WriteLine(header);
        foreach (var c in changes)
        {
            Console.WriteLine("  [" + c.Status.PadRight(12) + "] " + c.File);
            Console.WriteLine("      " + c.Detail);
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("bf-launcher-cli — служебный запуск " + LauncherProduct.DisplayName + " без интерфейса · " + AppVersion.Informational);
        Console.WriteLine();
        Console.WriteLine("Использование: bf-launcher-cli [команда] [--root <папка сборки>]");
        Console.WriteLine();
        Console.WriteLine("Команды:");
        Console.WriteLine("  --version           показать версию лаунчера");
        Console.WriteLine("  detect              определить профиль и показать список служб (по умолчанию)");
        Console.WriteLine("  status              проверить состояние служб (процессы и порты)");
        Console.WriteLine("  check               проверить, какие конфиги XAMPP/портала нужно поправить под путь");
        Console.WriteLine("  apply               применить правку конфигов (с резервными копиями .launcher-bak)");
        Console.WriteLine("  report [<файл>]     диагностический отчёт (порты, сеть, MySQL) в файл или на экран");
        Console.WriteLine("  start-all           запустить стенд и отмеченные в настройках серверы по порядку");
        Console.WriteLine("  start-stand         запустить только стенд (MySQL, Apache, BlazeServer, эмулятор BC2)");
        Console.WriteLine("  start-servers       запустить только отмеченные игровые серверы");
        Console.WriteLine("  presets             показать пресеты запуска");
        Console.WriteLine("  preset-start <id|название>  запустить стенд и серверы пресета");
        Console.WriteLine("  preset-stop <id|название>   остановить игровые серверы пресета");
        Console.WriteLine("  start <id>          запустить одну службу");
        Console.WriteLine("  stop-all            остановить все службы");
        Console.WriteLine("  stop-stand          остановить только стенд");
        Console.WriteLine("  stop-servers        остановить только игровые серверы");
        Console.WriteLine("  stop <id>           остановить одну службу");
        Console.WriteLine("  restart <id>        перезапустить одну службу (стоп, затем старт)");
        Console.WriteLine("  settings-get <id>   показать настройки сервера в JSON");
        Console.WriteLine("  settings-export <id> <файл>   выгрузить настройки сервера в JSON-файл");
        Console.WriteLine("  settings-import <id> <файл>   загрузить настройки сервера из JSON-файла и сохранить");
        Console.WriteLine("  rcon <id> <команда> выполнить команду Frostbite RCON (BF3/BF4/BFH)");
        Console.WriteLine("  backups             список снимков истории настроек");
        Console.WriteLine("  restore-backup <id> откатить настройки к снимку истории");
        Console.WriteLine("  clients-check <bf3|bf4|bfh|mohw> <папка игры>   проверить клиентские файлы");
        Console.WriteLine("  clients-copy <bf3|bf4|bfh|mohw> <папка игры>    скопировать клиентские файлы в игру");
        Console.WriteLine("  selftest            smoke-тест настроек/бэкапов на временной копии конфигов");
        Console.WriteLine();
        Console.WriteLine("Путь берётся из --root, переменной BF_LAUNCHER_ROOT или настроек лаунчера.");
    }
}
