using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Launcher.Core;

namespace Launcher.Gui;

public sealed class LaunchPresetWindow : Window
{
    private readonly Profile _profile;
    private readonly LauncherSettings _settings;
    private readonly string _lang;
    private readonly List<LaunchPreset> _presets;
    private string _currentId = "";
    private bool _sync;

    private readonly ComboBox _presetCombo;
    private readonly TextBox _nameBox;
    private readonly CheckBox _battlelogCheck;
    private readonly TextBlock _errorText;
    private readonly Button _deleteButton;
    private readonly Dictionary<string, CheckBox> _serviceChecks = new();

    public bool Saved { get; private set; }
    public string SavedMessage { get; private set; } = "";

    public LaunchPresetWindow(Profile profile, LauncherSettings settings, string lang, string? initialPresetId = null)
    {
        _profile = profile;
        _settings = settings;
        _lang = lang;
        _presets = (settings.LaunchPresets ?? new List<LaunchPreset>())
            .Where(p => p is not null)
            .Select(LaunchPresetService.Clone)
            .ToList();
        if (_presets.Count == 0)
        {
            _presets.Add(new LaunchPreset
            {
                Id = LaunchPresetService.NewId(),
                Name = T("preset.new_name"),
                OpenBattlelog = true,
            });
        }
        _currentId = _presets.FirstOrDefault(p => string.Equals(p.Id, initialPresetId, StringComparison.OrdinalIgnoreCase))?.Id
            ?? _presets.FirstOrDefault(p => string.Equals(p.Id, settings.SelectedPresetId, StringComparison.OrdinalIgnoreCase))?.Id
            ?? _presets[0].Id;

        Title = T("preset.editor_title");
        Width = 720;
        Height = 700;
        MinWidth = 620;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Brush.Parse("#0c0e13");
        try
        {
            var iconUri = new Uri($"avares://{typeof(LaunchPresetWindow).Assembly.GetName().Name}/Assets/app.png");
            using var iconStream = AssetLoader.Open(iconUri);
            Icon = new WindowIcon(iconStream);
        }
        catch
        {
        }

        _presetCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        _presetCombo.SelectionChanged += OnPresetSelectionChanged;
        _nameBox = new TextBox { MaxLength = 60 };
        _nameBox.TextChanged += (_, _) => ApplyFieldsToCurrent();
        _battlelogCheck = new CheckBox { Content = T("preset.open_battlelog") };
        _battlelogCheck.IsCheckedChanged += (_, _) => ApplyFieldsToCurrent();
        _errorText = new TextBlock
        {
            Foreground = Brush.Parse("#ef7d7d"),
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false,
        };
        _deleteButton = new Button { Content = T("preset.delete"), MinWidth = 96 };
        _deleteButton.Classes.Add("ghost");
        _deleteButton.Click += OnDeleteClick;

        var root = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
            Margin = new Thickness(18),
        };
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(new TextBlock
        {
            Text = T("preset.editor_title"),
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#e7ebf2"),
        });
        body.Children.Add(new TextBlock
        {
            Text = T("preset.editor_intro"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush.Parse("#b7c3d6"),
            FontSize = 12.5,
        });

        var pickerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 8 };
        var pickerLabel = new TextBlock { Text = T("preset.picker_label"), Foreground = Brush.Parse("#c3cede"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(pickerLabel, 0);
        Grid.SetColumn(_presetCombo, 1);
        var addButton = new Button { Content = T("preset.add"), MinWidth = 92 };
        addButton.Classes.Add("ghost");
        addButton.Click += OnAddClick;
        Grid.SetColumn(addButton, 2);
        Grid.SetColumn(_deleteButton, 3);
        pickerGrid.Children.Add(pickerLabel);
        pickerGrid.Children.Add(_presetCombo);
        pickerGrid.Children.Add(addButton);
        pickerGrid.Children.Add(_deleteButton);
        body.Children.Add(pickerGrid);

        body.Children.Add(new TextBlock { Text = T("preset.name_label"), Foreground = Brush.Parse("#c3cede"), FontSize = 12.5 });
        body.Children.Add(_nameBox);

        body.Children.Add(new TextBlock { Text = T("preset.services_label"), Foreground = Brush.Parse("#c3cede"), FontSize = 12.5 });
        body.Children.Add(new TextBlock
        {
            Text = T("preset.stand_hint"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush.Parse("#8897ad"),
            FontSize = 12,
        });

        var servicesPanel = new StackPanel { Spacing = 4 };
        foreach (var def in LaunchPresetService.LaunchableServices(_profile))
        {
            var check = new CheckBox { Content = def.Label, Tag = def.Id };
            check.IsCheckedChanged += OnServiceCheckChanged;
            _serviceChecks[def.Id] = check;
            servicesPanel.Children.Add(check);
        }
        var servicesBorder = new Border
        {
            Background = Brush.Parse("#10141d"),
            BorderBrush = Brush.Parse("#1b2331"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 8),
            Child = new ScrollViewer
            {
                MaxHeight = 270,
                VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                Content = servicesPanel,
            },
        };
        body.Children.Add(servicesBorder);
        body.Children.Add(_battlelogCheck);
        body.Children.Add(_errorText);
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0),
        };
        var cancel = new Button { Content = T("diag.cancel"), MinWidth = 110 };
        cancel.Classes.Add("ghost");
        cancel.Click += (_, _) => Close(false);
        var save = new Button { Content = T("common.save"), MinWidth = 130 };
        save.Classes.Add("primary");
        save.Click += OnSaveClick;
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        Grid.SetRow(buttons, 2);
        root.Children.Add(buttons);

        Content = root;
        RefreshSelector();
        LoadCurrent();
    }

