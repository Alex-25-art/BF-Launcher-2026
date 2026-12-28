using System.Diagnostics;

namespace Launcher.Core;

public sealed class ServiceManager
{
    private readonly Profile _profile;
    private readonly LauncherSettings _settings;
    private readonly Dictionary<string, Process> _started = new();
    private readonly Dictionary<string, ServiceStatus> _statuses = new();
    private readonly List<string> _log = new();
    private readonly object _gate = new();
    private readonly LogMasker _logMasker = new();
    private readonly HashSet<string> _intentionalStops = new();
    private readonly Dictionary<string, bool> _blazeHealth = new();
    private readonly Dictionary<string, bool> _maseHealth = new();

    public event Action<string>? LogAdded;
    public event Action? StatusesChanged;
    public event Action<string, int>? ServiceCrashed;
    public event Action<string>? MaseRecovered;

    public ServiceManager(Profile profile, LauncherSettings settings)
    {
        _profile = profile;
        _settings = settings;
    }

    public Profile Profile => _profile;
    public IReadOnlyList<ServiceDefinition> Services => _profile.Services;

    public IReadOnlyList<string> LogSnapshot
    {
        get { lock (_gate) return _log.ToArray(); }
    }

    public IReadOnlyList<ServiceStatus> StatusSnapshot
    {
        get
        {
            lock (_gate)
            {
                return _profile.Services
                    .Select(s => _statuses.TryGetValue(s.Id, out var st) ? st : new ServiceStatus { Id = s.Id, State = ServiceState.Unknown, Detail = "" })
                    .ToList();
            }
        }
    }

    public void AddLog(string message)
    {
        var now = DateTime.Now;
        var line = now.ToString("HH:mm:ss") + "  " + _logMasker.Mask(message);
        lock (_gate)
        {
            _log.Add(line);
            if (_log.Count > 1000) _log.RemoveRange(0, _log.Count - 1000);
        }
        LogAdded?.Invoke(line);
    }

    public ServiceDefinition? Find(string id) => _profile.Services.FirstOrDefault(s => s.Id == id);

    private ServiceStatus StatusOf(string id)
    {
        lock (_gate)
        {
            return _statuses.TryGetValue(id, out var st) ? st : new ServiceStatus { Id = id, State = ServiceState.Unknown };
        }
    }

    private string T(string key, params object[] args) => args.Length == 0 ? Localization.T(_settings.Language, key) : Localization.F(_settings.Language, key, args);

    public async Task<IReadOnlyList<ServiceStatus>> RefreshAsync()
    {
        var list = await Task.Run(() =>
        {
            var listening = PortProbe.GetListeningPids();
            var udp = PortProbe.GetUdpListeningPids();
            return _profile.Services.Select(def => Probe(def, listening, udp)).ToList();
        }).ConfigureAwait(false);
        lock (_gate)
        {
            for (var i = 0; i < list.Count; i++)
            {
                var st = list[i];
                if (_blazeHealth.TryGetValue(st.Id, out var blazeOk) && st.State is ServiceState.Running or ServiceState.Starting)
                    list[i] = new ServiceStatus { Id = st.Id, State = st.State, Detail = st.Detail, Pid = st.Pid, BlazeOk = blazeOk };
                if (_maseHealth.TryGetValue(st.Id, out var maseOk) && st.State is ServiceState.Running or ServiceState.Starting)
                    list[i] = new ServiceStatus { Id = st.Id, State = st.State, Detail = st.Detail, Pid = st.Pid, BlazeOk = maseOk };
                _statuses[st.Id] = list[i];
            }
        }
        if (_profile.Id == "2026") Bc2DebugWindowHider.HideAll();
        StatusesChanged?.Invoke();
        return list;
    }

    private ServiceStatus Probe(ServiceDefinition def, Dictionary<int, int>? listening = null, Dictionary<int, int>? udpListening = null)
    {
        if (!File.Exists(def.Executable))
            return new ServiceStatus { Id = def.Id, State = ServiceState.Missing, Detail = T("status.file_not_found") };

        if (def.Ports.Length > 0)
        {
            if (listening is null && udpListening is null)
            {
                listening = PortProbe.GetListeningPids();
                udpListening = PortProbe.GetUdpListeningPids();
            }
            var tracked = TrackedAlive(def.Id);
            var openPorts = new List<int>();
            foreach (var port in def.Ports.Distinct())
            {
                bool open;
                if (tracked is not null)
                {
                    open = (listening?.ContainsKey(port) == true) || (udpListening?.ContainsKey(port) == true) || PortProbe.IsOpen(port, 150);
                }
                else if (listening is not null || udpListening is not null)
                {
                    open = (listening?.ContainsKey(port) == true) || (udpListening?.ContainsKey(port) == true);
                }
                else
                {
                    open = PortProbe.IsOpen(port);
                }
                if (open) openPorts.Add(port);
            }
            if (openPorts.Count == 0)
            {
                if (tracked is not null)
                    return new ServiceStatus { Id = def.Id, State = ServiceState.Starting, Detail = T("status.starting_port"), Pid = tracked.Id };
                return new ServiceStatus { Id = def.Id, State = ServiceState.Stopped, Detail = T("state.stopped") };
            }
            if (tracked is not null)
                return new ServiceStatus { Id = def.Id, State = ServiceState.Running, Detail = T("status.port_open", openPorts[0]), Pid = tracked.Id };

            var map = listening;
            if (map is null)
            {
                map = new Dictionary<int, int>();
                var real = PortProbe.GetListeningPids();
                foreach (var kv in real) map[kv.Key] = kv.Value;
            }

            // Порт открыт процессом одного из сервисов профиля с тем же exe (например, бот-сервис и обычный сервер
            // используют один и тот же bfh_server_Final.exe и одни порты). Определяем владельца по файлу-маркеру:
            // при запуске бот-сервис пишет instance_bots.txt рядом с exe, при остановке удаляет его.
            // Так обычный сервер не считается запущенным, когда работает бот-сервис (и наоборот) — иначе его
            // остановка триггерит автоперезапуск, а остановка бот-сервиса «теряет» статус.
            if (!def.IsBotServer)
            {
                var botConflict = FindBotMarkerOwner(openPorts, map);
                if (botConflict is { } bc) return ConflictStatus(def, bc);
            }

            // Бот-сервис (bf3-bots/bf4-bots/bfh-bots) не должен считаться запущенным, когда порт держит ОБЫЧНЫЙ сервер
            // той же игры (без маркера instance_bots.txt и без -BotAttached): у них один exe и одна папка,
            // и запускать одновременно нельзя.
            if (def.IsBotServer)
            {
                var normalConflict = FindNormalOwnerForBot(def, openPorts, map);
                if (normalConflict is { } nc) return ConflictStatus(def, nc);
            }

            int? firstOwnedPid = null;
            foreach (var port in openPorts)
            {
                if (!map.TryGetValue(port, out var ownerPid) || ownerPid <= 0) continue;
                var processName = "";
                var processPath = "";
                try
                {
                    using var owner = Process.GetProcessById(ownerPid);
                    processName = owner.ProcessName;
                    try { processPath = owner.MainModule?.FileName ?? ""; } catch { }
                }
                catch { }

                if (processPath.Length > 0 && IsExpectedExecutable(def, processPath))
                {
                    firstOwnedPid ??= ownerPid;
                    continue;
                }

                var displayName = processName.Length > 0 ? (ownerPid <= 4 ? processName : processName + ".exe") : "?";
                var displayPath = processPath.Length > 0 ? processPath : "?";
                return new ServiceStatus
                {
                    Id = def.Id,
                    State = ServiceState.Error,
                    Detail = T("status.port_foreign", port, displayName, ownerPid, displayPath),
                    Pid = ownerPid,
                };
            }

            var openPort = openPorts[0];
            return new ServiceStatus { Id = def.Id, State = ServiceState.Running, Detail = T("status.port_open", openPort), Pid = firstOwnedPid };
        }

        // Сервисы без проверяемых портов (например, BC2) могут иметь несколько процессов-инстансов одного exe:
        // процесс считается «своим», если в его командной строке есть уникальный маркер сервиса — инстанс или логин.
        var owned = FindOwnedProcess(def);
        return owned.Count > 0
            ? new ServiceStatus { Id = def.Id, State = ServiceState.Running, Detail = owned.Count > 1 ? T("status.processes", owned.Count) : T("status.process_running"), Pid = owned[0].Id }
            : new ServiceStatus { Id = def.Id, State = ServiceState.Stopped, Detail = T("state.stopped") };
    }

