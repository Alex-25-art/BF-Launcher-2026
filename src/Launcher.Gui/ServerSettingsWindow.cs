using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Launcher.Core;

namespace Launcher.Gui;

public sealed class ServerSettingsWindow : Window
{
    private readonly string _root;
    private readonly ServiceDefinition _def;
    private readonly ServerSettingsData _data;
    private readonly string _lang;
    private readonly List<ServiceDefinition> _siblings;

    private readonly TextBox _nameBox;
    private readonly TextBox _descBox;
    private readonly NumericUpDown _playersBox;
    private readonly TextBox _passwordBox;
    private NumericUpDown? _botsBox;
    private readonly TextBlock _errorText;
    private readonly TextBlock _infoText;
    private readonly Button _saveButton;
    private CheckBox? _hardcoreBox;
    private CheckBox? _commanderBox;
    private CheckBox? _spectatorsBox;
    private CheckBox? _hackerBox;
    private CheckBox? _vietnamBox;
    private CheckBox? _allUnlockBox;
    private CheckBox? _ammoBox;
    private CheckBox? _magsBox;
    private ComboBox? _tickRateCombo;
    private ComboBox? _xpCombo;
    private CheckBox? _showPasswordBox;
    private CheckBox? _copyAllBox;
    private bool _syncCheck;
    private readonly List<(BotSettingField Field, Control Control)> _botControls = new();
    private BotSettingsLoadResult? _botLoad;
    private StackPanel? _botChangedBox;
    private Button? _botResetAllButton;
    private bool _botRefreshingList;

    public bool Saved { get; private set; }
    public string SavedMessage { get; private set; } = "";

