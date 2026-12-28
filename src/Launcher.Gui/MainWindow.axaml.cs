using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Launcher.Core;

namespace Launcher.Gui;

public partial class MainWindow : Window
{
    private sealed class CardUi
    {
        public TextBlock Status = null!;
        public TextBlock Detail = null!;
        public Button Action = null!;
        public Button Restart = null!;
    }

    private sealed class BotCardUi
    {
        public Border ModTag = null!;
        public TextBlock ModText = null!;
        public TextBlock Status = null!;
        public TextBlock Detail = null!;
        public Button Action = null!;
        public Button Settings = null!;
        public Button Restart = null!;
        public TextBlock? ModLoaded;
        public Button? ModFix;
    }

    private readonly Dictionary<string, BotCardUi> _botsCards = new();
    private readonly Dictionary<string, string> _botsModTag = new();
    private bool _botsModComboSyncing;
    private bool _presetComboSyncing;

    private readonly LauncherSettings _settings;
    private readonly List<string> _logLines = new();
    private readonly Dictionary<string, CardUi> _cards = new();
    private readonly Dictionary<string, Button> _flagButtons = new();
    private readonly DispatcherTimer _timer;
    private Profile? _profile;
    private ServiceManager? _manager;
    private bool _busy;
    private bool _refreshing;
    private bool _diagRefreshing;
    private bool _startupPortToastShown;
    private DiagnosticReport? _lastReport;
    private string _currentPage = "portal";

    private readonly Dictionary<string, ServiceState> _prevStates = new();
    private readonly Dictionary<string, DateTime> _lastCrashHandled = new();
    private readonly Dictionary<string, List<DateTime>> _restartEvents = new();
    private readonly HashSet<string> _restarting = new();
    private readonly Dictionary<string, int> _manualStopVersions = new();
    private List<ServiceDefinition> _rconServers = new();
    private readonly List<(string Id, string Label)> _logSources = new();
    private readonly List<string> _rconLines = new();
    private string _logSource = "launcher";
    private string _logLevelFilter = "all";
    private bool _logComboSyncing;
    private bool _logLevelSyncing;
    private bool _rconComboSyncing;
    private bool _rconStatusLoading;
    private readonly List<MapListEntry> _mapListEntries = new();
    private readonly ObservableCollection<string> _mapListItems = new();
    private bool _mapListSyncing;
    private bool _mapListDirty;
    private DispatcherTimer? _rconTimer;
    private string _lastRconMapKey = "";
    private string _lastRconDefId = "";
    private int _rconCurrentIndex = -1;
    private int _rconNextIndex = -1;
    private DateTime _lastRconSnapshotAt = DateTime.MinValue;
    private string _mapListDiskStamp = "";
    private bool _mapListExternalNotified;
    private bool _rconPlayerComboSyncing;
    private int _mapListDragFrom = -1;
    private int _mapListDragTo = -1;
    private Point _mapListDragStart;
    private bool _mapListDragging;
    private bool _clientComboSyncing;
    private bool _profileComboSyncing;
    private TrayIcon? _trayIcon;
    private NativeMenuItem? _trayShowItem;
    private NativeMenuItem? _trayStartItem;
    private NativeMenuItem? _trayStopItem;
    private NativeMenuItem? _trayExitItem;
    private bool _reallyExit;
    private bool _trayCreated;
    private bool _autoStartTriggered;
    private static readonly string[] ClientGameKeys = { "bf3", "bf4", "bfh", "mohw" };

    public MainWindow()
    {
        InitializeComponent();
        LogMasker.SanitizeFile(AppPaths.LogFile);
        try
        {
            var iconUri = new Uri($"avares://{typeof(MainWindow).Assembly.GetName().Name}/Assets/app.png");
            using var iconStream = AssetLoader.Open(iconUri);
            Icon = new WindowIcon(iconStream);
        }
        catch
        {
        }

        _settings = SettingsStore.Load();
        if (string.IsNullOrWhiteSpace(_settings.RootPath) || !Directory.Exists(_settings.RootPath))
        {
            var guess = ProfileCatalog.GuessRoot(_settings);
            if (!string.IsNullOrWhiteSpace(guess)) _settings.RootPath = guess!;
        }
        RootBox.Text = _settings.RootPath;
        HostIpBox.Text = _settings.HostIp;
        DnsDomainBox.Text = _settings.DnsDomain;
        DnsIpBox.Text = _settings.DnsIp;
        _profileComboSyncing = true;
        if (LauncherProduct.ExpectedProfileId is "auto")
        {
            ProfileSelectLabel.IsVisible = true;
            ProfileSelectCombo.IsVisible = true;
            ProfileSelectCombo.ItemsSource = new[] { T("settings.profile_auto"), T("settings.profile_2026"), T("settings.profile_2025") };
            ProfileSelectCombo.SelectedIndex = _settings.ProfileId switch { "2026" => 1, "2025" => 2, _ => 0 };
        }
        else
        {
            ProfileSelectLabel.IsVisible = false;
            ProfileSelectCombo.IsVisible = false;
        }
        ProfileSelectCombo.SelectionChanged += OnProfileSelectChanged;
        _profileComboSyncing = false;
        AutoFixCheck.IsChecked = _settings.AutoFixConfigs;
        AutoRestartCheck.IsChecked = _settings.AutoRestartServers;
        AutoStartLaunchCheck.IsChecked = _settings.AutoStartOnLaunch;
        MinimizeTrayCheck.IsChecked = _settings.MinimizeToTray;
        SettingsResultText.Text = T("settings.result_initial");
        _clientComboSyncing = true;
        ClientGameCombo.ItemsSource = new[] { "Battlefield 3", "Battlefield 4", "BF Hardline", "MOHW" };
        ClientGameCombo.SelectedIndex = 0;
        _clientComboSyncing = false;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _timer.Tick += async (_, _) =>
        {
            if (!_busy && !_refreshing && _manager is not null) await RefreshStatusesAsync();
        };
        _timer.Start();
        _rconTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
        _rconTimer.Tick += async (_, _) =>
        {
            if (_currentPage != "rcon" || _busy || _rconStatusLoading || _manager is null) return;
            if (RconAutoRefreshCheck.IsChecked != true) return;
            if (SelectedRconDef() is null) return;
            await CheckMapListDiskChangeAsync();
            await RefreshRconStatusAsync(true);
        };
        _rconTimer.Start();
        MapListEntriesBox.ItemsSource = _mapListItems;
        MapListEntriesBox.AddHandler(InputElement.PointerPressedEvent, OnMapListPointerPressed, RoutingStrategies.Tunnel);
        MapListEntriesBox.AddHandler(InputElement.PointerMovedEvent, OnMapListPointerMoved, RoutingStrategies.Tunnel);
        MapListEntriesBox.AddHandler(InputElement.PointerReleasedEvent, OnMapListPointerReleased, RoutingStrategies.Tunnel);
        MapListEntriesBox.AddHandler(InputElement.PointerCaptureLostEvent, OnMapListPointerCaptureLost, RoutingStrategies.Tunnel);
        Closed += (_, _) =>
        {
            _timer.Stop();
            _rconTimer?.Stop();
            try { _trayIcon?.Dispose(); } catch { }
        };

        ApplyLanguage();
        InitializeProfile();
        ShowPage("portal");
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        EnsureTrayIcon();
        if (_settings.AutoStartOnLaunch && !_autoStartTriggered)
        {
            _autoStartTriggered = true;
            _ = AutoStartOnLaunchAsync();
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_reallyExit && _settings.MinimizeToTray && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            Hide();
            Notify(T("notify.minimized_title"), T("notify.minimized_text"));
            return;
        }
        base.OnClosing(e);
    }

    private string T(string key, params object[] args) =>
        args.Length == 0 ? Localization.T(_settings.Language, key) : Localization.F(_settings.Language, key, args);

    private string VersionLabel() =>
        AppVersion.IsBeta ? T("top.version_beta", AppVersion.Number) : "v" + AppVersion.Informational;

    private string ProductDisplayName() => LauncherProduct.DisplayName;

    private void ApplyLanguage()
    {
        if (LanguagePanel.Children.Count == 0)
        {
            LanguagePanel.Children.Clear();
            _flagButtons.Clear();
            var assemblyName = typeof(MainWindow).Assembly.GetName().Name;
            foreach (var option in Localization.Languages)
            {
                using var stream = AssetLoader.Open(new Uri($"avares://{assemblyName}/Assets/flags/{option.Flag}.png"));
                var bitmap = new Bitmap(stream);
                var image = new Image
                {
                    Source = bitmap,
                    Width = 16,
                    Height = 11,
                    Stretch = Stretch.Fill,
                };
                var button = new Button { Content = image, Tag = option.Code };
                button.Classes.Add("flag");
                ToolTip.SetTip(button, option.NativeName);
                button.Click += OnLanguageFlagClick;
                LanguagePanel.Children.Add(button);
                _flagButtons[option.Code] = button;
            }
        }
        foreach (var option in Localization.Languages)
        {
            if (_flagButtons.TryGetValue(option.Code, out var button))
                SetClass(button, "active", string.Equals(option.Code, _settings.Language, StringComparison.OrdinalIgnoreCase));
        }

        ToolTip.SetTip(NavPortal, T("nav.portal"));
        ToolTip.SetTip(NavServices, T("nav.services"));
        NavBots.IsVisible = LauncherProduct.IsBotsPageRelevant;
        ToolTip.SetTip(NavBots, T("nav.bots"));
        ToolTip.SetTip(NavRcon, T("nav.rcon"));
        ToolTip.SetTip(NavDiagnostics, T("nav.diagnostics"));
        ToolTip.SetTip(NavLog, T("nav.log"));
        ToolTip.SetTip(NavSettings, T("nav.settings"));
        NavPortalText.Text = T("nav.portal_short");
        NavServicesText.Text = T("nav.services");
        NavBotsText.Text = T("nav.bots_short");
        NavRconText.Text = T("nav.rcon_short");
        NavDiagnosticsText.Text = T("nav.diag_short");
        NavLogText.Text = T("nav.log");
        NavSettingsText.Text = T("nav.settings");

        PresetLabel.Text = T("preset.label");
        PresetStartButton.Content = T("preset.start");
        PresetStopButton.Content = T("preset.stop");
        PresetEditButton.Content = T("preset.edit");
        ToolTip.SetTip(PresetStartButton, T("preset.tip_start"));
        ToolTip.SetTip(PresetStopButton, T("preset.tip_stop"));
        ToolTip.SetTip(PresetEditButton, T("preset.tip_edit"));

        BotsHeaderTitle.Text = T("bots.header_title");
        BotsHeaderText.Text = T("bots.header_text");
        BotsStartAllButton.Content = T("bots.start_all");
        BotsStopAllButton.Content = T("bots.stop_all");
        BotsRefreshButton.Content = T("bots.refresh");
        BotsInstallModButton.Content = T("bots.install_button");
        BotsCheckUpdatesButton.Content = T("bots.updates_button");
        ToolTip.SetTip(BotsStartAllButton, T("bots.start_all_tip"));
        ToolTip.SetTip(BotsStopAllButton, T("bots.stop_all_tip"));
        ToolTip.SetTip(BotsInstallModButton, T("bots.install_tip"));
        ToolTip.SetTip(BotsCheckUpdatesButton, T("bots.updates_tip"));

        DiagPortsTitle.Text = T("diag.ports_title");
        CopyReportButton.Content = T("diag.copy_report");
        SaveReportButton.Content = T("diag.save_report");
        RefreshDiagnosticsButton.Content = T("diag.refresh");
        SelfTestTitle.Text = T("selftest.title");
        SelfTestHint.Text = T("selftest.hint");
        SelfTestButton.Content = T("selftest.run");
        DiagNetworkTitle.Text = T("diag.network_title");
        FixNetworkButton.Content = T("diag.network_fix");
        ToolTip.SetTip(FixNetworkButton, T("diag.network_fix_tip"));
        CreateFirewallButton.Content = T("diag.firewall_create");
        ToolTip.SetTip(CreateFirewallButton, T("diag.firewall_tip"));
        RepairMysqlButton.Content = T("diag.repair_mysql");
        ToolTip.SetTip(RepairMysqlButton, T("diag.repair_mysql_tip"));
        DiagMysqlTitle.Text = T("diag.mysql_title");
        DiagMysqlLogTitle.Text = T("diag.mysql_log_title");

        ToolTip.SetTip(StartStandButton, T("tip.start_stand"));
        ToolTip.SetTip(StopStandButton, T("tip.stop_stand"));
        ToolTip.SetTip(StartServersButton, T("tip.start_servers"));
        ToolTip.SetTip(StopServersButton, T("tip.stop_servers"));
        ToolTip.SetTip(StopAllButton, T("tip.stop_all"));
        StartStandButton.Content = T("top.start_stand");
        StopStandButton.Content = T("top.stop_stand");
        StopServersButton.Content = T("top.stop_servers");
        StartAllPortalButton.Content = T("top.start_all_portal");
        ToolTip.SetTip(StartAllPortalButton, T("tip.start_all_portal"));
        StopAllButton.Content = T("top.stop_all");

        RconHeaderTitle.Text = T("rcon.title");
        RconHeaderText.Text = T("rcon.description");
        RconServerLabel.Text = T("rcon.server");
        RconPingButton.Content = T("rcon.test");
        RconConsoleTitle.Text = T("rcon.console_title");
        RconSendButton.Content = T("rcon.send");
        RconCommandBox.PlaceholderText = T("rcon.placeholder");
        RconStatusTitle.Text = T("rcon.status_title");
        RconAutoRefreshCheck.Content = T("rcon.auto_refresh");
        RconRefreshButton.Content = T("common.refresh");
        RconUpdatedText.Text = _lastRconSnapshotAt == DateTime.MinValue ? "" : T("rcon.status_updated", _lastRconSnapshotAt.ToString("HH:mm:ss"));
        RconNextMapButton.Content = T("rcon.next_map");
        RconRestartRoundButton.Content = T("rcon.restart_round");
        RconEndRoundButton.Content = T("rcon.end_round");
        RconPlayersTitle.Text = T("rcon.players_title");
        if (string.IsNullOrEmpty(RconStatusText.Text) || RconStatusText.Text == "—") RconStatusText.Text = T("rcon.status_idle");
        RconQuickTitle.Text = T("rcon.quick_title");
        RconSayBox.PlaceholderText = T("rcon.say_placeholder");
        RconSayButton.Content = T("rcon.say_button");
        RconPlayerLabel.Text = T("rcon.player_label");
        RconPlayerBox.PlaceholderText = T("rcon.player_placeholder");
        RconKickButton.Content = T("rcon.kick_button");
        RconBanButton.Content = T("rcon.ban_button");
        RconKillButton.Content = T("rcon.kill_button");
        RconQuickNextButton.Content = T("rcon.quick_next");
        RconQuickMapLoadButton.Content = T("rcon.quick_map_load");
        RconQuickMapSaveButton.Content = T("rcon.quick_map_save");
        RconPasswordLabel.Text = T("rcon.password_label");
        RconNewPasswordBox.PlaceholderText = T("rcon.password_placeholder");
        RconChangePasswordButton.Content = T("rcon.password_button");
        RconQuickHint.Text = T("rcon.quick_hint");
        MapListTitle.Text = T("maplist.title");
        MapListMapLabel.Text = T("maplist.map_label");
        MapListModeLabel.Text = T("maplist.mode_label");
        MapListRoundsLabel.Text = T("maplist.rounds_label");
        MapListAddButton.Content = T("maplist.add");
        MapListUpButton.Content = T("maplist.up");
        MapListDownButton.Content = T("maplist.down");
        MapListDuplicateButton.Content = T("maplist.duplicate");
        MapListRemoveButton.Content = T("maplist.remove");
        MapListApplyNextButton.Content = T("maplist.apply_next");
        MapListApplyNowButton.Content = T("maplist.apply_now");
        MapListReloadButton.Content = T("maplist.reload");
        MapListSaveButton.Content = T("maplist.save");
        MapListHint.Text = T("maplist.hint");
        UpdateMapListSelectedRounds();
        if (_mapListEntries.Count > 0) RefreshMapListItems(MapListEntriesBox.SelectedIndex);

        LogSourceLabel.Text = T("log.source_label");
        LogRefreshButton.Content = T("log.refresh");
        LogLevelLabel.Text = T("log.level_label");
        LogExportButton.Content = T("log.export_button");
        _logLevelSyncing = true;
        try
        {
            LogLevelCombo.ItemsSource = new[] { T("log.level_all"), "INFO", "WARN", "ERROR" };
            LogLevelCombo.SelectedIndex = 0;
        }
        finally
        {
            _logLevelSyncing = false;
        }
        LogSearchBox.PlaceholderText = T("log.search_placeholder");
        LogCopyButton.Content = T("log.copy_button");
        LogOpenFileButton.Content = T("log.open_file_button");

        BehaviorTitle.Text = T("settings.behavior_title");
        AutoRestartCheck.Content = T("settings.auto_restart");
        AutoStartLaunchCheck.Content = T("settings.auto_start_launch");
        MinimizeTrayCheck.Content = T("settings.minimize_tray");
        BackupsTitle.Text = T("backup.title");
        BackupsDesc.Text = T("backup.desc");
        BackupsRefreshButton.Content = T("backup.refresh");
        BackupsEmptyText.Text = T("backup.empty");
        ClientsTitle.Text = T("clients.title");
        ClientsDesc.Text = T("clients.desc");
        ClientsVersionsTitle.Text = T("clients.versions_title");
        ClientsVersionsNote.Text = T("clients.versions_note");
        ClientBrowseButton.Content = T("clients.browse");
        ClientCheckButton.Content = T("clients.check");
        ClientCopyButton.Content = T("clients.copy_button");
        ClientRemoteButton.Content = T("clients.remote_button");
        ClientDirBox.PlaceholderText = T("clients.dir_placeholder");
        SettingsTransferTitle.Text = T("transfer.title");
        SettingsTransferDesc.Text = T("transfer.desc");
        SettingsExportButton.Content = T("transfer.export_button");
        SettingsImportButton.Content = T("transfer.import_button");
        SettingsTransferResult.Text = "";
        UpdateTrayTexts();

        PortalHeading.Text = T("portal.heading");
        PortalDescription.Text = T("portal.description");
        OpenWindowButton.Content = T("portal.open_window");
        OpenBrowserButton.Content = T("portal.open_browser");
        UnderHoodTitle.Text = T("portal.under_hood_title");
        UnderHoodText.Text = T("portal.under_hood_text");
        NextStepsTitle.Text = T("portal.next_steps_title");
        NextStepsText.Text = T("portal.next_steps_text");

        ServicesHeaderTitle.Text = T("services.header_title");
        ServicesHeaderText.Text = T("services.header_text");

        BuildFolderTitle.Text = T("settings.build_folder_title");
        BuildFolderDesc.Text = T("settings.build_folder_desc");
        RootBox.PlaceholderText = T("settings.root_placeholder");
        RootBrowseButton.Content = T("settings.browse");
        ProfileSelectLabel.Text = T("settings.profile_label");
        HostIpBox.PlaceholderText = T("settings.host_placeholder");
        DnsDomainBox.PlaceholderText = T("settings.dns_domain_placeholder");
        DnsIpBox.PlaceholderText = T("settings.dns_ip_placeholder");
        AutoFixCheck.Content = T("settings.autofix");
        SaveSettingsButton.Content = T("settings.save_button");
        CheckConfigsButton.Content = T("settings.check_button");
        ResetStandTitle.Text = T("reset.title");
        ResetStandDesc.Text = T("reset.desc");
        ResetStandButton.Content = T("reset.button");
        ResultTitle.Text = T("settings.result_title");
        AboutTitle.Text = T("settings.about_title");
        VersionPillText.Text = VersionLabel();
        ToolTip.SetTip(VersionPill, LauncherProduct.DisplayName + " " + AppVersion.Informational);
        AboutText.Text = LauncherProduct.DisplayName + " " + AppVersion.Informational;
        Title = LauncherProduct.DisplayName + " — " + VersionLabel();
        if (string.IsNullOrEmpty(SettingsResultText.Text) ||
            SettingsResultText.Text == "—" ||
            SettingsResultText.Text == T("settings.result_initial"))
            SettingsResultText.Text = T("settings.result_initial");
        RebuildLogSources();
        RebuildRconServers();
        RefreshLogView();
        RefreshBackups();
    }

    private void UpdateTrayTexts()
    {
        if (_trayShowItem is not null) _trayShowItem.Header = T("tray.show");
        if (_trayStartItem is not null) _trayStartItem.Header = T("tray.start_all_portal");
        if (_trayStopItem is not null) _trayStopItem.Header = T("tray.stop_all");
        if (_trayExitItem is not null) _trayExitItem.Header = T("tray.exit");
        if (_trayIcon is not null) _trayIcon.ToolTipText = T("tray.tooltip");
    }