    private static bool IsExpectedExecutable(ServiceDefinition def, string processPath)
    {
        try
        {
            return string.Equals(Path.GetFullPath(processPath), Path.GetFullPath(def.Executable), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsOurProcessPid(ServiceDefinition def, int pid, int? trackedPid = null)
    {
        if (trackedPid is int tp && tp == pid) return true;
        try
        {
            using var process = Process.GetProcessById(pid);
            var path = process.MainModule?.FileName ?? "";
            return path.Length > 0 && IsExpectedExecutable(def, path);
        }
        catch
        {
            return false;
        }
    }

    public bool WasStoppedIntentionally(string id)
    {
        lock (_gate) return _intentionalStops.Contains(id);
    }

    public static bool IsSameGameConflict(ServiceStatus? status) =>
        status is { State: ServiceState.Conflict } && !string.IsNullOrWhiteSpace(status.ConflictServiceId);

    public async Task<OperationResult> StartAsync(string id) => await StartInternalAsync(id, true, true).ConfigureAwait(false);

    public async Task<OperationResult> StartReplacingAsync(string id)
    {
        var def = Find(id);
        if (def is null) return OperationResult.Failure(T("msg.service_not_found", id));
        var current = await Task.Run(() => Probe(def)).ConfigureAwait(false);
        if (IsSameGameConflict(current))
        {
            var blocker = Find(current.ConflictServiceId);
            if (blocker is null) return OperationResult.Failure(current.Detail);
            AddLog(T("log.conflict_switch", def.Label, blocker.Label));
            var stop = await StopAsync(blocker.Id).ConfigureAwait(false);
            if (!stop.Ok) return stop;
            await Task.Delay(500).ConfigureAwait(false);
            await RefreshAsync().ConfigureAwait(false);
        }
        return await StartAsync(id).ConfigureAwait(false);
    }

    public async Task<OperationResult> RestartAsync(string id)
    {
        var def = Find(id);
        if (def is null) return OperationResult.Failure(T("msg.service_not_found", id));
        AddLog(T("log.restarting", def.Label));
        var stop = await StopAsync(id).ConfigureAwait(false);
        if (!stop.Ok) return stop;
        await Task.Delay(700).ConfigureAwait(false);
        return await StartAsync(id).ConfigureAwait(false);
    }

    private async Task<OperationResult> StartInternalAsync(string id, bool allowHealthRetry, bool allowBlazeReset)
    {
        var def = Find(id);
        if (def is null) return OperationResult.Failure(T("msg.service_not_found", id));
        if (!File.Exists(def.Executable))
        {
            var missing = T("msg.file_not_found", def.Label, def.Executable);
            AddLog(missing);
            return OperationResult.Failure(missing);
        }

        var current = await Task.Run(() => Probe(def)).ConfigureAwait(false);
        if (current.State == ServiceState.Conflict)
        {
            var conflictMsg = !string.IsNullOrWhiteSpace(current.ConflictServiceLabel)
                ? T("msg.port_conflict_other", def.Label, current.ConflictServiceLabel, current.ConflictPort?.ToString() ?? "")
                : current.Detail;
            AddLog(conflictMsg);
            return OperationResult.Failure(conflictMsg);
        }
        if (current.State is ServiceState.Running or ServiceState.Starting)
        {
            // Если процесс с нашим exe на порту запущен как другой сервис (например, обычный BFH уже поднят,
            // а пользователь жмёт «Запустить» на сервере с ботами на тех же портах) — сообщаем про конфликт явно.
            var conflicting = _profile.Services.FirstOrDefault(s =>
                !string.Equals(s.Id, def.Id, StringComparison.OrdinalIgnoreCase) &&
                s.Ports.Length > 0 && def.Ports.Length > 0 && s.Ports.Intersect(def.Ports).Any() &&
                StatusOf(s.Id).State is ServiceState.Running or ServiceState.Starting);
            if (conflicting is not null)
            {
                var conflictMsg = T("msg.port_conflict_other", def.Label, conflicting.Label, string.Join(", ", def.Ports.Intersect(conflicting.Ports)));
                AddLog(conflictMsg);
                return OperationResult.Failure(conflictMsg);
            }
            return OperationResult.Success(T("msg.already_started", def.Label));
        }
        if (current.State == ServiceState.Error)
        {
            AddLog(current.Detail);
            return OperationResult.Failure(current.Detail);
        }

        // BF3/BF4: мод-лоадер (xinput9_1_0.dll) общий для обычного и бот-сервера одной папки.
        // Перед стартом ставим нужный файл, чтобы обычный сервер не получал ботов.
        if (HasSwitchableLoader(def))
        {
            // Обычный и бот-сервис одной игры делят exe, папку и порты — одновременно их не поднимаем.
            var sameDirRunning = _profile.Services.Any(s =>
                !string.Equals(s.Id, def.Id, StringComparison.OrdinalIgnoreCase) &&
                HasSwitchableLoader(s) &&
                s.IsBotServer != def.IsBotServer &&
                string.Equals(Path.GetDirectoryName(s.Executable) ?? "", Path.GetDirectoryName(def.Executable) ?? "", StringComparison.OrdinalIgnoreCase) &&
                StatusOf(s.Id).State is ServiceState.Running or ServiceState.Starting);
            if (sameDirRunning)
            {
                var other = _profile.Services.First(s =>
                    !string.Equals(s.Id, def.Id, StringComparison.OrdinalIgnoreCase) &&
                    HasSwitchableLoader(s) &&
                    s.IsBotServer != def.IsBotServer &&
                    string.Equals(Path.GetDirectoryName(s.Executable) ?? "", Path.GetDirectoryName(def.Executable) ?? "", StringComparison.OrdinalIgnoreCase));
                var msg = T("msg.port_conflict_other", def.Label, other.Label, "");
                AddLog(msg);
                return OperationResult.Failure(msg);
            }
            if (!EnsureBotLoaderForStart(def))
            {
                var msg = T("msg.bot_loader_switch_failed", def.Label);
                AddLog(msg);
                return OperationResult.Failure(msg);
            }
        }

        if (def.IsBotServer && def.BotMod is not null)
        {
            var apply = BotModCatalog.Apply(_profile.Root, def.GameKey, def.BotMod, _settings.Language);
            if (!apply.Ok)
            {
                AddLog(apply.Message);
                return OperationResult.Failure(apply.Message);
            }
            if (apply.Copied > 0) AddLog(apply.Message);
        }

        var depsResult = await StartDependenciesAsync(def).ConfigureAwait(false);
        if (!depsResult.Ok) return depsResult;

        if (def.RequiresInput && def.InputLines.Length == 0)
        {
            var needInput = T("msg.dns_need_settings", def.Label);
            AddLog(needInput);
            return OperationResult.Failure(needInput);
        }

        AddLog(string.IsNullOrEmpty(def.Arguments) ? T("log.start", def.Label) : T("log.start_args", def.Label, def.Arguments));
        var logBaseline = ServerLogs.IsBlazeGame(def) || ServerLogs.IsMaseGame(def) ? ServerLogs.CaptureBaseline(def, _profile.Root) : new LogBaseline();
        Process process;
        try
        {
            lock (_gate) _intentionalStops.Remove(def.Id);
            var psi = new ProcessStartInfo
            {
                FileName = def.Executable,
                Arguments = def.Arguments,
                WorkingDirectory = string.IsNullOrEmpty(def.WorkingDirectory) ? Path.GetDirectoryName(def.Executable)! : def.WorkingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = def.InputLines.Length > 0,
            };
            process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            process.OutputDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) AddLog("[" + def.Id + "] " + Truncate(e.Data, 300)); };
            process.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) AddLog("[" + def.Id + "!] " + Truncate(e.Data, 300)); };
            process.Exited += (_, _) =>
            {
                var code = -1;
                try { code = process.ExitCode; } catch { }
                bool unexpected;
                lock (_gate) unexpected = !_intentionalStops.Contains(def.Id);
                try { AddLog(unexpected ? T("log.process_crashed", def.Id, code) : T("log.process_exited", def.Id, code)); } catch { }
                if (unexpected) ServiceCrashed?.Invoke(def.Id, code);
            };
            if (!process.Start())
            {
                var failStart = T("msg.process_start_failed", def.Label);
                AddLog(failStart);
                return OperationResult.Failure(failStart);
            }
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            if (def.InputLines.Length > 0)
            {
                // Ввод не закрываем: DNS-сервер ждёт «exit» для снятия записи hosts.
                foreach (var line in def.InputLines) process.StandardInput.WriteLine(line);
                process.StandardInput.Flush();
            }
            if (def.IsBotServer && def.GameKey == "bc2")
                StartBc2BotAttach(def); // после старта сервера — прикрепить Phoenix (асинхронно, ждёт уровень)
            lock (_gate) _started[def.Id] = process;
        }
        catch (Exception ex)
        {
            var err = T("msg.start_error", def.Label, ex.Message);
            AddLog(err);
            return OperationResult.Failure(err);
        }

