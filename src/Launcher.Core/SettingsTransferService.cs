using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Launcher.Core;

public sealed class SettingsExportData
{
    public string? HostIp { get; set; }
    public string? DnsDomain { get; set; }
    public string? DnsIp { get; set; }
    public string? PortalUrl { get; set; }
    public string? Language { get; set; }
    public bool? AutoFixConfigs { get; set; }
    public bool? AutoRestartServers { get; set; }
    public bool? AutoStartOnLaunch { get; set; }
    public bool? MinimizeToTray { get; set; }
    public List<string>? AutoStartIds { get; set; }
    public List<LaunchPreset>? LaunchPresets { get; set; }
    public string? SelectedPresetId { get; set; }
    public Dictionary<string, string>? ClientDirs { get; set; }
    public Dictionary<string, string>? BotMods { get; set; }
}

public sealed class LauncherSettingsExport
{
    public string Format { get; set; } = "";
    public int FormatVersion { get; set; } = 1;
    public DateTime ExportedAt { get; set; } = DateTime.Now;
    public string App { get; set; } = LauncherProduct.DisplayName;
    public SettingsExportData Settings { get; set; } = new();
}

public sealed class SettingsImportResult
{
    public bool Ok { get; init; }
    public string Message { get; init; } = "";
    public SettingsExportData? Data { get; init; }
}

public static class SettingsTransferService
{
    public const string FormatId = "bf-launcher-settings";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string ExportJson(LauncherSettings s)
    {
        var data = new SettingsExportData
        {
            HostIp = s.HostIp ?? "",
            DnsDomain = s.DnsDomain ?? "",
            DnsIp = s.DnsIp ?? "",
            PortalUrl = s.PortalUrl ?? "",
            Language = s.Language ?? "",
            AutoFixConfigs = s.AutoFixConfigs,
            AutoRestartServers = s.AutoRestartServers,
            AutoStartOnLaunch = s.AutoStartOnLaunch,
            MinimizeToTray = s.MinimizeToTray,
            AutoStartIds = (s.AutoStartIds ?? new List<string>()).ToList(),
            LaunchPresets = (s.LaunchPresets ?? new List<LaunchPreset>()).Select(LaunchPresetService.Clone).ToList(),
            SelectedPresetId = s.SelectedPresetId ?? "",
            ClientDirs = new Dictionary<string, string>(s.ClientDirs ?? new Dictionary<string, string>()),
            BotMods = new Dictionary<string, string>(s.BotMods ?? new Dictionary<string, string>()),
        };
        var export = new LauncherSettingsExport { Format = FormatId, Settings = data, ExportedAt = DateTime.Now };
        return JsonSerializer.Serialize(export, Json);
    }

    public static OperationResult ExportToFile(LauncherSettings settings, string file, string language)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);
        try
        {
            File.WriteAllText(file, ExportJson(settings), new UTF8Encoding(false));
            return OperationResult.Success(T("transfer.exported", file));
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(T("transfer.export_failed", ex.Message));
        }
    }

    public static SettingsImportResult ReadFile(string file, string language)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);
        SettingsImportResult Fail(string message) => new() { Ok = false, Message = message };
        try
        {
            var json = File.ReadAllText(file);
            var export = JsonSerializer.Deserialize<LauncherSettingsExport>(json, Json);
            if (export is null || !string.Equals(export.Format, FormatId, StringComparison.OrdinalIgnoreCase))
                return Fail(T("transfer.invalid_format"));
            if (export.Settings is null || !HasAnyField(export.Settings))
                return Fail(T("transfer.import_empty"));
            return new SettingsImportResult { Ok = true, Data = export.Settings };
        }
        catch (Exception ex)
        {
            return Fail(T("transfer.import_failed", ex.Message));
        }
    }

    private static bool HasAnyField(SettingsExportData d) =>
        d.HostIp is not null || d.DnsDomain is not null || d.DnsIp is not null || d.PortalUrl is not null ||
        d.Language is not null || d.AutoFixConfigs is not null || d.AutoRestartServers is not null ||
        d.AutoStartOnLaunch is not null || d.MinimizeToTray is not null || d.AutoStartIds is not null ||
        d.LaunchPresets is not null || d.SelectedPresetId is not null ||
        d.ClientDirs is not null || d.BotMods is not null;

    public static int Apply(LauncherSettings target, SettingsExportData data)
    {
        var n = 0;
        if (data.HostIp is not null) { target.HostIp = data.HostIp; n++; }
        if (data.DnsDomain is not null) { target.DnsDomain = data.DnsDomain; n++; }
        if (data.DnsIp is not null) { target.DnsIp = data.DnsIp; n++; }
        if (data.PortalUrl is not null) { target.PortalUrl = data.PortalUrl; n++; }
        if (data.Language is not null) { target.Language = Localization.Normalize(data.Language); n++; }
        if (data.AutoFixConfigs is bool fix) { target.AutoFixConfigs = fix; n++; }
        if (data.AutoRestartServers is bool restart) { target.AutoRestartServers = restart; n++; }
        if (data.AutoStartOnLaunch is bool autoStart) { target.AutoStartOnLaunch = autoStart; n++; }
        if (data.MinimizeToTray is bool tray) { target.MinimizeToTray = tray; n++; }
        if (data.AutoStartIds is not null) { target.AutoStartIds = data.AutoStartIds.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); n++; }
        if (data.LaunchPresets is not null) { target.LaunchPresets = data.LaunchPresets.Where(p => p is not null).Select(LaunchPresetService.Clone).ToList(); n++; }
        if (data.SelectedPresetId is not null) { target.SelectedPresetId = data.SelectedPresetId; n++; }
        if (data.ClientDirs is not null) { target.ClientDirs = new Dictionary<string, string>(data.ClientDirs, StringComparer.OrdinalIgnoreCase); n++; }
        if (data.BotMods is not null) { target.BotMods = new Dictionary<string, string>(data.BotMods, StringComparer.OrdinalIgnoreCase); n++; }
        return n;
    }
}