    private void EnsureTrayIcon()
    {
        if (_trayCreated) return;
        try
        {
            var iconUri = new Uri($"avares://{typeof(MainWindow).Assembly.GetName().Name}/Assets/app.ico");
            using var stream = AssetLoader.Open(iconUri);
            var menu = new NativeMenu();
            _trayShowItem = new NativeMenuItem(T("tray.show"));
            _trayShowItem.Click += (_, _) => ShowFromTray();
            _trayStartItem = new NativeMenuItem(T("tray.start_all_portal"));
            _trayStartItem.Click += (_, _) => Dispatcher.UIThread.Post(() => _ = StartAllAndOpenPortalAsync());
            _trayStopItem = new NativeMenuItem(T("tray.stop_all"));
            _trayStopItem.Click += (_, _) => Dispatcher.UIThread.Post(() => _ = StopAllFromTrayAsync());
            _trayExitItem = new NativeMenuItem(T("tray.exit"));
            _trayExitItem.Click += (_, _) => Dispatcher.UIThread.Post(() => { _reallyExit = true; Close(); });
            menu.Items.Add(_trayShowItem);
            menu.Items.Add(_trayStartItem);
            menu.Items.Add(_trayStopItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(_trayExitItem);

            _trayIcon = new TrayIcon
            {
                Icon = new WindowIcon(stream),
                ToolTipText = T("tray.tooltip"),
                Menu = menu,
                IsVisible = true,
            };
            _trayIcon.Clicked += (_, _) => Dispatcher.UIThread.Post(ShowFromTray);
            var icons = TrayIcon.GetIcons(Application.Current!) ?? new TrayIcons();
            icons.Add(_trayIcon);
            TrayIcon.SetIcons(Application.Current!, icons);
            _trayCreated = true;
        }
        catch
        {
            _trayCreated = false;
        }
    }

    private void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void Notify(string title, string text, bool warning = false)
    {
        try { new ToastWindow(title, text, warning).Show(); } catch { }
    }

    private void NotifyOperationResult(string successTitleKey, OperationResult result)
    {
        Notify(result.Ok ? T(successTitleKey) : T("notify.op_failed_title"), result.Message, !result.Ok);
    }

    private void OnLanguageFlagClick(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (sender is not Button button || button.Tag is not string rawCode) return;
        var code = Localization.Normalize(rawCode);
        if (string.Equals(code, _settings.Language, StringComparison.OrdinalIgnoreCase)) return;
        _settings.Language = code;
        SettingsStore.Save(_settings);
        ApplyLanguage();
        InitializeProfile();
        ShowPage(_currentPage);
    }

    private void OnManagerLog(string line) => Dispatcher.UIThread.Post(() => AppendLog(line));
    private void OnManagerStatusesChanged() => Dispatcher.UIThread.Post(ApplyStatuses);
    private void OnManagerServiceCrashed(string id, int code) =>
        Dispatcher.UIThread.Post(() => { _ = HandleUnexpectedExitAsync(id, code); });

    private void OnManagerMaseRecovered(string label) =>
        Dispatcher.UIThread.Post(() => Notify(T("notify.mase_recovered_title"), T("notify.mase_recovered_text", label)));

    private string BackendStatusText(string id, bool ok)
    {
        var def = _profile?.Services.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
        if (def is not null && ServerLogs.IsMaseGame(def))
            return T(ok ? "services.mase_ok" : "services.mase_not_registered");
        return T(ok ? "services.blaze_ok" : "services.blaze_not_logged");
    }

    private void InitializeProfile()
    {
        if (_manager is not null)
        {
            _manager.LogAdded -= OnManagerLog;
            _manager.StatusesChanged -= OnManagerStatusesChanged;
            _manager.ServiceCrashed -= OnManagerServiceCrashed;
            _manager.MaseRecovered -= OnManagerMaseRecovered;
        }
        _manager = null;
        _profile = null;
        _cards.Clear();
        _prevStates.Clear();
        _restarting.Clear();
        _manualStopVersions.Clear();
        _lastCrashHandled.Clear();
        ServicesPanel.Children.Clear();
        _lastReport = null;
        DiagBadge.IsVisible = false;
        DiagnosticsPortsPanel.Children.Clear();
        DiagPortsSummary.Text = "…";
        DiagNetworkIp.Text = "…";
        DiagNetworkConfig.Text = "…";
        DiagNetworkPath.Text = "…";
        DiagFirewallStatus.Text = "…";
        DiagMysqlPortStatus.Text = "…";
        DiagMysqlLoginStatus.Text = "…";
        DiagMysqlLogPath.Text = "";
        DiagMysqlLogText.Text = "";
        CopyReportButton.IsEnabled = false;
        SaveReportButton.IsEnabled = false;
        SelfTestButton.IsEnabled = false;
        SelfTestResultBorder.IsVisible = false;
        SelfTestStatus.Text = "";
        FixNetworkButton.IsEnabled = false;
        CreateFirewallButton.IsEnabled = false;
        RepairMysqlButton.IsEnabled = false;

        if (string.IsNullOrWhiteSpace(_settings.RootPath) || !Directory.Exists(_settings.RootPath))
        {
            ProfilePill.Text = T("top.profile_not_found");
            SvcCountPill.Text = T("top.services_count", 0, 0);
            PortalStatusText.Text = T("top.portal_not_found");
            StartStandButton.IsEnabled = false;
            StopStandButton.IsEnabled = false;
            StartServersButton.IsEnabled = false;
            StopServersButton.IsEnabled = false;
            StopAllButton.IsEnabled = false;
            StartAllPortalButton.IsEnabled = false;
            RefreshDiagnosticsButton.IsEnabled = false;
            AppendLog(T("log.folder_not_found"));
            DnsDomainBox.IsVisible = false;
            DnsIpBox.IsVisible = false;
            RebuildLogSources();
            RebuildRconServers();
            RefreshBackups();
            RefreshPresetBar();
            return;
        }

        _profile = ProfileCatalog.Detect(_settings.RootPath, _settings);
        if (_profile is null)
        {
            ProfilePill.Text = T("top.profile_unknown");
            SvcCountPill.Text = T("top.services_count", 0, 0);
            PortalStatusText.Text = T("log.profile_not_recognized", _settings.RootPath);
            StartStandButton.IsEnabled = false;
            StopStandButton.IsEnabled = false;
            StartServersButton.IsEnabled = false;
            StopServersButton.IsEnabled = false;
            StopAllButton.IsEnabled = false;
            StartAllPortalButton.IsEnabled = false;
            RefreshDiagnosticsButton.IsEnabled = false;
            AppendLog(T("log.profile_not_recognized", _settings.RootPath));
            DnsDomainBox.IsVisible = false;
            DnsIpBox.IsVisible = false;
            RebuildLogSources();
            RebuildRconServers();
            RefreshBackups();
            RefreshPresetBar();
            return;
        }

        if (LaunchPresetService.EnsureDefaults(_profile, _settings, _settings.Language)) SettingsStore.Save(_settings);
        var is2025 = _profile.Id == "2025";
        DnsDomainBox.IsVisible = is2025;
        DnsIpBox.IsVisible = is2025;
        ToolTip.SetTip(FixNetworkButton, T(is2025 ? "diag.network_fix_tip_2025" : "diag.network_fix_tip"));
        _manager = new ServiceManager(_profile, _settings);
        _manager.LogAdded += OnManagerLog;
        _manager.StatusesChanged += OnManagerStatusesChanged;
        _manager.ServiceCrashed += OnManagerServiceCrashed;
        _manager.MaseRecovered += OnManagerMaseRecovered;

        BuildServiceCards();
        ProfilePill.Text = T("top.profile", _profile.Id);
        StartStandButton.IsEnabled = true;
        StopStandButton.IsEnabled = true;
        StartServersButton.IsEnabled = true;
        StopServersButton.IsEnabled = true;
        StopAllButton.IsEnabled = true;
        StartAllPortalButton.IsEnabled = true;
        RefreshDiagnosticsButton.IsEnabled = true;
        SelfTestButton.IsEnabled = true;
        RepairMysqlButton.IsEnabled = true;
        AppendLog(T("log.profile", _profile.Title));
        AppendLog(T("log.build_folder", _profile.Root));
        AppendLog(T("log.services_in_profile", _profile.Services.Count));
        RebuildLogSources();
        RebuildRconServers();
        RefreshBackups();
        LoadClientDirForSelection();
        ApplyStatuses();
        RefreshPresetBar();
        RebuildBotsPanel();
        _ = RefreshStatusesAsync();
        _ = RefreshDiagnosticsAsync();
        if (!_settings.AutoSelfTestDone)
        {
            _settings.AutoSelfTestDone = true;
            SettingsStore.Save(_settings);
            _ = RunAutoSelfTestAsync();
        }
    }

    private void AppendLog(string line)
    {
        var masked = LogMasker.MaskInline(line);
        _logLines.Add(masked);
        if (_logLines.Count > 500) _logLines.RemoveRange(0, _logLines.Count - 500);
        try
        {
            var now = DateTime.Now;
            var lineWithDate = prefixTimestampDate(masked, now);
            AppendLogFileRotated(lineWithDate);
        }
        catch { }
        if (_logSource == "launcher") RefreshLogView();
    }

    private const long MaxLogFileBytes = 1_500_000;

    private static void AppendLogFileRotated(string line)
    {
        try
        {
            var path = AppPaths.LogFile;
            var info = new FileInfo(path);
            if (info.Exists && info.Length > MaxLogFileBytes)
            {
                var old = Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + ".old" + Path.GetExtension(path));
                try { File.Copy(path, old, true); } catch { }
                try { File.WriteAllText(path, "", new System.Text.UTF8Encoding(false)); } catch { }
            }
            System.IO.File.AppendAllText(path, line + Environment.NewLine, new System.Text.UTF8Encoding(false));
        }
        catch { }
    }

    private static string prefixTimestampDate(string line, DateTime now)
    {
        // Manager lines already start with "HH:mm:ss  " (from ServiceManager.AddLog); keep the time as-is.
        if (line.Length >= 8 && line[2] == ':' && line[5] == ':')
            return now.ToString("yyyy-MM-dd ") + line;
        // UI-side lines have no timestamp; add "HH:mm:ss".
        return now.ToString("yyyy-MM-dd ") + now.ToString("HH:mm:ss") + "  " + line;
    }

