// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Generate section of the MIDI clip editor's side panel (specs/125; nota-design "Nota Clip
// Editor" 1a): Generate / Transform segments, the tool as a dropdown, a parameter list built
// from the tool's own descriptor (no per-tool panel), the seed, the Replace / Add output, and
// at the foot the result line, Apply — solid brass only while something is pending — with
// Revert, and Defaults. Every knob move re-runs the tool and previews the result in the roll
// (brass outlines over the notes) — audible, undo-free — so Apply is a decision the user has
// already heard. The preview runs only while the section is on screen.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Midi;
using static Nota.App.ClipEditorKit;
using Nota.Application.Localization;

namespace Nota.App;

public sealed class MidiToolsView
{
    private readonly PianoRollView _roll;

    /// <summary>The section's body.</summary>
    public Control Body { get; }

    /// <summary>Rows the panel may move to "More…" when the section is too tall for it, most
    /// important first: the tool's parameters in its own order, then Output, Seed and Defaults.
    /// The panel takes them from the end, one at a time, so the result line and Apply / Revert
    /// always stay in view. A new array whenever the tool changes.</summary>
    public Control[] Secondary { get; private set; } = Array.Empty<Control>();
    private Control _seedRow = null!, _output = null!, _defaults = null!;
    private readonly Dictionary<string, MidiToolSettings> _settings = new(StringComparer.Ordinal);

    private readonly TextBlock _toolText = new() { FontSize = NotaType.Body };
    private readonly StackPanel _paramList = new() { Spacing = 9 };
    private readonly TextBlock _paramTitle = new();
    private readonly TextBlock _scopeText = Meta("");
    private readonly TextBlock _seedText = Mono("1");
    private readonly TextBlock _resultText = Mono("", 10, NotaPalette.TextMuted);
    private readonly Button _applyButton;
    private Action<int> _setKind = _ => { };

    private MidiToolKind _kind = MidiToolKind.Generate;
    private MidiTool? _tool;
    private MidiToolBlend _blend = MidiToolBlend.Replace;
    private int _seed = 1;

    // The clip as it stood before the preview, plus the selection the tool is scoped to.
    // The working set: each clip the tool runs on — its notes (clip-local beats), the selected
    // ones among them, and its length. One clip normally; with several clips open (specs/029)
    // every clip that has selected notes, or the active clip when none is selected, each run
    // on its own so what a tool adds stays in that clip.
    private List<(ClipNotes Clip, HashSet<int> Scope, double Length)> _work = new();
    private (int Track, int Clip) _workFor;   // the active clip it was read for
    private (int, int) ActiveClip => (_roll.ActiveClip.TrackId, _roll.ActiveClip.ClipIndex);
    private int SourceCount => _work.Sum(w => w.Clip.Notes.Count);
    private bool _suppressResync;