        var deadline = DateTime.UtcNow.AddSeconds(Math.Max(1, def.WaitSeconds));
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(250).ConfigureAwait(false);
if (def.Ports.Length > 0)
                {
                    foreach (var port in def.Ports)
                    {
                        if (PortProbe.IsOpen(port))
                        {
                            AddLog(T("log.ready_port", def.Label, port));
                            if (ServerLogs.IsBlazeGame(def))
                            {
                                var health = await CheckBlazeHealthAsync(def, logBaseline, allowHealthRetry, allowBlazeReset).ConfigureAwait(false);
                                if (!health.Ok)
                                {
                                    await RefreshAsync().ConfigureAwait(false);
                                    return health;
                                }
                            }
                            if (def.IsBotServer) SetBotMarker(def);
                            if (def.IsBotServer && def.BotMod is not null && def.BotMod.Kind == "loader")
                                _ = CheckBotModLoadedAsync(def, process.Id);
                            await RefreshAsync().ConfigureAwait(false);
                            return OperationResult.Success(T("msg.started", def.Label));
                        }
                    }
                }
            else if (!SafeHasExited(process))
            {
                await Task.Delay(700).ConfigureAwait(false);
                if (!SafeHasExited(process))
                {
                    if (ServerLogs.IsMaseGame(def))
                    {
                        var mase = await CheckMaseHealthAsync(def, logBaseline, allowHealthRetry).ConfigureAwait(false);
                        if (!mase.Ok)
                        {
                            await RefreshAsync().ConfigureAwait(false);
                            return mase;
                        }
                    }
                    AddLog(T("log.process_running", def.Label));
                    await RefreshAsync().ConfigureAwait(false);
                    return OperationResult.Success(T("msg.started", def.Label));
                }
            }