    private string T(string key, params object[] args) =>
        args.Length == 0 ? Localization.T(_lang, key) : Localization.F(_lang, key, args);

    private LaunchPreset? CurrentPreset() =>
        _presets.FirstOrDefault(p => string.Equals(p.Id, _currentId, StringComparison.OrdinalIgnoreCase));

    private void RefreshSelector()
    {
        var keep = CurrentPreset();
        _sync = true;
        try
        {
            _presetCombo.ItemsSource = null;
            _presetCombo.ItemsSource = _presets;
            _presetCombo.SelectedItem = keep;
        }
        finally
        {
            _sync = false;
        }
        _deleteButton.IsEnabled = _presets.Count > 1;
    }

    private void LoadCurrent()
    {
        var preset = CurrentPreset();
        _sync = true;
        try
        {
            _presetCombo.SelectedItem = preset;
            _nameBox.Text = preset?.Name ?? "";
            _battlelogCheck.IsChecked = preset?.OpenBattlelog == true;
            var ids = new HashSet<string>(preset?.ServiceIds ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            foreach (var pair in _serviceChecks) pair.Value.IsChecked = ids.Contains(pair.Key);
        }
        finally
        {
            _sync = false;
        }
        _errorText.IsVisible = false;
        _errorText.Text = "";
    }

    private void ApplyFieldsToCurrent()
    {
        if (_sync) return;
        var preset = CurrentPreset();
        if (preset is null) return;
        preset.Name = _nameBox.Text ?? "";
        preset.OpenBattlelog = _battlelogCheck.IsChecked == true;
        preset.ServiceIds = _serviceChecks.Where(p => p.Value.IsChecked == true).Select(p => p.Key).ToList();
    }

    private void OnPresetSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_sync) return;
        if (_presetCombo.SelectedItem is not LaunchPreset preset) return;
        if (string.Equals(preset.Id, _currentId, StringComparison.OrdinalIgnoreCase)) return;
        ApplyFieldsToCurrent();
        _currentId = preset.Id;
        LoadCurrent();
    }

    private void OnServiceCheckChanged(object? sender, RoutedEventArgs e)
    {
        if (_sync) return;
        if (sender is CheckBox check && check.Tag is string id && check.IsChecked == true)
        {
            var def = _profile.Services.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
            if (def is not null)
            {
                foreach (var other in LaunchPresetService.LaunchableServices(_profile))
                {
                    if (other.IsBotServer == def.IsBotServer) continue;
                    if (!string.Equals(other.GameKey, def.GameKey, StringComparison.OrdinalIgnoreCase)) continue;
                    if (_serviceChecks.TryGetValue(other.Id, out var otherCheck) && otherCheck.IsChecked == true)
                        otherCheck.IsChecked = false;
                }
            }
        }
        ApplyFieldsToCurrent();
    }

    private void OnAddClick(object? sender, RoutedEventArgs e)
    {
        ApplyFieldsToCurrent();
        var baseName = T("preset.new_name");
        var name = baseName;
        var n = 2;
        while (_presets.Any(p => string.Equals((p.Name ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase)))
            name = baseName + " " + n++;
        var preset = new LaunchPreset
        {
            Id = LaunchPresetService.NewId(),
            Name = name,
            OpenBattlelog = true,
        };
        _presets.Add(preset);
        _currentId = preset.Id;
        RefreshSelector();
        LoadCurrent();
        _nameBox.Focus();
        _nameBox.SelectAll();
    }

    private void OnDeleteClick(object? sender, RoutedEventArgs e)
    {
        if (_presets.Count <= 1)
        {
            ShowError(T("preset.err_last"));
            return;
        }
        var preset = CurrentPreset();
        if (preset is null) return;
        var index = _presets.IndexOf(preset);
        _presets.Remove(preset);
        _currentId = _presets[Math.Min(index, _presets.Count - 1)].Id;
        RefreshSelector();
        LoadCurrent();
    }

    private void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        ApplyFieldsToCurrent();
        var preset = CurrentPreset();
        if (preset is null) return;
        var error = LaunchPresetService.Validate(_profile, preset, _presets, _lang);
        if (error.Length > 0)
        {
            ShowError(error);
            return;
        }
        foreach (var p in _presets)
        {
            p.Name = (p.Name ?? "").Trim();
            p.ServiceIds = (p.ServiceIds ?? new List<string>())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        _settings.LaunchPresets = _presets;
        _settings.SelectedPresetId = preset.Id;
        SettingsStore.Save(_settings);
        Saved = true;
        SavedMessage = T("preset.saved");
        Close(true);
    }

    private void ShowError(string text)
    {
        _errorText.Text = text;
        _errorText.IsVisible = text.Length > 0;
    }
}