    public MidiToolsView(PianoRollView roll)
    {
        _roll = roll;
        var kinds = Segments(new[] { Loc.T("midi_tools.generate"), Loc.T("midi_tools.transform") }, 0, i =>
        {
            var kind = i == 0 ? MidiToolKind.Generate : MidiToolKind.Transform;
            if (_kind == kind) return;
            _kind = kind;
            SelectTool(null);
        }, out _setKind, fill: true);

        var title = SectionTitle("");
        _paramTitle = (TextBlock)title.Children[0];
        ValueEntry.AttachPlainReadout(_seedText, typed =>
        {
            if (int.TryParse(typed, out int seed)) SetSeed(Math.Clamp(seed, 0, MaxSeed));
        });
        var seedBox = Field(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { CapsLabel(Loc.T("midi_tools.seed")), _seedText },
        });
        var reroll = ClipEditorKit.Button(Loc.T("midi_tools.reroll"), () =>
        {
            SetSeed(Random.Shared.Next(1, MaxSeed + 1));
        });
        reroll.HorizontalAlignment = HorizontalAlignment.Right;
        var seedRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6, Margin = new Thickness(0, 2, 0, 0) };
        seedRow.Children.Add(seedBox);
        Grid.SetColumn(reroll, 1); seedRow.Children.Add(reroll);
        _seedRow = seedRow;
        var parameters = Section(title, 9, _paramList, seedRow);

        var output = _output = Section(SectionTitle(Loc.T("common.output"), _scopeText), 8,
            Segments(new[] { Loc.T("midi_tools.replace"), Loc.T("midi_tools.add") }, 0, i =>
            {
                _blend = i == 0 ? MidiToolBlend.Replace : MidiToolBlend.Add;
                Preview();
            }, out _, fill: true));

        _applyButton = new Button { Content = Loc.T("midi_tools.apply"), Height = 30, FontSize = NotaType.Name, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Stretch, Classes = { "primary" } };
        _applyButton.Click += (_, _) => Apply();
        _resultText.HorizontalAlignment = HorizontalAlignment.Center;
        var revert = ClipEditorKit.Button(Loc.T("midi_tools.revert"), Revert);
        revert.Height = 30;
        var applyRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6 };
        applyRow.Children.Add(_applyButton);
        Grid.SetColumn(revert, 1); applyRow.Children.Add(revert);
        var defaults = _defaults = ClipEditorKit.Button(Loc.T("midi_tools.defaults"), ResetTool);
        var foot = new StackPanel { Spacing = 6, Children = { _resultText, applyRow, defaults } };

        var toolPick = Dropdown(_toolText, ShowToolMenu);
        Body = new StackPanel { Spacing = 12, Children = { kinds, toolPick, parameters, output, foot } };

        RebuildToolList();
        RebuildParams();
        _roll.Changed += OnRollChanged;
        // A preview must not outlive the rail: switching clips replaces the whole editor,
        // and the engine is still holding the previewed notes with nothing in undo to get
        // back from them.
        Body.DetachedFromVisualTree += (_, _) => _roll.CancelPreview();
        Resync();
        PaintResult(null);
    }

    /// <summary>Called by the clip editor when the rail is shown or hidden. Hiding drops any
    /// preview, so a tool the user walked away from never silently sticks.</summary>
    public void SetActive(bool active)
    {
        if (active) { Resync(); Preview(); }
        else { _roll.CancelPreview(); PaintResult(null); }
    }

    // --- state ------------------------------------------------------------

    private void OnRollChanged()
    {
        // ShowPreview raises Changed too; re-reading then would capture the preview as the
        // source and the tool would compound on its own output.
        if (_suppressResync || _roll.Previewing) return;
        Resync();
        PaintApply();
    }

    /// <summary>Re-reads the clip and the selection as the working set for the next run.</summary>
    private void Resync()
    {
        var (clips, selected) = _roll.SourceByClip();
        var set = _roll.Clips;
        _workFor = ActiveClip;
        _work = new();
        for (int k = 0; k < clips.Count; k++)
            if (selected[k].Count > 0) _work.Add((clips[k], selected[k], set.Clips[k].LengthBeats));
        if (_work.Count == 0 && set.Active < clips.Count)
            _work.Add((clips[set.Active], new HashSet<int>(), set.ActiveClip.LengthBeats));
        int scoped = _work.Sum(w => w.Scope.Count);
        _scopeText.Text = scoped > 0
            ? Loc.F("midi_tools.selected", scoped)
            : Loc.F("midi_tools.clip", SourceCount);
    }

    private MidiToolContext Context(double lengthBeats) => new()
    {
        LengthBeats = lengthBeats,
        Grid = _roll.Grids.Quantize.Beats(_roll.BeatsPerBar),   // like Quantize: never the zoom's step
        ScaleOn = _roll.ScaleOn,
        ScaleRoot = _roll.ScaleRoot,
        ScaleMask = MidiScales.MaskAt(_roll.ScaleIndex),
        Seed = _seed,
        Bpm = _roll.Bpm?.Invoke() ?? 120,
    };

    private MidiToolSettings SettingsFor(MidiTool tool)
    {
        if (!_settings.TryGetValue(tool.Id, out var s)) _settings[tool.Id] = s = tool.NewSettings();
        return s;
    }

    private void Preview()
    {
        if (_tool is null) { _roll.CancelPreview(); PaintResult(null); return; }
        // Without a selection a tool works on the active clip. When that is another one now, the
        // result pending in the clip that was left is dropped first.
        if (_roll.Previewing && _workFor != ActiveClip && _work.All(w => w.Scope.Count == 0))
        {
            _roll.CancelPreview();
            Resync();
        }
        // A tool must not build on notes still stacked under a pending placement: let it go
        // first (its Changed re-reads the working set through OnRollChanged).
        if (!_roll.Previewing) _roll.SettlePlacement();
        var results = _work.Select(w => new ClipNotes(w.Clip.TrackId, w.Clip.ClipIndex,
            MidiToolRunner.Apply(_tool, w.Clip.Notes, w.Scope, SettingsFor(_tool), Context(w.Length), _blend))).ToList();
        _suppressResync = true;
        _roll.ShowPreview(results);
        _suppressResync = false;
        PaintResult(results.Sum(r => r.Notes.Count));
    }

    private void Apply()
    {
        if (_tool is null || !_roll.Previewing) return;
        _suppressResync = true;
        _roll.ApplyPreview();
        _suppressResync = false;
        Resync();
        // Deliberately no re-preview: the applied result is the new source, so running the
        // tool again here would show it applied twice before the user asked for anything.
        // The next knob move (or Reroll) arms a fresh preview from the new source.
        _resultText.Text = Loc.F("midi_tools.notes_applied", SourceCount);
        _resultText.Foreground = NotaPalette.TextMuted;
        PaintApply();
    }

    private void Revert()
    {
        _roll.CancelPreview();
        Resync();
        PaintResult(null);
    }

    private void ResetTool()
    {
        _seed = 1;
        _seedText.Text = "1";
        if (_tool is null) return;
        SettingsFor(_tool).Reset();
        RebuildParams();
        Preview();
    }

    /// <summary>The line over Apply: what the pending result does, or what to do first.</summary>
    private void PaintResult(int? resultCount)
    {
        if (resultCount is not int count)
            _resultText.Text = _tool is null ? Loc.T("midi_tools.pick_a_tool") : "—";
        else
        {
            int delta = count - SourceCount;
            _resultText.Text = _blend == MidiToolBlend.Add
                ? Loc.F("midi_tools.notes", delta)
                : Loc.F("midi_tools.notes_was", count, SourceCount);
        }
        _resultText.Foreground = NotaPalette.TextMuted;
        PaintApply();
    }

    /// <summary>Apply is solid brass only while something is actually pending.</summary>
    private void PaintApply() => _applyButton.IsEnabled = _roll.Previewing && _tool is not null;

    private int MaxSeed => _tool?.Id == "randomize" ? 999 : 9998;

    private void SetSeed(int seed)
    {
        _seed = seed;
        _seedText.Text = seed.ToString(NotaNum.Culture);
        Preview();
    }

    internal void OpenRandomize(bool active)
    {
        _kind = MidiToolKind.Transform;
        SelectTool(MidiToolCatalog.Find("randomize"), active);
    }

    private void SelectTool(MidiTool? tool, bool preview = true)
    {
        _roll.CancelPreview();
        Resync();
        _tool = tool;
        if (_seed > MaxSeed) { _seed = 1; _seedText.Text = "1"; }
        RebuildToolList();
        RebuildParams();
        if (preview) Preview();
    }

    // --- tool list --------------------------------------------------------

    private void RebuildToolList()
    {
        _setKind(_kind == MidiToolKind.Generate ? 0 : 1);
        _toolText.Text = _tool?.Name ?? Loc.T("midi_tools.pick_a_tool");
        _toolText.Foreground = _tool is null ? NotaPalette.TextTertiary : NotaPalette.TextPrimary;
    }

    // The kind's tools as a menu, each with its blurb as the tooltip; the current one checked.
    private void ShowToolMenu(Control anchor)
    {
        var menu = new MenuFlyout();
        foreach (var tool in MidiToolCatalog.All.Where(t => t.Kind == _kind))
        {
            var item = new MenuItem { Header = tool.Name, ToggleType = MenuItemToggleType.Radio, IsChecked = _tool?.Id == tool.Id };
            if (!string.IsNullOrEmpty(tool.Blurb)) ToolTip.SetTip(item, tool.Blurb);
            var captured = tool;
            item.Click += (_, _) => SelectTool(captured);
            menu.Items.Add(item);
        }
        menu.ShowAt(anchor);
    }

    // --- parameter list ---------------------------------------------------

    private void RebuildParams()
    {
        _paramList.Children.Clear();
        _paramTitle.Text = _tool is null ? Loc.T("midi_tools.parameters") : _tool.Name;
        if (_tool is null)
        {
            _paramList.Children.Add(new TextBlock { Text = Loc.T("midi_tools.pick_a_tool_to_see"), FontSize = NotaType.Body, Foreground = NotaPalette.TextTertiary });
            RebuildSecondary();
            return;
        }
        var settings = SettingsFor(_tool);
        foreach (var p in _tool.Params) _paramList.Children.Add(ParamRow(p, settings));
        RebuildSecondary();
    }

    // The rows "More…" may take, most important first (it takes them from the end).
    private void RebuildSecondary()
    {
        var rows = new List<Control>();
        if (_tool is not null) rows.AddRange(_paramList.Children);
        rows.Add(_output);
        rows.Add(_seedRow);
        rows.Add(_defaults);
        Secondary = rows.ToArray();
    }

    private Control ParamRow(MidiToolParam p, MidiToolSettings settings)
    {
        switch (p.Kind)
        {
            case MidiParamKind.Choice:
            {
                var value = Mono(p.Display(settings[p.Id]));
                var drop = Dropdown(value, a => ShowMenu(a, p.Choices ?? Array.Empty<string>(), (int)Math.Round(settings[p.Id]), i =>
                {
                    settings.Set(p.Id, i);
                    value.Text = p.Display(settings[p.Id]);
                    Preview();
                }));
                return Labelled(p.Name, drop);
            }

            case MidiParamKind.Toggle:
            {
                return SwitchRow(p.Name, () => settings.Flag(p.Id), () =>
                {
                    settings.Set(p.Id, settings.Flag(p.Id) ? 0 : 1);
                    Preview();
                }, out _, height: 20);
            }

            default:
            {
                double span = Math.Max(1e-9, p.Max - p.Min);
                return SliderRow(NotaText.Label(p.Name), 62,
                    () => (settings[p.Id] - p.Min) / span,
                    v =>
                    {
                        double raw = p.Min + v * span;
                        if (p.Kind is MidiParamKind.Int or MidiParamKind.Note) raw = Math.Round(raw);
                        if (Math.Abs(raw - settings[p.Id]) < 1e-9) return;
                        settings.Set(p.Id, raw);
                        Preview();
                    },
                    () => p.Display(settings[p.Id]), out _,
                    reset: () => { settings.Set(p.Id, p.Default); Preview(); });
            }
        }
    }

    // A label in the slider-label column, then a control filling the rest.
    private static Control Labelled(string label, Control control)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("62,*"), ColumnSpacing = 10 };
        grid.Children.Add(CapsLabel(NotaText.Label(label)));
        Grid.SetColumn(control, 1); grid.Children.Add(control);
        return grid;
    }

    private static TextBlock CapsLabel(string text) => new()
    {
        Text = text, FontSize = 8.5, FontWeight = FontWeight.Medium, Foreground = NotaPalette.TextTertiary,
        VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
    };
}