    private void BuildServiceCards()
    {
        ServicesPanel.Children.Clear();
        _cards.Clear();
        if (_profile is null) return;

        foreach (var def in _profile.Services)
        {
            var card = new Border
            {
                Background = Brush.Parse("#10141d"),
                BorderBrush = Brush.Parse("#1b2331"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 10),
            };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("42,*,Auto"), ColumnSpacing = 12 };

            var badge = new Border
            {
                Width = 38,
                Height = 34,
                CornerRadius = new CornerRadius(9),
                Background = Brush.Parse(def.BadgeColor),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = string.IsNullOrEmpty(def.Badge) ? def.Id.ToUpperInvariant() : def.Badge,
                    FontSize = 10.5,
                    FontWeight = FontWeight.Bold,
                    Foreground = Brush.Parse("#0a0f17"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            Grid.SetColumn(badge, 0);
            grid.Children.Add(badge);

            var mid = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            mid.Children.Add(new TextBlock { Text = def.Label, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Brush.Parse("#e7ebf2") });
            mid.Children.Add(new TextBlock { Text = def.Description, FontSize = 11.5, Foreground = Brush.Parse("#7f8da3"), TextWrapping = TextWrapping.Wrap });
            if (def.Ports.Length > 0)
                mid.Children.Add(new TextBlock { Text = T("services.ports", string.Join(", ", def.Ports)) + (def.AutoStart ? "" : T("services.manual_suffix")), FontFamily = new FontFamily("Consolas"), FontSize = 11.5, Foreground = Brush.Parse("#6e7c92") });
            else if (!def.AutoStart)
                mid.Children.Add(new TextBlock { Text = T("services.manual_only"), FontSize = 11.5, Foreground = Brush.Parse("#6e7c92") });
            Grid.SetColumn(mid, 1);
            grid.Children.Add(mid);

            var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            if (def.Selectable)
            {
                var selectBox = new CheckBox
                {
                    Content = T("services.checkbox"),
                    IsChecked = _settings.AutoStartIds?.Any(id => string.Equals(id, def.Id, StringComparison.OrdinalIgnoreCase)) == true,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                ToolTip.SetTip(selectBox, T("services.checkbox_tip"));
                var serverId = def.Id;
                selectBox.IsCheckedChanged += (_, _) => OnServerSelectionChanged(serverId, selectBox.IsChecked == true);
                right.Children.Add(selectBox);
            }
            var info = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
            var status = new TextBlock { Text = "…", FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = Brush.Parse("#98a5b5"), HorizontalAlignment = HorizontalAlignment.Right };
            var detail = new TextBlock { Text = "", FontSize = 11, Foreground = Brush.Parse("#6e7c92"), HorizontalAlignment = HorizontalAlignment.Right };
            info.Children.Add(status);
            info.Children.Add(detail);
            var button = new Button { Content = T("common.start"), MinWidth = 108, FontSize = 12, Tag = def.Id };
            button.Classes.Add("ghost");
            button.Click += OnServiceButtonClick;
            if (!string.IsNullOrEmpty(def.GameKey))
            {
                var settingsButton = new Button { Content = T("svc.settings"), MinWidth = 96, FontSize = 12, Tag = def.Id };
                settingsButton.Classes.Add("ghost");
                ToolTip.SetTip(settingsButton, T("svc.settings_tip"));
                settingsButton.Click += OnServerSettingsClick;
                right.Children.Add(settingsButton);
            }
            right.Children.Add(info);
            var restart = new Button { Content = T("common.restart"), MinWidth = 108, FontSize = 12, Tag = def.Id };
            restart.Classes.Add("ghost");
            ToolTip.SetTip(restart, T("services.restart_tip"));
            restart.Click += OnServiceRestartClick;
            right.Children.Add(restart);
            right.Children.Add(button);
            Grid.SetColumn(right, 2);
            grid.Children.Add(right);

            card.Child = grid;
            ServicesPanel.Children.Add(card);
            _cards[def.Id] = new CardUi { Status = status, Detail = detail, Action = button, Restart = restart };
        }
    }

    // ── Вкладка «Серверы с ботами» ─────────────────────────────────────────
    private static readonly string[] BotGameKeys = { "bc2", "bf3", "bf4", "bfh" };

    private List<ServiceDefinition> BotServices() =>
        _profile?.Services
            .Where(s => BotGameKeys.Contains(s.GameKey) && s.Id.EndsWith("-bots", StringComparison.OrdinalIgnoreCase))
            .OrderBy(s => s.Order)
            .ToList() ?? new List<ServiceDefinition>();

    private string BotModState(ServiceDefinition def)
    {
        var root = _profile?.Root ?? "";
        if (string.IsNullOrEmpty(root)) return "unknown";
        if (def.BotMod is not null)
            return BotModCatalog.IsInstalled(root, def.BotMod) ? "installed" : "not-installed";
        // Манифестов модов в Bots нет — старая проверка по известным файлам:
        // BFH — Thugbot, BF3 — AltBotMod, BF4 — BotMod, BC2 — Phoenix.
        var serverDir = Path.GetDirectoryName(def.Executable) ?? "";
        switch (def.GameKey)
        {
            case "bfh":
                return File.Exists(Path.Combine(serverDir, "ThugbotCore.dll")) ? "installed" : "not-installed";
            case "bf4":
                return Directory.Exists(Path.Combine(serverDir, "BotMod")) || Directory.Exists(Path.Combine(root, "BotMod"))
                    ? "installed" : "not-installed";
            case "bf3":
                return Directory.Exists(Path.Combine(serverDir, "BotMod")) || Directory.Exists(Path.Combine(root, "BotMod"))
                    ? "installed" : "not-installed";
            case "bc2":
                return File.Exists(Path.Combine(root, "Bots", "Project-Phoenix-BC2-3.1.1", "bin", "PhoenixAttach.exe")) ? "installed" : "not-installed";
            default:
                return "unknown";
        }
    }

    private string BotModShort(ServiceDefinition def) => def.GameKey switch
    {
        "bfh" => "ThugbotCore.dll",
        "bf4" => "BotMod",
        "bf3" => "AltBotMod (BotMod)",
        "bc2" => "Phoenix (PhoenixAttach.exe)",
        _ => "",
    };

    private void RebuildBotsPanel()
    {
        BotsPanel.Children.Clear();
        _botsCards.Clear();
        _botsModTag.Clear();
        var services = BotServices();
        if (services.Count == 0)
        {
            BotsPanel.Children.Add(new TextBlock { Text = T("bots.empty"), Foreground = Brush.Parse("#7f8da3"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap });
            UpdateBotsSummary();
            return;
        }

        foreach (var def in services)
        {
            var card = new Border
            {
                Background = Brush.Parse("#10141d"),
                BorderBrush = Brush.Parse("#1b2331"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 10),
            };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("42,*,Auto"), ColumnSpacing = 12 };

            var badge = new Border
            {
                Width = 38,
                Height = 34,
                CornerRadius = new CornerRadius(9),
                Background = Brush.Parse(def.BadgeColor),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = def.Badge,
                    FontSize = 10.5,
                    FontWeight = FontWeight.Bold,
                    Foreground = Brush.Parse("#0a0f17"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            Grid.SetColumn(badge, 0);
            grid.Children.Add(badge);

            var mid = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            mid.Children.Add(new TextBlock { Text = def.Label, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Brush.Parse("#e7ebf2") });
            mid.Children.Add(new TextBlock { Text = def.Description, FontSize = 11.5, Foreground = Brush.Parse("#7f8da3"), TextWrapping = TextWrapping.Wrap });

            var modState = BotModState(def);
            var modTag = new Border
            {
                CornerRadius = new CornerRadius(999),
                Padding = new Thickness(8, 2),
                Margin = new Thickness(0, 4, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock { FontSize = 10.5, FontWeight = FontWeight.Bold, Text = T(modState == "installed" ? "bots.mod_installed" : "bots.mod_missing") },
            };
            SetModTagColor(modTag, modState);
            var modText = (TextBlock)((Border)modTag).Child!;
            var tagRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
            modTag.Margin = new Thickness(0);
            tagRow.Children.Add(modTag);
            Button? modFixButton = null;
            if (modState != "installed" && def.BotMod is not null && def.IsBotServer)
            {
                modFixButton = new Button { Content = T("bots.mod_fix_button"), FontSize = 11.5, Padding = new Thickness(10, 3), Tag = def.GameKey, VerticalAlignment = VerticalAlignment.Center };
                modFixButton.Classes.Add("ghost");
                ToolTip.SetTip(modFixButton, T("bots.mod_fix_tip"));
                var fixGame = def.GameKey;
                modFixButton.Click += async (_, _) =>
                {
                    if (_busy || _profile is null) return;
                    var current = _profile.Services.FirstOrDefault(s => s.IsBotServer && string.Equals(s.GameKey, fixGame, StringComparison.OrdinalIgnoreCase))?.BotMod;
                    if (current is not null) await ApplyBotModFromUiAsync(fixGame, current, force: true, confirm: true);
                };
                tagRow.Children.Add(modFixButton);
            }
            mid.Children.Add(tagRow);

            TextBlock? modLoadedText = null;
            if (_profile is not null && def.IsBotServer)
            {
                var gameMods = BotModCatalog.ModsFor(_profile.Root, def.GameKey);
                if (gameMods.Count > 0)
                {
                    var modRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                    modRow.Children.Add(new TextBlock { Text = T("bots.mod_label"), FontSize = 12, Foreground = Brush.Parse("#8f9db2"), VerticalAlignment = VerticalAlignment.Center });
                    var modCombo = new ComboBox { Width = 280, FontSize = 12, Tag = def.GameKey };
                    ToolTip.SetTip(modCombo, T("bots.mod_tip"));
                    _botsModComboSyncing = true;
                    modCombo.ItemsSource = gameMods;
                    modCombo.SelectedItem = gameMods.FirstOrDefault(m => string.Equals(m.Id, def.BotMod?.Id, StringComparison.OrdinalIgnoreCase)) ?? gameMods[0];
                    _botsModComboSyncing = false;
                    modCombo.SelectionChanged += OnBotModSelectionChanged;
                    modRow.Children.Add(modCombo);
                    var modFolderBtn = new Button { Content = T("bots.mod_files_button"), FontSize = 11.5, Padding = new Thickness(10, 3), Tag = def.GameKey, VerticalAlignment = VerticalAlignment.Center };
                    modFolderBtn.Classes.Add("ghost");
                    ToolTip.SetTip(modFolderBtn, T("bots.mod_files_tip"));
                    modFolderBtn.Click += OnOpenBotModFilesFolderClick;
                    modRow.Children.Add(modFolderBtn);
                    var settingsFolderBtn = new Button { Content = T("bots.mod_folder_button"), FontSize = 11.5, Padding = new Thickness(10, 3), Tag = def.GameKey, VerticalAlignment = VerticalAlignment.Center };
                    settingsFolderBtn.Classes.Add("ghost");
                    ToolTip.SetTip(settingsFolderBtn, T("bots.mod_folder_tip"));
                    settingsFolderBtn.Click += OnOpenBotModSettingsFolderClick;
                    modRow.Children.Add(settingsFolderBtn);
                    modLoadedText = new TextBlock { Text = "", FontSize = 11.5, Foreground = Brush.Parse("#8f9db2"), VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
                    modRow.Children.Add(modLoadedText);
                    mid.Children.Add(modRow);
                }
            }

            var portsInfo = def.Ports.Length > 0
                ? T("services.ports", string.Join(", ", def.Ports)) + (def.RconPort > 0 ? " · RCON " + def.RconHost + ":" + def.RconPort : "")
                : "";
            if (portsInfo.Length > 0)
                mid.Children.Add(new TextBlock { Text = portsInfo, FontFamily = new FontFamily("Consolas"), FontSize = 11.5, Foreground = Brush.Parse("#6e7c92") });
            Grid.SetColumn(mid, 1);
            grid.Children.Add(mid);

            var right = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            var status = new TextBlock { Text = "…", FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = Brush.Parse("#98a5b5"), HorizontalAlignment = HorizontalAlignment.Right };
            var detail = new TextBlock { Text = "", FontSize = 11, Foreground = Brush.Parse("#6e7c92"), HorizontalAlignment = HorizontalAlignment.Right };
            right.Children.Add(status);
            right.Children.Add(detail);

            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
            var botSelectBox = new CheckBox
            {
                Content = T("services.checkbox"),
                IsChecked = _settings.AutoStartIds?.Any(id => string.Equals(id, def.Id, StringComparison.OrdinalIgnoreCase)) == true,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 12,
            };
            ToolTip.SetTip(botSelectBox, T("bots.autostart_tip"));
            var botId = def.Id;
            botSelectBox.IsCheckedChanged += (_, _) => OnServerSelectionChanged(botId, botSelectBox.IsChecked == true);
            row.Children.Add(botSelectBox);
            Button? settingsButton = null;
            if (!string.IsNullOrEmpty(def.GameKey))
            {
                settingsButton = new Button { Content = T("svc.settings"), MinWidth = 96, FontSize = 12, Tag = def.Id };
                settingsButton.Classes.Add("ghost");
                ToolTip.SetTip(settingsButton, T("svc.settings_tip"));
                settingsButton.Click += OnServerSettingsClick;
                row.Children.Add(settingsButton);
            }
            var action = new Button { Content = T("common.start"), MinWidth = 108, FontSize = 12, Tag = def.Id };
            action.Classes.Add("ghost");
            action.Click += OnBotsServiceButtonClick;
            row.Children.Add(action);
            var restart = new Button { Content = T("common.restart"), MinWidth = 108, FontSize = 12, Tag = def.Id };
            restart.Classes.Add("ghost");
            ToolTip.SetTip(restart, T("services.restart_tip"));
            restart.Click += OnBotsRestartClick;
            row.Children.Add(restart);
            right.Children.Add(row);
            Grid.SetColumn(right, 2);
            grid.Children.Add(right);

            card.Child = grid;
            BotsPanel.Children.Add(card);
            _botsCards[def.Id] = new BotCardUi
            {
                ModTag = modTag,
                ModText = modText,
                Status = status,
                Detail = detail,
                Action = action,
                Settings = row.Children.OfType<Button>().FirstOrDefault(b => ReferenceEquals(b, settingsButton)),
                Restart = restart,
                ModLoaded = modLoadedText,
                ModFix = modFixButton,
            };
            _botsModTag[def.Id] = modState;
        }
        UpdateBotsSummary();
        ApplyBotsStatuses();
    }

    private static void SetModTagColor(Border tag, string state)
    {
        var foreground = state == "installed" ? "#35d6a4" : state == "not-installed" ? "#e3b25e" : "#9aa7b8";
        var background = state == "installed" ? "#35d6a4" : state == "not-installed" ? "#e3b25e" : "#9aa7b8";
        switch (state)
        {
            case "installed":
                tag.Background = Brush.Parse("#1e3a30");
                tag.BorderBrush = Brush.Parse("#2e6b55");
                break;
            case "not-installed":
                tag.Background = Brush.Parse("#3a3020");
                tag.BorderBrush = Brush.Parse("#6b582e");
                break;
            default:
                tag.Background = Brush.Parse("#20242e");
                tag.BorderBrush = Brush.Parse("#3a4252");
                break;
        }
        if (tag.Child is TextBlock tb) tb.Foreground = Brush.Parse(foreground);
    }

    private void UpdateBotsSummary()
    {
        var services = BotServices();
        var running = services.Count(s => _manager?.StatusSnapshot.FirstOrDefault(st => st.Id == s.Id)?.State == ServiceState.Running);
        var missingMod = services.Count(s => BotModState(s) == "not-installed");
        SvcCountPill.Text = T("top.services_count", running, services.Count);
        // Пилюля про ботов в шапку не добавляем — SvcCountPill уже общий. Можно просто оставить.
    }

    private void ApplyBotsStatuses()
    {
        var manager = _manager;
        if (manager is null) return;
        var statuses = manager.StatusSnapshot;
        var byId = statuses.ToDictionary(s => s.Id);
        foreach (var pair in _botsCards)
        {
            if (!byId.TryGetValue(pair.Key, out var st)) continue;
            var ui = pair.Value;
            ui.Status.Text = StateText(st.State);
            ui.Status.Foreground = Brush.Parse(StateColor(st.State));
            var detailParts = new List<string>();
            if (st.State is not (ServiceState.Stopped or ServiceState.Missing)) detailParts.Add(st.Detail);
            var blaze = st.BlazeOk is bool blazeOk && st.State == ServiceState.Running
                ? BackendStatusText(pair.Key, blazeOk)
                : "";
            if (blaze.Length > 0) detailParts.Add(blaze);
            if (st.Pid is int pid) detailParts.Add("PID " + pid);
            ui.Detail.Text = string.Join(" · ", detailParts);
            ui.Restart.IsEnabled = !_busy && st.State is ServiceState.Running or ServiceState.Starting;
            if (ui.ModFix is not null) ui.ModFix.IsEnabled = !_busy;
            if (ui.ModLoaded is not null)
            {
                var def = _profile?.Services.FirstOrDefault(s => s.Id == pair.Key);
                var root = _profile?.Root ?? "";
                var showLoad = st.State == ServiceState.Running && def?.BotMod is not null && def.BotMod.Kind == "loader" && root.Length > 0;
                var loadState = showLoad ? BotModCatalog.CheckLoaded(root, def!, st.Pid) : "";
                ui.ModLoaded.IsVisible = loadState.Length > 0;
                ui.ModLoaded.Text = loadState == "loaded" ? T("bots.mod_loaded") : (loadState.Length > 0 ? T("bots.mod_not_loaded") : "");
                ui.ModLoaded.Foreground = Brush.Parse(loadState == "loaded" ? "#35d6a4" : "#e3b25e");
            }

            switch (st.State)
            {
                case ServiceState.Running:
                case ServiceState.Starting:
                case ServiceState.Stopping:
                    ui.Action.Content = T("common.stop");
                    ui.Action.IsEnabled = !_busy;
                    break;
                case ServiceState.Missing:
                    ui.Action.Content = T("common.no_file");
                    ui.Action.IsEnabled = false;
                    break;
                default:
                    ui.Action.Content = T("common.start");
                    ui.Action.IsEnabled = !_busy;
                    break;
            }
        }
        BotsStartAllButton.IsEnabled = !_busy && servicesCount() > 0;
        BotsStopAllButton.IsEnabled = !_busy && servicesCount() > 0;
    }

    private int servicesCount() => BotServices().Count;

    private async void OnBotsServiceButtonClick(object? sender, RoutedEventArgs e)
    {
        if (_manager is null || _busy) return;
        if (sender is not Button button || button.Tag is not string id) return;
        var status = _manager.StatusSnapshot.FirstOrDefault(s => s.Id == id);
        var stop = status is not null && status.State is ServiceState.Running or ServiceState.Starting;
        if (stop)
        {
            var def = _profile?.Services.FirstOrDefault(s => s.Id == id);
            if (def is not null && def.Selectable) NoteManualStop(id);
            else NoteManualStopForSelectable();
        }
        var replace = false;
        if (!stop && ServiceManager.IsSameGameConflict(status))
        {
            if (!await ConfirmConflictSwitchAsync(status)) return;
            replace = true;
        }
        SetBusy(true);
        try
        {
            var result = stop ? await _manager.StopAsync(id)
                : replace ? await _manager.StartReplacingAsync(id)
                : await _manager.StartAsync(id);
            AppendLog(result.Message);
            NotifyOperationResult(stop ? "notify.op_server_stopped" : "notify.op_server_started", result);
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private ServiceDefinition? RunningServiceForGame(string game) =>
        _profile?.Services.FirstOrDefault(s =>
            string.Equals(s.GameKey, game, StringComparison.OrdinalIgnoreCase) &&
            (_manager?.StatusSnapshot.FirstOrDefault(st => st.Id == s.Id)?.State is ServiceState.Running or ServiceState.Starting));

    private async Task<bool> ApplyBotModFromUiAsync(string game, BotModInfo mod, bool force = false, bool confirm = true)
    {
        if (_manager is null || _profile is null || _busy) return false;
        var root = _profile.Root;
        var def = _profile.Services.FirstOrDefault(s => s.IsBotServer && string.Equals(s.GameKey, game, StringComparison.OrdinalIgnoreCase));
        if (def is null) return false;
        if (!force && string.Equals(mod.Id, def.BotMod?.Id ?? "", StringComparison.OrdinalIgnoreCase)) return false;

        var running = RunningServiceForGame(game);
        if (running is not null)
        {
            Notify(T("bots.mod_stop_title"), T("bots.mod_stop_text", running.Label), true);
            return false;
        }
        if (confirm)
        {
            var ok = await ConfirmAsync(T("bots.mod_confirm_title"), T("bots.mod_confirm_text", mod.Display, def.Label), T("bots.mod_apply"));
            if (!ok) return false;
        }

        SetBusy(true);
        BotModApplyResult res;
        try
        {
            var prev = def.BotMod;
            res = await Task.Run(() => BotModCatalog.Apply(root, game, mod, _settings.Language, def.Label, prev));
        }
        catch (Exception ex)
        {
            res = new BotModApplyResult { Ok = false, Message = T("bots.mod_apply_failed", mod.Display, ex.Message) };
        }
        finally
        {
            SetBusy(false);
        }
        AppendLog(res.Message);
        if (!res.Ok)
        {
            Notify(T("bots.mod_failed_title"), res.Message, true);
            return false;
        }
        _settings.BotMods ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _settings.BotMods[game] = mod.Id;
        SettingsStore.Save(_settings);
        InitializeProfile();
        ShowPage(_currentPage);
        Notify(T("bots.mod_applied_title"), T("bots.mod_applied_text", mod.Display, def.Label));
        return true;
    }

    private async void OnBotModSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_botsModComboSyncing || _busy || _profile is null) return;
        if (sender is not ComboBox combo || combo.Tag is not string game) return;
        if (combo.SelectedItem is not BotModInfo mod) return;
        var root = _profile.Root;
        var def = _profile.Services.FirstOrDefault(s => s.IsBotServer && string.Equals(s.GameKey, game, StringComparison.OrdinalIgnoreCase));
        if (def is null) return;
        var activeId = def.BotMod?.Id ?? "";
        if (string.Equals(mod.Id, activeId, StringComparison.OrdinalIgnoreCase)) return;

        var applied = await ApplyBotModFromUiAsync(game, mod);
        if (!applied)
        {
            _botsModComboSyncing = true;
            combo.SelectedItem = BotModCatalog.ModsFor(root, game).FirstOrDefault(m => string.Equals(m.Id, activeId, StringComparison.OrdinalIgnoreCase));
            _botsModComboSyncing = false;
        }
    }

    private void OnOpenBotModFilesFolderClick(object? sender, RoutedEventArgs e)
    {
        if (_profile is null) return;
        if (sender is not Button button || button.Tag is not string game) return;
        var def = _profile.Services.FirstOrDefault(s => s.IsBotServer && string.Equals(s.GameKey, game, StringComparison.OrdinalIgnoreCase));
        var dir = BotModCatalog.ModFilesDir(def?.BotMod);
        if (dir.Length == 0)
        {
            Notify(T("bots.mod_files_button"), T("bots.mod_files_missing"), true);
            return;
        }
        OpenFolder(dir);
    }

    private void OnOpenBotModSettingsFolderClick(object? sender, RoutedEventArgs e)
    {
        if (_profile is null) return;
        if (sender is not Button button || button.Tag is not string game) return;
        var def = _profile.Services.FirstOrDefault(s => s.IsBotServer && string.Equals(s.GameKey, game, StringComparison.OrdinalIgnoreCase));
        var dir = BotModCatalog.ConfigDir(_profile.Root, def);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
        {
            Notify(T("bots.mod_folder_button"), T("bots.mod_folder_missing"), true);
            return;
        }
        OpenFolder(dir);
    }

    private void OpenFolder(string dir)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = "explorer.exe", Arguments = "\"" + dir + "\"", UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
    }

    private async void OnBotsStartAllClick(object? sender, RoutedEventArgs e) => await BotsStartAllAsync();

    private async Task BotsStartAllAsync()
    {
        if (_manager is null || _busy) return;
        SetBusy(true);
        AppendLog(T("log.header.start_bots"));
        try
        {
            int started = 0, failed = 0;
            foreach (var def in BotServices())
            {
                var result = await _manager.StartAsync(def.Id);
                if (result.Ok) started++; else { failed++; AppendLog(result.Message); }
            }
            var message = failed == 0
                ? T("bots.start_all_ok", started)
                : T("bots.start_all_partial", started, failed);
            AppendLog(message);
            Notify(failed == 0 ? T("notify.op_bots_started") : T("notify.op_failed_title"), message, failed != 0);
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnBotsStopAllClick(object? sender, RoutedEventArgs e)
    {
        if (_manager is null || _busy) return;
        NoteManualStopForSelectable();
        SetBusy(true);
        AppendLog(T("log.header.stop_bots"));
        try
        {
            int stopped = 0;
            foreach (var def in BotServices())
            {
                var result = await _manager.StopAsync(def.Id);
                if (result.Ok) stopped++;
            }
            var message = T("bots.stop_all_ok", stopped);
            AppendLog(message);
            Notify(T("notify.op_bots_stopped"), message);
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnBotsRefreshClick(object? sender, RoutedEventArgs e)
    {
        if (_manager is null || _busy) return;
        await RefreshStatusesAsync();
        RebuildBotsPanel();
    }

    private sealed class BotInstallOutcome
    {
        public BotModInstallResult Result = null!;
        public bool Activate;
    }

    private sealed class BotUpdateRow
    {
        public ServiceDefinition Def = null!;
        public BotModInfo Mod = null!;
        public string Text = "";
    }

    private async void OnInstallBotModClick(object? sender, RoutedEventArgs e)
    {
        if (_profile is null || _busy) return;
        var root = _profile.Root;
        var dialog = new Window
        {
            Title = T("bots.install_title"),
            Width = 680,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Background = Brush.Parse("#0c0e13"),
        };
        var panel = new StackPanel { Margin = new Thickness(18), Spacing = 10 };
        panel.Children.Add(new TextBlock
        {
            Text = T("bots.install_title"),
            FontSize = 17,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#e7ebf2"),
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(new TextBlock
        {
            Text = T("bots.install_intro"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush.Parse("#b7c3d6"),
            FontSize = 13,
        });
        panel.Children.Add(new TextBlock
        {
            Text = T("bots.install_path_label"),
            Foreground = Brush.Parse("#c3cede"),
            FontSize = 12.5,
        });

        var pathGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 8 };
        var pathBox = new TextBox { PlaceholderText = T("bots.install_placeholder") };
        Grid.SetColumn(pathBox, 0);
        var zipBtn = new Button { Content = T("bots.install_zip_button"), MinWidth = 84 };
        zipBtn.Classes.Add("ghost");
        Grid.SetColumn(zipBtn, 1);
        var folderBtn = new Button { Content = T("bots.install_folder_button"), MinWidth = 96 };
        folderBtn.Classes.Add("ghost");
        Grid.SetColumn(folderBtn, 2);
        pathGrid.Children.Add(pathBox);
        pathGrid.Children.Add(zipBtn);
        pathGrid.Children.Add(folderBtn);
        panel.Children.Add(pathGrid);

        zipBtn.Click += async (_, _) =>
        {
            try
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = T("bots.install_zip_title"),
                    AllowMultiple = false,
                    FileTypeFilter = new[] { new FilePickerFileType("ZIP") { Patterns = new[] { "*.zip" } } },
                });
                var local = files.FirstOrDefault()?.TryGetLocalPath();
                if (!string.IsNullOrEmpty(local)) pathBox.Text = local;
            }
            catch { }
        };
        folderBtn.Click += async (_, _) =>
        {
            try
            {
                var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                {
                    Title = T("bots.install_folder_title"),
                    AllowMultiple = false,
                });
                var local = folders.FirstOrDefault()?.TryGetLocalPath();
                if (!string.IsNullOrEmpty(local)) pathBox.Text = local;
            }
            catch { }
        };

        panel.Children.Add(new TextBlock { Text = T("bots.install_game_label"), Foreground = Brush.Parse("#c3cede"), FontSize = 12.5 });
        var gameCombo = new ComboBox
        {
            ItemsSource = new[] { T("bots.install_game_auto"), "BC2", "BF3", "BF4", "BFH" },
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        panel.Children.Add(gameCombo);

        var namePanel = new StackPanel { Spacing = 4 };
        namePanel.Children.Add(new TextBlock { Text = T("bots.install_name_label"), Foreground = Brush.Parse("#c3cede"), FontSize = 12.5 });
        var nameBox = new TextBox { PlaceholderText = T("bots.install_auto_ph") };
        namePanel.Children.Add(nameBox);
        var verPanel = new StackPanel { Spacing = 4 };
        verPanel.Children.Add(new TextBlock { Text = T("bots.install_version_label"), Foreground = Brush.Parse("#c3cede"), FontSize = 12.5 });
        var versionBox = new TextBox { PlaceholderText = T("bots.install_auto_ph") };
        verPanel.Children.Add(versionBox);
        var fieldsGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 10 };
        Grid.SetColumn(namePanel, 0);
        Grid.SetColumn(verPanel, 1);
        fieldsGrid.Children.Add(namePanel);
        fieldsGrid.Children.Add(verPanel);
        panel.Children.Add(fieldsGrid);

        var makeActive = new CheckBox { Content = T("bots.install_make_active"), IsChecked = true };
        panel.Children.Add(makeActive);

        var resultText = new SelectableTextBlock
        {
            Text = "",
            Foreground = Brush.Parse("#a9b7cc"),
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false,
        };
        panel.Children.Add(resultText);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 4, 0, 0),
        };
        var closeBtn = new Button { Content = T("bots.updates_close"), MinWidth = 110 };
        closeBtn.Classes.Add("ghost");
        closeBtn.Click += (_, _) => dialog.Close(null);
        var installBtn = new Button { Content = T("bots.install_apply"), MinWidth = 150 };
        installBtn.Classes.Add("primary");
        buttons.Children.Add(closeBtn);
        buttons.Children.Add(installBtn);
        panel.Children.Add(buttons);

        installBtn.Click += async (_, _) =>
        {
            var src = (pathBox.Text ?? "").Trim().Trim('"');
            if (src.Length == 0)
            {
                resultText.IsVisible = true;
                resultText.Text = T("bots.install_err_path", src);
                return;
            }
            var gameKey = gameCombo.SelectedIndex switch { 1 => "bc2", 2 => "bf3", 3 => "bf4", 4 => "bfh", _ => (string?)null };
            var nameOv = (nameBox.Text ?? "").Trim();
            var verOv = (versionBox.Text ?? "").Trim();
            installBtn.IsEnabled = false;
            closeBtn.IsEnabled = false;
            resultText.IsVisible = true;
            resultText.Text = T("bots.installing");
            BotModInstallResult result;
            try
            {
                result = await Task.Run(() => BotModInstaller.Install(root, src, gameKey, nameOv.Length > 0 ? nameOv : null, verOv.Length > 0 ? verOv : null, _settings.Language));
            }
            catch (Exception ex)
            {
                result = new BotModInstallResult { Ok = false, Message = T("bots.install_failed", ex.Message) };
            }
            AppendLog(result.Message);
            resultText.Text = result.Message;
            if (!result.Ok)
            {
                installBtn.IsEnabled = true;
                closeBtn.IsEnabled = true;
                return;
            }
            dialog.Close(new BotInstallOutcome { Result = result, Activate = makeActive.IsChecked == true });
        };

        dialog.Content = panel;
        var outcome = await dialog.ShowDialog<BotInstallOutcome?>(this);
        if (outcome?.Result is null || !outcome.Result.Ok) return;
        var res = outcome.Result;
        InitializeProfile();
        ShowPage(_currentPage);
        Notify(T("bots.install_done_title"), res.Message);
        if (!outcome.Activate) return;
        var mods = BotModCatalog.ModsFor(root, res.GameKey);
        var newMod = mods.FirstOrDefault(m => string.Equals(m.Id, res.ModId, StringComparison.OrdinalIgnoreCase));
        if (newMod is null) return;
        if (RunningServiceForGame(res.GameKey) is { } running)
        {
            _settings.BotMods ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            _settings.BotMods[res.GameKey] = newMod.Id;
            SettingsStore.Save(_settings);
            InitializeProfile();
            ShowPage(_currentPage);
            Notify(T("bots.install_done_title"), T("bots.install_saved_later", newMod.Display, running.Label));
        }
        else
        {
            await ApplyBotModFromUiAsync(res.GameKey, newMod, force: true, confirm: false);
        }
    }

    private async void OnCheckBotModUpdatesClick(object? sender, RoutedEventArgs e)
    {
        if (_profile is null || _busy) return;
        var root = _profile.Root;
        var rows = new List<BotUpdateRow>();
        foreach (var def in BotServices())
        {
            if (def.BotMod is null) continue;
            var installed = BotModCatalog.IsInstalled(root, def.BotMod);
            foreach (var cand in BotModCatalog.UpdateCandidates(root, def.GameKey, def.BotMod))
                rows.Add(new BotUpdateRow { Def = def, Mod = cand, Text = T("bots.updates_row_candidate", def.Label, def.BotMod.Display, cand.Display) });
            if (!installed)
                rows.Add(new BotUpdateRow { Def = def, Mod = def.BotMod, Text = T("bots.updates_row_files", def.Label, def.BotMod.Display) });
        }

        var dialog = new Window
        {
            Title = T("bots.updates_title"),
            Width = 680,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Background = Brush.Parse("#0c0e13"),
        };
        var panel = new StackPanel { Margin = new Thickness(18), Spacing = 10 };
        panel.Children.Add(new TextBlock
        {
            Text = T("bots.updates_title"),
            FontSize = 17,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#e7ebf2"),
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(new TextBlock
        {
            Text = T("bots.updates_intro"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush.Parse("#b7c3d6"),
            FontSize = 13,
        });
        if (rows.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = T("bots.updates_none"),
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush.Parse("#a9b7cc"),
                FontSize = 13,
            });
        }
        foreach (var row in rows)
        {
            var rowBorder = new Border
            {
                Background = Brush.Parse("#10141d"),
                BorderBrush = Brush.Parse("#1b2331"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 8),
            };
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
            var txt = new TextBlock
            {
                Text = row.Text,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush.Parse("#d8e0ec"),
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(txt, 0);
            g.Children.Add(txt);
            var btn = new Button { Content = T("bots.updates_apply"), MinWidth = 110, FontSize = 12 };
            btn.Classes.Add("primary");
            var chosen = row;
            btn.Click += (_, _) => dialog.Close(chosen);
            Grid.SetColumn(btn, 1);
            g.Children.Add(btn);
            rowBorder.Child = g;
            panel.Children.Add(rowBorder);
        }
        var closeBtn = new Button { Content = T("bots.updates_close"), MinWidth = 110, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 0) };
        closeBtn.Classes.Add("ghost");
        closeBtn.Click += (_, _) => dialog.Close(null);
        panel.Children.Add(closeBtn);
        dialog.Content = panel;

        var chosenRow = await dialog.ShowDialog<BotUpdateRow?>(this);
        if (chosenRow is null) return;
        await ApplyBotModFromUiAsync(chosenRow.Def.GameKey, chosenRow.Mod, force: true, confirm: false);
    }

    private async Task RefreshStatusesAsync()
    {
        var manager = _manager;
        if (manager is null) return;
        _refreshing = true;
        try
        {
            await manager.RefreshAsync();
            var statuses = manager.StatusSnapshot;
            foreach (var st in statuses)
            {
                if (_prevStates.TryGetValue(st.Id, out var prev) && prev == ServiceState.Running && st.State == ServiceState.Stopped &&
                    !manager.WasStoppedIntentionally(st.Id))
                {
                    _ = HandleUnexpectedExitAsync(st.Id, -1);
                }
                _prevStates[st.Id] = st.State;
            }
            if (_currentPage == "log" && _logSource != "launcher") RefreshLogView();
        }
        catch (Exception ex)
        {
            AppendLog(T("log.status_check_error", ex.Message));
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void ApplyStatuses()
    {
        var manager = _manager;
        if (manager is null) return;
        var statuses = manager.StatusSnapshot;
        var byId = statuses.ToDictionary(s => s.Id);

        foreach (var pair in _cards)
        {
            if (!byId.TryGetValue(pair.Key, out var st)) continue;
            var ui = pair.Value;
            ui.Status.Text = StateText(st.State);
            ui.Status.Foreground = Brush.Parse(StateColor(st.State));
            var detailText = st.State is ServiceState.Stopped or ServiceState.Missing ? "" : st.Detail;
            var blaze = st.BlazeOk is bool blazeOk && st.State == ServiceState.Running
                ? " · " + BackendStatusText(pair.Key, blazeOk)
                : "";
            ui.Detail.Text = detailText + blaze + (st.Pid is int pid ? (detailText.Length > 0 || blaze.Length > 0 ? " · " : "") + "PID " + pid : "");
            ui.Restart.IsEnabled = !_busy && st.State is ServiceState.Running or ServiceState.Starting;

            switch (st.State)
            {
                case ServiceState.Running:
                case ServiceState.Starting:
                case ServiceState.Stopping:
                    ui.Action.Content = T("common.stop");
                    ui.Action.IsEnabled = !_busy;
                    break;
                case ServiceState.Missing:
                    ui.Action.Content = T("common.no_file");
                    ui.Action.IsEnabled = false;
                    break;
                default:
                    ui.Action.Content = T("common.start");
                    ui.Action.IsEnabled = !_busy;
                    break;
            }
        }

        var running = statuses.Count(s => s.State == ServiceState.Running);
        SvcCountPill.Text = T("top.services_count", running, statuses.Count);
        var selectedServers = _profile?.Services.Count(s => (s.Selectable || s.IsBotServer) && _settings.AutoStartIds?.Any(id => string.Equals(id, s.Id, StringComparison.OrdinalIgnoreCase)) == true) ?? 0;
        StartServersButton.Content = T("top.start_servers", selectedServers);
        StartServersButton.IsEnabled = !_busy && _manager is not null && selectedServers > 0;

        var parts = new List<string> { T("top.portal", _profile?.PortalUrl ?? _settings.PortalUrl) };
        foreach (var id in new[] { "mysql", "apache", "blaze", "blaze3" })
        {
            if (byId.TryGetValue(id, out var st)) parts.Add(LabelOf(id) + ": " + StateText(st.State).ToLowerInvariant());
        }
        var portalReady = byId.TryGetValue("mysql", out var my) && my.State == ServiceState.Running &&
                          byId.TryGetValue("apache", out var ap) && ap.State == ServiceState.Running;
        if (portalReady) parts.Add(T("top.portal_ready"));
        PortalStatusText.Text = string.Join(" · ", parts);
        ApplyBotsStatuses();
    }

    private string LabelOf(string id)
    {
        var def = _profile?.Services.FirstOrDefault(s => s.Id == id);
        return def?.Label ?? id;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        var hasManager = _manager is not null;
        StartStandButton.IsEnabled = !busy && hasManager;
        StopStandButton.IsEnabled = !busy && hasManager;
        StartServersButton.IsEnabled = !busy && hasManager;
        StopServersButton.IsEnabled = !busy && hasManager;
        StopAllButton.IsEnabled = !busy && hasManager;
        StartAllPortalButton.IsEnabled = !busy && hasManager;
        RefreshDiagnosticsButton.IsEnabled = !busy && hasManager;
        RconSendButton.IsEnabled = !busy && SelectedRconDef() is not null;
        RconPingButton.IsEnabled = !busy && SelectedRconDef() is not null;
        var rconSelected = SelectedRconDef() is not null;
        RconRefreshButton.IsEnabled = !busy && rconSelected;
        RconAutoRefreshCheck.IsEnabled = rconSelected;
        RconNextMapButton.IsEnabled = !busy && rconSelected;
        RconRestartRoundButton.IsEnabled = !busy && rconSelected;
        RconEndRoundButton.IsEnabled = !busy && rconSelected;
        RconSayButton.IsEnabled = !busy && rconSelected;
        RconSayBox.IsEnabled = rconSelected;
        RconPlayerPickCombo.IsEnabled = rconSelected;
        RconPlayerBox.IsEnabled = rconSelected;
        RconKickButton.IsEnabled = !busy && rconSelected;
        RconBanButton.IsEnabled = !busy && rconSelected;
        RconKillButton.IsEnabled = !busy && rconSelected;
        RconQuickNextButton.IsEnabled = !busy && rconSelected;
        RconQuickMapLoadButton.IsEnabled = !busy && rconSelected;
        RconQuickMapSaveButton.IsEnabled = !busy && rconSelected;
        RconNewPasswordBox.IsEnabled = rconSelected;
        RconChangePasswordButton.IsEnabled = !busy && rconSelected;
        MapListReloadButton.IsEnabled = !busy && rconSelected;
        MapListSaveButton.IsEnabled = !busy && rconSelected;
        MapListEntriesBox.IsEnabled = rconSelected;
        MapListMapCombo.IsEnabled = rconSelected;
        MapListModeCombo.IsEnabled = rconSelected;
        MapListRoundsBox.IsEnabled = rconSelected;
        UpdateMapListButtons();
        BackupsRefreshButton.IsEnabled = !busy && _profile is not null;
        ClientBrowseButton.IsEnabled = !busy && _profile is not null;
        ClientCheckButton.IsEnabled = !busy && _profile is not null;
        ClientCopyButton.IsEnabled = !busy && _profile is not null;
        CopyReportButton.IsEnabled = !busy && _lastReport is not null;
        SaveReportButton.IsEnabled = !busy && _lastReport is not null;
        FixNetworkButton.IsEnabled = !busy && _lastReport is not null && (!_lastReport.Network.IpMatches || !_lastReport.Network.ServerPathOk);
        CreateFirewallButton.IsEnabled = !busy && _lastReport is not null && !_lastReport.Network.FirewallRulesOk;
        RepairMysqlButton.IsEnabled = !busy && _lastReport is not null;
        SelfTestButton.IsEnabled = !busy && _profile is not null;
        UpdatePresetControls();
        ApplyStatuses();
    }

    private string StateText(ServiceState state) => state switch
    {
        ServiceState.Running => T("state.running"),
        ServiceState.Starting => T("state.starting"),
        ServiceState.Stopped => T("state.stopped"),
        ServiceState.Stopping => T("state.stopping"),
        ServiceState.Missing => T("state.missing"),
        ServiceState.Conflict => T("state.conflict"),
        ServiceState.Error => T("state.error"),
        _ => "…",
    };

    private static string StateColor(ServiceState state) => state switch
    {
        ServiceState.Running => "#35d6a4",
        ServiceState.Starting => "#e3b25e",
        ServiceState.Stopping => "#e3b25e",
        ServiceState.Missing => "#c76b6b",
        ServiceState.Conflict => "#f2c14e",
        ServiceState.Error => "#ef7d7d",
        _ => "#7f8da3",
    };

    private static void SetClass(Control control, string name, bool on)
    {
        if (on)
        {
            if (!control.Classes.Contains(name)) control.Classes.Add(name);
        }
        else
        {
            control.Classes.Remove(name);
        }
    }

    private void ShowPage(string page)
    {
        if (page == "bots" && !LauncherProduct.IsBotsPageRelevant) page = "services";
        _currentPage = page;
        PortalPage.IsVisible = page == "portal";
        ServicesPage.IsVisible = page == "services";
        BotsPage.IsVisible = page == "bots";
        RconPage.IsVisible = page == "rcon";
        DiagnosticsPage.IsVisible = page == "diagnostics";
        LogPage.IsVisible = page == "log";
        SettingsPage.IsVisible = page == "settings";
        SetClass(NavPortal, "active", page == "portal");
        SetClass(NavServices, "active", page == "services");
        SetClass(NavBots, "active", page == "bots");
        SetClass(NavRcon, "active", page == "rcon");
        SetClass(NavDiagnostics, "active", page == "diagnostics");
        SetClass(NavLog, "active", page == "log");
        SetClass(NavSettings, "active", page == "settings");

        (PageTitle.Text, PageSubtitle.Text) = page switch
        {
            "services" => (T("page.services.title"), T("page.services.subtitle")),
            "bots" => (T("page.bots.title"), T("page.bots.subtitle")),
            "rcon" => (T("page.rcon.title"), T("page.rcon.subtitle")),
            "diagnostics" => (T("page.diagnostics.title"), T("page.diagnostics.subtitle")),
            "log" => (T("page.log.title"), T("page.log.subtitle")),
            "settings" => (T("page.settings.title"), T("page.settings.subtitle")),
            _ => (T("page.portal.title"), T("page.portal.subtitle")),
        };
        if (page == "bots") RebuildBotsPanel();
        if (page == "log") RefreshLogView();
        if (page == "rcon")
        {
            RefreshRconMapList();
            _ = RefreshRconStatusAsync();
        }
        else
        {
            _lastRconMapKey = "";
        }
        if (page == "settings") RefreshBackups();
        if (page == "diagnostics" && _profile is not null && _manager is not null) _ = RefreshDiagnosticsAsync();
    }

    private void OnNavClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string page) ShowPage(page);
    }

    private void OnServerSelectionChanged(string id, bool selected)
    {
        var ids = new List<string>(_settings.AutoStartIds ?? new List<string>());
        ids.RemoveAll(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase));
        if (selected) ids.Add(id);
        _settings.AutoStartIds = ids;
        SettingsStore.Save(_settings);
        ApplyStatuses();
        AppendLog(T(selected ? "log.selected_for_start" : "log.removed_from_autostart", LabelOf(id)));
    }

    private LaunchPreset? SelectedPreset() => LaunchPresetService.Selected(_settings);

    private void RefreshPresetBar()
    {
        _presetComboSyncing = true;
        try
        {
            if (_profile is null || _manager is null)
            {
                PresetCombo.ItemsSource = null;
                PresetCombo.SelectedItem = null;
            }
            else
            {
                var presets = _settings.LaunchPresets ?? new List<LaunchPreset>();
                var selected = LaunchPresetService.Selected(_settings);
                PresetCombo.ItemsSource = null;
                PresetCombo.ItemsSource = presets;
                PresetCombo.SelectedItem = selected;
                if (selected is not null && !string.Equals(_settings.SelectedPresetId, selected.Id, StringComparison.OrdinalIgnoreCase))
                {
                    _settings.SelectedPresetId = selected.Id;
                    SettingsStore.Save(_settings);
                }
            }
        }
        finally
        {
            _presetComboSyncing = false;
        }
        UpdatePresetControls();
    }

    private void UpdatePresetControls()
    {
        var ready = _profile is not null && _manager is not null;
        var hasPreset = SelectedPreset() is not null;
        PresetCombo.IsEnabled = !_busy && ready && hasPreset;
        PresetStartButton.IsEnabled = !_busy && ready && hasPreset;
        PresetStopButton.IsEnabled = !_busy && ready && hasPreset;
        PresetEditButton.IsEnabled = !_busy && ready;
    }

    private void OnPresetSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_presetComboSyncing) return;
        if (PresetCombo.SelectedItem is not LaunchPreset preset) return;
        if (string.Equals(_settings.SelectedPresetId, preset.Id, StringComparison.OrdinalIgnoreCase)) return;
        _settings.SelectedPresetId = preset.Id;
        SettingsStore.Save(_settings);
    }

    private async Task StartSelectedPresetAsync(bool openPortal, bool confirmConflicts = true)
    {
        if (_manager is null || _busy) return;
        var preset = SelectedPreset();
        if (preset is null) return;
        var conflicts = new List<ServiceStatus>();
        try
        {
            var current = await _manager.RefreshAsync();
            var ids = new HashSet<string>(preset.ServiceIds ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            conflicts = current.Where(st => ids.Contains(st.Id) && ServiceManager.IsSameGameConflict(st)).ToList();
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
            return;
        }
        var replaceConflicts = false;
        if (confirmConflicts)
        {
            foreach (var conflict in conflicts)
            {
                if (!await ConfirmConflictSwitchAsync(conflict)) return;
            }
            replaceConflicts = conflicts.Count > 0;
        }
        SetBusy(true);
        AppendLog(T("log.header.start_preset", preset.Name));
        try
        {
            var result = await _manager.StartPresetAsync(preset, replaceConflicts);
            AppendLog(result.Message);
            NotifyOperationResult("notify.preset_started", result);
            if (openPortal && preset.OpenBattlelog && result.Ok) OpenPortalWindow();
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task StopSelectedPresetAsync()
    {
        if (_manager is null || _busy) return;
        var preset = SelectedPreset();
        if (preset is null) return;
        NoteManualStopForSelectable();
        SetBusy(true);
        AppendLog(T("log.header.stop_preset", preset.Name));
        try
        {
            var result = await _manager.StopPresetAsync(preset);
            AppendLog(result.Message);
            NotifyOperationResult("notify.preset_stopped", result);
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnPresetStartClick(object? sender, RoutedEventArgs e) => await StartSelectedPresetAsync(openPortal: true);

    private async void OnPresetStopClick(object? sender, RoutedEventArgs e) => await StopSelectedPresetAsync();

    private async void OnPresetEditClick(object? sender, RoutedEventArgs e)
    {
        if (_busy || _profile is null) return;
        var dialog = new LaunchPresetWindow(_profile, _settings, _settings.Language, SelectedPreset()?.Id);
        bool? closed;
        try
        {
            closed = await dialog.ShowDialog<bool?>(this);
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
            return;
        }
        if (closed == true && dialog.Saved)
        {
            AppendLog(dialog.SavedMessage);
            RefreshPresetBar();
        }
    }

    private async void OnStartStandClick(object? sender, RoutedEventArgs e)
    {
        if (_manager is null || _busy) return;
        if (_profile is not null)
        {
            DiagnosticReport? report = _lastReport;
            if (report is null || (DateTime.Now - report.GeneratedAt).TotalSeconds > 10)
            {
                try
                {
                    report = await DiagnosticsService.RunAsync(_profile, _settings);
                    _lastReport = report;
                    RenderDiagnostics(report);
                    UpdateDiagnosticBadge(report);
                }
                catch
                {
                    report = _lastReport;
                }
            }
            if (report is not null)
            {
                var conflicts = report.Ports.Where(p => p.InUse && !p.IsOurs).ToList();
                var lines = new List<string>();
                foreach (var p in conflicts.Take(6))
                {
                    var proc = p.ProcessName.Length > 0 ? (p.Pid <= 4 ? p.ProcessName : p.ProcessName + ".exe") : "?";
                    lines.Add(p.Port + " — " + proc + " (PID " + p.Pid + ") — " + p.ServiceLabel);
                }
                if (report.Mysql.PortOpen && report.Mysql.LoginChecked && !report.Mysql.LoginOk &&
                    !conflicts.Any(p => p.ServiceId == "mysql"))
                    lines.Add("MySQL: " + T("diag.mysql_login_failed") + (report.Mysql.Message.Length > 0 ? " — " + report.Mysql.Message : ""));
                if (lines.Count > 0)
                {
                    var ok = await ConfirmAsync(T("diag.start_warning_title"), T("diag.start_warning_text", string.Join("\n", lines)), T("diag.continue"));
                    if (!ok) return;
                }
            }
        }
        SetBusy(true);
        AppendLog(T("log.header.start_stand"));
        try
        {
            var result = await _manager.StartStandAsync();
            AppendLog(result.Message);
            NotifyOperationResult("notify.op_stand_started", result);
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnStopStandClick(object? sender, RoutedEventArgs e)
    {
        if (_manager is null || _busy) return;
        NoteManualStopForSelectable();
        SetBusy(true);
        AppendLog(T("log.header.stop_stand"));
        try
        {
            var result = await _manager.StopStandAsync();
            AppendLog(result.Message);
            NotifyOperationResult("notify.op_stand_stopped", result);
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnStartServersClick(object? sender, RoutedEventArgs e)
    {
        if (_manager is null || _busy) return;
        SetBusy(true);
        AppendLog(T("log.header.start_servers"));
        try
        {
            var result = await _manager.StartSelectedServersAsync();
            AppendLog(result.Message);
            NotifyOperationResult("notify.op_servers_started", result);
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnStopServersClick(object? sender, RoutedEventArgs e)
    {
        if (_manager is null || _busy) return;
        NoteManualStopForSelectable();
        SetBusy(true);
        AppendLog(T("log.header.stop_servers"));
        try
        {
            var result = await _manager.StopServersAsync();
            AppendLog(result.Message);
            NotifyOperationResult("notify.op_servers_stopped", result);
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnStopAllClick(object? sender, RoutedEventArgs e)
    {
        if (_manager is null || _busy) return;
        NoteManualStopForSelectable();
        SetBusy(true);
        AppendLog(T("log.header.stop_all"));
        try
        {
            var result = await _manager.StopAllAsync();
            AppendLog(result.Message);
            NotifyOperationResult("notify.op_all_stopped", result);
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnServiceButtonClick(object? sender, RoutedEventArgs e)
    {
        if (_manager is null || _busy) return;
        if (sender is not Button button || button.Tag is not string id) return;
        var status = _manager.StatusSnapshot.FirstOrDefault(s => s.Id == id);
        var stop = status is not null && status.State is ServiceState.Running or ServiceState.Starting;
        if (stop)
        {
            var def = _profile?.Services.FirstOrDefault(s => s.Id == id);
            if (def is not null && def.Selectable) NoteManualStop(id);
            else NoteManualStopForSelectable();
        }
        var replace = false;
        if (!stop && ServiceManager.IsSameGameConflict(status))
        {
            if (!await ConfirmConflictSwitchAsync(status)) return;
            replace = true;
        }
        SetBusy(true);
        try
        {
            var result = stop ? await _manager.StopAsync(id)
                : replace ? await _manager.StartReplacingAsync(id)
                : await _manager.StartAsync(id);
            AppendLog(result.Message);
            NotifyOperationResult(stop ? "notify.op_server_stopped" : "notify.op_server_started", result);
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnServiceRestartClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string id) await RestartServiceFromUiAsync(id);
    }

    private async void OnBotsRestartClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string id) await RestartServiceFromUiAsync(id);
    }

    private async Task RestartServiceFromUiAsync(string id)
    {
        if (_manager is null || _busy) return;
        var def = _profile?.Services.FirstOrDefault(s => s.Id == id);
        if (def is null) return;
        if (def.Selectable) NoteManualStop(id);
        else NoteManualStopForSelectable();
        SetBusy(true);
        try
        {
            var result = await _manager.RestartAsync(id);
            AppendLog(result.Message);
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnServerSettingsClick(object? sender, RoutedEventArgs e)
    {
        if (_busy || _profile is null) return;
        if (sender is not Button button || button.Tag is not string id) return;
        var def = _profile.Services.FirstOrDefault(s => s.Id == id);
        if (def is null || string.IsNullOrEmpty(def.GameKey)) return;

        var load = ServerSettingsService.Load(_profile.Root, def, _settings.Language);
        if (!load.Ok || load.Data is null)
        {
            AppendLog(load.Message);
            return;
        }

        var siblings = _profile.Services
            .Where(s => string.Equals(s.GameKey, def.GameKey, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(s.Id, def.Id, StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrEmpty(s.InstanceFolder))
            .OrderBy(s => s.Order)
            .ToList();
        var dialog = new ServerSettingsWindow(_profile.Root, def, load.Data, _settings.Language, siblings);
        bool? closed;
        try
        {
            closed = await dialog.ShowDialog<bool?>(this);
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
            return;
        }
        if (closed == true && dialog.Saved)
        {
            AppendLog(dialog.SavedMessage);
            InitializeProfile();
            ShowPage(_currentPage);
        }
    }

    // ── Запуск всего и портал ───────────────────────────────────────────────
    private async Task AutoStartOnLaunchAsync()
    {
        await Task.Delay(800);
        if (_manager is null || _busy) return;
        if (SelectedPreset() is not null)
        {
            await StartSelectedPresetAsync(openPortal: false, confirmConflicts: false);
            return;
        }
        AppendLog(T("log.autostart_launch"));
        await StartAllAndOpenPortalAsync(openPortal: false);
    }

    private async void OnStartAllPortalClick(object? sender, RoutedEventArgs e) => await StartAllAndOpenPortalAsync();

    private async Task StartAllAndOpenPortalAsync(bool openPortal = true)
    {
        if (_manager is null || _busy) return;
        SetBusy(true);
        AppendLog(T("log.header.start_all_portal"));
        try
        {
            var result = await _manager.StartAllAsync();
            AppendLog(result.Message);
            NotifyOperationResult("notify.op_all_started", result);
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
        if (openPortal) OpenPortalWindow();
    }

    private async Task StopAllFromTrayAsync()
    {
        if (_manager is null || _busy) return;
        NoteManualStopForSelectable();
        SetBusy(true);
        AppendLog(T("log.header.stop_all"));
        try
        {
            var result = await _manager.StopAllAsync();
            AppendLog(result.Message);
            NotifyOperationResult("notify.op_all_stopped", result);
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    // ── Автоперезапуск и уведомления ───────────────────────────────────────
    private void NoteManualStop(string id)
    {
        _manualStopVersions.TryGetValue(id, out var version);
        _manualStopVersions[id] = version + 1;
    }

    private void NoteManualStopForSelectable()
    {
        if (_profile is null) return;
        foreach (var def in _profile.Services.Where(s => s.Selectable))
            NoteManualStop(def.Id);
    }

    private int ManualStopVersion(string id) => _manualStopVersions.TryGetValue(id, out var version) ? version : 0;

    private async Task HandleUnexpectedExitAsync(string id, int exitCode)
    {
        var manager = _manager;
        if (manager is null || _profile is null) return;
        var def = _profile.Services.FirstOrDefault(s => s.Id == id);
        if (def is null || !def.Selectable) return;
        var now = DateTime.UtcNow;
        if (_lastCrashHandled.TryGetValue(id, out var handledAt) && (now - handledAt).TotalSeconds < 8) return;
        _lastCrashHandled[id] = now;
        if (_restarting.Contains(id)) return;

        AppendLog(T("log.server_crashed", def.Label, exitCode));
        Notify(T("notify.crashed_title"), T("notify.crashed_text", def.Label), true);
        if (!_settings.AutoRestartServers) return;

        var stopVersion = ManualStopVersion(id);
        if (!_restartEvents.TryGetValue(id, out var events)) { events = new List<DateTime>(); _restartEvents[id] = events; }
        events.RemoveAll(t => (now - t).TotalMinutes > 10);
        if (events.Count >= 3)
        {
            AppendLog(T("log.restart_limit", def.Label));
            Notify(T("notify.restart_limit_title"), T("notify.restart_limit_text", def.Label), true);
            return;
        }
        events.Add(now);
        _restarting.Add(id);
        try
        {
            await Task.Delay(2000);
            var waited = 0;
            while (_busy && waited < 30000)
            {
                await Task.Delay(250);
                waited += 250;
                if (!ReferenceEquals(_manager, manager)) return;
                if (ManualStopVersion(id) != stopVersion) return;
                if (!_settings.AutoRestartServers) return;
            }
            if (!ReferenceEquals(_manager, manager)) return;
            if (!_settings.AutoRestartServers) return;
            if (ManualStopVersion(id) != stopVersion) return;
            if (_busy) return;

            var statuses = await manager.RefreshAsync();
            if (!ReferenceEquals(_manager, manager)) return;
            if (!_settings.AutoRestartServers) return;
            if (ManualStopVersion(id) != stopVersion) return;
            if (_busy) return;
            if (statuses.FirstOrDefault(s => s.Id == id)?.State != ServiceState.Stopped) return;

            SetBusy(true);
            try
            {
                if (!ReferenceEquals(_manager, manager)) return;
                if (ManualStopVersion(id) != stopVersion) return;
                AppendLog(T("log.auto_restarting", def.Label));
                var result = await manager.StartAsync(id);
                AppendLog(result.Message);
                if (result.Ok) Notify(T("notify.restarted_title"), T("notify.restarted_text", def.Label));
                else Notify(T("notify.restart_failed_title"), T("notify.restart_failed_text", def.Label, result.Message), true);
            }
            finally
            {
                SetBusy(false);
            }
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            _restarting.Remove(id);
        }
    }

    // ── Журнал: источник и хвост лога сервера ───────────────────────────────
    private void RebuildLogSources()
    {
        _logComboSyncing = true;
        try
        {
            _logSources.Clear();
            _logSources.Add(("launcher", T("log.source.launcher")));
            if (_profile is not null)
                foreach (var def in _profile.Services.Where(s => !string.IsNullOrEmpty(s.GameKey)))
                    _logSources.Add((def.Id, T("log.source.server", def.Label)));
            LogSourceCombo.ItemsSource = _logSources.Select(s => s.Label).ToList();
            var idx = _logSources.FindIndex(s => s.Id == _logSource);
            if (idx < 0) { idx = 0; _logSource = "launcher"; }
            LogSourceCombo.SelectedIndex = idx;
        }
        finally
        {
            _logComboSyncing = false;
        }
    }

    private void OnLogSourceChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_logComboSyncing) return;
        var idx = LogSourceCombo.SelectedIndex;
        if (idx < 0 || idx >= _logSources.Count) return;
        _logSource = _logSources[idx].Id;
        RefreshLogView();
    }

    private void OnLogRefreshClick(object? sender, RoutedEventArgs e) => RefreshLogView();

    private void OnLogSearchChanged(object? sender, TextChangedEventArgs e) => RefreshLogView();

    private void OnLogLevelChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_logLevelSyncing) return;
        _logLevelFilter = LogLevelCombo.SelectedIndex switch { 1 => "info", 2 => "warn", 3 => "error", _ => "all" };
        RefreshLogView();
    }

    private string ApplyLogFilter(string text, bool serverSource)
    {
        var query = (LogSearchBox.Text ?? "").Trim();
        var filter = _logLevelFilter;
        var lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        var result = new List<string>(lines.Length);
        var previous = LogLevelKind.Info;
        foreach (var line in lines)
        {
            var level = serverSource ? LogLevels.ClassifyServerLine(line, previous) : LogLevels.ClassifyLauncherLine(line);
            if (serverSource) previous = level;
            if (!LogLevels.Matches(level, filter)) continue;
            if (query.Length > 0 && !line.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
            result.Add(line);
        }
        if (result.Count == 0)
            return query.Length > 0 ? T("log.search_none", query) : T("log.filter_none");
        return string.Join(Environment.NewLine, result);
    }

    private void RefreshLogView()
    {
        if (_logSource == "launcher")
        {
            LogFileHint.Text = AppPaths.LogFile;
            if (_logLines.Count == 0)
            {
                LogText.Text = T("log.empty");
                return;
            }
            LogText.Text = ApplyLogFilter(string.Join(Environment.NewLine, _logLines), false);
            return;
        }
        if (_profile is null)
        {
            LogText.Text = "";
            LogFileHint.Text = "";
            return;
        }
        var def = _profile.Services.FirstOrDefault(s => s.Id == _logSource);
        if (def is null)
        {
            LogText.Text = "";
            LogFileHint.Text = "";
            return;
        }
        var path = ServerLogs.FindLatestLog(def, _profile.Root);
        LogFileHint.Text = path ?? T("log.server_no_file");
        var text = path is null ? "" : LogMasker.MaskMultiline(ServerLogs.ReadTailLines(path, 300));
        LogText.Text = string.IsNullOrEmpty(text) ? T("log.server_empty") : ApplyLogFilter(text, true);
    }

    private async void OnLogCopyClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is null) throw new InvalidOperationException("clipboard unavailable");
            await clipboard.SetTextAsync(LogText.Text ?? "");
            AppendLog(T("log.copied"));
        }
        catch (Exception ex)
        {
            AppendLog(T("log.copy_failed", ex.Message));
        }
    }

    private async void OnLogExportClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var text = LogText.Text ?? "";
            if (string.IsNullOrWhiteSpace(text) || text == T("log.empty") || text == T("log.server_empty"))
            {
                AppendLog(T("log.export_empty"));
                return;
            }
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = T("log.export_title"),
                SuggestedFileName = "bf-launcher-" + (_logSource == "launcher" ? "log" : _logSource) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt",
                DefaultExtension = "txt",
                FileTypeChoices = new[] { new FilePickerFileType("TXT") { Patterns = new[] { "*.txt" } } },
            });
            if (file is null) return;
            var path = file.TryGetLocalPath();
            if (string.IsNullOrEmpty(path)) return;
            File.WriteAllText(path, text + Environment.NewLine, new System.Text.UTF8Encoding(false));
            AppendLog(T("log.export_done", path));
        }
        catch (Exception ex)
        {
            AppendLog(T("log.export_failed", ex.Message));
        }
    }

    private void OnLogOpenFileClick(object? sender, RoutedEventArgs e)
    {
        string? path = null;
        if (_logSource == "launcher") path = AppPaths.LogFile;
        else if (_profile is not null)
        {
            var def = _profile.Services.FirstOrDefault(s => s.Id == _logSource);
            if (def is not null) path = ServerLogs.FindLatestLog(def, _profile.Root);
        }
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            AppendLog(T("log.file_missing"));
            return;
        }
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = "explorer.exe", Arguments = "/select,\"" + path + "\"", UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
    }

    private async void OnSettingsExportClick(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = T("transfer.export_dialog_title"),
                SuggestedFileName = "bf-launcher-settings-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json",
                DefaultExtension = "json",
                FileTypeChoices = new[] { new FilePickerFileType("JSON") { Patterns = new[] { "*.json" } } },
            });
            if (file is null) return;
            var path = file.TryGetLocalPath();
            if (string.IsNullOrEmpty(path)) return;
            var result = SettingsTransferService.ExportToFile(_settings, path, _settings.Language);
            SettingsTransferResult.Text = result.Message;
            AppendLog(result.Message);
            if (result.Ok) Notify(T("transfer.export_done_title"), result.Message);
        }
        catch (Exception ex)
        {
            var msg = T("transfer.export_failed", ex.Message);
            SettingsTransferResult.Text = msg;
            AppendLog(msg);
        }
    }

    private async void OnSettingsImportClick(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = T("transfer.import_dialog_title"),
                AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType("JSON") { Patterns = new[] { "*.json" } } },
            });
            var path = files.FirstOrDefault()?.TryGetLocalPath();
            if (string.IsNullOrEmpty(path)) return;
            var read = SettingsTransferService.ReadFile(path, _settings.Language);
            if (!read.Ok || read.Data is null)
            {
                SettingsTransferResult.Text = read.Message;
                AppendLog(read.Message);
                Notify(T("transfer.confirm_title"), read.Message, true);
                return;
            }
            var d = read.Data;
            var summary = T("transfer.confirm_text",
                string.IsNullOrWhiteSpace(d.HostIp) ? "—" : d.HostIp,
                d.AutoStartIds?.Count ?? 0,
                d.ClientDirs?.Count ?? 0,
                d.BotMods?.Count ?? 0);
            if (!await ConfirmAsync(T("transfer.confirm_title"), summary, T("transfer.import_button"))) return;
            var backup = SettingsStore.BackupBeforeImport();
            var fields = SettingsTransferService.Apply(_settings, d);
            SettingsStore.Save(_settings);
            RootBox.Text = _settings.RootPath;
            HostIpBox.Text = _settings.HostIp;
            DnsDomainBox.Text = _settings.DnsDomain;
            DnsIpBox.Text = _settings.DnsIp;
            AutoFixCheck.IsChecked = _settings.AutoFixConfigs;
            AutoRestartCheck.IsChecked = _settings.AutoRestartServers;
            AutoStartLaunchCheck.IsChecked = _settings.AutoStartOnLaunch;
            MinimizeTrayCheck.IsChecked = _settings.MinimizeToTray;
            ApplyLanguage();
            InitializeProfile();
            ShowPage(_currentPage);
            var msg = T("transfer.imported", fields) + (backup.Length > 0 ? " " + T("transfer.backup_saved", backup) : "");
            SettingsTransferResult.Text = msg;
            AppendLog(msg);
            Notify(T("transfer.import_done_title"), msg);
        }
        catch (Exception ex)
        {
            var msg = T("transfer.import_failed", ex.Message);
            SettingsTransferResult.Text = msg;
            AppendLog(msg);
        }
    }

    // ── RCON и MapList ──────────────────────────────────────────────────────
    private void RebuildRconServers()
    {
        _rconComboSyncing = true;
        try
        {
            var previous = SelectedRconDef()?.Id;
            _rconServers = _profile?.Services
                .Where(s => s.RconPort > 0 && s.GameKey is "bf3" or "bf4" or "bfh")
                .OrderBy(s => s.Order)
                .ToList() ?? new List<ServiceDefinition>();
            RconServerCombo.ItemsSource = _rconServers.Select(s => s.Label + " · " + s.RconHost + ":" + s.RconPort).ToList();
            var idx = previous is null ? -1 : _rconServers.FindIndex(s => string.Equals(s.Id, previous, StringComparison.OrdinalIgnoreCase));
            RconServerCombo.SelectedIndex = _rconServers.Count == 0 ? -1 : (idx >= 0 ? idx : 0);
        }
        finally
        {
            _rconComboSyncing = false;
        }
        var hasRcon = SelectedRconDef() is not null;
        RconSendButton.IsEnabled = !_busy && hasRcon;
        RconPingButton.IsEnabled = !_busy && hasRcon;
        RconRefreshButton.IsEnabled = !_busy && hasRcon;
        RconAutoRefreshCheck.IsEnabled = hasRcon;
        RconNextMapButton.IsEnabled = !_busy && hasRcon;
        RconRestartRoundButton.IsEnabled = !_busy && hasRcon;
        RconEndRoundButton.IsEnabled = !_busy && hasRcon;
        RconSayButton.IsEnabled = !_busy && hasRcon;
        RconSayBox.IsEnabled = hasRcon;
        RconPlayerPickCombo.IsEnabled = hasRcon;
        RconPlayerBox.IsEnabled = hasRcon;
        RconKickButton.IsEnabled = !_busy && hasRcon;
        RconBanButton.IsEnabled = !_busy && hasRcon;
        RconKillButton.IsEnabled = !_busy && hasRcon;
        RconQuickNextButton.IsEnabled = !_busy && hasRcon;
        RconQuickMapLoadButton.IsEnabled = !_busy && hasRcon;
        RconQuickMapSaveButton.IsEnabled = !_busy && hasRcon;
        RconNewPasswordBox.IsEnabled = hasRcon;
        RconChangePasswordButton.IsEnabled = !_busy && hasRcon;
        MapListReloadButton.IsEnabled = !_busy && hasRcon;
        MapListSaveButton.IsEnabled = !_busy && hasRcon;
        RconCommandBox.IsEnabled = hasRcon;
        _lastRconDefId = "";
        _lastRconMapKey = "";
        _lastRconSnapshotAt = DateTime.MinValue;
        RconUpdatedText.Text = "";
        _rconPlayerComboSyncing = true;
        try
        {
            RconPlayerPickCombo.ItemsSource = Array.Empty<string>();
            RconPlayerPickCombo.SelectedIndex = -1;
        }
        finally
        {
            _rconPlayerComboSyncing = false;
        }
        RefreshRconMapList();
    }

    private ServiceDefinition? SelectedRconDef()
    {
        var idx = RconServerCombo.SelectedIndex;
        return idx >= 0 && idx < _rconServers.Count ? _rconServers[idx] : null;
    }

    private bool IsRconServerRunning(ServiceDefinition def)
    {
        if (_prevStates.TryGetValue(def.Id, out var state) && state == ServiceState.Running) return true;
        if (_profile is null || def.RconPort <= 0) return false;
        foreach (var s in _profile.Services)
        {
            if (s.RconPort != def.RconPort) continue;
            if (!string.Equals(s.RconHost, def.RconHost, StringComparison.OrdinalIgnoreCase)) continue;
            if (_prevStates.TryGetValue(s.Id, out var shared) && shared == ServiceState.Running) return true;
        }
        return false;
    }

    private void OnRconServerChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_rconComboSyncing) return;
        _lastRconDefId = "";
        _lastRconMapKey = "";
        _lastRconSnapshotAt = DateTime.MinValue;
        RconUpdatedText.Text = "";
        _rconPlayerComboSyncing = true;
        try
        {
            RconPlayerPickCombo.ItemsSource = Array.Empty<string>();
            RconPlayerPickCombo.SelectedIndex = -1;
        }
        finally
        {
            _rconPlayerComboSyncing = false;
        }
        RefreshRconMapList();
        _ = RefreshRconStatusAsync();
    }

    private static string MapListDiskStamp(string root, ServiceDefinition def)
    {
        var path = MapListService.MapListPath(root, def);
        if (path is null || !File.Exists(path)) return "";
        try
        {
            var info = new FileInfo(path);
            return info.Length.ToString(CultureInfo.InvariantCulture) + "|" + info.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture);
        }
        catch
        {
            return "";
        }
    }

    private void RefreshRconMapList()
    {
        var def = SelectedRconDef();
        var root = _profile?.Root;
        _mapListEntries.Clear();
        _mapListDirty = false;
        _mapListExternalNotified = false;
        _rconCurrentIndex = -1;
        _rconNextIndex = -1;
        _mapListDiskStamp = "";
        _mapListSyncing = true;
        try
        {
            if (def is null || _profile is null || string.IsNullOrEmpty(root))
            {
                MapListPathText.Text = T("maplist.no_server");
                FillMapListCombos(null);
                RefreshMapListItems(-1);
                return;
            }
            var res = MapListService.Load(root, def, _settings.Language);
            if (res.Ok)
            {
                MapListPathText.Text = T("maplist.path", res.Path);
                _mapListEntries.AddRange(MapListService.ParseEntries(def.GameKey, res.Text));
                _mapListDiskStamp = MapListDiskStamp(root, def);
            }
            else
            {
                MapListPathText.Text = res.Message;
            }
            FillMapListCombos(def);
            RefreshMapListItems(-1);
        }
        finally
        {
            _mapListSyncing = false;
        }
        MapListSaveButton.IsEnabled = !_busy && def is not null;
        UpdateMapListButtons();
    }

    private void FillMapListCombos(ServiceDefinition? def)
    {
        if (def is null)
        {
            MapListMapCombo.ItemsSource = Array.Empty<string>();
            MapListModeCombo.ItemsSource = Array.Empty<string>();
            MapListMapCombo.SelectedIndex = -1;
            MapListModeCombo.SelectedIndex = -1;
            MapListMapCombo.Tag = null;
            MapListModeCombo.Tag = null;
            return;
        }
        var maps = MapCatalog.Maps(def.GameKey);
        var modes = MapCatalog.Modes(def.GameKey);
        MapListMapCombo.ItemsSource = maps.Select(m => m.Name + " · " + m.Code).ToList();
        MapListMapCombo.Tag = maps;
        MapListModeCombo.ItemsSource = modes.Select(m => m.Name + " · " + m.Code).ToList();
        MapListModeCombo.Tag = modes;
        MapListMapCombo.SelectedIndex = maps.Count > 0 ? 0 : -1;
        MapListModeCombo.SelectedIndex = modes.Count > 0 ? 0 : -1;
    }

    private string MapListEntryLabel(MapListEntry entry, int index)
    {
        var game = SelectedRconDef()?.GameKey ?? "";
        var label = (index + 1) + ". " + MapCatalog.MapName(game, entry.Map) + " — " + MapCatalog.ModeName(game, entry.Mode) + " ×" + entry.Rounds;
        if (!_mapListDirty)
        {
            if (index == _rconCurrentIndex) label += "  " + T("maplist.marker_current");
            else if (index == _rconNextIndex) label += "  " + T("maplist.marker_next");
        }
        return label;
    }

    private void RefreshMapListItems(int selectIndex)
    {
        var prev = _mapListSyncing;
        _mapListSyncing = true;
        try
        {
            var items = _mapListEntries.Select((entry, index) => MapListEntryLabel(entry, index)).ToList();
            _mapListItems.Clear();
            foreach (var item in items) _mapListItems.Add(item);
            MapListEntriesBox.SelectedIndex = selectIndex >= 0 && selectIndex < _mapListEntries.Count ? selectIndex : -1;
        }
        finally
        {
            _mapListSyncing = prev;
        }
        UpdateMapListButtons();
    }

    private void UpdateMapListSelectedRounds()
    {
        var sel = MapListEntriesBox.SelectedIndex;
        if (sel >= 0 && sel < _mapListEntries.Count)
            MapListSelectedRoundsText.Text = T("maplist.selected_rounds", _mapListEntries[sel].Rounds);
        else
            MapListSelectedRoundsText.Text = T("maplist.selected_rounds_none");
    }

    private void UpdateMapListButtons()
    {
        var has = SelectedRconDef() is not null && !_busy;
        var sel = MapListEntriesBox.SelectedIndex;
        var rounds = sel >= 0 && sel < _mapListEntries.Count ? _mapListEntries[sel].Rounds : 0;
        MapListAddButton.IsEnabled = has && MapListMapCombo.SelectedIndex >= 0 && MapListModeCombo.SelectedIndex >= 0;
        MapListUpButton.IsEnabled = has && sel > 0;
        MapListDownButton.IsEnabled = has && sel >= 0 && sel < _mapListEntries.Count - 1;
        MapListDuplicateButton.IsEnabled = has && sel >= 0;
        MapListRoundsMinusButton.IsEnabled = has && sel >= 0 && rounds > 1;
        MapListRoundsPlusButton.IsEnabled = has && sel >= 0 && rounds < 99;
        MapListRemoveButton.IsEnabled = has && sel >= 0;
        MapListApplyNextButton.IsEnabled = has && sel >= 0;
        MapListApplyNowButton.IsEnabled = has && sel >= 0;
        UpdateMapListSelectedRounds();
    }

    private void MarkMapListDirty()
    {
        _mapListDirty = true;
        _mapListExternalNotified = false;
    }

    private void OnMapListSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_mapListSyncing) return;
        UpdateMapListButtons();
    }

