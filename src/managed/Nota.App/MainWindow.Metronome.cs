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
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Presentation;
using Nota.Infrastructure;

namespace Nota.App;

public partial class MainWindow
{
    private void ShowMetronomeEditor()
    {
        if (_vm is not { } vm) return;
        var panel = new StackPanel { Spacing = NotaSpace.Tile, Width = 340 };
        var flyout = new Flyout { Content = panel, ShowMode = FlyoutShowMode.Transient };
        panel.AddHandler(InputElement.KeyDownEvent, (_, e) => HandleTransportKeyTunnel(e), RoutingStrategies.Tunnel);
        var body = new ContentControl();
        var marker = Timeline.MeterAtPlayhead();
        var sounds = new MetronomeSoundsPanel(this, vm);
        var pattern = new ClickPatternEditor(marker, vm.Settings, Timeline.SetClickPattern, clickSounds => _ = sounds.LoadAsync(clickSounds));
        var options = BuildMetronomeOptions(vm, marker, Timeline.SetGridAccents);
        panel.Children.Add(ClipEditorKit.Segments(
            [Loc.T("metronome.pattern"), Loc.T("metronome.sounds"), Loc.T("metronome.options")], 0,
            index => body.Content = index switch { 0 => pattern, 1 => sounds, _ => options }, out _));
        body.Content = pattern;
        panel.Children.Add(body);
        var pulseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        pulseTimer.Tick += (_, _) =>
        {
            var grid = Timeline.ProjectMeterGrid;
            double beat = Timeline.PlayheadBeats;
            var region = grid?.AtBeat(beat);
            if (!vm.Engine.IsPlaying || !ReferenceEquals(body.Content, pattern) ||
                (region?.Marker.Bar ?? 0) != pattern.RegionBar)
            {
                pattern.ClearPlayhead();
                return;
            }
            pattern.ShowPlayhead(beat - (region?.StartBeat ?? 0));
        };
        flyout.Opened += (_, _) => pulseTimer.Start();
        flyout.Closed += (_, _) => pulseTimer.Stop();
        flyout.ShowAt(MetronomeBtn);
    }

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
        };
        choices.SelectionChanged += (_, _) =>
        {
            if (choices.SelectedIndex < 0) return;
            vm.Transport.CountInBars = bars[choices.SelectedIndex];
            vm.Settings.Current.CountInBars = vm.Transport.CountInBars;
            vm.Settings.Save();
        };
        return new StackPanel { Spacing = NotaSpace.Tile, Children =
            { new TextBlock { Text = Loc.T("metronome.count_in") }, choices, BuildGridAccentEditor(marker, applyGrid) } };
    }

    private static Control BuildGridAccentEditor(MeterMarker marker, Func<int, int, uint, bool> apply)
    {
        var count = new NumericUpDown
        {
            Minimum = 1, Maximum = 32, Width = 116, HorizontalAlignment = HorizontalAlignment.Left,
            Value = marker.GridCount > 0 ? marker.GridCount : Math.Clamp(marker.Numerator, 1, 32),
            FormatString = "0",
        };
        var columns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        var scroll = new ScrollViewer { Content = columns, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        var invalid = new TextBlock { Text = Loc.T("metronome.region_changed"), IsVisible = false };
        var clear = new Button { Content = Loc.T("metronome.clear_grid_accents"), Classes = { "chip", "flat" } };
        uint accents = marker.GridAccents;

        int Subdivisions() => (int)(count.Value ?? 1);
        void Apply()
        {
            invalid.IsVisible = !apply(marker.Bar, Subdivisions(), accents);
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
                    Classes = { "chip", "flat" },
                };
                Avalonia.Automation.AutomationProperties.SetName(button, Loc.F("metronome.grid_accent_at", i + 1));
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
        return new StackPanel
        {
            Spacing = NotaSpace.Tile,
            Children =
            {
                new TextBlock { Text = Loc.F("metronome.grid_accents_at", marker.Bar + 1) },
                new TextBlock { Text = Loc.T("metronome.grid_subdivisions") },
                count, scroll, clear, invalid,
            },
        };
    }

    private sealed class MetronomeSoundsPanel : StackPanel
    {
        private readonly MainWindowViewModel _vm;
        private readonly TextBlock _normalName = new() { TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
        private readonly TextBlock _strongName = new() { TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
        private readonly TextBlock _error = new() { Text = Loc.T("metronome.sound_load_failed"), IsVisible = false, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

        public MetronomeSoundsPanel(MainWindow owner, MainWindowViewModel vm)
        {
            _vm = vm;
            Spacing = NotaSpace.Tile;
            Children.Add(BuildSoundRow(owner, false, _normalName));
            Children.Add(BuildSoundRow(owner, true, _strongName));
            Children.Add(_error);
            RefreshNames();
        }

        private Control BuildSoundRow(MainWindow owner, bool strong, TextBlock name)
        {
            var choose = new Button { Content = Loc.T("metronome.choose_sound"), Classes = { "chip", "flat" } };
            var reset = new Button { Content = Loc.T("metronome.built_in_sound"), Classes = { "chip", "flat" } };
            var row = new StackPanel { Spacing = NotaSpace.Tile };
            row.Children.Add(new TextBlock { Text = strong ? Loc.T("metronome.strong") : Loc.T("metronome.normal") });
            row.Children.Add(name);
            row.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = NotaSpace.Tile,
                Children = { choose, reset } });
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
            _error.IsVisible = !await _vm.Engine.SetClickSoundAsync(strong, path);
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
            _normalName.Text = Path.GetFileName(sounds.Normal) ?? Loc.T("metronome.built_in_sound");
            _strongName.Text = Path.GetFileName(sounds.Strong) ?? Loc.T("metronome.built_in_sound");
        }
    }

    private sealed class ClickPatternEditor : StackPanel
    {
        private const int MaxClicks = 32;
        private readonly MeterMarker _marker;
        private readonly ISettingsService _settings;
        private readonly Func<int, int, ulong, bool> _apply;
        private readonly TextBlock _invalid = new() { Text = Loc.T("metronome.region_changed"), IsVisible = false };
        private readonly NumericUpDown _countField;
        private readonly ComboBox _presetPicker = new() { MinWidth = 122, PlaceholderText = Loc.T("metronome.custom_pattern") };
        private readonly StackPanel _columns = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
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
            if (_playheadColumn >= 0 && _playheadColumn < _columns.Children.Count)
                ((StackPanel)_columns.Children[_playheadColumn]).Background = null;
            _playheadColumn = column;
            if (column >= 0 && column < _columns.Children.Count)
                ((StackPanel)_columns.Children[column]).Background = NotaPalette.Wash(NotaPalette.Accent, 51);
        }

        public ClickPatternEditor(MeterMarker marker, ISettingsService settings,
            Func<int, int, ulong, bool> apply, Action<ClickSounds> loadSounds)
        {
            _marker = marker;
            _settings = settings;
            _apply = apply;
            Spacing = NotaSpace.Tile;
            _countField = new NumericUpDown
            {
                Minimum = 1, Maximum = MaxClicks, Width = 116, FormatString = "0",
            };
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
            Children.Add(new TextBlock
            {
                Text = Loc.F("metronome.region", marker.Bar + 1, marker.Numerator, marker.Denominator),
            });
            Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = NotaSpace.Tile, Children =
                {
                    Field(Loc.T("metronome.clicks"), _countField), Field(Loc.T("metronome.preset"), _presetPicker),
                } });

            var labels = new StackPanel { Spacing = 2 };
            foreach (int level in new[] { 2, 1, 0 })
                labels.Children.Add(new TextBlock
                {
                    Text = AccentName(level), Height = 24, VerticalAlignment = VerticalAlignment.Center,
                });
            var scroll = new ScrollViewer
            {
                Content = _columns, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            var matrix = new DockPanel { Children = { labels, scroll } };
            DockPanel.SetDock(labels, Dock.Left);
            Children.Add(matrix);

            var name = new TextBox { PlaceholderText = Loc.T("metronome.preset_name"), MaxLength = 64, MinWidth = 140 };
            var save = new Button { Content = Loc.T("common.save_preset"), Classes = { "chip", "flat" } };
            save.Click += (_, _) =>
            {
                if (name.Text?.Trim() is not { Length: > 0 } title) return;
                _settings.Current.MetronomePatterns[title] = new ClickPatternPreset(Count, _accents, _settings.Current.MetronomeSounds);
                _settings.Save();
                RefreshPresets(title);
            };
            Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = NotaSpace.Tile, Children = { name, save } });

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

        private void BuildGrid()
        {
            _playheadColumn = -1;
            _columns.Children.Clear();
            for (int i = 0; i < Count; i++)
            {
                int index = i;
                var column = new StackPanel { Spacing = 2 };
                foreach (int level in new[] { 2, 1, 0 })
                {
                    var cell = new ToggleButton
                    {
                        Content = new Glyph(GlyphKind.Dot, 8),
                        IsChecked = (int)((_accents >> (index * 2)) & 3) == level,
                        Classes = { "chip", "flat" }, Width = 24, Height = 24, Padding = new Thickness(0),
                        HorizontalContentAlignment = HorizontalAlignment.Center,
                    };
                    var label = Loc.F("metronome.click_state", index + 1, AccentName(level));
                    Avalonia.Automation.AutomationProperties.SetName(cell, label);
                    ToolTip.SetTip(cell, label);
                    cell.Click += (_, _) =>
                    {
                        _useDefault = false;
                        _accents = (_accents & ~(3UL << (index * 2))) | ((ulong)level << (index * 2));
                        for (int row = 0; row < column.Children.Count; row++)
                            ((ToggleButton)column.Children[row]).IsChecked = row == 2 - level;
                        ApplyPattern();
                    };
                    column.Children.Add(cell);
                }
                _columns.Children.Add(column);
            }
        }

        private static string AccentName(int level) => level switch
        {
            2 => Loc.T("metronome.strong"),
            1 => Loc.T("metronome.normal"),
            _ => Loc.T("metronome.muted"),
        };

        private static Control Field(string label, Control control) => new StackPanel
        {
            Spacing = 2, Children = { new TextBlock { Text = label }, control },
        };
    }
}