            if (SafeHasExited(process))
            {
                var code = -1;
                try { code = process.ExitCode; } catch { }
                var message = T("msg.exited_code", def.Label, code);
                AddLog(message);
                await RefreshAsync().ConfigureAwait(false);
                return OperationResult.Failure(message);
            }
        }

        var timeout = T("msg.timeout", def.Label, def.WaitSeconds) +
                      (def.Ports.Length > 0 ? T("msg.timeout_port_suffix", string.Join("/", def.Ports)) : "");
        AddLog(timeout);
        await RefreshAsync().ConfigureAwait(false);
        return OperationResult.Failure(timeout);
    }

    private sealed class BlazeWaitResult
    {
        public bool Ok { get; init; }
        public bool DuplicateLogin { get; init; }
    }

    private async Task<OperationResult> CheckBlazeHealthAsync(ServiceDefinition def, LogBaseline baseline, bool allowHealthRetry, bool allowBlazeReset)
    {
        var waitSeconds = def.GameKey switch { "bf3" => 40, "bfh" => 50, _ => 30 };
        var wait = await WaitForBlazeLoginAsync(def, baseline, waitSeconds).ConfigureAwait(false);
        lock (_gate) _blazeHealth[def.Id] = wait.Ok;
        if (wait.Ok)
        {
            AddLog(T("log.blaze_ok", def.Label));
            return OperationResult.Success(T("msg.started", def.Label));
        }

        if (wait.DuplicateLogin)
        {
            AddLog(T("log.blaze_duplicate", def.Label));
            if (!allowBlazeReset)
                return OperationResult.Failure(T("msg.blaze_duplicate_busy", def.Label));
            var othersRunning = _profile.Services.Any(s =>
                s.Selectable &&
                !string.Equals(s.Id, def.Id, StringComparison.OrdinalIgnoreCase) &&
                Probe(s).State == ServiceState.Running);
            if (othersRunning)
            {
                AddLog(T("msg.blaze_duplicate_busy", def.Label));
                return OperationResult.Failure(T("msg.blaze_duplicate_busy", def.Label));
            }
            AddLog(T("log.blaze_reset", def.Label));
            await StopAsync(def.Id).ConfigureAwait(false);
            if (!await RestartBlazeAsync().ConfigureAwait(false))
            {
                var resetFailed = T("msg.blaze_reset_failed", def.Label);
                AddLog(resetFailed);
                return OperationResult.Failure(resetFailed);
            }
            await Task.Delay(1500).ConfigureAwait(false);
            return await StartInternalAsync(def.Id, false, false).ConfigureAwait(false);
        }

        AddLog(T("log.blaze_failed", def.Label, waitSeconds));
        if (!allowHealthRetry)
            return OperationResult.Failure(T("msg.blaze_failed", def.Label));
        AddLog(T("log.blaze_retry", def.Label));
        await StopAsync(def.Id).ConfigureAwait(false);
        await Task.Delay(2500).ConfigureAwait(false);
        return await StartInternalAsync(def.Id, false, true).ConfigureAwait(false);
    }

    private async Task<BlazeWaitResult> WaitForBlazeLoginAsync(ServiceDefinition def, LogBaseline baseline, int timeoutSeconds)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (true)
        {
            var newText = ServerLogs.ReadNewLogText(def, _profile.Root, baseline);
            if (ServerLogs.ContainsBlazeMarker(newText))
                return new BlazeWaitResult { Ok = true };
            if (ServerLogs.ContainsDuplicateLogin(newText))
                return new BlazeWaitResult { DuplicateLogin = true };
            if (DateTime.UtcNow >= deadline) return new BlazeWaitResult();
            await Task.Delay(500).ConfigureAwait(false);
        }
    }

    private async Task<bool> RestartBlazeAsync()
    {
        var blaze = _profile.Services.FirstOrDefault(s => string.Equals(s.Id, "blaze", StringComparison.OrdinalIgnoreCase))
                    ?? _profile.Services.FirstOrDefault(s => string.Equals(s.Id, "blaze3", StringComparison.OrdinalIgnoreCase));
        if (blaze is null) return false;
        var stop = await StopAsync(blaze.Id).ConfigureAwait(false);
        if (!stop.Ok) return false;
        await Task.Delay(600).ConfigureAwait(false);
        var start = await StartAsync(blaze.Id).ConfigureAwait(false);
        return start.Ok;
    }

    private sealed class MaseWaitResult
    {
        public bool Ok { get; init; }
        public bool Lost { get; init; }
    }

    private async Task<OperationResult> CheckMaseHealthAsync(ServiceDefinition def, LogBaseline baseline, bool allowHealthRetry)
    {
        const int waitSeconds = 15;
        var wait = await WaitForMaseLoginAsync(def, baseline, waitSeconds).ConfigureAwait(false);
        lock (_gate) _maseHealth[def.Id] = wait.Ok;
        if (wait.Ok)
        {
            AddLog(T("log.mase_ok", def.Label));
            return OperationResult.Success(T("msg.started", def.Label));
        }

        AddLog(T("log.mase_failed", def.Label, waitSeconds));
        if (!allowHealthRetry)
            return OperationResult.Failure(T("msg.mase_failed", def.Label));

        AddLog(T("log.mase_restart", def.Label));
        await StopAsync(def.Id).ConfigureAwait(false);
        if (!await RestartMaseAsync().ConfigureAwait(false))
        {
            var failed = T("msg.mase_restart_failed", def.Label);
            AddLog(failed);
            return OperationResult.Failure(failed);
        }
        await Task.Delay(1500).ConfigureAwait(false);
        var retry = await StartInternalAsync(def.Id, false, true).ConfigureAwait(false);
        if (retry.Ok) MaseRecovered?.Invoke(def.Label);
        return retry;
    }

    private async Task<MaseWaitResult> WaitForMaseLoginAsync(ServiceDefinition def, LogBaseline baseline, int timeoutSeconds)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (true)
        {
            var newText = ServerLogs.ReadNewLogText(def, _profile.Root, baseline);
            if (ServerLogs.ContainsMaseReady(newText))
                return new MaseWaitResult { Ok = true };
            if (ServerLogs.ContainsMaseLost(newText))
                return new MaseWaitResult { Lost = true };
            if (DateTime.UtcNow >= deadline) return new MaseWaitResult();
            await Task.Delay(500).ConfigureAwait(false);
        }
    }

    private async Task<bool> RestartMaseAsync()
    {
        var mase = _profile.Services.FirstOrDefault(s => string.Equals(s.Id, "bc2-emu", StringComparison.OrdinalIgnoreCase));
        if (mase is null) return false;
        var stop = await StopAsync(mase.Id).ConfigureAwait(false);
        if (!stop.Ok) return false;
        await Task.Delay(800).ConfigureAwait(false);
        var start = await StartAsync(mase.Id).ConfigureAwait(false);
        return start.Ok;
    }

    public Task<OperationResult> StopAsync(string id) => StopAsync(id, true);

    private async Task<OperationResult> StopAsync(string id, bool refresh)
    {
        var def = Find(id);
        if (def is null) return OperationResult.Failure(T("msg.service_not_found", id));

        var tracked = TrackedAlive(def.Id);
        var trackedOnStart = tracked is not null;
        var trackedPid = tracked?.Id;
        var listening = PortProbe.GetListeningPids();
        var portPids = def.Ports.Where(p => listening.ContainsKey(p)).Select(p => listening[p]).Distinct().ToList();
        var owned = def.Ports.Length == 0 ? FindOwnedProcess(def) : new List<Process>();
        var isRunning = tracked is not null || portPids.Count > 0 || owned.Count > 0 || def.Ports.Any(p => PortProbe.IsOpen(p));
        if (!isRunning) return OperationResult.Success(T("msg.already_stopped", def.Label));

        (int Port, int Pid, string Name, string Path)? foreignPort = null;
        if (def.Ports.Length > 0 && portPids.Count > 0)
        {
            foreach (var pid in portPids)
            {
                if (IsOurProcessPid(def, pid, trackedPid)) continue;
                var port = def.Ports.FirstOrDefault(p => listening.TryGetValue(p, out var lp) && lp == pid);
                var name = "";
                var path = "";
                try
                {
                    using var proc = Process.GetProcessById(pid);
                    name = proc.ProcessName;
                    try { path = proc.MainModule?.FileName ?? ""; } catch { }
                }
                catch { }
                var displayName = name.Length > 0 ? (pid <= 4 ? name : name + ".exe") : "?";
                var displayPath = path.Length > 0 ? path : "?";
                foreignPort ??= (port, pid, displayName, displayPath);
            }
        }
        if (def.Ports.Length > 0 && tracked is null && portPids.Count > 0 && foreignPort is { } foreign &&
            !portPids.Any(pid => IsOurProcessPid(def, pid, trackedPid)))
        {
            var conflict = T("status.port_foreign", foreign.Port, foreign.Name, foreign.Pid, foreign.Path);
            AddLog(conflict);
            return OperationResult.Failure(conflict);
        }

        AddLog(T("log.stopping", def.Label));
        lock (_gate)
        {
            _intentionalStops.Add(def.Id);
            _blazeHealth.Remove(def.Id);
            _maseHealth.Remove(def.Id);
        }

        if (def.StopKind == StopKind.MySqlAdmin && File.Exists(def.StopHelper) && portPids.Count > 0 && foreignPort is null)
        {
            var ok = await RunHelperAsync(def.StopHelper, def.StopArguments, 12).ConfigureAwait(false);
            if (ok) await WaitStopAsync(def, 12).ConfigureAwait(false);
            else AddLog(T("log.mysqladmin_fallback", def.Label));
        }
        else if (def.StopKind == StopKind.ApacheShutdown && File.Exists(def.StopHelper) && portPids.Count > 0 && foreignPort is null)
        {
            var ok = await RunHelperAsync(def.StopHelper, def.StopArguments, 8).ConfigureAwait(false);
            if (ok) await WaitStopAsync(def, 8).ConfigureAwait(false);
            else AddLog(T("log.httpd_fallback", def.Label));
        }

        // Штатная остановка игровых серверов Frostbite через RCON quit (чтобы Blaze сразу освободил сессию логина).
        if (FrostbiteRcon.IsSupported(def) &&
            (tracked is not null || portPids.Count > 0 || def.Ports.Any(p => PortProbe.IsOpen(p, 150))))
        {
            var quitSent = await FrostbiteRcon.TryQuitAsync(def.RconHost, def.RconPort, def.RconPassword, 2000).ConfigureAwait(false);
            if (quitSent)
            {
                AddLog(T("log.rcon_quit_sent", def.Label));
                if (trackedOnStart && tracked is not null)
                {
                    using var exitCts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    try { await tracked.WaitForExitAsync(exitCts.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) { }
                }
                else
                {
                    var quitDeadline = DateTime.UtcNow.AddSeconds(8);
                    while (DateTime.UtcNow < quitDeadline)
                    {
                        await Task.Delay(300).ConfigureAwait(false);
                        if (TrackedAlive(def.Id) is null && !def.Ports.Any(p => PortProbe.IsOpen(p, 100))) break;
                    }
                }
                var stillAlive = trackedOnStart
                    ? tracked is not null && !SafeHasExited(tracked)
                    : TrackedAlive(def.Id) is not null || def.Ports.Any(p => PortProbe.IsOpen(p, 100));
                if (!stillAlive)
                {
                    lock (_gate) { _started.Remove(def.Id); _blazeHealth.Remove(def.Id); _maseHealth.Remove(def.Id); }
                    if (def.IsBotServer) ClearBotMarker(def);
                    RestoreBotLoaderAfterStop(def);
                    if (refresh) await RefreshAsync().ConfigureAwait(false);
                    AddLog(T("log.stopped_graceful", def.Label));
                    return OperationResult.Success(T("msg.stopped", def.Label));
                }
                AddLog(T("log.rcon_quit_fallback", def.Label));
            }
        }

        tracked = TrackedAlive(def.Id);
        if (tracked is not null && !string.IsNullOrEmpty(def.StopInputLine))
        {
            try
            {
                tracked.StandardInput.WriteLine(def.StopInputLine);
                tracked.StandardInput.Flush();
                using var exitCts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                try { await tracked.WaitForExitAsync(exitCts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { }
            }
            catch
            {
            }
        }
        if (def.IsBotServer && def.GameKey == "bc2") StopBc2BotAttach(def);
        if (tracked is not null) KillTracked(def.Id, tracked);

        var after = PortProbe.GetListeningPids();
        foreach (var port in def.Ports)
        {
            if (after.TryGetValue(port, out var pid) && IsOurProcessPid(def, pid, trackedPid)) KillPid(pid, def.Label);
        }

        var ownedBefore = def.Ports.Length == 0 ? FindOwnedProcess(def).Select(p => p.Id).ToList() : new List<int>();
        foreach (var pid in ownedBefore)
        {
            var alive = false;
            try { alive = !Process.GetProcessById(pid).HasExited; } catch { }
            if (alive) KillPid(pid, def.Label);
        }
        if (def.Ports.Length == 0 && ownedBefore.Count == 0)
        {
            foreach (var p in FindOwnedProcess(def))
            {
                KillPid(p.Id, def.Label);
            }
        }

        // RCON-порт сервиса (например, BC2 слушает RCON на неуправляемом адресе инстанса и может не ответить с этой машины)
        if (def.RconPorts.Length > 0 && portPids.Count > 0)
        {
            foreach (var pid in portPids)
            {
                if (IsOurProcessPid(def, pid, trackedPid)) KillPid(pid, def.Label);
            }
        }

        if (def.IsBotServer) ClearBotMarker(def);

        // Обычный сервер BF3/BF4 временно прятал бот-лоадер; вернуть его (если никто не запущен).
        RestoreBotLoaderAfterStop(def);

        if (refresh)
        {
            await RefreshAsync().ConfigureAwait(false);
            var status = StatusSnapshot.FirstOrDefault(s => s.Id == def.Id);
            if (status is not null && status.State == ServiceState.Running && def.Ports.Length > 0)
            {
                var message = T("msg.port_still_open", def.Label);
                AddLog(message);
                return OperationResult.Failure(message);
            }
        }

        AddLog(T("log.stopped", def.Label));
        return OperationResult.Success(T("msg.stopped", def.Label));
    }

    private async Task<OperationResult> StartDependenciesAsync(ServiceDefinition def)
    {
        var deps = _profile.Services
            .Where(s => s.Order < def.Order && !string.Equals(s.Id, def.Id, StringComparison.OrdinalIgnoreCase))
            .Where(s => s.Required || IsOptionalDependencyFor(s, def))
            .OrderBy(s => s.Order)
            .ToList();

        foreach (var dep in deps)
        {
            var result = await StartAsync(dep.Id).ConfigureAwait(false);
            if (!result.Ok)
                return OperationResult.Failure(T("msg.dependency_failed", dep.Label, def.Label, result.Message));
        }
        return OperationResult.Success("");
    }

    private static bool IsOptionalDependencyFor(ServiceDefinition dependency, ServiceDefinition target)
    {
        return string.Equals(dependency.Id, "bc2-emu", StringComparison.OrdinalIgnoreCase) &&
               target.Id.StartsWith("bc2-", StringComparison.OrdinalIgnoreCase);
    }

    private bool IsSelectedForAutoStart(ServiceDefinition def)
    {
        return _settings.AutoStartIds?.Any(id => string.Equals(id, def.Id, StringComparison.OrdinalIgnoreCase)) == true;
    }

    private bool ShouldAutoStart(ServiceDefinition def)
    {
        if (def.IsBotServer) return IsSelectedForAutoStart(def);
        if (!def.AutoStart) return false;
        if (def.Required) return true;
        if (def.Selectable) return IsSelectedForAutoStart(def);
        if (string.Equals(def.Id, "bc2-emu", StringComparison.OrdinalIgnoreCase))
        {
            return IsSelectedForAutoStart(def) ||
                   _profile.Services.Any(s => (s.Selectable || s.IsBotServer) &&
                                              s.Id.StartsWith("bc2-", StringComparison.OrdinalIgnoreCase) &&
                                              IsSelectedForAutoStart(s));
        }
        return true;
    }

    private void ApplyConfigFixes()
    {
        if (_profile.Id is "2026" or "2025" && _settings.AutoFixConfigs)
        {
            var changes = new ConfigGenerator(_profile.Root, _settings).Apply();
            foreach (var c in changes)
            {
                if (c.Status == "updated") AddLog(T("log.config_updated", c.File, c.Detail));
                else if (c.Status is "missing" or "error") AddLog(T("log.config_status", c.Status, c.File, c.Detail));
            }
        }
    }

    public async Task<OperationResult> StartStandAsync()
    {
        ApplyConfigFixes();
        var defs = _profile.Services.Where(s => s.AutoStart && !s.Selectable).OrderBy(s => s.Order).ToList();
        int started = 0, failed = 0;
        foreach (var def in defs)
        {
            var result = await StartAsync(def.Id).ConfigureAwait(false);
            if (result.Ok)
            {
                started++;
            }
            else
            {
                failed++;
                AddLog(result.Message);
                if (def.Required)
                {
                    AddLog(T("log.stand_aborted", def.Label));
                    break;
                }
            }
        }
        await RefreshAsync().ConfigureAwait(false);
        return failed == 0
            ? OperationResult.Success(T("msg.stand_started", started, defs.Count))
            : OperationResult.Failure(T("msg.stand_partial", started, defs.Count, failed));
    }

    public async Task<OperationResult> StartSelectedServersAsync()
    {
        var selected = _profile.Services
            .Where(s => (s.Selectable || s.IsBotServer) && IsSelectedForAutoStart(s))
            .OrderBy(s => s.Order)
            .ToList();
        if (selected.Count == 0)
        {
            var msg = T("msg.no_servers_selected");
            AddLog(msg);
            return OperationResult.Failure(msg);
        }

        var current = await RefreshAsync().ConfigureAwait(false);
        var standMissing = _profile.Services
            .Where(s => s.AutoStart && !s.Selectable)
            .Any(s => current.FirstOrDefault(st => st.Id == s.Id)?.State != ServiceState.Running);
        if (standMissing)
        {
            AddLog(T("log.stand_not_running"));
            var standResult = await StartStandAsync().ConfigureAwait(false);
            if (!standResult.Ok)
                return OperationResult.Failure(T("msg.servers_not_started", standResult.Message));
        }

        int started = 0, failed = 0;
        foreach (var def in selected)
        {
            var result = await StartAsync(def.Id).ConfigureAwait(false);
            if (result.Ok)
            {
                started++;
            }
            else
            {
                failed++;
                AddLog(result.Message);
            }
        }
        await RefreshAsync().ConfigureAwait(false);
        return failed == 0
            ? OperationResult.Success(T("msg.selected_servers_started", started, selected.Count))
            : OperationResult.Failure(T("msg.selected_servers_partial", started, selected.Count, failed));
    }

    public async Task<OperationResult> StartPresetAsync(LaunchPreset preset, bool replaceConflicts = false)
    {
        var name = string.IsNullOrWhiteSpace(preset.Name) ? preset.Id : preset.Name;
        var ids = (preset.ServiceIds ?? new List<string>())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var defs = new List<ServiceDefinition>();
        var failed = 0;
        foreach (var id in ids)
        {
            var def = Find(id);
            if (def is null || (!def.Selectable && !def.IsBotServer))
            {
                failed++;
                var missing = T("msg.service_not_found", id);
                AddLog(missing);
                continue;
            }
            defs.Add(def);
        }
        defs = defs.OrderBy(s => s.Order).ToList();

        ApplyConfigFixes();
        var current = await RefreshAsync().ConfigureAwait(false);
        var standMissing = _profile.Services
            .Where(s => s.AutoStart && !s.Selectable)
            .Any(s => current.FirstOrDefault(st => st.Id == s.Id)?.State != ServiceState.Running);
        if (standMissing)
        {
            AddLog(T("log.stand_not_running"));
            var standResult = await StartStandAsync().ConfigureAwait(false);
            if (!standResult.Ok)
                return OperationResult.Failure(T("msg.preset_stand_failed", name, standResult.Message));
        }

        var started = 0;
        foreach (var def in defs)
        {
            var result = replaceConflicts
                ? await StartReplacingAsync(def.Id).ConfigureAwait(false)
                : await StartAsync(def.Id).ConfigureAwait(false);
            if (result.Ok)
            {
                started++;
            }
            else
            {
                failed++;
                AddLog(result.Message);
            }
        }
        await RefreshAsync().ConfigureAwait(false);
        return failed == 0
            ? OperationResult.Success(T("msg.preset_started", name, started, defs.Count))
            : OperationResult.Failure(T("msg.preset_partial", name, started, defs.Count, failed));
    }

    public async Task<OperationResult> StopPresetAsync(LaunchPreset preset)
    {
        var name = string.IsNullOrWhiteSpace(preset.Name) ? preset.Id : preset.Name;
        var ids = (preset.ServiceIds ?? new List<string>())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var defs = new List<ServiceDefinition>();
        foreach (var id in ids)
        {
            var def = Find(id);
            if (def is not null && (def.Selectable || def.IsBotServer)) defs.Add(def);
        }
        if (defs.Count == 0) return await StopStandAsync().ConfigureAwait(false);
        var stopped = 0;
        foreach (var def in defs.OrderByDescending(s => s.Order))
        {
            var result = await StopAsync(def.Id).ConfigureAwait(false);
            if (result.Ok) stopped++;
            else AddLog(result.Message);
        }
        await RefreshAsync().ConfigureAwait(false);
        return OperationResult.Success(T("msg.preset_stopped", name, stopped));
    }

    public async Task<OperationResult> StopStandAsync()
    {
        foreach (var def in _profile.Services.Where(s => s.AutoStart && !s.Selectable).OrderByDescending(s => s.Order))
        {
            var result = await StopAsync(def.Id).ConfigureAwait(false);
            if (!result.Ok) AddLog(result.Message);
        }
        await RefreshAsync().ConfigureAwait(false);
        return OperationResult.Success(T("msg.stand_stopped"));
    }

    public async Task<OperationResult> StopServersAsync()
    {
        await StopSelectableServersAsync().ConfigureAwait(false);
        await RefreshAsync().ConfigureAwait(false);
        return OperationResult.Success(T("msg.servers_stopped"));
    }

    private async Task StopSelectableServersAsync()
    {
        var statuses = await RefreshAsync().ConfigureAwait(false);
        var byId = statuses.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
        var targets = _profile.Services
            .Where(s => s.Selectable && byId.TryGetValue(s.Id, out var st) && st.State is not (ServiceState.Stopped or ServiceState.Missing or ServiceState.Conflict))
            .OrderByDescending(s => s.Order)
            .ToList();
        if (targets.Count == 0) return;
        await Task.WhenAll(targets.Select(async def =>
        {
            var result = await StopAsync(def.Id, false).ConfigureAwait(false);
            if (!result.Ok) AddLog(result.Message);
        })).ConfigureAwait(false);
    }

    public async Task<OperationResult> StartAllAsync()
    {
        ApplyConfigFixes();

        int started = 0, failed = 0, total = 0;
        foreach (var def in _profile.Services.Where(ShouldAutoStart).OrderBy(s => s.Order))
        {
            total++;
            var result = await StartAsync(def.Id).ConfigureAwait(false);
            if (result.Ok)
            {
                started++;
            }
            else
            {
                failed++;
                AddLog(result.Message);
                if (def.Required)
                {
                    AddLog(T("log.sequence_aborted", def.Label));
                    break;
                }
            }
        }

        await RefreshAsync().ConfigureAwait(false);
        return failed == 0
            ? OperationResult.Success(T("msg.marked_services_started", started, total))
            : OperationResult.Failure(T("msg.started_partial", started, total, failed));
    }

    public async Task<OperationResult> StopAllAsync()
    {
        await StopSelectableServersAsync().ConfigureAwait(false);
        foreach (var def in _profile.Services.Where(s => !s.Selectable).OrderByDescending(s => s.Order))
        {
            var result = await StopAsync(def.Id).ConfigureAwait(false);
            if (!result.Ok) AddLog(result.Message);
        }
        await RefreshAsync().ConfigureAwait(false);
        return OperationResult.Success(T("msg.all_stopped"));
    }

    private async Task WaitStopAsync(ServiceDefinition def, int seconds)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(300).ConfigureAwait(false);
            var tracked = TrackedAlive(def.Id);
            var still = def.Ports.Length > 0 ? def.Ports.Any(p => PortProbe.IsOpen(p, 100)) : FindOwnedProcess(def).Count > 0;
            if (tracked is null && !still) return;
        }
    }

    private async Task<bool> RunHelperAsync(string exe, string args, int timeoutSeconds)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args,
                WorkingDirectory = Path.GetDirectoryName(exe)!,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using var process = Process.Start(psi);
            if (process is null) return false;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
            try
            {
                await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); } catch { }
                return false;
            }
            var output = (await stdout.ConfigureAwait(false)).Trim();
            var error = (await stderr.ConfigureAwait(false)).Trim();
            var text = output.Length > 0 ? output : error;
            if (text.Length > 0) AddLog("  " + Truncate(text.Replace("\r", " ").Replace("\n", " "), 200));
            return process.ExitCode == 0;
        }
        catch (Exception ex)
        {
            AddLog("  helper: " + ex.Message);
            return false;
        }
    }

    private void KillTracked(string id, Process process)
    {
        lock (_gate) _started.Remove(id);
        try
        {
            if (!process.HasExited)
            {
                AddLog(T("log.killing_pid", process.Id));
                process.Kill(entireProcessTree: true);
                process.WaitForExit(4000);
            }
        }
        catch { }
        try { process.Dispose(); } catch { }
    }

    private void KillPid(int pid, string label)
    {
        if (pid <= 4) return;
        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.HasExited) return;
            AddLog(T("log.killing_label_pid", label, pid));
            process.Kill(entireProcessTree: true);
            process.WaitForExit(4000);
        }
        catch (Exception ex)
        {
            if (ex is not ArgumentException) AddLog(T("log.kill_failed", pid, ex.Message));
        }
    }

    private Process? TrackedAlive(string id)
    {
        lock (_gate)
        {
            if (!_started.TryGetValue(id, out var p)) return null;
            try
            {
                if (!p.HasExited) return p;
            }
            catch { }
            _started.Remove(id);
            try { p.Dispose(); } catch { }
            return null;
        }
    }

    private static List<Process> FindOwnedProcess(ServiceDefinition def)
    {
        var result = new List<Process>();
        var name = Path.GetFileNameWithoutExtension(def.Executable);
        Process[] all;
        try { all = Process.GetProcessesByName(name); } catch { return result; }

        // Маркер инстанса из аргументов: -serverInstancePath "Instance2/" или -Login bfbc2_2
        var marker = ExtractInstanceMarker(def.Arguments);
        var botMarker = def.BotMarkerArg;
        Dictionary<int, string>? commandLines = null;

        foreach (var p in all)
        {
            try
            {
                var path = p.MainModule?.FileName;
                if (string.IsNullOrEmpty(path) ||
                    !string.Equals(Path.GetFullPath(path), Path.GetFullPath(def.Executable), StringComparison.OrdinalIgnoreCase))
                {
                    try { p.Dispose(); } catch { }
                    continue;
                }
                if (string.IsNullOrEmpty(marker))
                {
                    result.Add(p);
                    continue;
                }
                commandLines ??= GetCommandLines(name);
                if (commandLines.Count == 0)
                {
                    // не удалось получить командные строки — считаем кандидатов своими
                    result.Add(p);
                    continue;
                }
                if (!commandLines.TryGetValue(p.Id, out var cmd))
                {
                    try { p.Dispose(); } catch { }
                    continue;
                }
                var instRx = new System.Text.RegularExpressions.Regex(@"(?<=[""\s\\/])" + System.Text.RegularExpressions.Regex.Escape(marker) + @"(?=[""/\\\s]|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                var loginRx = new System.Text.RegularExpressions.Regex(@"(?:^|\s)-Login\s+""?" + System.Text.RegularExpressions.Regex.Escape(marker) + @"(?=[""\s]|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                var hasInstance = loginRx.IsMatch(cmd) || instRx.IsMatch(cmd);
                var IsBotProcess = cmd.Contains("-BotAttached", StringComparison.OrdinalIgnoreCase);
                if (!hasInstance) { try { p.Dispose(); } catch { } continue; }
                // Обычный сервер не должен считать своим процесс бот-сервера (с -BotAttached), и наоборот:
                // бот-сервер (bc2-bots / bf3-bots / bf4-bots; у них BotMarkerArg непустой) видит только процессы с флагом.
                // Сервисы с пустым BotMarkerArg (обычный сервер или bfh-bots, где отличие по PseudoPlayer/файлу-маркеру)
                // не считают процессы с -BotAttached своими.
                if (!string.IsNullOrEmpty(botMarker))
                {
                    if (IsBotProcess != def.IsBotServer) { try { p.Dispose(); } catch { } continue; }
                    result.Add(p);
                }
                else
                {
                    if (IsBotProcess && !def.IsBotServer) { try { p.Dispose(); } catch { } continue; }
                    result.Add(p);
                }
            }
            catch
            {
                try { p.Dispose(); } catch { }
            }
        }
        return result;
    }

    private static string? ExtractInstanceMarker(string arguments)
    {
        var inst = System.Text.RegularExpressions.Regex.Match(arguments, @"-serverInstancePath\s+""?([^""\s]+)""?", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (inst.Success) return inst.Groups[1].Value.Trim('/', '\\', '"');
        var login = System.Text.RegularExpressions.Regex.Match(arguments, @"-Login\s+""?([^""\s]+)""?", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (login.Success) return login.Groups[1].Value.Trim('"');
        return null;
    }

    private ServiceStatus ConflictStatus(ServiceDefinition def, ConflictOwner conflict)
    {
        var conflictPort = def.Ports.Intersect(conflict.Service.Ports).FirstOrDefault();
        if (conflictPort == 0) conflictPort = conflict.Port;
        var detail = T("status.port_conflict_same_game", conflictPort, conflict.Service.Label, conflict.Pid);
        return new ServiceStatus
        {
            Id = def.Id,
            State = ServiceState.Conflict,
            Detail = detail,
            Pid = conflict.Pid,
            ConflictServiceId = conflict.Service.Id,
            ConflictServiceLabel = conflict.Service.Label,
            ConflictPort = conflictPort,
        };
    }

    private sealed record ConflictOwner(ServiceDefinition Service, int Pid, int Port);

    private ConflictOwner? FindBotMarkerOwner(IEnumerable<int> openPorts, Dictionary<int, int> map)
    {
        foreach (var port in openPorts)
        {
            if (!map.TryGetValue(port, out var ownerPid) || ownerPid <= 0) continue;
            foreach (var s in _profile.Services.Where(x => x.IsBotServer))
            {
                if (!s.Ports.Contains(port)) continue;
                if (!File.Exists(BotMarkerPath(s))) continue;
                if (!IsOurProcessPid(s, ownerPid)) continue;
                return new ConflictOwner(s, ownerPid, port);
            }
        }
        return null;
    }

    /// <summary>Для бот-сервиса: есть ли на открытых портах процесс ОБЫЧНОГО сервера той же игры
    /// (тот же exe, без маркера instance_bots.txt и без -BotAttached).</summary>
    private ConflictOwner? FindNormalOwnerForBot(ServiceDefinition def, IEnumerable<int> openPorts, Dictionary<int, int> map)
    {
        foreach (var port in openPorts)
        {
            if (!map.TryGetValue(port, out var ownerPid) || ownerPid <= 0) continue;
            string path = "";
            string cmd = "";
            try
            {
                using var owner = Process.GetProcessById(ownerPid);
                try { path = owner.MainModule?.FileName ?? ""; } catch { }
            }
            catch { continue; }
            if (path.Length == 0 || !IsExpectedExecutable(def, path)) continue;
            if (HasSwitchableLoader(def))
            {
                try
                {
                    var lines = GetCommandLines(Path.GetFileNameWithoutExtension(def.Executable));
                    if (lines.TryGetValue(ownerPid, out var cl)) cmd = cl;
                }
                catch { }
                if (cmd.Contains("-BotAttached", StringComparison.OrdinalIgnoreCase)) continue;
            }
            // Маркер instance_bots.txt рядом с exe ставит бот-сервис при старте — если есть, это бот-процесс.
            if (File.Exists(BotMarkerPath(def))) continue;
            var ownerDef = _profile.Services.FirstOrDefault(s =>
                !s.IsBotServer &&
                s.Ports.Contains(port) &&
                string.Equals(s.GameKey, def.GameKey, StringComparison.OrdinalIgnoreCase) &&
                IsExpectedExecutable(s, path));
            if (ownerDef is null) continue;
            return new ConflictOwner(ownerDef, ownerPid, port);
        }
        return null;
    }

private static string BotMarkerPath(ServiceDefinition def)
    {
        var dir = Path.GetDirectoryName(def.Executable) ?? "";
        return Path.Combine(dir, "instance_bots.txt");
    }

    private async Task CheckBotModLoadedAsync(ServiceDefinition def, int pid)
    {
        try
        {
            var mod = def.BotMod;
            if (mod is null || mod.Kind != "loader") return;
            var last = "none";
            for (var i = 0; i < 20; i++)
            {
                await Task.Delay(500).ConfigureAwait(false);
                try
                {
                    using var p = Process.GetProcessById(pid);
                    if (p.HasExited) return;
                }
                catch
                {
                    return;
                }
                last = BotModCatalog.CheckLoaded(_profile.Root, def, pid);
                if (last == "loaded")
                {
                    AddLog(T("log.bot_mod_loaded", def.Label, mod.Display));
                    return;
                }
            }
            AddLog(last == "wrong"
                ? T("log.bot_mod_wrong", def.Label, mod.Display)
                : T("log.bot_mod_not_loaded", def.Label, mod.Display));
        }
        catch
        {
        }
    }

    private string ResolveBc2AttachExe(ServiceDefinition def) =>
        !string.IsNullOrWhiteSpace(def.BotAttachExe)
            ? def.BotAttachExe
            : Path.Combine(_profile.Root, "Bots", "Project-Phoenix-BC2-3.1.1", "bin", "PhoenixAttach.exe");

    private void StartBc2BotAttach(ServiceDefinition def)
    {
        try
        {
            var phoenix = ResolveBc2AttachExe(def);
            var args = string.IsNullOrWhiteSpace(def.BotAttachStartArgs) ? "--start" : def.BotAttachStartArgs;
            if (!File.Exists(phoenix)) { AddLog("PhoenixAttach.exe not found: " + phoenix); return; }
            var psi = new ProcessStartInfo
            {
                FileName = phoenix,
                Arguments = args,
                WorkingDirectory = Path.GetDirectoryName(phoenix)!,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            AddLog("Phoenix bots attach: starting PhoenixAttach " + args);
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            AddLog("Phoenix attach failed: " + ex.Message);
        }
    }

    private void StopBc2BotAttach(ServiceDefinition def)
    {
        try
        {
            var phoenix = ResolveBc2AttachExe(def);
            var args = string.IsNullOrWhiteSpace(def.BotAttachStopArgs) ? "--stop" : def.BotAttachStopArgs;
            if (!File.Exists(phoenix)) return;
            var psi = new ProcessStartInfo
            {
                FileName = phoenix,
                Arguments = args,
                WorkingDirectory = Path.GetDirectoryName(phoenix)!,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            AddLog("Phoenix bots detach: PhoenixAttach " + args);
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            AddLog("Phoenix detach failed: " + ex.Message);
        }
    }

    private static void SetBotMarker(ServiceDefinition def)
    {
        try
        {
            var marker = BotMarkerPath(def);
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            File.WriteAllText(marker, "1\n");
        }
        catch { }
    }

    private static void ClearBotMarker(ServiceDefinition def)
    {
        try
        {
            var marker = BotMarkerPath(def);
            if (File.Exists(marker)) File.Delete(marker);
        }
        catch { }
    }

    /// <summary>Есть ли у сервиса переключаемый файл-лоадер (BF3/BF4: xinput9_1_0.dll).</summary>
    private static bool HasSwitchableLoader(ServiceDefinition def)
    {
        return !string.IsNullOrEmpty(def.BotLoaderFile) && !string.IsNullOrEmpty(def.BotLoaderOrigFile);
    }

    /// <summary>Является ли файл лоадером бот-мода (содержит ссылку на BotModCore.dll).</summary>
    private static bool IsBotLoaderFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new BinaryReader(fs);
            var head = reader.ReadBytes((int)Math.Min(fs.Length, 256 * 1024));
            return System.Text.Encoding.ASCII.GetString(head).Contains("BotModCore.dll");
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Перед стартом сервиса гарантировать правильный лоадер в папке сервера.
    /// Обычный сервер (bf3-1/bf4-1) → оригинал; бот-сервис (bf3-bots/bf4-bots) → бот-лоадер.
    /// Возвращает false, если переключить не удалось (файл занят и т.п.).</summary>
    private bool EnsureBotLoaderForStart(ServiceDefinition def)
    {
        if (!HasSwitchableLoader(def)) return true;
        var dir = Path.GetDirectoryName(def.Executable) ?? "";
        if (dir.Length == 0) return true;

        var loader = Path.Combine(dir, def.BotLoaderFile);
        var orig = Path.Combine(dir, def.BotLoaderOrigFile);
        var stash = Path.Combine(dir, def.BotLoaderStashFile);

        try
        {
            lock (_gate)
            {
                var loaderIsBot = IsBotLoaderFile(loader);
                var stashExists = File.Exists(stash);

                if (def.IsBotServer)
                {
                    // Бот-сервис: нужен бот-лоадер. Если он спрятан — достаём назад.
                    if (stashExists)
                    {
                        if (File.Exists(loader)) File.Delete(loader);
                        File.Move(stash, loader);
                        AddLog(T("log.bot_loader_restored", def.Label, def.BotLoaderFile));
                    }
                    if (!IsBotLoaderFile(loader))
                    {
                        AddLog(T("log.bot_loader_missing", def.Label, loader));
                    }
                    return true;
                }

                // Обычный сервер той же игры: нужен оригинал. Бот-лоадер временно прячем.
                if (loaderIsBot)
                {
                    if (File.Exists(orig))
                    {
                        if (File.Exists(stash)) File.Delete(stash);
                        File.Move(loader, stash);
                        File.Copy(orig, loader, overwrite: true);
                        AddLog(T("log.bot_loader_off", def.Label, def.BotLoaderFile));
                    }
                    else
                    {
                        AddLog(T("log.bot_loader_no_orig", def.Label, orig));
                    }
                }
                else if (stashExists && !File.Exists(orig))
                {
                    // Оригинала нет, но есть спрятанный лоадер и текущий файл не бот-лоадер:
                    // значит оригинал уже установлен (или файл неизвестен) — просто чистим stash.
                    File.Delete(stash);
                }
                return true;
            }
        }
        catch (Exception ex)
        {
            AddLog(T("log.bot_loader_error", def.Label, ex.Message));
            return false;
        }
    }

    /// <summary>После остановки сервера вернуть бот-лоадер на место, если больше ни один сервер
    /// той же папки/игры не запущен с ботами (иначе потеряем мод для будущего бот-запуска).</summary>
    private void RestoreBotLoaderAfterStop(ServiceDefinition def)
    {
        if (!HasSwitchableLoader(def)) return;
        var dir = Path.GetDirectoryName(def.Executable) ?? "";
        if (dir.Length == 0) return;

        var loader = Path.Combine(dir, def.BotLoaderFile);
        var stash = Path.Combine(dir, def.BotLoaderStashFile);

        try
        {
            lock (_gate)
            {
                if (!File.Exists(stash)) return;
                var anyRunning = _profile.Services.Any(s =>
                    !string.Equals(s.Id, def.Id, StringComparison.OrdinalIgnoreCase) &&
                    HasSwitchableLoader(s) &&
                    string.Equals(Path.GetDirectoryName(s.Executable) ?? "", dir, StringComparison.OrdinalIgnoreCase) &&
                    StatusOf(s.Id).State is ServiceState.Running or ServiceState.Starting);
                if (anyRunning) return;

                if (File.Exists(loader)) File.Delete(loader);
                File.Move(stash, loader);
                AddLog(T("log.bot_loader_restored", def.Label, def.BotLoaderFile));
            }
        }
        catch (Exception ex)
        {
            AddLog(T("log.bot_loader_error", def.Label, ex.Message));
        }
    }

    private static Dictionary<int, string> GetCommandLines(string processName)
    {
        var result = new Dictionary<int, string>();
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -Command \"Get-CimInstance Win32_Process | Where-Object { $_.Name -eq '" + processName + ".exe' } | ForEach-Object { $_.ProcessId.ToString() + [char]9 + $_.CommandLine }\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
            };
            using var p = Process.Start(psi);
            if (p is null) return result;
            string? line;
            while ((line = p.StandardOutput.ReadLine()) is not null)
            {
                var tab = line.IndexOf('\t');
                if (tab <= 0) continue;
                if (int.TryParse(line.Substring(0, tab), out var pid)) result[pid] = line.Substring(tab + 1);
            }
            p.WaitForExit(8000);
        }
        catch
        {
            // не удалось получить командные строки — считаем кандидатов своими
        }
        return result;
    }

    private static bool SafeHasExited(Process process)
    {
        try { return process.HasExited; } catch { return true; }
    }

    private static string Truncate(string text, int max) => text.Length <= max ? text : text.Substring(0, max) + "…";
}