    private void OnMapListAddClick(object? sender, RoutedEventArgs e)
    {
        var def = SelectedRconDef();
        if (def is null) return;
        if (MapListMapCombo.Tag is not List<MapCatalogEntry> maps || MapListModeCombo.Tag is not List<MapCatalogEntry> modes) return;
        var mi = MapListMapCombo.SelectedIndex;
        var mo = MapListModeCombo.SelectedIndex;
        if (mi < 0 || mi >= maps.Count || mo < 0 || mo >= modes.Count) return;
        var rounds = MapListRoundsBox.Value.HasValue ? (int)MapListRoundsBox.Value.Value : 1;
        _mapListEntries.Add(new MapListEntry { Map = maps[mi].Code, Mode = modes[mo].Code, Rounds = Math.Clamp(rounds, 1, 99) });
        MarkMapListDirty();
        RefreshMapListItems(_mapListEntries.Count - 1);
    }

    private void OnMapListUpClick(object? sender, RoutedEventArgs e)
    {
        var i = MapListEntriesBox.SelectedIndex;
        if (i <= 0 || i >= _mapListEntries.Count) return;
        (_mapListEntries[i - 1], _mapListEntries[i]) = (_mapListEntries[i], _mapListEntries[i - 1]);
        MarkMapListDirty();
        RefreshMapListItems(i - 1);
    }