    public ServerSettingsWindow(string root, ServiceDefinition def, ServerSettingsData data, string lang, IReadOnlyList<ServiceDefinition>? siblings = null)
    {
        _root = root;
        _def = def;
        _data = data;
        _lang = lang;
        _siblings = siblings?.ToList() ?? new List<ServiceDefinition>();

        Title = T("srvset.title") + " — " + def.Label;
        Width = 680;
        Height = 800;
        MinWidth = 580;
        MinHeight = 540;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Brush.Parse("#0c0e13");
        try
        {
            var iconUri = new Uri($"avares://{typeof(ServerSettingsWindow).Assembly.GetName().Name}/Assets/app.png");
            using var iconStream = AssetLoader.Open(iconUri);
            Icon = new WindowIcon(iconStream);
        }
        catch
        {
        }

        _nameBox = new TextBox { Text = data.Name };
        _descBox = new TextBox { Text = data.Description };
        _playersBox = new NumericUpDown
        {
            Minimum = 1,
            Maximum = data.MaxPlayersLimit,
            Value = Math.Clamp(data.MaxPlayers, 1, data.MaxPlayersLimit),
            Increment = 1,
            FormatString = "0",
            Width = 150,
            HorizontalAlignment = HorizontalAlignment.Left,
            IsEnabled = !data.MaxPlayersFixed,
        };
        _passwordBox = new TextBox { Text = data.AdminPassword, PasswordChar = '●', Width = 230 };
        _errorText = new TextBlock
        {
            Foreground = Brush.Parse("#ef7d7d"),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
        };
        _infoText = new TextBlock
        {
            Foreground = Brush.Parse("#7fd6b5"),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
        };
        _saveButton = new Button { Content = T("common.save"), MinWidth = 130 };
        _saveButton.Classes.Add("primary");
        _saveButton.Click += OnSaveClick;
        var cancel = new Button { Content = T("diag.cancel"), MinWidth = 110 };
        cancel.Classes.Add("ghost");
        cancel.Click += (_, _) => Close(false);

        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = T("srvset.title"), FontSize = 20, FontWeight = FontWeight.Bold, Foreground = Brush.Parse("#e7ebf2") },
                new TextBlock { Text = data.GameTitle + " · " + def.Label + " · " + def.InstanceFolder, FontSize = 12.5, Foreground = Brush.Parse("#7f8da3") },
            },
        });
        content.Children.Add(BuildServerSection());
        content.Children.Add(BuildXpSection());
        var botSection = BuildBotSection();
        if (botSection is not null) content.Children.Add(botSection);

        var ioRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var exportButton = new Button { Content = T("srvset.export_button") };
        exportButton.Classes.Add("ghost");
        exportButton.Click += OnExportClick;
        var importButton = new Button { Content = T("srvset.import_button") };
        importButton.Classes.Add("ghost");
        importButton.Click += OnImportClick;
        ioRow.Children.Add(exportButton);
        ioRow.Children.Add(importButton);
        ioRow.Children.Add(Hint(T("srvset.export_import_hint")));
        content.Children.Add(ioRow);

        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
        var messages = new StackPanel { Spacing = 2 };
        messages.Children.Add(_errorText);
        messages.Children.Add(_infoText);
        Grid.SetColumn(messages, 0);
        footer.Children.Add(messages);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(cancel);
        buttons.Children.Add(_saveButton);
        Grid.SetColumn(buttons, 1);
        footer.Children.Add(buttons);

        var rootGrid = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Margin = new Thickness(18, 16, 18, 14) };
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = content,
        };
        Grid.SetRow(scroll, 0);
        rootGrid.Children.Add(scroll);
        Grid.SetRow(footer, 1);
        footer.Margin = new Thickness(0, 12, 0, 0);
        rootGrid.Children.Add(footer);
        Content = rootGrid;
    }

    private string T(string key, params object[] args) =>
        args.Length == 0 ? Localization.T(_lang, key) : Localization.F(_lang, key, args);

    private Border BuildServerSection()
    {
        var body = new StackPanel { Spacing = 10 };

        var presets = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        presets.Children.Add(new TextBlock { Text = T("srvset.presets"), Foreground = Brush.Parse("#aab7ca"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
        var presetNormal = new Button { Content = T("srvset.preset_normal"), FontSize = 12 };
        presetNormal.Classes.Add("ghost");
        presetNormal.Click += (_, _) => ApplyPreset(false);
        var presetHardcore = new Button { Content = T("srvset.preset_hardcore"), FontSize = 12 };
        presetHardcore.Classes.Add("ghost");
        presetHardcore.Click += (_, _) => ApplyPreset(true);
        presets.Children.Add(presetNormal);
        presets.Children.Add(presetHardcore);
        body.Children.Add(presets);

        body.Children.Add(Labeled(T("srvset.name"), _nameBox));
        body.Children.Add(Labeled(T("srvset.description"), _descBox));
        body.Children.Add(Labeled(T("srvset.players"), _playersBox));
        if (_data.MaxPlayersFixed) body.Children.Add(Hint(T("srvset.max_players_fixed_hint")));
        if (_def.IsBotServer)
        {
            _botsBox = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 128,
                Value = Math.Clamp(_data.BotCount, 1, 128),
                Increment = 1,
                FormatString = "0",
                Width = 150,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            body.Children.Add(Labeled(T("srvset.bot_count"), _botsBox, T("srvset.bot_count_hint", _data.GameTitle)));
        }

        var checks = new StackPanel { Spacing = 4 };
        _hardcoreBox = new CheckBox { Content = T("srvset.hardcore"), IsChecked = _data.Hardcore };
        checks.Children.Add(_hardcoreBox);
        checks.Children.Add(Hint(T("srvset.hardcore_hint")));

        if (_data.SupportsSpectators)
        {
            _spectatorsBox = new CheckBox { Content = T("srvset.spectators"), IsChecked = _data.Spectators };
            checks.Children.Add(_spectatorsBox);
        }
        if (_data.SupportsCommander)
        {
            _commanderBox = new CheckBox { Content = T("srvset.commander"), IsChecked = _data.Commander };
            checks.Children.Add(_commanderBox);
        }
        if (_data.SupportsHacker)
        {
            _hackerBox = new CheckBox { Content = T("srvset.hacker"), IsChecked = _data.Hacker };
            checks.Children.Add(_hackerBox);
            WireHardcoreHacker();
        }
        if (_data.SupportsVietnam)
        {
            _vietnamBox = new CheckBox { Content = T("srvset.vietnam"), IsChecked = _data.Vietnam };
            checks.Children.Add(_vietnamBox);
            checks.Children.Add(Hint(T("srvset.vietnam_hint")));
        }
        body.Children.Add(checks);

        if (_data.SupportsTickRate)
        {
            _tickRateCombo = new ComboBox
            {
                ItemsSource = new[] { "60 Hz", "120 Hz" },
                SelectedIndex = _data.TickRate >= 90 ? 1 : 0,
                Width = 160,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            body.Children.Add(Labeled(T("srvset.tickrate"), _tickRateCombo, T("srvset.tickrate_hint", _data.GameTitle)));
        }

        var pwdRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        pwdRow.Children.Add(_passwordBox);
        _showPasswordBox = new CheckBox { Content = T("srvset.show_password"), VerticalAlignment = VerticalAlignment.Center };
        _showPasswordBox.IsCheckedChanged += (_, _) => _passwordBox.PasswordChar = _showPasswordBox.IsChecked == true ? '\0' : '●';
        pwdRow.Children.Add(_showPasswordBox);
        var genButton = new Button { Content = T("srvset.generate_password"), FontSize = 12 };
        genButton.Classes.Add("ghost");
        genButton.Click += OnGeneratePasswordClick;
        pwdRow.Children.Add(genButton);
        body.Children.Add(Labeled(T("srvset.admin_password"), pwdRow, T("srvset.admin_password_hint")));

        if (_siblings.Count > 0)
        {
            _copyAllBox = new CheckBox { Content = T("srvset.copy_to_siblings", _siblings.Count + 1, _data.GameTitle) };
            body.Children.Add(_copyAllBox);
            body.Children.Add(Hint(T("srvset.copy_to_siblings_hint", _data.GameTitle)));
        }

        return Section(T("srvset.section.server"), body);
    }

    private Border BuildXpSection()
    {
        var body = new StackPanel { Spacing = 10 };
        if (_data.SupportsBc2Xp)
        {
            _xpCombo = new ComboBox
            {
                ItemsSource = new[]
                {
                    T("srvset.xp_bc2_normal"),
                    T("srvset.xp_bc2_x2"),
                    T("srvset.xp_bc2_x5"),
                },
                SelectedIndex = _data.Bc2XpMode == 2 ? 1 : _data.Bc2XpMode == 5 ? 2 : 0,
                Width = 240,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            body.Children.Add(Labeled(T("srvset.xp_rate"), _xpCombo));
        }
        else if (_data.SupportsXpMultiplier)
        {
            _xpCombo = new ComboBox
            {
                ItemsSource = new[] { T("srvset.xp_1"), T("srvset.xp_2") },
                SelectedIndex = _data.XpMultiplier > 1 ? 1 : 0,
                Width = 200,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            body.Children.Add(Labeled(T("srvset.xp_rate"), _xpCombo, T("srvset.xp_dates_hint")));
        }

        var checks = new StackPanel { Spacing = 4 };
        _allUnlockBox = new CheckBox { Content = T("srvset.all_unlock"), IsChecked = _data.AllUnlock };
        checks.Children.Add(_allUnlockBox);
        if (_data.SupportsUnlimitedAmmo)
        {
            _ammoBox = new CheckBox { Content = T("srvset.ul_ammo"), IsChecked = _data.UnlimitedAmmo };
            _magsBox = new CheckBox { Content = T("srvset.ul_mags"), IsChecked = _data.UnlimitedMags };
            checks.Children.Add(_ammoBox);
            checks.Children.Add(_magsBox);
        }
        body.Children.Add(checks);
        body.Children.Add(Hint(T("srvset.xp_shared_hint", _data.GameTitle)));
        return Section(T("srvset.section.xp"), body);
    }

    private Border? BuildBotSection()
    {
        if (!_def.IsBotServer || !BotSettingsService.Supports(_def.GameKey)) return null;
        _botLoad = BotSettingsService.Load(_root, _def);
        if (!_botLoad.Ok || !_botLoad.Available) return null;
        var fields = BotSettingsService.FieldsFor(_def.GameKey);
        if (fields.Count == 0) return null;

        var body = new StackPanel { Spacing = 10 };
        if (!string.IsNullOrEmpty(_botLoad.Message)) body.Children.Add(Hint(T(_botLoad.Message)));
        if (_botLoad.OverrideStale)
        {
            body.Children.Add(new TextBlock
            {
                Text = T("botset.warn_bf3_stale"),
                Foreground = Brush.Parse("#f0b35c"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
            });
        }
        string? currentGroup = null;
        foreach (var field in fields)
        {
            if (field.GroupKey != currentGroup)
            {
                currentGroup = field.GroupKey;
                body.Children.Add(new TextBlock
                {
                    Text = T(field.GroupKey),
                    FontSize = 12.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brush.Parse("#c8d3e2"),
                    Margin = new Thickness(0, 6, 0, 0),
                });
            }
            var value = field.Default;
            if (_data.BotValues is not null && _data.BotValues.TryGetValue(field.Key, out var stored)) value = BotSettingsService.Normalize(field, stored) ?? field.Default;
            else if (_botLoad.Values.TryGetValue(field.Key, out var loaded)) value = loaded;
            var ctl = CreateBotControl(field, value);
            _botControls.Add((field, ctl));
            AttachBotChangeHook(field, ctl);
            var hint = string.IsNullOrEmpty(field.HintKey) ? null : T(field.HintKey);
            if (field.Kind == BotFieldKind.Bool)
            {
                var sp = new StackPanel { Spacing = 3 };
                sp.Children.Add(ctl);
                if (!string.IsNullOrEmpty(hint)) sp.Children.Add(Hint(hint!));
                body.Children.Add(sp);
            }
            else
            {
                body.Children.Add(Labeled(T(field.LabelKey), ctl, hint));
            }
        }
        if (BotSettingsService.HasBackup(_root, _def))
        {
            var restoreButton = new Button { Content = T("botset.btn_restore_backup"), FontSize = 12 };
            restoreButton.Classes.Add("ghost");
            restoreButton.Click += OnBotRestoreBackupClick;
            body.Children.Add(restoreButton);
        }
        var changedHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        changedHeader.Children.Add(new TextBlock
        {
            Text = T("botset.changed_title"),
            Foreground = Brush.Parse("#c8d3e2"),
            FontSize = 12.5,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        });
        _botResetAllButton = new Button { Content = T("botset.reset_all", 0), FontSize = 12 };
        _botResetAllButton.Classes.Add("ghost");
        _botResetAllButton.Click += OnBotResetAllClick;
        Grid.SetColumn(_botResetAllButton, 1);
        changedHeader.Children.Add(_botResetAllButton);
        body.Children.Add(changedHeader);
        _botChangedBox = new StackPanel { Spacing = 4 };
        body.Children.Add(_botChangedBox);
        body.Children.Add(Hint(T(_botLoad.ApplyHintKey)));
        RefreshBotChangedList();
        var title = T("botset.section_title", _def.BotMod?.Display ?? "");
        return Section(title, body);
    }

    private Control CreateBotControl(BotSettingField field, string value)
    {
        switch (field.Kind)
        {
            case BotFieldKind.Bool:
                return new CheckBox { Content = T(field.LabelKey), IsChecked = value == "1" };
            case BotFieldKind.Int:
            {
                var number = decimal.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? (decimal)Math.Clamp((double)v, field.Min, field.Max) : (decimal)field.Min;
                return new NumericUpDown
                {
                    Minimum = (decimal)field.Min,
                    Maximum = (decimal)field.Max,
                    Increment = (decimal)Math.Max(1, field.Step),
                    Value = number,
                    FormatString = "0",
                    Width = 150,
                    HorizontalAlignment = HorizontalAlignment.Left,
                };
            }
            case BotFieldKind.Double:
            {
                var number = decimal.TryParse(value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? (decimal)Math.Clamp((double)v, field.Min, field.Max) : (decimal)field.Min;
                return new NumericUpDown
                {
                    Minimum = (decimal)field.Min,
                    Maximum = (decimal)field.Max,
                    Increment = (decimal)Math.Max(0.01, field.Step),
                    Value = number,
                    FormatString = "0.###",
                    Width = 150,
                    HorizontalAlignment = HorizontalAlignment.Left,
                };
            }
            case BotFieldKind.Choice:
            {
                var labels = field.Choices.Select((c, i) => i < field.ChoiceLabelKeys.Length ? T(field.ChoiceLabelKeys[i]) : c).ToArray();
                var idx = Array.FindIndex(field.Choices, c => string.Equals(c, value, StringComparison.OrdinalIgnoreCase));
                return new ComboBox
                {
                    ItemsSource = labels,
                    SelectedIndex = idx >= 0 ? idx : 0,
                    Width = 280,
                    HorizontalAlignment = HorizontalAlignment.Left,
                };
            }
            default:
                return new TextBox { Text = value };
        }
    }

    private void AttachBotChangeHook(BotSettingField field, Control control)
    {
        switch (field.Kind)
        {
            case BotFieldKind.Bool:
                ((CheckBox)control).IsCheckedChanged += (_, _) => RefreshBotChangedList();
                break;
            case BotFieldKind.Int:
            case BotFieldKind.Double:
                ((NumericUpDown)control).ValueChanged += (_, _) => RefreshBotChangedList();
                break;
            case BotFieldKind.Choice:
                ((ComboBox)control).SelectionChanged += (_, _) => RefreshBotChangedList();
                break;
            default:
                ((TextBox)control).TextChanged += (_, _) => RefreshBotChangedList();
                break;
        }
    }

    private string GetBotControlValue(BotSettingField field, Control control)
    {
        string raw;
        switch (field.Kind)
        {
            case BotFieldKind.Bool:
                raw = ((CheckBox)control).IsChecked == true ? "1" : "0";
                break;
            case BotFieldKind.Int:
            {
                var num = ((NumericUpDown)control).Value ?? (decimal)field.Min;
                raw = ((int)Math.Round((double)num)).ToString(CultureInfo.InvariantCulture);
                break;
            }
            case BotFieldKind.Double:
            {
                var num = ((NumericUpDown)control).Value ?? (decimal)field.Min;
                raw = ((double)num).ToString("0.###", CultureInfo.InvariantCulture);
                break;
            }
            case BotFieldKind.Choice:
            {
                var idx = Math.Clamp(((ComboBox)control).SelectedIndex, 0, field.Choices.Length - 1);
                raw = field.Choices[idx];
                break;
            }
            default:
                raw = ((TextBox)control).Text ?? "";
                break;
        }
        return BotSettingsService.Normalize(field, raw) ?? field.Default;
    }

    private void SetBotControlValue(BotSettingField field, Control control, string rawValue)
    {
        var value = BotSettingsService.Normalize(field, rawValue) ?? field.Default;
        switch (field.Kind)
        {
            case BotFieldKind.Bool:
                ((CheckBox)control).IsChecked = value == "1";
                break;
            case BotFieldKind.Int:
            case BotFieldKind.Double:
                if (double.TryParse(value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var num))
                    ((NumericUpDown)control).Value = (decimal)Math.Clamp(num, field.Min, field.Max);
                break;
            case BotFieldKind.Choice:
                var idx = Array.FindIndex(field.Choices, c => string.Equals(c, value, StringComparison.OrdinalIgnoreCase));
                ((ComboBox)control).SelectedIndex = idx >= 0 ? idx : 0;
                break;
            default:
                ((TextBox)control).Text = value;
                break;
        }
    }

    private string DisplayBotValue(BotSettingField field, string value)
    {
        if (field.Kind == BotFieldKind.Bool) return value == "1" ? T("botset.value_on") : T("botset.value_off");
        if (field.Kind == BotFieldKind.Choice)
        {
            for (var i = 0; i < field.Choices.Length && i < field.ChoiceLabelKeys.Length; i++)
            {
                if (string.Equals(field.Choices[i], value, StringComparison.OrdinalIgnoreCase)) return T(field.ChoiceLabelKeys[i]);
            }
        }
        return value;
    }

    private void RefreshBotChangedList()
    {
        if (_botChangedBox is null || _botRefreshingList) return;
        _botRefreshingList = true;
        try
        {
            _botChangedBox.Children.Clear();
            var changed = 0;
            foreach (var (field, control) in _botControls)
            {
                var current = GetBotControlValue(field, control);
                var def = BotSettingsService.Normalize(field, field.Default) ?? field.Default;
                if (string.Equals(current, def, StringComparison.OrdinalIgnoreCase)) continue;
                changed++;
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
                row.Children.Add(new TextBlock
                {
                    Text = T("botset.changed_row", T(field.LabelKey), DisplayBotValue(field, current), DisplayBotValue(field, def)),
                    Foreground = Brush.Parse("#aab7ca"),
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Center,
                });
                var reset = new Button { Content = T("botset.reset_default"), FontSize = 11.5 };
                reset.Classes.Add("ghost");
                reset.Click += (_, _) => ResetBotField(field, control);
                Grid.SetColumn(reset, 1);
                row.Children.Add(reset);
                _botChangedBox.Children.Add(row);
            }
            if (changed == 0) _botChangedBox.Children.Add(Hint(T("botset.changed_none")));
            if (_botResetAllButton is not null)
            {
                _botResetAllButton.IsVisible = changed > 0;
                _botResetAllButton.Content = T("botset.reset_all", changed);
            }
        }
        finally
        {
            _botRefreshingList = false;
        }
    }

    private void ResetBotField(BotSettingField field, Control control)
    {
        _botRefreshingList = true;
        try { SetBotControlValue(field, control, field.Default); }
        finally { _botRefreshingList = false; }
        RefreshBotChangedList();
    }

    private void OnBotResetAllClick(object? sender, RoutedEventArgs e)
    {
        _botRefreshingList = true;
        try
        {
            foreach (var (field, control) in _botControls)
                SetBotControlValue(field, control, field.Default);
        }
        finally
        {
            _botRefreshingList = false;
        }
        RefreshBotChangedList();
        ShowInfo(T("botset.reset_all_done"));
    }

    private void OnBotRestoreBackupClick(object? sender, RoutedEventArgs e)
    {
        var values = BotSettingsService.LoadBackupValues(_root, _def);
        if (values is null)
        {
            ShowError(T("botset.backup_missing"));
            return;
        }
        _botRefreshingList = true;
        try
        {
            foreach (var (field, control) in _botControls)
            {
                if (values.TryGetValue(field.Key, out var value))
                    SetBotControlValue(field, control, value);
            }
        }
        finally
        {
            _botRefreshingList = false;
        }
        if (_data.BotValues is not null)
        {
            foreach (var pair in values) _data.BotValues[pair.Key] = pair.Value;
        }
        RefreshBotChangedList();
        ShowInfo(T("botset.backup_restored_form", Path.GetFileName(BotSettingsService.BackupFilePath(_root, _def))));
    }

    private void ApplyBotValuesToControls()
    {
        if (_data.BotValues is null || _botControls.Count == 0) return;
        _botRefreshingList = true;
        try
        {
            foreach (var (field, control) in _botControls)
            {
                if (!_data.BotValues.TryGetValue(field.Key, out var raw)) continue;
                SetBotControlValue(field, control, raw);
            }
        }
        finally
        {
            _botRefreshingList = false;
        }
        RefreshBotChangedList();
    }

    private void CollectBotControls()
    {
        if (_botControls.Count == 0) return;
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (field, control) in _botControls)
            values[field.Key] = GetBotControlValue(field, control);
        _data.BotValues = values;
    }

    private void WireHardcoreHacker()
    {
        if (_hardcoreBox is null || _hackerBox is null) return;
        if (_data.Hardcore) _hackerBox.IsChecked = false;
        if (_data.Hacker) _hardcoreBox.IsChecked = false;
        _hackerBox.IsEnabled = _hardcoreBox.IsChecked != true;
        _hardcoreBox.IsEnabled = _hackerBox.IsChecked != true;

        _hardcoreBox.IsCheckedChanged += (_, _) =>
        {
            if (_syncCheck) return;
            _syncCheck = true;
            var on = _hardcoreBox.IsChecked == true;
            if (on) _hackerBox.IsChecked = false;
            _hackerBox.IsEnabled = !on;
            _syncCheck = false;
        };
        _hackerBox.IsCheckedChanged += (_, _) =>
        {
            if (_syncCheck) return;
            _syncCheck = true;
            var on = _hackerBox.IsChecked == true;
            if (on) _hardcoreBox.IsChecked = false;
            _hardcoreBox.IsEnabled = !on;
            _syncCheck = false;
        };
    }

    private void ApplyPreset(bool hardcore)
    {
        _syncCheck = true;
        _hardcoreBox!.IsChecked = hardcore;
        if (_hackerBox is not null)
        {
            _hackerBox.IsChecked = false;
            _hackerBox.IsEnabled = !hardcore;
            _hardcoreBox.IsEnabled = true;
        }
        _syncCheck = false;
        if (_tickRateCombo is not null) _tickRateCombo.SelectedIndex = hardcore ? 1 : 0;
        if (_xpCombo is not null) _xpCombo.SelectedIndex = hardcore ? 1 : 0;
        if (_allUnlockBox is not null) _allUnlockBox.IsChecked = hardcore;
        if (_ammoBox is not null) _ammoBox.IsChecked = hardcore;
        if (_magsBox is not null) _magsBox.IsChecked = hardcore;
        ShowInfo(T("srvset.preset_applied", hardcore ? T("srvset.preset_hardcore") : T("srvset.preset_normal")));
    }

    private void ApplyDataToControls()
    {
        _nameBox.Text = _data.Name;
        _descBox.Text = _data.Description;
        _playersBox.Value = _data.MaxPlayersFixed ? 64 : Math.Clamp(_data.MaxPlayers, 1, _data.MaxPlayersLimit);
        if (_botsBox is not null) _botsBox.Value = Math.Clamp(_data.BotCount, 1, 128);
        _syncCheck = true;
        _hardcoreBox!.IsChecked = _data.Hardcore;
        if (_hardcoreBox is not null && _hackerBox is not null)
        {
            _hackerBox.IsChecked = _data.Hardcore ? false : _data.Hacker;
            _hackerBox.IsEnabled = !_data.Hardcore;
            _hardcoreBox.IsEnabled = _hackerBox.IsChecked != true;
        }
        _syncCheck = false;
        if (_spectatorsBox is not null) _spectatorsBox.IsChecked = _data.Spectators;
        if (_commanderBox is not null) _commanderBox.IsChecked = _data.Commander;
        if (_vietnamBox is not null) _vietnamBox.IsChecked = _data.Vietnam;
        if (_tickRateCombo is not null) _tickRateCombo.SelectedIndex = _data.TickRate >= 90 ? 1 : 0;
        if (_xpCombo is not null)
        {
            if (_data.SupportsBc2Xp) _xpCombo.SelectedIndex = _data.Bc2XpMode == 2 ? 1 : _data.Bc2XpMode == 5 ? 2 : 0;
            else _xpCombo.SelectedIndex = _data.XpMultiplier > 1 ? 1 : 0;
        }
        if (_allUnlockBox is not null) _allUnlockBox.IsChecked = _data.AllUnlock;
        if (_ammoBox is not null) _ammoBox.IsChecked = _data.UnlimitedAmmo;
        if (_magsBox is not null) _magsBox.IsChecked = _data.UnlimitedMags;
        _passwordBox.Text = _data.AdminPassword;
        ApplyBotValuesToControls();
    }

    private bool CollectFromControls()
    {
        _data.Name = (_nameBox.Text ?? "").Trim();
        _data.Description = (_descBox.Text ?? "").Trim();
        var players = _playersBox.Value.HasValue ? (int)_playersBox.Value.Value : _data.MaxPlayers;
        _data.MaxPlayers = _data.MaxPlayersFixed ? 64 : Math.Clamp(players, 1, _data.MaxPlayersLimit);
        if (_botsBox is not null) _data.BotCount = _botsBox.Value.HasValue ? (int)_botsBox.Value.Value : _data.BotCount;
        _data.Hardcore = _hardcoreBox?.IsChecked == true;
        if (_spectatorsBox is not null) _data.Spectators = _spectatorsBox.IsChecked == true;
        if (_commanderBox is not null) _data.Commander = _commanderBox.IsChecked == true;
        if (_hackerBox is not null) _data.Hacker = _hackerBox.IsChecked == true;
        if (_vietnamBox is not null) _data.Vietnam = _vietnamBox.IsChecked == true;
        if (_tickRateCombo is not null) _data.TickRate = _tickRateCombo.SelectedIndex == 1 ? 120 : 60;
        if (_xpCombo is not null)
        {
            if (_data.SupportsBc2Xp)
                _data.Bc2XpMode = _xpCombo.SelectedIndex == 1 ? 2 : _xpCombo.SelectedIndex == 2 ? 5 : 0;
            else
                _data.XpMultiplier = _xpCombo.SelectedIndex == 1 ? 2 : 1;
        }
        if (_allUnlockBox is not null) _data.AllUnlock = _allUnlockBox.IsChecked == true;
        if (_ammoBox is not null) _data.UnlimitedAmmo = _ammoBox.IsChecked == true;
        if (_magsBox is not null) _data.UnlimitedMags = _magsBox.IsChecked == true;
        _data.AdminPassword = (_passwordBox.Text ?? "").Trim();
        CollectBotControls();

        if (string.IsNullOrWhiteSpace(_data.Name))
        {
            ShowError(T("srvset.err_name_empty"));
            return false;
        }
        if (!ServerSettingsService.IsValidPassword(_data.AdminPassword))
        {
            ShowError(T("srvset.err_password"));
            return false;
        }
        return true;
    }

    private void ShowError(string text)
    {
        _errorText.Text = text;
        _infoText.Text = "";
    }

    private void ShowInfo(string text)
    {
        _infoText.Text = text;
        _errorText.Text = "";
    }

    private static Border Section(string title, Control body)
    {
        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Brush.Parse("#e7ebf2") });
        stack.Children.Add(body);
        return new Border
        {
            Background = Brush.Parse("#10141d"),
            BorderBrush = Brush.Parse("#1b2331"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 14),
            Child = stack,
        };
    }

    private static Control Labeled(string label, Control control, string? hint = null)
    {
        var sp = new StackPanel { Spacing = 4 };
        sp.Children.Add(new TextBlock { Text = label, Foreground = Brush.Parse("#aab7ca"), FontSize = 12.5 });
        sp.Children.Add(control);
        if (!string.IsNullOrEmpty(hint)) sp.Children.Add(Hint(hint!));
        return sp;
    }

    private static TextBlock Hint(string text) => new()
    {
        Text = text,
        Foreground = Brush.Parse("#6e7c92"),
        FontSize = 11.5,
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private void OnGeneratePasswordClick(object? sender, RoutedEventArgs e)
    {
        _passwordBox.Text = ServerSettingsService.GenerateAdminPassword();
        if (_showPasswordBox is not null) _showPasswordBox.IsChecked = true;
        ShowInfo(T("srvset.password_generated", _passwordBox.Text));
    }

    private async void OnExportClick(object? sender, RoutedEventArgs e)
    {
        if (!CollectFromControls()) return;
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = T("srvset.export_title"),
                SuggestedFileName = "bf-" + _def.Id + "-settings.json",
                DefaultExtension = "json",
                FileTypeChoices = new[] { new FilePickerFileType("JSON") { Patterns = new[] { "*.json" } } },
            });
            if (file is null) return;
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek) stream.SetLength(0);
            var bytes = new UTF8Encoding(false).GetBytes(ServerSettingsService.ExportToJson(_data));
            await stream.WriteAsync(bytes, 0, bytes.Length);
            await stream.FlushAsync();
            ShowInfo(T("srvset.exported", file.Name));
        }
        catch (Exception ex)
        {
            ShowError(T("srvset.export_failed", ex.Message));
        }
    }

    private async void OnImportClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = T("srvset.import_title"),
                AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType("JSON") { Patterns = new[] { "*.json" } } },
            });
            var file = files.FirstOrDefault();
            if (file is null) return;
            await using var stream = await file.OpenReadAsync();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var json = await reader.ReadToEndAsync();
            var result = ServerSettingsService.ImportFromJson(json, _data.GameKey);
            if (!result.Ok || result.Data is null)
            {
                ShowError(T("srvset.import_failed", result.Message));
                return;
            }
            var imported = result.Data;
            _data.Name = imported.Name;
            _data.Description = imported.Description;
            _data.MaxPlayers = _data.MaxPlayersFixed ? 64 : imported.MaxPlayers;
            _data.Hardcore = imported.Hardcore;
            _data.Commander = imported.Commander;
            _data.Spectators = imported.Spectators;
            _data.Hacker = imported.Hacker;
            _data.Vietnam = imported.Vietnam;
            _data.TickRate = imported.TickRate;
            _data.XpMultiplier = imported.XpMultiplier;
            _data.Bc2XpMode = imported.Bc2XpMode;
            _data.AllUnlock = imported.AllUnlock;
            _data.UnlimitedAmmo = imported.UnlimitedAmmo;
            _data.UnlimitedMags = imported.UnlimitedMags;
            _data.AdminPassword = imported.AdminPassword;
            if (imported.BotValues is not null && _data.BotValues is not null)
            {
                foreach (var pair in imported.BotValues)
                {
                    if (_data.BotValues.ContainsKey(pair.Key)) _data.BotValues[pair.Key] = pair.Value;
                }
            }
            ApplyDataToControls();
            ShowInfo(T("srvset.imported", file.Name));
        }
        catch (Exception ex)
        {
            ShowError(T("srvset.import_failed", ex.Message));
        }
    }

    private void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        if (!CollectFromControls()) return;

        _saveButton.IsEnabled = false;
        try
        {
            var result = ServerSettingsService.Save(_root, _def, _data, _lang);
            if (!result.Ok)
            {
                ShowError(result.Message);
                return;
            }
            var message = result.Message;
            if (_copyAllBox?.IsChecked == true && _siblings.Count > 0)
            {
                var okCount = 0;
                var failures = new List<string>();
                foreach (var sibling in _siblings)
                {
                    var siblingLoad = ServerSettingsService.Load(_root, sibling, _lang);
                    if (!siblingLoad.Ok || siblingLoad.Data is null)
                    {
                        failures.Add(sibling.Label + ": " + siblingLoad.Message);
                        continue;
                    }
                    var siblingData = siblingLoad.Data;
                    siblingData.CopyRulesFrom(_data);
                    var siblingSave = ServerSettingsService.Save(_root, sibling, siblingData, _lang);
                    if (siblingSave.Ok) okCount++;
                    else failures.Add(sibling.Label + ": " + siblingSave.Message);
                }
                message += Environment.NewLine + (failures.Count == 0
                    ? T("srvset.copied_to_siblings", okCount, _data.GameTitle)
                    : T("srvset.copied_to_siblings_partial", okCount, _siblings.Count, string.Join("; ", failures)));
            }
            Saved = true;
            SavedMessage = message;
            Close(true);
        }
        catch (Exception ex)
        {
            ShowError(T("srvset.save_failed", ex.Message));
        }
        finally
        {
            _saveButton.IsEnabled = true;
        }
    }
}
