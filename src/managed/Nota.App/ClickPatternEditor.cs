// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using MeterMarker = Nota.Engine.MeterMarker;

namespace Nota.App;

internal sealed class ClickPatternEditor : StackPanel
{
    private const int MaxClicks = 32;
    private readonly MeterMarker _marker;
    private readonly ISettingsService _settings;
    private readonly Func<int, int, ulong, bool> _apply;
    private readonly TextBlock _invalid = new()
    {
        Text = Loc.T("metronome.region_changed"), Classes = { "Caption", "alert" },
        IsVisible = false, TextWrapping = TextWrapping.Wrap,
    };
    private readonly NumericUpDown _countField;
    private readonly ComboBox _presetPicker = new()
    {
        PlaceholderText = Loc.T("metronome.custom_pattern"), HorizontalAlignment = HorizontalAlignment.Stretch,
    };
    private readonly UniformGrid _beats = new();
    private string[] _presetNames = [];
    private (string Name, ClickPatternPreset Pattern)[] _factoryPresets = [];
    private ulong _accents;
    private bool _useDefault, _loading;
    private int _playheadColumn = -1;
    private readonly Button _preview = new() { Height = 36, MinWidth = 120, Focusable = true, IsTabStop = true };
    private readonly TextBlock _tempo = new() { Classes = { "CellLabel" }, VerticalAlignment = VerticalAlignment.Center };
    private bool _previewing;
    private double _bpm;
    public int RegionBar => _marker.Bar;

    public void ShowPlayhead(double regionBeat)
    {
        double barLength = 4.0 * _marker.Numerator / _marker.Denominator;
        double phase = Math.Max(0, regionBeat) % barLength;
        SetPlayheadColumn(Math.Min(Count - 1, (int)(phase / barLength * Count)));
    }

    public void ClearPlayhead() => SetPlayheadColumn(-1);

    public void SetPlayheadColumn(int column)
    {
        if (_playheadColumn == column) return;
        if (_playheadColumn >= 0 && _playheadColumn < _beats.Children.Count)
            ((BeatCell)_beats.Children[_playheadColumn]).Playing = false;
        _playheadColumn = column;
        if (column >= 0 && column < _beats.Children.Count)
            ((BeatCell)_beats.Children[column]).Playing = true;
    }