    private void OnMapListDownClick(object? sender, RoutedEventArgs e)
    {
        var i = MapListEntriesBox.SelectedIndex;
        if (i < 0 || i >= _mapListEntries.Count - 1) return;
        (_mapListEntries[i + 1], _mapListEntries[i]) = (_mapListEntries[i], _mapListEntries[i + 1]);
        MarkMapListDirty();
        RefreshMapListItems(i + 1);
    }

    private void OnMapListDuplicateClick(object? sender, RoutedEventArgs e)
    {
        var i = MapListEntriesBox.SelectedIndex;
        if (i < 0 || i >= _mapListEntries.Count) return;
        var src = _mapListEntries[i];
        _mapListEntries.Insert(i + 1, new MapListEntry { Map = src.Map, Mode = src.Mode, Rounds = src.Rounds });
        MarkMapListDirty();
        RefreshMapListItems(i + 1);
    }

    private void OnMapListRoundsMinusClick(object? sender, RoutedEventArgs e) => AdjustSelectedMapListRounds(-1);

    private void OnMapListRoundsPlusClick(object? sender, RoutedEventArgs e) => AdjustSelectedMapListRounds(1);

    private void AdjustSelectedMapListRounds(int delta)
    {
        var i = MapListEntriesBox.SelectedIndex;
        if (i < 0 || i >= _mapListEntries.Count) return;
        var next = Math.Clamp(_mapListEntries[i].Rounds + delta, 1, 99);
        if (next == _mapListEntries[i].Rounds) return;
        _mapListEntries[i].Rounds = next;
        MarkMapListDirty();
        RefreshMapListItems(i);
    }

