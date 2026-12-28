namespace Launcher.Core;

public sealed class LauncherSettings
{
    public string RootPath { get; set; } = "";
    public string ProfileId { get; set; } = "auto";
    public bool AutoFixConfigs { get; set; } = true;
    public int MySqlPort { get; set; } = 3306;
    public string HostIp { get; set; } = "";
    public string DnsDomain { get; set; } = "";
    public string DnsIp { get; set; } = "";
    public string PortalUrl { get; set; } = "http://localhost/";
    public List<string>? AutoStartIds { get; set; }
    public List<LaunchPreset>? LaunchPresets { get; set; }
    public string? SelectedPresetId { get; set; }
    public string Language { get; set; } = "ru_RU";
    public bool AutoRestartServers { get; set; } = true;
    public bool AutoStartOnLaunch { get; set; }
    public bool MinimizeToTray { get; set; }
    public Dictionary<string, string>? ClientDirs { get; set; }
    public Dictionary<string, string>? BotMods { get; set; }
    public bool AutoSelfTestDone { get; set; }
}

public sealed class LaunchPreset
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<string> ServiceIds { get; set; } = new();
    public bool OpenBattlelog { get; set; } = true;
    public override string ToString() => Name;
}

public enum StopKind
{
    KillTree,
    MySqlAdmin,
    ApacheShutdown,
}

public sealed class ServiceDefinition
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public string Description { get; init; } = "";
    public string Executable { get; init; } = "";
    public string Arguments { get; init; } = "";
    public string WorkingDirectory { get; init; } = "";
    public int[] Ports { get; init; } = Array.Empty<int>();
    public int[] RconPorts { get; init; } = Array.Empty<int>();
    public int WaitSeconds { get; init; } = 30;
    public bool Required { get; init; } = true;
    public bool AutoStart { get; init; } = true;
    public bool Selectable { get; init; }
    public int Order { get; init; } = 100;
    public StopKind StopKind { get; init; } = StopKind.KillTree;
    public string StopHelper { get; init; } = "";
    public string StopArguments { get; init; } = "";
    public string Badge { get; init; } = "";
    public string BadgeColor { get; init; } = "#4d9bf5";
    public string GameKey { get; init; } = "";
    public string InstanceFolder { get; init; } = "";
    public string BatPath { get; init; } = "";
    public string RconHost { get; init; } = "127.0.0.1";
    public int RconPort { get; init; }
    public string RconPassword { get; init; } = "";
    public bool IsBotServer { get; init; }
    public string BotMarkerArg { get; init; } = "";
    public string[] InputLines { get; init; } = Array.Empty<string>();
    public bool RequiresInput { get; init; }
    public string StopInputLine { get; init; } = "";
    /// <summary>Имя файла-лоадера бот-мода в папке сервера (xinput9_1_0.dll для BF3/BF4). Пусто = нет переключения.</summary>
    public string BotLoaderFile { get; init; } = "";
    /// <summary>Имя оригинала лоадера (xinput9_1_0_orig.dll). Пусто = нет переключения.</summary>
    public string BotLoaderOrigFile { get; init; } = "";
    /// <summary>Имя, куда временно прячется бот-лоадер при запуске обычного сервера. Пусто = нет переключения.</summary>
    public string BotLoaderStashFile { get; init; } = "";
    /// <summary>Выбранный бот-мод из реестра Bots\*\mod.json (null — манифестов нет, работает старая схема).</summary>
    public BotModInfo? BotMod { get; init; }
    /// <summary>BC2: путь к exe-прицепщику бот-мода (PhoenixAttach.exe).</summary>
    public string BotAttachExe { get; init; } = "";
    public string BotAttachStartArgs { get; init; } = "--start";
    public string BotAttachStopArgs { get; init; } = "--stop";
}

public sealed class Profile
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Root { get; init; } = "";
    public string PortalUrl { get; init; } = "http://localhost/";
    public List<ServiceDefinition> Services { get; init; } = new();
}

public enum ServiceState
{
    Unknown,
    Stopped,
    Starting,
    Running,
    Stopping,
    Missing,
    Conflict,
    Error,
}

public sealed class ServiceStatus
{
    public string Id { get; init; } = "";
    public ServiceState State { get; init; }
    public string Detail { get; init; } = "";
    public int? Pid { get; init; }
    public bool? BlazeOk { get; init; }
    public string ConflictServiceId { get; init; } = "";
    public string ConflictServiceLabel { get; init; } = "";
    public int? ConflictPort { get; init; }
}

public sealed class OperationResult
{
    public bool Ok { get; init; }
    public string Message { get; init; } = "";
    public static OperationResult Success(string message) => new() { Ok = true, Message = message };
    public static OperationResult Failure(string message) => new() { Ok = false, Message = message };
}

public sealed class ConfigChange
{
    public string File { get; init; } = "";
    public string Status { get; init; } = "";
    public string Detail { get; init; } = "";
}

public sealed class PortDiagnostic
{
    public int Port { get; init; }
    public string ServiceId { get; init; } = "";
    public string ServiceLabel { get; init; } = "";
    public bool IsRcon { get; init; }
    public bool InUse { get; init; }
    public int Pid { get; init; }
    public string ProcessName { get; init; } = "";
    public string ProcessPath { get; init; } = "";
    public bool IsOurs { get; init; }
    public bool IsUnknownOwner { get; init; }
}

public sealed class MysqlDiagnostic
{
    public int Port { get; init; }
    public bool PortOpen { get; init; }
    public bool LoginChecked { get; init; }
    public bool LoginOk { get; init; }
    public string Message { get; init; } = "";
    public string ErrorLogPath { get; init; } = "";
    public string ErrorLogTail { get; init; } = "";
}

public sealed class NetworkAdapterInfo
{
    public string Name { get; init; } = "";
    public string Ip { get; init; } = "";
    public bool HasGateway { get; init; }
}

public sealed class NetworkDiagnostic
{
    public string PrimaryIp { get; init; } = "";
    public List<NetworkAdapterInfo> Adapters { get; init; } = new();
    public string ConfigLocalIp { get; init; } = "";
    public string ConfigExternIp { get; init; } = "";
    public string ServerPath { get; init; } = "";
    public bool IpMatches { get; init; }
    public bool ServerPathOk { get; init; }
    public bool FirewallRulesOk { get; init; }
}

public sealed class DiagnosticReport
{
    public DateTime GeneratedAt { get; init; }
    public List<PortDiagnostic> Ports { get; init; } = new();
    public MysqlDiagnostic Mysql { get; init; } = new();
    public NetworkDiagnostic Network { get; init; } = new();
}
