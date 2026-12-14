// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using Nota.Application;
using MeterMarker = Nota.Engine.MeterMarker;
using Nota.Application.Localization;
using Nota.Presentation;
using Nota.Infrastructure;

namespace Nota.App;

// The metronome popover (right-click the metronome): a title with the meter region it edits,
// the Click pattern · Sounds · Options tabs, and under them one small form per tab — labels in
// a column on the left, Nota's own fields (DESIGN.md § Fields, § Menus, popovers, dialogs).
public partial class MainWindow
{
    private const double MetronomePopoverW = 312, MetronomeLabelW = 72;

    private void ShowMetronomeEditor()
    {
        if (_vm is not { } vm) return;
        var panel = new StackPanel { Spacing = 12, Width = MetronomePopoverW };
        var flyout = new Flyout { Content = panel, ShowMode = FlyoutShowMode.Transient };
        flyout.FlyoutPresenterClasses.Add("form");
        panel.AddHandler(InputElement.KeyDownEvent, (_, e) => HandleTransportKeyTunnel(e), RoutingStrategies.Tunnel);
        var body = new ContentControl();
        var marker = Timeline.MeterAtPlayhead();
        var sounds = new MetronomeSoundsPanel(this, vm);
        var pattern = new ClickPatternEditor(marker, vm.Settings, Timeline.SetClickPattern, clickSounds => _ = sounds.LoadAsync(clickSounds));
        var options = BuildMetronomeOptions(vm, marker, Timeline.SetGridAccents);

        var title = new TextBlock { Text = Loc.T("metronome.title"), Classes = { "Title" }, VerticalAlignment = VerticalAlignment.Center };
        var region = new TextBlock
        {
            Text = Loc.F("metronome.region", marker.Bar + 1, marker.Numerator, marker.Denominator),
            Classes = { "CellLabel" }, VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(region, 1);
        panel.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { title, region } });
        panel.Children.Add(ClipEditorKit.Segments(
            [Loc.T("metronome.pattern"), Loc.T("metronome.sounds"), Loc.T("metronome.options")], 0,
            index => body.Content = index switch { 0 => pattern, 1 => sounds, _ => options }, out _, fill: true));
        body.Content = pattern;
        panel.Children.Add(body);
        var pulseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        pulseTimer.Tick += (_, _) =>
        {
            var grid = Timeline.ProjectMeterGrid;
            double beat = Timeline.PlayheadBeats;
            var at = grid?.AtBeat(beat);
            if (!vm.Engine.Transport.IsPlaying || !ReferenceEquals(body.Content, pattern) ||
                (at?.Marker.Bar ?? 0) != pattern.RegionBar)
            {
                pattern.ClearPlayhead();
                return;
            }
            pattern.ShowPlayhead(beat - (at?.StartBeat ?? 0));
        };
        flyout.Opened += (_, _) => pulseTimer.Start();
        flyout.Closed += (_, _) => pulseTimer.Stop();
        flyout.ShowAt(MetronomeBtn);
    }

    // ---- Shared form pieces -------------------------------------------------------------

    /// <summary>A form of labelled rows: the label in ink 3 on the left, the control on the right.</summary>
    private static Grid MetronomeForm(params (string Label, Control Control)[] rows)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions($"{MetronomeLabelW.ToString(NotaNum.Culture)},*"),
            ColumnSpacing = 8, RowSpacing = NotaSpace.Tile,
        };
        for (int i = 0; i < rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock { Text = rows[i].Label, Classes = { "CellLabel" }, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(label, i);
            Grid.SetRow(rows[i].Control, i);
            Grid.SetColumn(rows[i].Control, 1);
            grid.Children.Add(label);
            grid.Children.Add(rows[i].Control);
        }
        return grid;
    }

    private static NumericUpDown MetronomeCountField(int value, int maximum) => new()
    {
        Minimum = 1, Maximum = maximum, Value = Math.Clamp(value, 1, maximum), Increment = 1, FormatString = "0",
        Width = 52, ShowButtonSpinner = false, HorizontalAlignment = HorizontalAlignment.Left, Classes = { "field" },
    };

    private static TextBlock MetronomeAlert(string text) => new()
    {
        Text = text, Classes = { "Caption", "alert" }, IsVisible = false, TextWrapping = TextWrapping.Wrap,
    };

    // ---- Options: count-in and grid accents ---------------------------------------------

    private static Control BuildMetronomeOptions(MainWindowViewModel vm, MeterMarker marker, Func<int, int, uint, bool> applyGrid)
    {
        int[] bars = [0, 1, 2, 4];
        var choices = new ComboBox
        {
            ItemsSource = new[]
            {
                Loc.T("metronome.count_in_off"), Loc.T("metronome.count_in_one"),
                Loc.F("metronome.count_in_bars", 2), Loc.F("metronome.count_in_bars", 4),
            },
            SelectedIndex = Array.IndexOf(bars, vm.Transport.CountInBars),
            MinWidth = 120, HorizontalAlignment = HorizontalAlignment.Left,
        };
        choices.SelectionChanged += (_, _) =>
        {
            if (choices.SelectedIndex < 0) return;
            vm.Transport.CountInBars = bars[choices.SelectedIndex];
            vm.Settings.Current.CountInBars = vm.Transport.CountInBars;
            vm.Settings.Save();
        };
        return new StackPanel
        {
            Spacing = 12,
            Children = { MetronomeForm((Loc.T("metronome.count_in"), choices)), BuildGridAccentEditor(marker, applyGrid) },
        };
    }

    private static Control BuildGridAccentEditor(MeterMarker marker, Func<int, int, uint, bool> apply)
    {
        var count = MetronomeCountField(marker.GridCount > 0 ? marker.GridCount : marker.Numerator, 32);
        var columns = new WrapPanel { ItemSpacing = 4, LineSpacing = 4 };
        var invalid = MetronomeAlert(Loc.T("metronome.region_changed"));
        var clear = new Button { Content = Loc.T("metronome.clear_grid_accents"), Classes = { "ghost" } };
        uint accents = marker.GridAccents;

        int Subdivisions() => (int)(count.Value ?? 1);
        void Apply()
        {
            invalid.IsVisible = !apply(marker.Bar, Subdivisions(), accents);
            clear.IsVisible = accents != 0;
        }
        void Rebuild()
        {
            columns.Children.Clear();
            for (int i = 0; i < Subdivisions(); i++)
            {
                uint bit = 1u << i;
                var button = new ToggleButton
                {
                    Content = (i + 1).ToString(NotaNum.Culture),
                    IsChecked = (accents & bit) != 0,
                    Classes = { "chip" }, MinWidth = 26, Padding = new Thickness(0),
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                };
                var name = Loc.F("metronome.grid_accent_at", i + 1);
                Avalonia.Automation.AutomationProperties.SetName(button, name);
                ToolTip.SetTip(button, name);
                button.Click += (_, _) =>
                {
                    accents = button.IsChecked == true ? accents | bit : accents & ~bit;
                    Apply();
                };
                columns.Children.Add(button);
            }
        }
        count.ValueChanged += (_, _) =>
        {
            accents &= uint.MaxValue >> (32 - Subdivisions());
            Rebuild();
            Apply();
        };
        clear.Click += (_, _) =>
        {
            accents = 0;
            Rebuild();
            Apply();
        };
        Rebuild();
        clear.IsVisible = accents != 0;   // only when there is something to clear

        var heading = new TextBlock { Text = Loc.T("metronome.grid_accents"), Classes = { "SectionLabel" }, VerticalAlignment = VerticalAlignment.Center };
        clear.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(clear, 1);
        return new StackPanel
        {
            Spacing = NotaSpace.Tile,
            Children =
            {
                new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { heading, clear } },
                MetronomeForm((Loc.T("metronome.grid_subdivisions"), count)),
                columns,
                new TextBlock { Text = Loc.T("metronome.grid_accents_hint"), Classes = { "CellLabel" }, TextWrapping = TextWrapping.Wrap },
                invalid,
            },
        };
    }

    // ---- Sounds: one row per click kind -------------------------------------------------

    private sealed class MetronomeSoundsPanel : StackPanel
    {
        private readonly MainWindowViewModel _vm;
        private readonly TextBlock _normalName = SoundName();
        private readonly TextBlock _strongName = SoundName();
        private readonly Button _normalReset = ResetButton();
        private readonly Button _strongReset = ResetButton();
        private readonly TextBlock _error = MetronomeAlert(Loc.T("metronome.sound_load_failed"));

        public MetronomeSoundsPanel(MainWindow owner, MainWindowViewModel vm)
        {
            _vm = vm;
            Spacing = NotaSpace.Tile;
            Children.Add(BuildSoundRow(owner, true, _strongName, _strongReset));
            Children.Add(BuildSoundRow(owner, false, _normalName, _normalReset));
            Children.Add(new TextBlock { Text = Loc.T("metronome.sounds_hint"), Classes = { "CellLabel" }, TextWrapping = TextWrapping.Wrap });
            Children.Add(_error);
            RefreshNames();
        }

        private static TextBlock SoundName() => new()
        {
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
            FontSize = 11.5,
        };

        private static Button ResetButton()
        {
            var reset = new Button
            {
                Content = new Glyph(GlyphKind.Close, 14), Classes = { "ghost" }, Padding = new Thickness(6, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            ToolTip.SetTip(reset, Loc.T("metronome.use_built_in"));
            Avalonia.Automation.AutomationProperties.SetName(reset, Loc.T("metronome.use_built_in"));
            return reset;
        }

        private Control BuildSoundRow(MainWindow owner, bool strong, TextBlock name, Button reset)
        {
            var choose = new Button { Content = Loc.T("metronome.choose"), VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(choose, Loc.T("metronome.choose_sound"));
            var well = new Border
            {
                Height = ClipEditorKit.FieldH, CornerRadius = NotaRadius.Field, Padding = new Thickness(9, 0),
                Child = name,
            };
            well.BindResource(Border.BackgroundProperty, "Brush.Well");
            var label = new TextBlock
            {
                Text = strong ? Loc.T("metronome.strong") : Loc.T("metronome.normal"),
                Classes = { "CellLabel" }, VerticalAlignment = VerticalAlignment.Center,
            };
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions($"{MetronomeLabelW.ToString(NotaNum.Culture)},*,Auto,Auto"),
                ColumnSpacing = 6, Children = { label, well, choose, reset },
            };
            Grid.SetColumn(well, 1);
            Grid.SetColumn(choose, 2);
            Grid.SetColumn(reset, 3);
            choose.Click += async (_, _) =>
            {
                string? copied = null;
                IsEnabled = false;
                try
                {
                    var title = Loc.T("metronome.choose_sound");
                    var files = await owner.PickFilesAsync(new FilePickerOpenOptions
                    {
                        Title = title, AllowMultiple = false,
                        FileTypeFilter = [new FilePickerFileType(title) { Patterns = ["*.wav", "*.aif", "*.aiff", "*.flac", "*.mp3", "*.ogg"] }],
                    });
                    if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
                    var directory = Path.Combine(NotaPaths.DataDir, "metronome", Guid.NewGuid().ToString("N"));
                    copied = Path.Combine(directory, Path.GetFileName(path));
                    string destination = copied;
                    bool imported = await Task.Run(() =>
                    {
                        // Bound the copy as well as the native decoded duration.
                        if (new FileInfo(path).Length > 32 * 1024 * 1024) return false;
                        Directory.CreateDirectory(directory);
                        File.Copy(path, destination);
                        return true;
                    });
                    if (!imported) _error.IsVisible = true;
                    else if (await SetSound(strong, copied)) copied = null;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    _error.IsVisible = true;
                }
                finally
                {
                    IsEnabled = true;
                    if (copied is not null)
                    {
                        try { File.Delete(copied); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
            };
            reset.Click += async (_, _) => await SetSound(strong, null);
            return row;
        }

        public async Task LoadAsync(ClickSounds sounds)
        {
            var result = await Task.WhenAll(SetSound(false, sounds.Normal), SetSound(true, sounds.Strong));
            _error.IsVisible = !result[0] || !result[1];
        }

        private async Task<bool> SetSound(bool strong, string? path)
        {
            _error.IsVisible = !await _vm.Engine.Transport.SetClickSoundAsync(strong, path);
            if (_error.IsVisible) return false;
            var sounds = _vm.Settings.Current.MetronomeSounds;
            _vm.Settings.Current.MetronomeSounds = strong ? sounds with { Strong = path } : sounds with { Normal = path };
            _vm.Settings.Save();
            RefreshNames();
            return true;
        }

        private void RefreshNames()
        {
            var sounds = _vm.Settings.Current.MetronomeSounds;
            Show(_normalName, _normalReset, sounds.Normal);
            Show(_strongName, _strongReset, sounds.Strong);
        }

        // A chosen file shows its name in ink 1 and a reset key; the built-in click is named in
        // ink 3 and has nothing to reset.
        private static void Show(TextBlock name, Button reset, string? path)
        {
            name.Text = Path.GetFileName(path) ?? Loc.T("metronome.built_in_sound");
            name.BindResource(TextBlock.ForegroundProperty, path is null ? "Brush.TextTertiary" : "Brush.TextPrimary");
            ToolTip.SetTip(name, path);
            reset.IsVisible = path is not null;
        }
    }

    // ---- Click pattern: the beat strip --------------------------------------------------

    private sealed class ClickPatternEditor : StackPanel
    {
        private const int MaxClicks = 32;
        private readonly MeterMarker _marker;
        private readonly ISettingsService _settings;
        private readonly Func<int, int, ulong, bool> _apply;
        private readonly TextBlock _invalid = MetronomeAlert(Loc.T("metronome.region_changed"));
        private readonly NumericUpDown _countField;
        private readonly ComboBox _presetPicker = new()
        {
            PlaceholderText = Loc.T("metronome.custom_pattern"), HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        private readonly WrapPanel _beats = new() { ItemSpacing = 4, LineSpacing = 6 };
        private string[] _presetNames = [];
        private (string Name, ClickPatternPreset Pattern)[] _factoryPresets = [];
        private ulong _accents;
        private bool _useDefault, _loading;
        private int _playheadColumn = -1;
        public int RegionBar => _marker.Bar;

        public void ShowPlayhead(double regionBeat)
        {
            double barLength = 4.0 * _marker.Numerator / _marker.Denominator;
            double phase = Math.Max(0, regionBeat) % barLength;
            SetPlayheadColumn(Math.Min(Count - 1, (int)(phase / barLength * Count)));
        }

        public void ClearPlayhead() => SetPlayheadColumn(-1);

        private void SetPlayheadColumn(int column)
        {
            if (_playheadColumn == column) return;
            if (_playheadColumn >= 0 && _playheadColumn < _beats.Children.Count)
                ((BeatCell)_beats.Children[_playheadColumn]).Playing = false;
            _playheadColumn = column;
            if (column >= 0 && column < _beats.Children.Count)
                ((BeatCell)_beats.Children[column]).Playing = true;
        }

        public ClickPatternEditor(MeterMarker marker, ISettingsService settings,
            Func<int, int, ulong, bool> apply, Action<ClickSounds> loadSounds)
        {
            _marker = marker;
            _settings = settings;
            _apply = apply;
            Spacing = 12;
            _countField = MetronomeCountField(Math.Max(1, marker.Numerator), MaxClicks);
            _countField.ValueChanged += (_, _) =>
            {
                if (_loading) return;
                _useDefault = false;
                BuildGrid();
                ApplyPattern();
            };
            _presetPicker.SelectionChanged += (_, _) =>
            {
                if (_loading || _presetPicker.SelectedIndex < 0) return;
                int index = _presetPicker.SelectedIndex;
                var preset = index < _factoryPresets.Length
                    ? _factoryPresets[index].Pattern
                    : _settings.Current.MetronomePatterns[_presetNames[index - _factoryPresets.Length]];
                Load(preset);
                if (ApplyPattern() && preset.Sounds is { } clickSounds) loadSounds(clickSounds);
            };
            Children.Add(MetronomeForm((Loc.T("metronome.preset"), _presetPicker), (Loc.T("metronome.clicks"), _countField)));

            Children.Add(new StackPanel
            {
                Spacing = NotaSpace.Tile,
                Children =
                {
                    _beats,
                    new TextBlock { Text = Loc.T("metronome.cycle_hint"), Classes = { "CellLabel" }, TextWrapping = TextWrapping.Wrap },
                },
            });

            var name = new TextBox
            {
                PlaceholderText = Loc.T("metronome.preset_name"), MaxLength = 64, Classes = { "field" },
            };
            var save = new Button { Content = Loc.T("common.save_preset"), IsEnabled = false };
            name.TextChanged += (_, _) => save.IsEnabled = name.Text?.Trim() is { Length: > 0 };
            void Save()
            {
                if (name.Text?.Trim() is not { Length: > 0 } title) return;
                _settings.Current.MetronomePatterns[title] = new ClickPatternPreset(Count, _accents, _settings.Current.MetronomeSounds);
                _settings.Save();
                RefreshPresets(title);
                name.Text = "";
            }
            save.Click += (_, _) => Save();
            name.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                Save();
            };
            Grid.SetColumn(save, 1);
            Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6, Children = { name, save } });

            Children.Add(_invalid);
            RefreshPresets(null);
            Load(new ClickPatternPreset(marker.ClickCount, marker.ClickAccents));
            _loading = true;
            if (_useDefault) _presetPicker.SelectedIndex = 0;
            _loading = false;
        }

        private int Count => (int)(_countField.Value ?? 1);

        private bool ApplyPattern()
        {
            bool applied = _apply(_marker.Bar, _useDefault ? 0 : Count, _useDefault ? 0 : _accents);
            _invalid.IsVisible = !applied;
            return applied;
        }

        private void RefreshPresets(string? selected)
        {
            _loading = true;
            _factoryPresets =
            [
                (Loc.T("metronome.default_pattern"), default),
                (Loc.T("metronome.preset_common_time"), GroupedPattern(4)),
                (Loc.T("metronome.preset_waltz"), GroupedPattern(3)),
                (Loc.T("metronome.preset_compound_duple"), GroupedPattern(3, 3)),
                (Loc.T("metronome.preset_five"), GroupedPattern(3, 2)),
                (Loc.T("metronome.preset_seven_short_first"), GroupedPattern(2, 2, 3)),
                (Loc.T("metronome.preset_seven_long_first"), GroupedPattern(3, 2, 2)),
                (Loc.T("metronome.preset_nine"), GroupedPattern(3, 3, 3)),
                (Loc.T("metronome.preset_twelve"), GroupedPattern(3, 3, 3, 3)),
            ];
            _presetNames = _settings.Current.MetronomePatterns.Keys.Order(StringComparer.CurrentCultureIgnoreCase).ToArray();
            _presetPicker.ItemsSource = _factoryPresets.Select(preset => preset.Name).Concat(_presetNames).ToArray();
            _presetPicker.SelectedIndex = selected is null ? -1 : Array.IndexOf(_presetNames, selected) + _factoryPresets.Length;
            _loading = false;
        }

        private static ClickPatternPreset GroupedPattern(params int[] groups)
        {
            int count = 0;
            ulong accents = 0;
            foreach (int group in groups)
            {
                accents |= 2UL << (count++ * 2);
                for (int i = 1; i < group; i++) accents |= 1UL << (count++ * 2);
            }
            return new ClickPatternPreset(count, accents);
        }

        private void Load(ClickPatternPreset preset)
        {
            _loading = true;
            _useDefault = preset.ClickCount == 0;
            _countField.Value = Math.Clamp(_useDefault ? _marker.Numerator : preset.ClickCount, 1, MaxClicks);
            _accents = _useDefault ? 0x5555555555555556UL : preset.ClickAccents;
            _loading = false;
            BuildGrid();
        }

        private int LevelAt(int index) => (int)((_accents >> (index * 2)) & 3);

        private void SetLevel(int index, int level)
        {
            _useDefault = false;
            _accents = (_accents & ~(3UL << (index * 2))) | ((ulong)level << (index * 2));
            ((BeatCell)_beats.Children[index]).Level = level;
            if (_presetPicker.SelectedIndex >= 0)
            {
                _loading = true;
                _presetPicker.SelectedIndex = -1;   // the pattern no longer matches a preset: "Custom"
                _loading = false;
            }
            ApplyPattern();
        }

        private void BuildGrid()
        {
            _playheadColumn = -1;
            _beats.Children.Clear();
            for (int i = 0; i < Count; i++)
            {
                int index = i;
                var cell = new BeatCell(index, LevelAt(index));
                cell.Click += (_, _) => SetLevel(index, cell.Level switch { 2 => 1, 1 => 0, _ => 2 });
                cell.ContextMenu = new ContextMenu
                {
                    ItemsSource = new[] { 2, 1, 0 }.Select(level =>
                    {
                        var item = new MenuItem
                        {
                            Header = AccentName(level), ToggleType = MenuItemToggleType.Radio,
                            GroupName = "accent",
                        };
                        item.Click += (_, _) => SetLevel(index, level);
                        cell.ContextRequested += (_, _) => item.IsChecked = cell.Level == level;
                        return item;
                    }).ToArray(),
                };
                _beats.Children.Add(cell);
            }
        }

        internal static string AccentName(int level) => level switch
        {
            2 => Loc.T("metronome.strong"),
            1 => Loc.T("metronome.normal"),
            _ => Loc.T("metronome.muted"),
        };
    }

    /// <summary>One click of the pattern: a bar in a well whose height is its accent (tall =
    /// strong, half = normal, a stub = muted) and its colour too (orange, muted orange, grey),
    /// its number under it. The click sounding now is drawn in heading ink. A click steps
    /// strong → normal → muted; right-click picks.</summary>
    private sealed class BeatCell : Button
    {
        private const double WellH = 34, Inset = 3;
        private readonly int _index;
        private readonly Border _bar = new()
        {
            VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = NotaRadius.Fine,
            Margin = new Thickness(Inset),
        };
        private int _level;
        private bool _playing;

        // Take the Button theme and the Button / Button.ghost styles, which match by style key.
        protected override Type StyleKeyOverride => typeof(Button);

        public BeatCell(int index, int level)
        {
            _index = index;
            Classes.Add("ghost");
            Padding = new Thickness(2);
            MinWidth = 0;
            Height = double.NaN;
            var well = new Border { Width = 22, Height = WellH, CornerRadius = NotaRadius.Cell, Child = _bar };
            well.BindResource(Border.BackgroundProperty, "Brush.Well");
            var number = new TextBlock
            {
                Text = (index + 1).ToString(NotaNum.Culture), Classes = { "CellLabel" },
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            Content = new StackPanel { Spacing = 3, Children = { well, number } };
            Level = level;
        }

        public int Level
        {
            get => _level;
            set
            {
                _level = value;
                _bar.Height = value switch { 2 => WellH - 2 * Inset, 1 => (WellH - 2 * Inset) / 2, _ => 2 };
                Paint();
                var name = Loc.F("metronome.click_state", _index + 1, ClickPatternEditor.AccentName(value));
                ToolTip.SetTip(this, name);
                Avalonia.Automation.AutomationProperties.SetName(this, name);
            }
        }

        public bool Playing
        {
            get => _playing;
            set { _playing = value; Paint(); }
        }

        // Strong in the accent, normal in the muted accent, muted a grey stub; the click
        // sounding now is drawn in heading ink so it stands out from the orange bars.
        private void Paint() => _bar.BindResource(Border.BackgroundProperty, _playing ? "Brush.TextHeading"
            : _level switch { 2 => "Brush.Accent", 1 => "Brush.AccentEdge", _ => "Brush.TextDisabled" });
    }
}