    private void OnMapListRemoveClick(object? sender, RoutedEventArgs e)
    {
        var i = MapListEntriesBox.SelectedIndex;
        if (i < 0 || i >= _mapListEntries.Count) return;
        _mapListEntries.RemoveAt(i);
        MarkMapListDirty();
        RefreshMapListItems(Math.Min(i, _mapListEntries.Count - 1));
    }

    private int MapListIndexAt(double y)
    {
        for (var i = 0; i < _mapListEntries.Count; i++)
        {
            var container = MapListEntriesBox.ContainerFromIndex(i);
            if (container is null) continue;
            var origin = container.TranslatePoint(new Point(0, 0), MapListEntriesBox);
            if (!origin.HasValue) continue;
            if (y >= origin.Value.Y && y < origin.Value.Y + container.Bounds.Height) return i;
        }
        return -1;
    }

    private void OnMapListPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_busy || SelectedRconDef() is null) return;
        var point = e.GetCurrentPoint(MapListEntriesBox);
        if (!point.Properties.IsLeftButtonPressed) return;
        var index = MapListIndexAt(point.Position.Y);
        if (index < 0)
        {
            _mapListDragFrom = -1;
            return;
        }
        _mapListDragFrom = index;
        _mapListDragTo = index;
        _mapListDragStart = point.Position;
        _mapListDragging = false;
    }

    private void OnMapListPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_mapListDragFrom < 0) return;
        var point = e.GetCurrentPoint(MapListEntriesBox);
        if (!point.Properties.IsLeftButtonPressed)
        {
            ResetMapListDrag(e.Pointer);
            return;
        }
        if (!_mapListDragging)
        {
            if (Math.Abs(point.Position.Y - _mapListDragStart.Y) < 5 && Math.Abs(point.Position.X - _mapListDragStart.X) < 6) return;
            if (_mapListDragFrom >= _mapListEntries.Count)
            {
                ResetMapListDrag(e.Pointer);
                return;
            }
            _mapListDragging = true;
            e.Pointer.Capture(MapListEntriesBox);
            MapListEntriesBox.SelectedIndex = _mapListDragFrom;
        }
        var target = MapListIndexAt(point.Position.Y);
        if (target < 0) target = point.Position.Y < 0 ? 0 : _mapListEntries.Count - 1;
        if (target >= 0 && target < _mapListEntries.Count) _mapListDragTo = target;
    }

    private void OnMapListPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_mapListDragFrom >= 0 && _mapListDragging)
        {
            var from = _mapListDragFrom;
            var to = _mapListDragTo;
            ResetMapListDrag(e.Pointer);
            MoveMapListEntry(from, to);
            return;
        }
        _mapListDragFrom = -1;
        _mapListDragTo = -1;
        _mapListDragging = false;
    }

    private void OnMapListPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _mapListDragFrom = -1;
        _mapListDragTo = -1;
        _mapListDragging = false;
    }

    private void ResetMapListDrag(IPointer? pointer)
    {
        _mapListDragFrom = -1;
        _mapListDragTo = -1;
        _mapListDragging = false;
        try { pointer?.Capture(null); } catch { }
    }

    private void MoveMapListEntry(int from, int to)
    {
        if (from < 0 || from >= _mapListEntries.Count || to < 0 || to >= _mapListEntries.Count || from == to)
        {
            RefreshMapListItems(from);
            return;
        }
        var item = _mapListEntries[from];
        _mapListEntries.RemoveAt(from);
        var insert = Math.Min(to, _mapListEntries.Count);
        _mapListEntries.Insert(insert, item);
        MarkMapListDirty();
        RefreshMapListItems(insert);
    }

    private async void OnMapListApplyNextClick(object? sender, RoutedEventArgs e) => await ApplyMapListSelectedAsync(false);

    private async void OnMapListApplyNowClick(object? sender, RoutedEventArgs e) => await ApplyMapListSelectedAsync(true);

    private bool MapListMatchesSnapshot(RconSnapshot snap)
    {
        if (snap.Rotation.Count != _mapListEntries.Count) return false;
        for (var i = 0; i < _mapListEntries.Count; i++)
        {
            var a = _mapListEntries[i];
            var b = snap.Rotation[i];
            if (!string.Equals(a.Map, b.Map, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(a.Mode, b.Mode, StringComparison.OrdinalIgnoreCase) ||
                a.Rounds != b.Rounds) return false;
        }
        return true;
    }

    private async Task ApplyMapListSelectedAsync(bool now)
    {
        var def = SelectedRconDef();
        var idx = MapListEntriesBox.SelectedIndex;
        if (def is null || _manager is null || _busy || idx < 0 || idx >= _mapListEntries.Count) return;
        var entry = _mapListEntries[idx];
        SetBusy(true);
        try
        {
            OperationResult result;
            var snap = await RconControlService.RefreshAsync(def, _settings.Language);
            if (!_mapListDirty && snap.Ok && MapListMatchesSnapshot(snap) && idx < snap.Rotation.Count)
                result = await RconControlService.ApplyIndexAsync(def, idx, entry.Map, entry.Mode, now, _settings.Language);
            else
                result = await RconControlService.PlayMapAsync(def, entry.Map, entry.Mode, now, _settings.Language);
            AppendRconOutput(result.Ok ? result.Message : "! " + result.Message);
            AppendLog(result.Message);
        }
        catch (Exception ex)
        {
            AppendRconOutput("! " + ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
        await RefreshRconStatusAsync(true);
    }

    private void OnRconPlayerPickChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_rconPlayerComboSyncing) return;
        if (RconPlayerPickCombo.SelectedItem is string name && name.Length > 0) RconPlayerBox.Text = name;
    }

    private string SelectedRconPlayerName()
    {
        var typed = (RconPlayerBox.Text ?? "").Trim();
        if (typed.Length > 0) return typed;
        return RconPlayerPickCombo.SelectedItem is string name ? name : "";
    }

    private void UpdateRconPlayerPickCombo(List<RconPlayerRow> players)
    {
        var names = players.Select(p => p.Name).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var current = RconPlayerPickCombo.SelectedItem as string;
        if (RconPlayerPickCombo.ItemsSource is List<string> existing && existing.SequenceEqual(names, StringComparer.OrdinalIgnoreCase)) return;
        _rconPlayerComboSyncing = true;
        try
        {
            RconPlayerPickCombo.ItemsSource = names;
            RconPlayerPickCombo.SelectedIndex = current is not null ? names.FindIndex(n => string.Equals(n, current, StringComparison.OrdinalIgnoreCase)) : -1;
        }
        finally
        {
            _rconPlayerComboSyncing = false;
        }
    }

    private void HandleRconMapChange(ServiceDefinition def, RconServerStatus st)
    {
        if (string.IsNullOrWhiteSpace(st.Map) || string.IsNullOrWhiteSpace(st.Mode)) return;
        var key = st.Map + "|" + st.Mode;
        if (!string.Equals(_lastRconDefId, def.Id, StringComparison.OrdinalIgnoreCase))
        {
            _lastRconDefId = def.Id;
            _lastRconMapKey = key;
            return;
        }
        if (_lastRconMapKey.Length > 0 && !string.Equals(_lastRconMapKey, key, StringComparison.Ordinal))
        {
            var text = T("notify.map_changed_text", MapCatalog.MapName(def.GameKey, st.Map), MapCatalog.ModeName(def.GameKey, st.Mode));
            Notify(T("notify.map_changed_title"), text);
            AppendLog(text);
            AppendRconOutput(text);
        }
        _lastRconMapKey = key;
    }

    private void UpdateMapListMarkersFromSnapshot(RconSnapshot snap)
    {
        var matches = !_mapListDirty && MapListMatchesSnapshot(snap);
        var cur = matches && snap.CurrentIndex >= 0 && snap.CurrentIndex < _mapListEntries.Count ? snap.CurrentIndex : -1;
        var nxt = matches && snap.NextIndex >= 0 && snap.NextIndex < _mapListEntries.Count ? snap.NextIndex : -1;
        if (cur == _rconCurrentIndex && nxt == _rconNextIndex) return;
        _rconCurrentIndex = cur;
        _rconNextIndex = nxt;
        if (!_mapListDragging) RefreshMapListItems(MapListEntriesBox.SelectedIndex);
    }

    private async Task CheckMapListDiskChangeAsync()
    {
        if (_busy || _mapListDragging) return;
        var def = SelectedRconDef();
        var root = _profile?.Root;
        if (def is null || _profile is null || string.IsNullOrEmpty(root) || _manager is null) return;
        var stamp = MapListDiskStamp(root, def);
        if (stamp.Length == 0) return;
        if (_mapListDiskStamp.Length == 0)
        {
            _mapListDiskStamp = stamp;
            return;
        }
        if (string.Equals(stamp, _mapListDiskStamp, StringComparison.Ordinal)) return;
        if (_mapListDirty)
        {
            if (!_mapListExternalNotified)
            {
                _mapListExternalNotified = true;
                AppendRconOutput("! " + T("maplist.external_unsaved"));
            }
            return;
        }
        RefreshRconMapList();
        var running = IsRconServerRunning(def);
        if (running)
        {
            var result = await RconControlService.ReloadMapListAsync(def, _settings.Language);
            var text = result.Ok ? T("maplist.external_applied") : "! " + result.Message;
            AppendRconOutput(text);
            AppendLog(result.Ok ? T("maplist.external_applied") : result.Message);
            if (result.Ok) await RefreshRconStatusAsync(true);
        }
        else
        {
            var text = T("maplist.external_reloaded");
            AppendRconOutput(text);
            AppendLog(text);
        }
    }

    private async void OnRconMapLoadClick(object? sender, RoutedEventArgs e)
    {
        var def = SelectedRconDef();
        if (def is null || _profile is null || _manager is null || _busy) return;
        RefreshRconMapList();
        SetBusy(true);
        try
        {
            var result = await RconControlService.ReloadMapListAsync(def, _settings.Language);
            AppendRconOutput(result.Ok ? result.Message : "! " + result.Message);
            AppendLog(result.Message);
        }
        catch (Exception ex)
        {
            AppendRconOutput("! " + ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
        await RefreshRconStatusAsync(true);
    }

    private async void OnRconMapSaveClick(object? sender, RoutedEventArgs e)
    {
        var def = SelectedRconDef();
        if (def is null || _manager is null || _busy) return;
        SetBusy(true);
        try
        {
            var result = await RconControlService.SaveMapListAsync(def, _settings.Language);
            AppendRconOutput(result.Ok ? result.Message : "! " + result.Message);
            AppendLog(result.Message);
            if (result.Ok) RefreshRconMapList();
        }
        catch (Exception ex)
        {
            AppendRconOutput("! " + ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
        await RefreshRconStatusAsync(true);
    }

    private async void OnRconSayClick(object? sender, RoutedEventArgs e)
    {
        var def = SelectedRconDef();
        if (def is null || _manager is null || _busy) return;
        var text = (RconSayBox.Text ?? "").Trim();
        SetBusy(true);
        try
        {
            var result = await RconControlService.SayAsync(def, text, _settings.Language);
            AppendRconOutput(result.Ok ? result.Message : "! " + result.Message);
            if (result.Ok)
            {
                RconSayBox.Text = "";
                AppendLog(result.Message);
            }
        }
        catch (Exception ex)
        {
            AppendRconOutput("! " + ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
        await RefreshRconStatusAsync(true);
    }

    private async void OnRconKickClick(object? sender, RoutedEventArgs e) => await RunRconPlayerCommandAsync("kick");

    private async void OnRconBanClick(object? sender, RoutedEventArgs e) => await RunRconPlayerCommandAsync("ban");

    private async void OnRconKillClick(object? sender, RoutedEventArgs e) => await RunRconPlayerCommandAsync("kill");

    private async Task RunRconPlayerCommandAsync(string kind)
    {
        var def = SelectedRconDef();
        if (def is null || _manager is null || _busy) return;
        var player = SelectedRconPlayerName();
        if (player.Length == 0)
        {
            AppendRconOutput("! " + T("rcon.err_player_empty"));
            return;
        }
        SetBusy(true);
        try
        {
            OperationResult result;
            if (kind == "ban")
            {
                var ok = await ConfirmAsync(T("rcon.ban_confirm_title"), T("rcon.ban_confirm_text", player), T("rcon.ban_button"));
                if (!ok) return;
                result = await RconControlService.BanAsync(def, player, "", _settings.Language);
            }
            else if (kind == "kill")
                result = await RconControlService.KillAsync(def, player, _settings.Language);
            else
                result = await RconControlService.KickAsync(def, player, "", _settings.Language);
            AppendRconOutput(result.Ok ? result.Message : "! " + result.Message);
            AppendLog(result.Message);
        }
        catch (Exception ex)
        {
            AppendRconOutput("! " + ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
        await RefreshRconStatusAsync(true);
    }

    private async void OnRconChangePasswordClick(object? sender, RoutedEventArgs e)
    {
        var def = SelectedRconDef();
        var root = _profile?.Root;
        if (def is null || _profile is null || _manager is null || _busy || string.IsNullOrEmpty(root)) return;
        var pwd = (RconNewPasswordBox.Text ?? "").Trim();
        if (!ServerSettingsService.IsValidPassword(pwd))
        {
            AppendRconOutput("! " + T("rcon.password_invalid"));
            return;
        }
        if (string.Equals(pwd, def.RconPassword, StringComparison.Ordinal))
        {
            AppendRconOutput("! " + T("rcon.err_password_same"));
            return;
        }
        var running = IsRconServerRunning(def);
        var reported = false;
        SetBusy(true);
        var output = "";
        try
        {
            if (running)
            {
                var runtime = await RconControlService.ChangePasswordAsync(def, pwd, _settings.Language);
                if (!runtime.Ok)
                {
                    output = T("rcon.password_server_failed", runtime.Message);
                }
                else
                {
                    var result = ServerSettingsService.ChangeAdminPassword(root, def, pwd, _settings.Language);
                    if (result.Ok)
                    {
                        output = T("rcon.password_ok");
                        RconNewPasswordBox.Text = "";
                        Notify(T("rcon.quick_title"), output);
                        AppendRconOutput(output);
                        AppendLog(output);
                        reported = true;
                        InitializeProfile();
                        ShowPage("rcon");
                    }
                    else
                    {
                        output = "! " + result.Message;
                    }
                }
            }
            else
            {
                var result = ServerSettingsService.ChangeAdminPassword(root, def, pwd, _settings.Language);
                if (result.Ok)
                {
                    output = T("rcon.password_saved_restart");
                    RconNewPasswordBox.Text = "";
                    AppendRconOutput(output);
                    AppendLog(output);
                    reported = true;
                    InitializeProfile();
                    ShowPage("rcon");
                }
                else
                {
                    output = "! " + result.Message;
                }
            }
        }
        catch (Exception ex)
        {
            output = "! " + ex.Message;
        }
        finally
        {
            SetBusy(false);
        }
        if (!reported)
        {
            AppendRconOutput(output);
            AppendLog(output);
        }
    }

    private async void OnRconRefreshClick(object? sender, RoutedEventArgs e) => await RefreshRconStatusAsync();

    private async void OnRconNextMapClick(object? sender, RoutedEventArgs e) =>
        await RunRconActionAsync(RconControlService.RunNextRoundAsync);

    private async void OnRconRestartRoundClick(object? sender, RoutedEventArgs e) =>
        await RunRconActionAsync(RconControlService.RestartRoundAsync);

    private async void OnRconEndRoundClick(object? sender, RoutedEventArgs e) =>
        await RunRconActionAsync(RconControlService.EndRoundAsync);

    private async Task RunRconActionAsync(Func<ServiceDefinition, string, Task<OperationResult>> action)
    {
        var def = SelectedRconDef();
        if (def is null || _manager is null || _busy) return;
        SetBusy(true);
        try
        {
            var result = await action(def, _settings.Language);
            AppendRconOutput(result.Ok ? result.Message : "! " + result.Message);
        }
        catch (Exception ex)
        {
            AppendRconOutput("! " + ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
        await RefreshRconStatusAsync();
    }

    private async Task RefreshRconStatusAsync(bool silent = false)
    {
        var def = SelectedRconDef();
        if (def is null || _manager is null)
        {
            RconStatusText.Text = T("rcon.status_no_server");
            RconPlayersText.Text = "";
            return;
        }
        if (_rconStatusLoading) return;
        _rconStatusLoading = true;
        if (!silent) RconStatusText.Text = T("rcon.status_loading");
        try
        {
            var snap = await RconControlService.RefreshAsync(def, _settings.Language);
            if (!ReferenceEquals(def, SelectedRconDef())) return;
            if (!snap.Ok || snap.Status is null)
            {
                RconStatusText.Text = snap.Message;
                RconPlayersText.Text = "";
                return;
            }
            var st = snap.Status;
            var parts = new List<string>
            {
                T("rcon.status_map", MapCatalog.MapName(def.GameKey, st.Map), MapCatalog.ModeName(def.GameKey, st.Mode)),
                T("rcon.status_players", st.Players, st.MaxPlayers),
            };
            if (snap.Rotation.Count > 0 && snap.CurrentIndex >= 0 && snap.CurrentIndex < snap.Rotation.Count)
            {
                var cur = snap.Rotation[snap.CurrentIndex];
                parts.Add(T("rcon.status_rotation", snap.CurrentIndex + 1, snap.Rotation.Count, MapCatalog.MapName(def.GameKey, cur.Map), MapCatalog.ModeName(def.GameKey, cur.Mode)));
            }
            if (snap.NextIndex >= 0 && snap.NextIndex < snap.Rotation.Count)
            {
                var nx = snap.Rotation[snap.NextIndex];
                parts.Add(T("rcon.status_next", MapCatalog.MapName(def.GameKey, nx.Map), MapCatalog.ModeName(def.GameKey, nx.Mode)));
            }
            if (st.RoundTime > 0) parts.Add(T("rcon.status_time", st.RoundTime / 60, st.RoundTime % 60));
            RconStatusText.Text = string.Join(" · ", parts);
            RconPlayersText.Text = FormatRconPlayers(snap.Players);
            _lastRconSnapshotAt = DateTime.Now;
            RconUpdatedText.Text = T("rcon.status_updated", _lastRconSnapshotAt.ToString("HH:mm:ss"));
            UpdateRconPlayerPickCombo(snap.Players);
            HandleRconMapChange(def, st);
            UpdateMapListMarkersFromSnapshot(snap);
        }
        catch (Exception ex)
        {
            RconStatusText.Text = T("rcon.err_failed", ex.Message);
            RconPlayersText.Text = "";
        }
        finally
        {
            _rconStatusLoading = false;
        }
    }

    private string FormatRconPlayers(List<RconPlayerRow> players)
    {
        if (players.Count == 0) return T("rcon.players_empty");
        var lines = new List<string> { T("rcon.players_header") };
        foreach (var p in players.OrderByDescending(p => p.Score))
        {
            var team = p.TeamId switch
            {
                1 => T("rcon.team_1"),
                2 => T("rcon.team_2"),
                _ => p.TeamId.ToString(),
            };
            var name = p.Name.Length <= 24 ? p.Name : p.Name.Substring(0, 23) + "…";
            lines.Add(string.Format("{0,-24} {1,-10} {2,3}/{3,-3} {4,5} {5,4}ms", name, team, p.Kills, p.Deaths, p.Score, p.Ping));
        }
        return string.Join("\n", lines);
    }

    private void AppendRconOutput(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        foreach (var line in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            _rconLines.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + line);
        if (_rconLines.Count > 300) _rconLines.RemoveRange(0, _rconLines.Count - 300);
        RconOutputText.Text = string.Join(Environment.NewLine, _rconLines);
    }

    private async void OnRconTestClick(object? sender, RoutedEventArgs e)
    {
        var def = SelectedRconDef();
        if (def is null || _manager is null || _busy) return;
        SetBusy(true);
        AppendRconOutput("> serverInfo (" + def.Label + ")");
        try
        {
            var result = await FrostbiteRcon.QueryAsync(def, "serverInfo", _settings.Language, 6000);
            AppendRconOutput(result.Ok ? result.Message : "! " + result.Message);
        }
        catch (Exception ex)
        {
            AppendRconOutput("! " + ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnRconSendClick(object? sender, RoutedEventArgs e)
    {
        var def = SelectedRconDef();
        var command = (RconCommandBox.Text ?? "").Trim();
        if (def is null || _manager is null || _busy || command.Length == 0) return;
        SetBusy(true);
        AppendRconOutput("> " + command);
        try
        {
            var result = await FrostbiteRcon.QueryAsync(def, command, _settings.Language, 8000);
            AppendRconOutput(result.Ok ? (string.IsNullOrEmpty(result.Message) ? T("rcon.empty_response") : result.Message) : "! " + result.Message);
        }
        catch (Exception ex)
        {
            AppendRconOutput("! " + ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void OnMapListReloadClick(object? sender, RoutedEventArgs e) => RefreshRconMapList();

    private void OnMapListSaveClick(object? sender, RoutedEventArgs e)
    {
        var def = SelectedRconDef();
        if (def is null || _profile is null || _busy) return;
        var text = MapListService.FormatEntries(def.GameKey, _mapListEntries);
        var result = MapListService.Save(_profile.Root, def, text, _settings.Language);
        AppendLog(result.Message);
        AppendRconOutput(result.Message);
        if (result.Ok) RefreshRconMapList();
    }

    // ── История настроек ───────────────────────────────────────────────────
    private void RefreshBackups()
    {
        BackupsPanel.Children.Clear();
        var root = _profile?.Root;
        if (string.IsNullOrEmpty(root))
        {
            BackupsEmptyText.IsVisible = true;
            return;
        }
        var list = SettingsBackupService.List(root);
        BackupsEmptyText.IsVisible = list.Count == 0;
        foreach (var b in list.Take(15))
        {
            var row = new Border
            {
                Background = Brush.Parse("#0d1119"),
                BorderBrush = Brush.Parse("#1b2331"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 6),
            };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
            var text = new TextBlock
            {
                Text = b.CreatedAt.ToString("dd.MM.yyyy HH:mm:ss") + " · " + (string.IsNullOrEmpty(b.ServerLabel) ? b.ServerId : b.ServerLabel) + " · " + ReasonText(b.Reason) + " · " + T("backup.files", b.Files.Count),
                Foreground = Brush.Parse("#c3cede"),
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
            };
            Grid.SetColumn(text, 0);
            grid.Children.Add(text);
            var restore = new Button { Content = T("backup.restore"), FontSize = 12, MinWidth = 104, IsEnabled = !_busy, Tag = b.Id };
            restore.Classes.Add("ghost");
            var snapshotId = b.Id;
            var serverLabel = string.IsNullOrEmpty(b.ServerLabel) ? b.ServerId : b.ServerLabel;
            var created = b.CreatedAt;
            restore.Click += (_, _) => _ = OnRestoreBackupClickAsync(snapshotId, serverLabel, created);
            Grid.SetColumn(restore, 1);
            grid.Children.Add(restore);
            row.Child = grid;
            BackupsPanel.Children.Add(row);
        }
    }

    private string ReasonText(string reason) => reason switch
    {
        "before-save" => T("backup.reason.save"),
        "before-restore" => T("backup.reason.restore"),
        "before-mod" => T("backup.reason.mod"),
        _ => reason,
    };

    private void OnRefreshBackupsClick(object? sender, RoutedEventArgs e) => RefreshBackups();

    private async Task OnRestoreBackupClickAsync(string snapshotId, string serverLabel, DateTime created)
    {
        if (_profile is null || _busy) return;
        var ok = await ConfirmAsync(T("backup.confirm_title"),
            T("backup.confirm_text", serverLabel, created.ToString("dd.MM.yyyy HH:mm:ss")),
            T("backup.restore"));
        if (!ok) return;
        SetBusy(true);
        try
        {
            var result = SettingsBackupService.Restore(_profile.Root, snapshotId, _settings.Language);
            AppendLog(result.Message);
            if (result.Ok) Notify(T("backup.restored_title"), result.Message);
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
        InitializeProfile();
        ShowPage("settings");
    }

    // ── Клиентские файлы ───────────────────────────────────────────────────
    private string CurrentClientGame()
    {
        var idx = ClientGameCombo.SelectedIndex;
        return idx >= 0 && idx < ClientGameKeys.Length ? ClientGameKeys[idx] : "bf3";
    }

    private static string ClientZipName(string game) => game switch
    {
        "bf4" => "BF4-Client.zip",
        "bfh" => "BFH-Client.zip",
        "mohw" => "MOHW-Client.zip",
        "bc2" => "BC2-Client.zip",
        _ => "BF3-Client.zip",
    };

    private void LoadClientDirForSelection()
    {
        var game = CurrentClientGame();
        var dir = "";
        if (_settings.ClientDirs is not null) _settings.ClientDirs.TryGetValue(game, out dir);
        ClientDirBox.Text = dir ?? "";
    }

    private void OnClientGameChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_clientComboSyncing) return;
        LoadClientDirForSelection();
    }

    private async void OnClientBrowseClick(object? sender, RoutedEventArgs e)
    {
        if (_profile is null || _busy) return;
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = T("clients.pick_folder"),
                AllowMultiple = false,
            });
            var folder = folders.FirstOrDefault();
            if (folder is null) return;
            var local = folder.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(local)) return;
            ClientDirBox.Text = local;
            SaveClientDir(CurrentClientGame(), local);
            RunClientCheck();
        }
        catch (Exception ex)
        {
            ClientResultText.Text = T("clients.err_picker", ex.Message);
        }
    }

    private void SaveClientDir(string game, string dir)
    {
        _settings.ClientDirs ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _settings.ClientDirs[game] = dir;
        SettingsStore.Save(_settings);
    }

    private void OnClientCheckClick(object? sender, RoutedEventArgs e) => RunClientCheck();

    private ClientFilesCheck? RunClientCheck()
    {
        if (_profile is null)
        {
            ClientResultText.Text = T("clients.err_no_root");
            return null;
        }
        var game = CurrentClientGame();
        var dir = (ClientDirBox.Text ?? "").Trim().Trim('"');
        var check = ClientFilesService.Check(_profile.Root, game, dir);
        if (!check.SourceExists)
        {
            ClientResultText.Text = T("clients.err_no_source", check.SourceDir);
            return check;
        }
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
        {
            ClientResultText.Text = T("clients.err_no_target", dir);
            return check;
        }
        var sb = new StringBuilder();
        sb.AppendLine(T(check.AllOk ? "clients.all_ok" : "clients.check_summary", check.Items.Count, check.Missing, check.Outdated));
        sb.AppendLine(T("clients.target_dir", dir));
        foreach (var item in check.Items.Where(i => !i.UpToDate).Take(40))
            sb.AppendLine("  " + T(item.TargetExists ? "clients.state.update" : "clients.state.missing", item.RelativePath));
        if (check.AllOk)
            foreach (var item in check.Items.Take(40))
                sb.AppendLine("  " + T("clients.state.ok", item.RelativePath));
        ClientResultText.Text = sb.ToString().TrimEnd();
        return check;
    }

    private async void OnClientCopyClick(object? sender, RoutedEventArgs e)
    {
        if (_profile is null || _busy) return;
        var game = CurrentClientGame();
        var dir = (ClientDirBox.Text ?? "").Trim().Trim('"');
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
        {
            ClientResultText.Text = T("clients.err_no_target", dir);
            return;
        }
        var gameLabel = ClientGameCombo.SelectedItem as string ?? game;
        var ok = await ConfirmAsync(T("clients.confirm_title"), T("clients.confirm_text", gameLabel, dir) + "\n\n" + T("clients.versions_remind"), T("clients.copy_button"));
        if (!ok) return;
        SetBusy(true);
        var copyMessage = "";
        var copiedOk = false;
        try
        {
            var result = ClientFilesService.Copy(_profile.Root, game, dir, _settings.Language);
            AppendLog(result.Message);
            copyMessage = result.Message;
            if (result.Ok)
            {
                SaveClientDir(game, dir);
                copiedOk = true;
            }
        }
        catch (Exception ex)
        {
            copyMessage = T("clients.copy_failed", ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
        RunClientCheck();
        if (copyMessage.Length > 0) ClientResultText.Text = copyMessage + Environment.NewLine + Environment.NewLine + ClientResultText.Text;
        if (copiedOk) await ShowClientReminderAsync(gameLabel);
    }

    private async Task ShowClientReminderAsync(string gameLabel)
    {
        var ip = _settings.HostIp;
        if (string.IsNullOrWhiteSpace(ip)) ip = _lastReport?.Network.PrimaryIp ?? "";
        if (string.IsNullOrWhiteSpace(ip)) ip = T("clients.remind_this_pc");
        await NoticeAsync(T("clients.remind_title"), T("clients.remind_text", gameLabel, ip) + "\n\n" + T("clients.versions_remind"), T("clients.remind_ok"));
    }

    private async Task NoticeAsync(string title, string message, string buttonLabel)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 600,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Background = Brush.Parse("#0c0e13"),
        };
        var panel = new StackPanel { Margin = new Thickness(18), Spacing = 10 };
        panel.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 17,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#e7ebf2"),
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush.Parse("#b7c3d6"),
            FontSize = 13,
        });
        var button = new Button
        {
            Content = buttonLabel,
            MinWidth = 130,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0),
        };
        button.Classes.Add("primary");
        button.Click += (_, _) => dialog.Close();
        panel.Children.Add(button);
        dialog.Content = panel;
        await dialog.ShowDialog(this);
    }

    private async void OnRemoteClientCheckClick(object? sender, RoutedEventArgs e)
    {
        if (_profile is null || _busy) return;
        var game = CurrentClientGame();
        var gameLabel = ClientGameCombo.SelectedItem as string ?? game;
        var profileRoot = _profile.Root;

        var dialog = new Window
        {
            Title = T("clients.remote_title"),
            Width = 660,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Background = Brush.Parse("#0c0e13"),
        };
        var panel = new StackPanel { Margin = new Thickness(18), Spacing = 10 };
        panel.Children.Add(new TextBlock
        {
            Text = T("clients.remote_title"),
            FontSize = 17,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#e7ebf2"),
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(new TextBlock
        {
            Text = T("clients.remote_intro", gameLabel),
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush.Parse("#b7c3d6"),
            FontSize = 13,
        });

        var hints = new Border
        {
            Background = Brush.Parse("#10141d"),
            BorderBrush = Brush.Parse("#1b2331"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 10),
        };
        var hintsPanel = new StackPanel { Spacing = 6 };
        hintsPanel.Children.Add(new TextBlock
        {
            Text = T("clients.remote_hints_title"),
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#d8e0ec"),
        });
        foreach (var key in new[] { "clients.remote_hint_share", "clients.remote_hint_path", "clients.remote_hint_auth", "clients.remote_hint_net", "clients.remote_hint_copy" })
        {
            hintsPanel.Children.Add(new TextBlock
            {
                Text = T(key),
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush.Parse("#a9b7cc"),
                FontSize = 12.5,
            });
        }
        hints.Child = hintsPanel;
        panel.Children.Add(hints);

        panel.Children.Add(new TextBlock
        {
            Text = T("clients.remote_path_label"),
            Foreground = Brush.Parse("#c3cede"),
            FontSize = 12.5,
        });
        var pathBox = new TextBox
        {
            PlaceholderText = T("clients.remote_placeholder"),
        };
        var currentDir = (ClientDirBox.Text ?? "").Trim().Trim('"');
        if (currentDir.StartsWith(@"\\", StringComparison.Ordinal)) pathBox.Text = currentDir;
        panel.Children.Add(pathBox);

        var resultText = new SelectableTextBlock
        {
            Text = "",
            Foreground = Brush.Parse("#a9b7cc"),
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false,
        };
        panel.Children.Add(resultText);

        var netHost = string.IsNullOrWhiteSpace(_settings.HostIp) ? "localhost" : _settings.HostIp.Trim();
        var zipUrl = $"http://{netHost}/download/{ClientZipName(game)}";
        var downloadsUrl = $"http://{netHost}/index.php?action=downloads4";
        panel.Children.Add(new TextBlock
        {
            Text = T("clients.remote_downloads_hint"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush.Parse("#b7c3d6"),
            FontSize = 12.5,
        });
        var zipRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        var zipText = new SelectableTextBlock
        {
            Text = zipUrl,
            Foreground = Brush.Parse("#9cc4ff"),
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var copyLinkBtn = new Button { Content = T("clients.remote_copy_link"), FontSize = 12 };
        copyLinkBtn.Classes.Add("ghost");
        copyLinkBtn.Click += async (_, _) =>
        {
            try
            {
                var clipboard = TopLevel.GetTopLevel(dialog)?.Clipboard;
                if (clipboard is null) return;
                await clipboard.SetTextAsync(zipUrl);
                copyLinkBtn.Content = T("clients.remote_link_copied");
            }
            catch { }
        };
        zipRow.Children.Add(zipText);
        zipRow.Children.Add(copyLinkBtn);
        panel.Children.Add(zipRow);
        panel.Children.Add(new SelectableTextBlock
        {
            Text = downloadsUrl,
            Foreground = Brush.Parse("#7f8da3"),
            FontFamily = new FontFamily("Consolas"),
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
        });

        var lastCheckedDir = "";
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 4, 0, 0),
        };
        var closeBtn = new Button { Content = T("clients.remote_close"), MinWidth = 110 };
        closeBtn.Classes.Add("ghost");
        closeBtn.Click += (_, _) => dialog.Close();
        var copyBtn = new Button { Content = T("clients.remote_copy_button"), MinWidth = 170, IsEnabled = false };
        copyBtn.Classes.Add("ghost");
        var checkBtn = new Button { Content = T("clients.remote_check"), MinWidth = 150 };
        checkBtn.Classes.Add("primary");
        buttons.Children.Add(closeBtn);
        buttons.Children.Add(copyBtn);
        buttons.Children.Add(checkBtn);
        panel.Children.Add(buttons);

        pathBox.TextChanged += (_, _) =>
        {
            lastCheckedDir = "";
            copyBtn.IsEnabled = false;
        };

        checkBtn.Click += async (_, _) =>
        {
            var dir = (pathBox.Text ?? "").Trim().Trim('"');
            if (dir.Length == 0)
            {
                resultText.Text = T("clients.remote_err_empty");
                resultText.IsVisible = true;
                return;
            }
            checkBtn.IsEnabled = false;
            copyBtn.IsEnabled = false;
            lastCheckedDir = "";
            resultText.IsVisible = true;
            resultText.Text = T("clients.remote_checking");
            try
            {
                var check = await Task.Run(() => ClientFilesService.Check(profileRoot, game, dir));
                if (!check.SourceExists)
                {
                    resultText.Text = T("clients.err_no_source", check.SourceDir);
                    return;
                }
                if (!Directory.Exists(dir))
                {
                    resultText.Text = T("clients.remote_not_found", dir);
                    return;
                }
                var sb = new StringBuilder();
                sb.AppendLine(T(check.AllOk ? "clients.all_ok" : "clients.check_summary", check.Items.Count, check.Missing, check.Outdated));
                sb.AppendLine(T("clients.target_dir", dir));
                foreach (var item in check.Items.Where(i => !i.UpToDate).Take(40))
                    sb.AppendLine("  " + T(item.TargetExists ? "clients.state.update" : "clients.state.missing", item.RelativePath));
                if (check.AllOk)
                    foreach (var item in check.Items.Take(40))
                        sb.AppendLine("  " + T("clients.state.ok", item.RelativePath));
                ClientDirBox.Text = dir;
                SaveClientDir(game, dir);
                lastCheckedDir = dir;
                copyBtn.IsEnabled = !check.AllOk;
                sb.AppendLine();
                sb.AppendLine(T("clients.remote_saved", dir));
                resultText.Text = sb.ToString().TrimEnd();
            }
            catch (Exception ex)
            {
                resultText.Text = T("clients.remote_failed", ex.Message);
            }
            finally
            {
                checkBtn.IsEnabled = true;
            }
        };

        copyBtn.Click += async (_, _) =>
        {
            var dir = lastCheckedDir;
            if (dir.Length == 0) return;
            var ok = await ConfirmAsync(T("clients.remote_copy_confirm_title"), T("clients.remote_copy_confirm_text", gameLabel, dir), T("clients.remote_copy_button"));
            if (!ok) return;
            checkBtn.IsEnabled = false;
            copyBtn.IsEnabled = false;
            resultText.IsVisible = true;
            resultText.Text = T("clients.remote_copying", dir);
            OperationResult copyResult;
            try
            {
                copyResult = await Task.Run(() => ClientFilesService.Copy(profileRoot, game, dir, _settings.Language));
            }
            catch (Exception ex)
            {
                copyResult = OperationResult.Failure(T("clients.copy_failed", ex.Message));
            }
            AppendLog(copyResult.Message);
            if (copyResult.Ok)
            {
                SaveClientDir(game, dir);
                var recheck = await Task.Run(() => ClientFilesService.Check(profileRoot, game, dir));
                var sb = new StringBuilder();
                sb.AppendLine(copyResult.Message);
                sb.AppendLine(T(recheck.AllOk ? "clients.all_ok" : "clients.check_summary", recheck.Items.Count, recheck.Missing, recheck.Outdated));
                resultText.Text = sb.ToString().TrimEnd();
                copyBtn.IsEnabled = !recheck.AllOk;
                checkBtn.IsEnabled = true;
                await ShowClientReminderAsync(gameLabel);
            }
            else
            {
                resultText.Text = copyResult.Message;
                copyBtn.IsEnabled = true;
                checkBtn.IsEnabled = true;
            }
        };

        dialog.Content = panel;
        await dialog.ShowDialog(this);
    }

    private async Task RefreshDiagnosticsAsync()
    {
        if (_profile is null || _manager is null || _diagRefreshing) return;
        _diagRefreshing = true;
        RefreshDiagnosticsButton.IsEnabled = false;
        DiagPortsSummary.Text = T("diag.loading");
        try
        {
            var report = await DiagnosticsService.RunAsync(_profile, _settings);
            _lastReport = report;
            RenderDiagnostics(report);
            UpdateDiagnosticBadge(report);
            MaybeNotifyStartupPortConflicts(report);
        }
        catch (Exception ex)
        {
            DiagPortsSummary.Text = T("diag.error", ex.Message);
        }
        finally
        {
            _diagRefreshing = false;
            RefreshDiagnosticsButton.IsEnabled = !_busy && _manager is not null;
        }
    }

    private async void OnRefreshDiagnosticsClick(object? sender, RoutedEventArgs e)
    {
        if (_manager is null || _busy) return;
        await RefreshDiagnosticsAsync();
    }

    private void UpdateDiagnosticBadge(DiagnosticReport report)
    {
        var foreignPorts = report.Ports.Count(p => p.InUse && !p.IsOurs);
        var mysqlLoginBad = report.Mysql.PortOpen && report.Mysql.LoginChecked && !report.Mysql.LoginOk &&
                            !report.Ports.Any(p => p.ServiceId == "mysql" && p.InUse && !p.IsOurs);
        var networkBad = (!report.Network.IpMatches || !report.Network.ServerPathOk) ? 1 : 0;
        var count = foreignPorts + (mysqlLoginBad ? 1 : 0) + networkBad;
        DiagBadge.IsVisible = count > 0;
        DiagBadgeText.Text = count > 9 ? "9+" : count.ToString();
    }

    private void MaybeNotifyStartupPortConflicts(DiagnosticReport report)
    {
        if (_startupPortToastShown) return;
        _startupPortToastShown = true;
        var conflicts = report.Ports.Where(p => p.InUse && !p.IsOurs).ToList();
        if (conflicts.Count == 0) return;
        var ports = string.Join(", ", conflicts.Take(8).Select(p => p.Port.ToString()));
        if (conflicts.Count > 8) ports += "…";
        Notify(T("notify.ports_title"), T("notify.ports_text", ports), true);
    }

    private async void OnCopyReportClick(object? sender, RoutedEventArgs e)
    {
        if (_lastReport is null) return;
        try
        {
            var text = BuildDiagnosticReportText(_lastReport);
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is null) throw new InvalidOperationException("clipboard unavailable");
            await clipboard.SetTextAsync(text);
            AppendLog(T("diag.report_copied"));
        }
        catch (Exception ex)
        {
            AppendLog(T("diag.report_copy_failed", ex.Message));
        }
    }

    private async void OnSaveReportClick(object? sender, RoutedEventArgs e)
    {
        if (_lastReport is null) return;
        try
        {
            var text = BuildDiagnosticReportText(_lastReport);
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = T("diag.save_report_title"),
                SuggestedFileName = "bf-portable-diagnostics-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt",
                DefaultExtension = "txt",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("Text") { Patterns = new[] { "*.txt" } },
                },
            });
            if (file is null) return;
            await using var stream = await file.OpenWriteAsync();
            await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            await writer.WriteAsync(text);
            AppendLog(T("diag.report_saved", file.Path.ToString()));
        }
        catch (Exception ex)
        {
            AppendLog(T("diag.report_save_failed", ex.Message));
        }
    }

    private async void OnSelfTestClick(object? sender, RoutedEventArgs e)
    {
        if (_profile is null || _manager is null || _busy) return;
        SetBusy(true);
        SelfTestButton.IsEnabled = false;
        SelfTestStatus.Text = T("selftest.running");
        SelfTestResultBorder.IsVisible = false;
        SelfTestResult.Text = "";
        try
        {
            var root = _profile.Root;
            (List<string> Lines, bool Ok) selfTestHolder = (null!, false);
            var lines = await Task.Run(() =>
            {
                var result = SmokeTestService.Run(root, out var ok);
                selfTestHolder = (result, ok);
                return result;
            });
            var selfTestOk = selfTestHolder.Ok;
            var text = string.Join(Environment.NewLine, lines);
            SelfTestResult.Text = text;
            SelfTestResultBorder.IsVisible = true;
            SelfTestStatus.Text = selfTestOk ? T("selftest.done_ok") : T("selftest.done_fail");
            AppendLog(selfTestOk ? T("selftest.logged_ok") : T("selftest.logged_fail"));
            AppendLog(text);
        }
        catch (Exception ex)
        {
            SelfTestStatus.Text = T("selftest.failed", ex.Message);
            SelfTestResult.Text = ex.Message;
            SelfTestResultBorder.IsVisible = true;
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
            SelfTestButton.IsEnabled = !_busy && _profile is not null;
        }
    }

    private async Task RunAutoSelfTestAsync()
    {
        if (_profile is null) return;
        try
        {
            var root = _profile.Root;
            AppendLog(T("selftest.auto_started"));
            var lines = await Task.Run(() =>
            {
                var result = SmokeTestService.Run(root, out var ok);
                return (Lines: result, Ok: ok);
            });
            foreach (var line in lines.Lines) AppendLog(line);
            if (lines.Ok)
            {
                AppendLog(T("selftest.auto_passed"));
            }
            else
            {
                AppendLog(T("selftest.auto_failed"));
                Notify(T("selftest.done_fail"), T("selftest.auto_failed"), true);
            }
        }
        catch (Exception ex)
        {
            AppendLog(T("selftest.failed", ex.Message));
        }
    }

    private string BuildDiagnosticReportText(DiagnosticReport report) => DiagnosticsReportText.Build(report, _profile, _settings);

    private async void OnRepairMysqlClick(object? sender, RoutedEventArgs e)
    {
        if (_profile is null || _manager is null || _busy) return;
        SetBusy(true);
        try
        {
            var result = await MysqlRepairService.RepairAsync(_profile, _settings, _manager);
            AppendLog(result.Message);
            await RefreshStatusesAsync();
            await RefreshDiagnosticsAsync();
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnFixNetworkClick(object? sender, RoutedEventArgs e)
    {
        if (_profile is null || _busy) return;
        SetBusy(true);
        try
        {
            var result = await DiagnosticsService.ApplyNetworkFixAsync(_profile, _settings);
            var is2025 = _profile.Id == "2025";
            AppendLog(result.Ok
                ? T(is2025 ? "diag.network_fixed_2025" : "diag.network_fixed", result.Message, _profile.Root)
                : T("diag.network_fix_failed", result.Message));
            await RefreshDiagnosticsAsync();
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnCreateFirewallClick(object? sender, RoutedEventArgs e)
    {
        if (_profile is null || _busy) return;
        SetBusy(true);
        try
        {
            var result = await Elevation.RunTaskAsync("firewall", _profile.Root);
            if (result.Ok) AppendLog(T("diag.firewall_created"));
            else if (result.Message == Elevation.CancelledMessage) AppendLog(T("diag.uac_cancelled"));
            else AppendLog(T("diag.firewall_failed"));
            await RefreshDiagnosticsAsync();
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnStopPortOwnerClick(object? sender, RoutedEventArgs e)
    {
        if (_manager is null || _busy) return;
        if (sender is not Button button || button.Tag is not PortDiagnostic diag) return;
        NoteManualStopForSelectable();
        SetBusy(true);
        AppendLog(T("log.header.stop_port", diag.Port));
        try
        {
            var result = await _manager.StopAsync(diag.ServiceId);
            AppendLog(result.Message);
            await RefreshDiagnosticsAsync();
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private static bool IsForeignMysql(PortDiagnostic p)
    {
        return string.Equals(p.ServiceId, "mysql", StringComparison.OrdinalIgnoreCase) &&
               (string.Equals(p.ProcessName, "mysqld", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.ProcessName, "mariadbd", StringComparison.OrdinalIgnoreCase));
    }

    private async void OnStopForeignMysqlClick(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (sender is not Button button || button.Tag is not PortDiagnostic diag) return;
        SetBusy(true);
        try
        {
            var serviceName = await DiagnosticsService.FindWindowsServiceNameAsync(diag.Pid);
            var warning = T("diag.foreign_mysql_warning", diag.Port,
                string.IsNullOrEmpty(diag.ProcessName) ? "?" : diag.ProcessName + ".exe",
                diag.Pid,
                string.IsNullOrEmpty(diag.ProcessPath) ? "?" : diag.ProcessPath);
            if (!string.IsNullOrWhiteSpace(serviceName))
                warning += "\n\n" + T("diag.foreign_mysql_service", serviceName);
            if (!await ConfirmAsync(T("diag.foreign_mysql_title"), warning, T("diag.foreign_mysql_confirm"))) return;

            AppendLog(T("log.header.stop_foreign_mysql", diag.Pid));
            var result = string.IsNullOrWhiteSpace(serviceName)
                ? await DiagnosticsService.StopForeignMysqlAsync(diag.Pid, "")
                : await Elevation.RunTaskAsync("stop-service", pid: diag.Pid, service: serviceName);
            if (!result.Ok && result.Message == Elevation.CancelledMessage)
            {
                AppendLog(T("diag.uac_cancelled"));
                return;
            }
            if (result.Ok)
            {
                AppendLog(string.IsNullOrWhiteSpace(serviceName)
                    ? T("diag.foreign_stop_ok", diag.Pid)
                    : T("diag.foreign_service_stopped", serviceName));
            }
            else
            {
                AppendLog(string.IsNullOrWhiteSpace(serviceName)
                    ? T("diag.foreign_stop_failed", result.Message)
                    : T("diag.foreign_service_stop_failed", serviceName));
            }
            await RefreshStatusesAsync();
            await RefreshDiagnosticsAsync();
        }
        catch (Exception ex)
        {
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task<bool> ConfirmConflictSwitchAsync(ServiceStatus? status)
    {
        if (_profile is null || status is null || !ServiceManager.IsSameGameConflict(status)) return true;
        var target = _profile.Services.FirstOrDefault(s => s.Id == status.Id);
        var blocker = _profile.Services.FirstOrDefault(s => s.Id == status.ConflictServiceId);
        if (target is null || blocker is null) return true;
        var port = status.ConflictPort?.ToString() ?? "?";
        var ok = await ConfirmAsync(
            T("conflict.dialog_title", port),
            T("conflict.dialog_text", port, blocker.Label, target.Label),
            T("conflict.confirm_button"));
        if (!ok) return false;
        NoteManualStop(blocker.Id);
        return true;
    }

    private async Task<bool> ConfirmAsync(string title, string warning, string confirmLabel)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 540,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Background = Brush.Parse("#0c0e13"),
        };
        var panel = new StackPanel { Margin = new Thickness(18), Spacing = 10 };
        panel.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 17,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#e7ebf2"),
        });
        panel.Children.Add(new TextBlock
        {
            Text = warning,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush.Parse("#b7c3d6"),
            FontSize = 13,
        });
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0),
        };
        var cancel = new Button { Content = T("diag.cancel"), MinWidth = 110 };
        cancel.Classes.Add("ghost");
        cancel.Click += (_, _) => dialog.Close(false);
        var confirm = new Button { Content = confirmLabel, MinWidth = 150 };
        confirm.Classes.Add("primary");
        confirm.Click += (_, _) => dialog.Close(true);
        buttons.Children.Add(cancel);
        buttons.Children.Add(confirm);
        panel.Children.Add(buttons);
        dialog.Content = panel;
        return await dialog.ShowDialog<bool>(this);
    }

    private void RenderDiagnostics(DiagnosticReport report)
    {
        DiagnosticsPortsPanel.Children.Clear();
        var total = report.Ports.Count;
        var free = report.Ports.Count(p => !p.InUse);
        var busy = total - free;
        var ours = report.Ports.Count(p => p.InUse && p.IsOurs);
        DiagPortsSummary.Text = T("diag.ports_summary", free, total, busy, ours) + " · " + T("diag.last_check", report.GeneratedAt.ToString("HH:mm:ss"));

        if (total == 0)
        {
            DiagnosticsPortsPanel.Children.Add(new TextBlock
            {
                Text = T("diag.empty"),
                Foreground = Brush.Parse("#7f8da3"),
                FontSize = 12.5,
            });
        }

        foreach (var p in report.Ports)
        {
            var card = new Border
            {
                Background = Brush.Parse("#10141d"),
                BorderBrush = Brush.Parse("#1b2331"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 8),
            };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("64,*,Auto,Auto"), ColumnSpacing = 12 };
            var portText = new TextBlock
            {
                Text = p.Port.ToString(),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 13,
                FontWeight = FontWeight.Bold,
                Foreground = Brush.Parse("#e7ebf2"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(portText, 0);
            grid.Children.Add(portText);

            var mid = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            mid.Children.Add(new TextBlock
            {
                Text = p.ServiceLabel + (p.IsRcon ? T("diag.port_rcon_suffix") : ""),
                FontSize = 13,
                FontWeight = FontWeight.SemiBold,
                Foreground = Brush.Parse("#d8e0ec"),
                TextWrapping = TextWrapping.Wrap,
            });
            if (p.InUse)
            {
                var ownerParts = new List<string>();
                if (!string.IsNullOrEmpty(p.ProcessName)) ownerParts.Add(p.ProcessName + ".exe");
                if (p.Pid > 0) ownerParts.Add("PID " + p.Pid);
                var owner = ownerParts.Count > 0 ? string.Join(" · ", ownerParts) : T("diag.no_owner");
                mid.Children.Add(new TextBlock
                {
                    Text = owner + (p.ProcessPath.Length > 0 ? " · " + p.ProcessPath : ""),
                    FontSize = 11,
                    Foreground = Brush.Parse("#6e7c92"),
                    TextWrapping = TextWrapping.Wrap,
                });
            }
            Grid.SetColumn(mid, 1);
            grid.Children.Add(mid);

            var statusColor = !p.InUse ? "#35d6a4" : p.IsOurs ? "#e3b25e" : "#ef7d7d";
            var statusText = !p.InUse
                ? T("diag.port_free")
                : p.IsOurs
                    ? T("diag.port_ours")
                    : p.IsUnknownOwner ? T("diag.port_unknown") : T("diag.port_foreign");
            var status = new TextBlock
            {
                Text = statusText,
                FontSize = 12.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = Brush.Parse(statusColor),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            Grid.SetColumn(status, 2);
            grid.Children.Add(status);

            if (p.InUse && p.IsOurs && p.Pid > 4 && !string.IsNullOrEmpty(p.ServiceId))
            {
                var stopButton = new Button { Content = T("diag.stop"), MinWidth = 108, FontSize = 12, Tag = p, IsEnabled = !_busy };
                stopButton.Classes.Add("ghost");
                ToolTip.SetTip(stopButton, T("diag.stop_tip"));
                stopButton.Click += OnStopPortOwnerClick;
                Grid.SetColumn(stopButton, 3);
                grid.Children.Add(stopButton);
            }
            else if (p.InUse && !p.IsOurs && p.Pid > 4 && IsForeignMysql(p))
            {
                var stopButton = new Button { Content = T("diag.stop_foreign_mysql"), MinWidth = 150, FontSize = 12, Tag = p, IsEnabled = !_busy };
                stopButton.Classes.Add("ghost");
                ToolTip.SetTip(stopButton, T("diag.stop_foreign_mysql_tip"));
                stopButton.Click += OnStopForeignMysqlClick;
                Grid.SetColumn(stopButton, 3);
                grid.Children.Add(stopButton);
            }

            card.Child = grid;
            DiagnosticsPortsPanel.Children.Add(card);
        }

        var m = report.Mysql;
        DiagMysqlTitle.Text = T("diag.mysql_title");
        DiagMysqlPortStatus.Text = m.PortOpen ? T("diag.mysql_port_open", m.Port) : T("diag.mysql_port_closed", m.Port);
        DiagMysqlPortStatus.Foreground = Brush.Parse(m.PortOpen ? "#35d6a4" : "#ef7d7d");
        string loginText;
        if (!m.PortOpen) loginText = T("diag.mysql_login_skipped");
        else if (!m.LoginChecked) loginText = T("diag.mysql_login_unavailable");
        else if (m.LoginOk) loginText = T("diag.mysql_login_ok") + (m.Message.Length > 0 ? " — " + m.Message : "");
        else loginText = T("diag.mysql_login_failed") + (m.Message.Length > 0 ? " — " + m.Message : "");
        DiagMysqlLoginStatus.Text = loginText;
        DiagMysqlLoginStatus.Foreground = Brush.Parse(m.LoginOk ? "#35d6a4" : (m.PortOpen ? "#ef7d7d" : "#98a5b5"));
        DiagMysqlLogTitle.Text = T("diag.mysql_log_title");
        DiagMysqlLogPath.Text = m.ErrorLogPath.Length > 0 ? T("diag.mysql_log_path", m.ErrorLogPath) : "";
        DiagMysqlLogText.Text = m.ErrorLogTail.Length > 0 ? m.ErrorLogTail : T("diag.mysql_log_missing");

        var net = report.Network;
        DiagNetworkTitle.Text = T("diag.network_title");
        var adaptersText = net.Adapters.Count == 0 ? "—" : string.Join(", ", net.Adapters.Select(a => a.Name + ": " + a.Ip));
        DiagNetworkIp.Text = T("diag.network_ip", net.PrimaryIp.Length > 0 ? net.PrimaryIp : T("diag.network_no_ip"), adaptersText);
        var ipState = net.IpMatches ? T("diag.network_matches") : T("diag.network_mismatch");
        DiagNetworkConfig.Text = T(_profile?.Id == "2025" ? "diag.network_config_2025" : "diag.network_config",
            string.IsNullOrEmpty(net.ConfigLocalIp) ? "—" : net.ConfigLocalIp,
            string.IsNullOrEmpty(net.ConfigExternIp) ? "—" : net.ConfigExternIp,
            ipState);
        DiagNetworkConfig.Foreground = Brush.Parse(net.IpMatches ? "#35d6a4" : "#e3b25e");
        var pathState = net.ServerPathOk ? T("diag.network_path_ok") : T("diag.network_path_bad");
        DiagNetworkPath.Text = T("diag.network_path", string.IsNullOrEmpty(net.ServerPath) ? "—" : net.ServerPath, pathState);
        DiagNetworkPath.Foreground = Brush.Parse(net.ServerPathOk ? "#35d6a4" : "#e3b25e");
        DiagFirewallStatus.Text = net.FirewallRulesOk ? T("diag.firewall_ok") : T("diag.firewall_missing");
        DiagFirewallStatus.Foreground = Brush.Parse(net.FirewallRulesOk ? "#35d6a4" : "#e3b25e");
        CopyReportButton.IsEnabled = !_busy;
        SaveReportButton.IsEnabled = !_busy;
        FixNetworkButton.IsEnabled = !_busy && (!net.IpMatches || !net.ServerPathOk);
        CreateFirewallButton.IsEnabled = !_busy && !net.FirewallRulesOk;
        RepairMysqlButton.IsEnabled = !_busy;
    }

    private void OnOpenPortalWindowClick(object? sender, RoutedEventArgs e) => OpenPortalWindow();

    private void OpenPortalWindow()
    {
        var url = _settings.PortalUrl;
        if (PortalLauncher.OpenInAppWindow(url)) AppendLog(T("log.portal_opening_window", url));
        else if (PortalLauncher.OpenInBrowser(url)) AppendLog(T("log.portal_opened_browser"));
        else AppendLog(T("log.portal_open_failed", url));
    }

    private void OnOpenPortalBrowserClick(object? sender, RoutedEventArgs e)
    {
        var url = _settings.PortalUrl;
        if (PortalLauncher.OpenInBrowser(url)) AppendLog(T("log.browser_opened", url));
        else AppendLog(T("log.browser_open_failed", url));
    }

    private void OnProfileSelectChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_profileComboSyncing) return;
        if (LauncherProduct.ExpectedProfileId is not "auto") return;
        var id = ProfileSelectCombo.SelectedIndex switch { 1 => "2026", 2 => "2025", _ => "auto" };
        _settings.ProfileId = id;
        if (id is "2026" or "2025")
        {
            var guess = RootBox.Text?.Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(guess) || !Directory.Exists(guess))
            {
                var candidate = id == "2026" ? @"C:\BF-Portable2026" : @"C:\BF-Portable2025";
                if (Directory.Exists(candidate)) RootBox.Text = candidate;
            }
        }
    }

    private async void OnRootBrowseClick(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = T("settings.pick_root_folder"),
                AllowMultiple = false,
            });
            var folder = folders.FirstOrDefault();
            if (folder is null) return;
            var local = folder.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(local)) return;
            RootBox.Text = local;
            _settings.RootPath = local;
            SettingsStore.Save(_settings);
            InitializeProfile();
        }
        catch (Exception ex)
        {
            SettingsResultText.Text = T("settings.err_picker", ex.Message);
        }
    }

    private void OnSaveSettingsClick(object? sender, RoutedEventArgs e)
    {
        _settings.RootPath = (RootBox.Text ?? "").Trim().Trim('"');
        _settings.ProfileId = LauncherProduct.ExpectedProfileId is "auto"
            ? ProfileSelectCombo.SelectedIndex switch { 1 => "2026", 2 => "2025", _ => "auto" }
            : LauncherProduct.ExpectedProfileId;
        _settings.HostIp = (HostIpBox.Text ?? "").Trim();
        _settings.DnsDomain = (DnsDomainBox.Text ?? "").Trim();
        _settings.DnsIp = (DnsIpBox.Text ?? "").Trim();
        _settings.AutoFixConfigs = AutoFixCheck.IsChecked == true;
        _settings.AutoRestartServers = AutoRestartCheck.IsChecked == true;
        _settings.AutoStartOnLaunch = AutoStartLaunchCheck.IsChecked == true;
        _settings.MinimizeToTray = MinimizeTrayCheck.IsChecked == true;
        var clientDir = (ClientDirBox.Text ?? "").Trim().Trim('"');
        var clientGame = CurrentClientGame();
        _settings.ClientDirs ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (clientDir.Length > 0) _settings.ClientDirs[clientGame] = clientDir;
        else _settings.ClientDirs.Remove(clientGame);
        SettingsStore.Save(_settings);
        InitializeProfile();

        var result = new List<string>
        {
            T("settings.saved"),
            T("settings.folder", _settings.RootPath),
            T("settings.profile", _profile is null ? T("settings.profile_unknown") : _profile.Id + " — " + _profile.Title),
            T("settings.services_count", _profile?.Services.Count ?? 0),
        };
        SettingsResultText.Text = string.Join(Environment.NewLine, result);
    }

    private void OnCheckConfigsClick(object? sender, RoutedEventArgs e)
    {
        var root = _profile?.Root ?? (RootBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            SettingsResultText.Text = T("settings.folder_missing", root);
            return;
        }
        if (_profile is null)
        {
            SettingsResultText.Text = T("settings.check_only_2026");
            return;
        }
        var changes = new ConfigGenerator(_profile.Root, _settings).Check();
        SettingsResultText.Text = string.Join(Environment.NewLine, changes.Select(c => "[" + c.Status + "] " + c.File + Environment.NewLine + "    " + c.Detail));
    }

    private async void OnResetStandClick(object? sender, RoutedEventArgs e)
    {
        if (_profile is null || _busy) return;
        var root = _profile.Root;
        if (SettingsBackupService.List(root).Count == 0)
        {
            SettingsResultText.Text = T("reset.no_snapshots");
            return;
        }
        var ok = await ConfirmAsync(T("reset.confirm_title"), T("reset.confirm_text"), T("reset.confirm_button"));
        if (!ok) return;
        SetBusy(true);
        try
        {
            var result = await Task.Run(() => SettingsBackupService.ResetAllToEarliest(root, _settings.Language));
            SettingsResultText.Text = result.Message;
            AppendLog(result.Message);
            if (result.Ok) Notify(T("reset.done_title"), result.Message);
            RefreshBackups();
        }
        catch (Exception ex)
        {
            SettingsResultText.Text = T("log.error", ex.Message);
            AppendLog(T("log.error", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }
    }
}