    public ClickPatternEditor(MeterMarker marker, ISettingsService settings,
        Func<int, int, ulong, bool> apply, Action<ClickSounds> loadSounds, Action<bool> preview)
    {
        _marker = marker;
        _settings = settings;
        _apply = apply;
        Spacing = 12;
        _countField = new NumericUpDown
        {
            Minimum = 1, Maximum = MaxClicks, Increment = 1, FormatString = "0", Width = 46,
            ShowButtonSpinner = false, Classes = { "field" },
        };
        _countField.ValueChanged += (_, _) =>
        {
            if (_loading) return;
            _presetPicker.SelectedIndex = -1;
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
        AutomationProperties.SetName(_presetPicker, Loc.T("metronome.preset"));
        AutomationProperties.SetName(_countField, Loc.T("metronome.clicks"));
        Children.Add(PresetRow());
        Children.Add(PatternCard());
        Children.Add(PreviewRow(preview));
        Children.Add(_invalid);
        RefreshPresets(null);
        Load(new ClickPatternPreset(marker.ClickCount, marker.ClickAccents));
        _loading = true;
        if (_useDefault) _presetPicker.SelectedIndex = 0;
        _loading = false;
    }

    private int Count => Math.Clamp((int)(_countField.Value ?? 1), 1, MaxClicks);

    private static Grid Row(string columns, double gap, params Control[] cells)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions(columns), ColumnSpacing = gap };
        for (int i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            row.Children.Add(cells[i]);
        }
        return row;
    }

    private static Button Icon(GlyphKind kind, string label, Action action)
    {
        var button = new Button
        {
            Content = new Glyph(kind, 16), Padding = new Thickness(0), Width = 28,
            Height = 28, Focusable = true, IsTabStop = true,
        };
        ToolTip.SetTip(button, label);
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => action();
        return button;
    }

    private Control PresetRow()
    {
        var name = new TextBox { PlaceholderText = Loc.T("metronome.preset_name"), MaxLength = 64, Classes = { "field" } };
        var save = new Button { Content = Loc.T("common.save_preset"), IsEnabled = false, Focusable = true, IsTabStop = true };
        var form = Row("*,Auto", 8, name, save);
        form.IsVisible = false;
        var bookmark = Icon(GlyphKind.Bookmark, Loc.T("common.save_preset"), () =>
        {
            form.IsVisible = !form.IsVisible;
            if (form.IsVisible) name.Focus();
        });
        bookmark.Width = 36;
        bookmark.Height = 32;
        name.TextChanged += (_, _) => save.IsEnabled = name.Text?.Trim() is { Length: > 0 };
        void Save()
        {
            if (name.Text?.Trim() is not { Length: > 0 } title) return;
            _settings.Current.MetronomePatterns[title] = new ClickPatternPreset(Count, _accents, _settings.Current.MetronomeSounds);
            _settings.Save();
            RefreshPresets(title);
            name.Text = "";
            form.IsVisible = false;
            bookmark.Focus();
        }
        save.Click += (_, _) => Save();
        name.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Save();
        };
        return new StackPanel { Spacing = 8, Children = { Row("*,Auto", 8, _presetPicker, bookmark), form } };
    }

    private Control PatternCard()
    {
        var fewer = Icon(GlyphKind.Minus, Loc.T("metronome.fewer"), () => _countField.Value = Math.Max(1, Count - 1));
        var more = Icon(GlyphKind.Plus, Loc.T("metronome.more"), () => _countField.Value = Math.Min(MaxClicks, Count + 1));
        var heading = new TextBlock { Text = Loc.T("metronome.clicks"), VerticalAlignment = VerticalAlignment.Center };
        var count = Row("*,Auto,Auto,Auto", 0, heading, fewer, _countField, more);
        Control Legend(int level) => Row("Auto,*", 6, Symbol(level),
            new TextBlock { Text = AccentName(level), Classes = { "CellLabel" }, VerticalAlignment = VerticalAlignment.Center });
        var legend = Row("*,*,*", 4, Legend(2), Legend(1), Legend(0));
        ToolTip.SetTip(legend, Loc.T("metronome.cycle_hint"));
        return new Border
        {
            CornerRadius = NotaRadius.Card, Padding = new Thickness(8, 10), Background = NotaPalette.SurfaceInset,
            Child = new StackPanel { Spacing = 10, Children = { count, _beats, legend } },
        };
    }

    private Control PreviewRow(Action<bool> preview)
    {
        _preview.Click += (_, _) => preview(!_previewing);
        var reset = new Button
        {
            Content = Loc.T("metronome.reset"), Classes = { "ghost" }, Focusable = true, IsTabStop = true,
        };
        reset.Click += (_, _) =>
        {
            Load(default);
            _loading = true;
            _presetPicker.SelectedIndex = 0;
            _loading = false;
            ApplyPattern();
        };
        return Row("Auto,*,Auto", 10, _preview, _tempo, reset);
    }

    public void UpdatePreview(bool available, int step, double bpm)
    {
        _preview.IsEnabled = (available && !_invalid.IsVisible) || step >= 0;
        if (_bpm != bpm)
        {
            _bpm = bpm;
            _tempo.Text = Loc.F("metronome.tempo", NotaNum.Bpm(bpm));
        }
        if (step >= 0) SetPlayheadColumn(step);
        if (_previewing == (step >= 0) && _preview.Content is not null) return;
        _previewing = step >= 0;
        var title = _previewing ? Loc.T("common.stop") : Loc.T("metronome.preview");
        _preview.Content = Row("Auto,Auto", 12, new Glyph(_previewing ? GlyphKind.Stop : GlyphKind.Play),
            new TextBlock { Text = title, FontWeight = FontWeight.SemiBold });
        _preview.Background = _previewing ? NotaPalette.Accent : NotaPalette.SurfaceRaised;
        _preview.Foreground = _previewing ? NotaPalette.TextOnAccent : NotaPalette.TextPrimary;
        AutomationProperties.SetName(_preview, title);
        ToolTip.SetTip(_preview, _previewing ? title : Loc.T("metronome.preview_tip"));
    }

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
        _beats.Columns = Math.Min(8, Count);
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

    private static string AccentName(int level) => level switch
    {
        2 => Loc.T("metronome.strong"),
        1 => Loc.T("metronome.normal"),
        _ => Loc.T("metronome.muted"),
    };

    private static Control Symbol(int level) => level switch
    {
        2 => new Glyph(GlyphKind.RecordRing, 16),
        1 => new Glyph(GlyphKind.Dot, 16),
        _ => new Glyph(GlyphKind.Minus, 16),
    };

    private sealed class BeatCell : Button
    {
        private readonly int _index;
        private readonly ContentControl _symbol = new() { HorizontalAlignment = HorizontalAlignment.Center };
        private readonly Border _face = new() { CornerRadius = NotaRadius.Field };
        private int _level;
        private bool _playing;
        protected override Type StyleKeyOverride => typeof(Button);

        public BeatCell(int index, int level)
        {
            _index = index;
            Focusable = IsTabStop = true;
            Padding = new Thickness(0);
            Margin = new Thickness(2);
            HorizontalAlignment = HorizontalAlignment.Stretch;
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            VerticalContentAlignment = VerticalAlignment.Stretch;
            Height = 60;
            var number = new TextBlock
            {
                Text = (index + 1).ToString(NotaNum.Culture), FontSize = 12,
                FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center,
            };
            _face.Child = new StackPanel
            {
                Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Children = { _symbol, number },
            };
            Content = _face;
            PointerEntered += (_, _) => Paint();
            PointerExited += (_, _) => Paint();
            Level = level;
        }

        public int Level
        {
            get => _level;
            set
            {
                _level = value;
                _symbol.Content = Symbol(value);
                Paint();
                var name = Loc.F("metronome.click_state", _index + 1, AccentName(value));
                ToolTip.SetTip(this, name);
                AutomationProperties.SetName(this, name);
            }
        }

        public bool Playing
        {
            get => _playing;
            set { _playing = value; Paint(); }
        }

        private void Paint()
        {
            _face.Background = _playing ? NotaPalette.Accent : IsPointerOver ? NotaPalette.SurfaceHover :
                _level == 2 ? NotaPalette.SurfaceRaised : _level == 1 ? NotaPalette.Panel : NotaPalette.BgSunken;
            Avalonia.Controls.Documents.TextElement.SetForeground(_face, _playing ? NotaPalette.TextOnAccent :
                _level == 2 ? NotaPalette.TextHeading : _level == 1 ? NotaPalette.TextPrimary : NotaPalette.TextTertiary);
        }
    }
}
