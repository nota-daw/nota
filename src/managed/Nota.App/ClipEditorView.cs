// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Detail · Clip for MIDI clips: one toolbar above the piano roll and its side panel
// (ClipSidePanel: Clip, Notes, Scale, Display and Generate on a section rail, left by default)
// and the status line under both (the gesture hint, the selection). Envelopes is a mode of the
// same canvas: the notes dim under a wash and the clip envelope (Velocity / Volume) is drawn
// over them in brass, on the roll's own beat axis so zoom and scroll carry over. With several
// clips open (specs/029) the header, panel and envelopes follow the roll's active clip.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Editing.EditTools;
using static Nota.App.ClipEditorKit;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Application.Palette;

namespace Nota.App;

public sealed partial class ClipEditorView : UserControl
{
    public PianoRollView Roll { get; }

    private EnvOverlay? _envOverlay;
    private readonly TrackCollection? _tracks;
    internal MidiClipToolbar Toolbar { get; }
    private readonly ClipPropsView _props;
    private readonly MidiToolsView _tools;
    private readonly ClipSidePanel _panel;
    private readonly ClipStatusLine _status = new();
    private readonly ToggleButton _devicesToggle;
    private Action<int> _setTab = _ => { };
    private bool _envMode, _toolsActive;

    public ClipEditorView(PianoRollView roll, string clipName, double startBeat,
                          TrackCollection? tracks = null, int trackId = -1, int clipIndex = -1, double lengthBeats = 4,
                          Action<bool>? setTrackMode = null, ClipGeometry? geometry = null)
    {
        Roll = roll;
        _tracks = tracks;
        if (trackId > 0 && clipIndex >= 0 && tracks?.FindById(trackId) is { } track)
        {
            _envOverlay = new EnvOverlay(roll, track, clipIndex, lengthBeats);
            clipName = ClipName(trackId, clipIndex, clipName);
        }

        // The side panel: Clip, Notes, Scale, Display, and Generate on its own. Generate's
        // preview runs only while its section is on screen, since its whole point is watching
        // the roll change while you turn a knob.
        // A clip with no start to move (a Session slot) takes its end on the ruler as its new length (#315).
        if (geometry is { Start: null, Resize: { } resize }) roll.CommitEndTrim ??= resize;
        _props = new ClipPropsView(roll, startBeat, ModeControl(roll, setTrackMode), geometry);
        _tools = new MidiToolsView(roll);
        _panel = new ClipSidePanel(ClipPanelKind.Midi, new[]
        {
            new ClipPanelSection(ClipPanelSections.Clip, Loc.T("common.clip"), GlyphKind.SectionClip, _props.ClipBody) { Secondary = _props.ClipSecondary },
            new ClipPanelSection(ClipPanelSections.Notes, Loc.T("clip_editor.notes"), GlyphKind.SectionNotes, _props.NotesBody) { Secondary = _props.NotesSecondary },
            new ClipPanelSection(ClipPanelSections.Scale, Loc.T("clip_editor.scale"), GlyphKind.SectionScale, ScaleSection()),
            new ClipPanelSection(ClipPanelSections.Display, Loc.T("clip_panel.display"), GlyphKind.SectionDisplay, DisplaySection()),
            new ClipPanelSection(ClipPanelSections.Generate, Loc.T("midi_tools.generate"), GlyphKind.SectionGenerate, _tools.Body) { Solo = true, SecondaryFrom = () => _tools.Secondary },
        })
        { IsVisible = ClipPanelPrefs.Shown(ClipPanelKind.Midi) };
        _panel.HideRequested += () => ClipPanelPrefs.SetShown(ClipPanelKind.Midi, false);
        _panel.SectionsShown += SyncGenerate;

        var tabs = Segments(new[] { Loc.T("clip_editor.notes"), Loc.T("clip_editor.envelopes") }, 0, i => ShowTab(i == 1), out _setTab);
        var modes = ((StackPanel)tabs.Child!).Children;
        for (int i = 0; i < modes.Count; i++)
        {
            var button = (ToggleButton)modes[i];
            MidiToolbarHelp.Attach(button, (string)button.Content!);
            button.Content = new Glyph(i == 0 ? GlyphKind.SectionNotes : GlyphKind.Automation, 16);
            button.Padding = new Thickness(8, 0);
        }
        // Session slots carry no clip envelope, so there is nothing to switch to (#461).
        tabs.IsVisible = _envOverlay is not null;
        _devicesToggle = new ToggleButton
        {
            Content = new Glyph(GlyphKind.Device, 16), Padding = new Thickness(8, 0),
            Classes = { "chip", "flat" }, IsVisible = false,
        };
        MidiToolbarHelp.Attach(_devicesToggle, Loc.T("clip_editor.detached_devices_tip"));
        _devicesToggle.Click += (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is DetailWindow window)
                window.SetDevicesVisible(_devicesToggle.IsChecked == true);
        };
        var settings = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children = { SnapControl(roll), HeaderDivider(), ScaleChip(), FoldControl(), HeaderDivider(), FitControl(roll), AuditionControl(), LanesControl(roll) },
        };
        var panel = PanelToggle(() => ClipPanelPrefs.Shown(ClipPanelKind.Midi), on => ClipPanelPrefs.SetShown(ClipPanelKind.Midi, on));
        Toolbar = new MidiClipToolbar(_devicesToggle, tabs, settings, panel, ChooseClip);
        Toolbar.SetClip(clipName, roll.TrackBrush);
        PaintScale();   // the chip and the Scale section both exist now

        // The gesture hint lives in the status line, the selection beside it.
        PaintToolHint();
        roll.LaneHoverChanged += PaintToolHint;
        _status.Info = _props.Summary;
        _props.SummaryChanged += () => _status.Info = _props.Summary;

        DockPanel.SetDock(Toolbar, Dock.Top);
        DockPanel.SetDock(_status, Dock.Bottom);
        DockPanel.SetDock(_panel, PanelDock);
        Content = new DockPanel { Background = NotaPalette.Gutter, Children = { Toolbar, _status, _panel, roll } };
        roll.ActiveClipChanged += OnActiveClipChanged;
        if (roll.Clips.IsMulti) OnActiveClipChanged();   // envelopes on the active clip's place on the axis
        AttachedToVisualTree += (_, _) => { ClipPanelPrefs.SideChanged += OnPanelSide; ClipPanelPrefs.ShownChanged += OnPanelShown; OnPanelShown(ClipPanelKind.Midi); ClipToolPrefs.Changed += OnToolPrefs; OnToolPrefs(); PianoRollView.SingleClickAddsNoteChanged += PaintToolHint; };
        DetachedFromVisualTree += (_, _) => { ClipPanelPrefs.SideChanged -= OnPanelSide; ClipPanelPrefs.ShownChanged -= OnPanelShown; ClipToolPrefs.Changed -= OnToolPrefs; PianoRollView.SingleClickAddsNoteChanged -= PaintToolHint; };
    }

    private static Dock PanelDock => ClipPanelPrefs.Side == ClipPanelSide.Left ? Dock.Left : Dock.Right;

    private void OnPanelSide() => DockPanel.SetDock(_panel, PanelDock);

    private void OnPanelShown(ClipPanelKind kind)
    {
        if (kind != ClipPanelKind.Midi) return;
        _panel.IsVisible = ClipPanelPrefs.Shown(ClipPanelKind.Midi);
        SyncGenerate();
    }

    internal static Availability RequireMidiClip(PaletteContext context) =>
        context.HasOpenMidiClip ? Availability.Yes : Availability.No(Loc.T("main.commands.open_a_midi_clip_first"));

    internal void OpenRandomize()
    {
        ClipPanelPrefs.SetShown(ClipPanelKind.Midi, true);
        _panel.Pick(ClipPanelSections.Generate);
        _tools.OpenRandomize(_toolsActive);
    }

    // Generate previews only while it is on screen; hiding it drops the preview, so walking
    // away from a half-tweaked generator leaves the clip as it was. Envelopes and Generate
    // don't share the canvas: showing Generate goes back to Notes.
    private void SyncGenerate()
    {
        bool on = _panel.IsVisible && _panel.IsShown(ClipPanelSections.Generate);
        if (on && _envMode) { _setTab(0); ShowTab(false); }
        if (on == _toolsActive) return;
        _toolsActive = on;
        _tools.SetActive(on);
    }

    internal void SetDetachedDevicesState(bool? visible)
    {
        _devicesToggle.IsChecked = visible == true;
        _devicesToggle.IsVisible = visible.HasValue;
    }

    private string ClipName(int trackId, int clipIndex, string fallback)
    {
        if (Roll.ClipNameOf?.Invoke(trackId, clipIndex) is { } label) return label;
        var named = _tracks?.FindById(trackId)?.Clips.GetName(clipIndex);
        return string.IsNullOrWhiteSpace(named) ? fallback : named;
    }

    private void RefreshClipName()
    {
        var clip = Roll.ActiveClip;
        if (clip.TrackId > 0)
            Toolbar.SetClip(ClipName(clip.TrackId, clip.ClipIndex, Loc.F("clip_editor.track_clip", clip.TrackId)), Roll.TrackBrush);
    }

    private void ChooseClip(Button anchor)
    {
        var menu = new MenuFlyout();
        var set = Roll.Clips;
        foreach (var clip in set.Clips)
        {
            string name = ClipName(clip.TrackId, clip.ClipIndex, Loc.F("clip_editor.track_clip", clip.TrackId));
            var item = new MenuItem
            {
                Header = name, ToggleType = MenuItemToggleType.Radio, IsChecked = clip == set.ActiveClip,
                IsEnabled = !clip.IsReference,
            };
            item.Click += (_, _) =>
            {
                int slot = Roll.Clips.IndexOf(clip.TrackId, clip.ClipIndex);
                if (Roll.Clips.IsEditable(slot)) Roll.SetActiveClip(slot);
            };
            menu.Items.Add(item);
        }
        if (menu.Items.Count > 0) menu.ShowAt(anchor);
    }

    // Clip | Track (specs/059), at the top of the Clip section: one clip, or every MIDI clip of
    // its track on the arrangement's timeline. The host rebuilds the editor on a switch.
    // Arrangement clips only.
    private static Control? ModeControl(PianoRollView roll, Action<bool>? setTrackMode)
    {
        if (setTrackMode is null) return null;
        var seg = Segments(new[] { Loc.T("common.clip"), Loc.T("common.track") }, roll.Clips.TrackMode ? 1 : 0, i => setTrackMode(i == 1), out _, fill: true);
        ToolTip.SetTip(seg, Loc.T("clip_editor.clip_the_selected_clip_track"));
        return seg;
    }

    // Another clip became active: name, colour, start and the envelope target follow it.
    private void OnActiveClipChanged()
    {
        var a = Roll.ActiveClip;
        RefreshClipName();
        if (a.TrackId <= 0 || _tracks?.FindById(a.TrackId) is not { } track) return;
        _props.SetStart(a.StartBeat);
        _envOverlay = new EnvOverlay(Roll, track, a.ClipIndex, a.LengthBeats)
        {
            Offset = Roll.Clips.EditorStart(Roll.Clips.Active),
        };
        if (_envMode) Roll.SetOverlay(_envOverlay);
        PaintFold();   // another track's clip may be folded differently
    }

    // Note audition (#46) is shared by all open editors.
    private static Control AuditionControl()
    {
        var wave = new Glyph(GlyphKind.SpeakerHigh, 16);
        var cross = new Glyph(GlyphKind.SpeakerMute, 16);
        var b = new ToggleButton
        {
            Padding = new Thickness(7, 0), Classes = { "chip", "flat" },
            Content = new Grid { Children = { new Glyph(GlyphKind.Speaker, 16), wave, cross } },
        };
        MidiToolbarHelp.Attach(b, name: Loc.T("clip_editor.hear"));
        void Sync()
        {
            bool on = PianoRollView.AuditionEnabled;
            b.IsChecked = on;
            wave.IsVisible = on;
            cross.IsVisible = !on;
            ToolTip.SetTip(b, on ? Loc.T("clip_editor.hear_notes_as_you_place") : Loc.T("clip_editor.hear_off_tip"));
        }
        b.Click += (_, _) => PianoRollView.SetAuditionEnabled(b.IsChecked == true);
        b.AttachedToVisualTree += (_, _) => { Sync(); PianoRollView.AuditionToggled += Sync; };
        b.DetachedFromVisualTree += (_, _) => PianoRollView.AuditionToggled -= Sync;
        Sync();
        return b;
    }

    // The lane area's toggle (#1231 4): on while the lanes show under the notes; off folds them
    // into their handle and gives the notes the room.
    private static Control LanesControl(PianoRollView roll)
    {
        var b = new ToggleButton
        {
            Padding = new Thickness(7, 0), Classes = { "chip", "flat" },
            Content = new Glyph(GlyphKind.Lanes, 16),
        };
        MidiToolbarHelp.Attach(b, name: Loc.T("clip_editor.lanes"));
        void Sync()
        {
            b.IsChecked = !roll.LanesCollapsed;
            if (roll.LanesCollapsed) ToolTip.SetTip(b, Loc.T("clip_editor.show_lanes_tip"));
            else ToolTip.SetTip(b, Loc.T("clip_editor.hide_lanes_tip"));
        }
        b.Click += (_, _) => roll.SetLanesCollapsed(b.IsChecked != true);
        b.AttachedToVisualTree += (_, _) => { Sync(); roll.LanesCollapsedChanged += Sync; };
        b.DetachedFromVisualTree += (_, _) => roll.LanesCollapsedChanged -= Sync;
        Sync();
        return b;
    }

    // Side panel › Display: note colour by articulation (specs/085, FR-015). App-wide like Hear,
    // so every open editor's switch follows a flip made in another.
    private static Control DisplaySection()
    {
        Action sync = () => { };
        var row = SwitchRow(Loc.T("clip_panel.colour_by_articulation"), () => PianoRollView.NoteColorByArticulation,
            () => PianoRollView.SetNoteColorByArticulation(!PianoRollView.NoteColorByArticulation), out sync);
        ToolTip.SetTip(row, Loc.T("articulations.colour.chip_tip"));
        void Sync() => sync();
        row.AttachedToVisualTree += (_, _) => { Sync(); PianoRollView.NoteColorModeChanged += Sync; };
        row.DetachedFromVisualTree += (_, _) => PianoRollView.NoteColorModeChanged -= Sync;
        return row;
    }

    // Fit to notes (⇧F): rows zoom so every note of the clip is in view.
    private static Control FitControl(PianoRollView roll)
    {
        var b = new Button { Content = new Glyph(GlyphKind.FitNotes, 16), Padding = new Thickness(7, 0), Classes = { "chip", "flat" } };
        MidiToolbarHelp.Attach(b, Loc.T("clip_editor.fit_to_notes_f"), Loc.T("clip_editor.fit"));
        b.Click += (_, _) => roll.FitToNotes();
        return b;
    }

    // The piano roll's snap chip: "Auto · 1/16", live with the roll's zoom; click for the grid menu.
    private static Control SnapControl(PianoRollView roll)
    {
        var (button, chip) = SnapChip.Create(EditorKind.PianoRoll, () => roll.SnapGridState);
        roll.GridChanged += chip.Refresh;
        button.Classes.Add("flat");
        MidiToolbarHelp.Attach(button, name: Loc.T("common.grid"));
        return button;
    }

    /// <summary>The bar length changed (#405): the panel's Start / Length / selection
    /// read-outs re-count (the roll redraws itself from its BeatsPerBar).</summary>
    public void RecountBars(double startBeat) => _props.Recount(startBeat);

    /// <summary>Follows a clip that was moved or resized in the arrangement while this editor
    /// stayed on screen. The roll's own length is pushed by <c>PianoRollView.SetNotes</c>
    /// (which also refreshes the panel's Length / Loop); this carries the pieces that
    /// otherwise keep their construction-time snapshot.</summary>
    public void SetClipBounds(double startBeat, double lengthBeats)
    {
        _props.SetStart(startBeat);
        _envOverlay?.SetLength(lengthBeats);
    }

    private void ShowTab(bool envelopes)
    {
        if (envelopes && _envOverlay is null) { _setTab(0); return; }
        _envMode = envelopes;
        Roll.SetOverlay(envelopes ? _envOverlay : null);
        if (envelopes && _panel.IsShown(ClipPanelSections.Generate)) _panel.Pick(ClipPanelSections.Notes);
    }

    // The status line's left side: the active tool's gestures, in the grid or in the lanes
    // under the pointer (specs/125, FR-002/US3 scenario 8).
    private void OnToolPrefs() { PaintToolHint(); _syncKeep(); }

    private void PaintToolHint()
    {
        bool lanes = Roll.PointerInLanes;
        var tool = PianoRollView.ActiveTool;
        if (Roll.ExpressionHover is { } overNote)
        {
            // The expression lanes: a gesture needs a note under it (US8).
            _status.Hint = !overNote ? Loc.T("clip_tools.expr_outside_hint") : tool switch
            {
                EditTool.Draw => Loc.T("clip_tools.expr_draw_hint"),
                EditTool.Erase => Loc.T("clip_tools.expr_erase_hint"),
                EditTool.Paint => Loc.T("clip_tools.paint_lane_hint"),
                EditTool.Line => Loc.T("clip_tools.line_lane_hint"),
                _ => Loc.T("clip_tools.expr_select_hint"),
            };
            return;
        }
        _status.Hint = tool switch
        {
            EditTool.Draw => lanes ? Loc.T("clip_tools.draw_lane_hint") : Loc.T("clip_tools.draw_hint"),
            EditTool.Erase => lanes ? Loc.T("clip_tools.erase_lane_hint") : Loc.T("clip_tools.erase_hint"),
            EditTool.Paint => lanes ? Loc.T("clip_tools.paint_lane_hint") : Loc.T("clip_tools.paint_hint"),
            EditTool.Line => lanes ? Loc.T("clip_tools.line_lane_hint") : Loc.T("clip_tools.line_hint"),
            EditTool.Split => Loc.T("clip_tools.split_hint"),
            EditTool.Mute => Loc.T("clip_tools.mute_hint"),
            _ => PianoRollView.SingleClickAddsNote ? Loc.T("clip_props.note_grid_edit_hint") : Loc.T("clip_props.note_grid_edit_hint_double"),
        };
    }

    // ---- scale ("Set Scale"): a header chip, and the Scale section --------------------
    // The chip: its switch turns the scale on and off, the rest opens a menu with the key and
    // the mode. The Scale section mirrors the switch, key and mode and adds Fold and Remove out
    // of scale.
    private Action _syncScale = () => { };
    private TextBlock _keyText = null!, _modeText = null!, _chipText = null!;
    private ToggleButton _chipSwitch = null!;
    private Button _dropOutOfScale = null!;

    private Control ScaleChip()
    {
        _chipSwitch = new ToggleButton
        {
            Content = new Glyph(GlyphKind.SectionScale, 16), Classes = { "chip", "flat" }, Padding = new Thickness(7, 0),
        };
        _chipText = new TextBlock
        {
            FontSize = NotaType.Body, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 116,
        };
        var menuZone = new Button
        {
            Classes = { "ghost" }, Padding = new Thickness(4, 0),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 6,
                Children = { _chipText, new Glyph(GlyphKind.ChevronDown, 9) },
            },
        };
        MidiToolbarHelp.Attach(_chipSwitch, Loc.T("clip_editor.scale_switch_tip"));
        MidiToolbarHelp.Attach(menuZone, Loc.T("clip_editor.scale_menu_tip"));
        _chipSwitch.Click += (_, _) =>
        {
            Roll.SetScale(!Roll.ScaleOn, Roll.ScaleRoot, Roll.ScaleIndex);
            PaintScale();
        };
        menuZone.Click += (_, _) =>
        {
            var menu = new MenuFlyout();
            menu.Items.Add(SubMenu(Loc.T("clip_editor.key"), PianoRollView.KeyNames, Roll.ScaleRoot, i => Roll.SetScale(true, i, Roll.ScaleIndex)));
            menu.Items.Add(SubMenu(Loc.T("clip_editor.mode"), PianoRollView.ScaleNames, Roll.ScaleIndex, i => Roll.SetScale(true, Roll.ScaleRoot, i)));
            menu.ShowAt(menuZone);
        };
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { _chipSwitch, menuZone } };
    }

    private MenuItem SubMenu(string title, string[] names, int current, Action<int> pick)
    {
        var parent = new MenuItem { Header = title };
        for (int i = 0; i < names.Length; i++)
        {
            int idx = i;
            var item = new MenuItem { Header = names[i], ToggleType = MenuItemToggleType.Radio, IsChecked = i == current };
            item.Click += (_, _) => { pick(idx); PaintScale(); };
            parent.Items.Add(item);
        }
        return parent;
    }

    private Control ScaleSection()
    {
        _keyText = Mono("");
        _modeText = new TextBlock { FontSize = NotaType.Body };
        var sw = SwitchRow(Loc.T("clip_editor.scale"), () => Roll.ScaleOn, () => { Roll.SetScale(!Roll.ScaleOn, Roll.ScaleRoot, Roll.ScaleIndex); PaintScale(); }, out _syncScale);
        var key = Dropdown(_keyText, a => ShowMenu(a, PianoRollView.KeyNames, Roll.ScaleRoot, i => { Roll.SetScale(true, i, Roll.ScaleIndex); PaintScale(); }));
        var mode = Dropdown(_modeText, a => ShowMenu(a, PianoRollView.ScaleNames, Roll.ScaleIndex, i => { Roll.SetScale(true, Roll.ScaleRoot, i); PaintScale(); }));
        // Deletes the notes the overlay dims; live only while some note is out of scale.
        _dropOutOfScale = ClipEditorKit.Button(Loc.T("clip_editor.remove_out_of_scale"), () => Roll.RemoveOutOfScaleNotes());
        ToolTip.SetTip(_dropOutOfScale, Loc.T("clip_editor.delete_every_note_outside_the"));
        Roll.Changed += () => _dropOutOfScale.IsEnabled = Roll.HasOutOfScaleNotes;
        Roll.FoldToggled += _ => PaintScale();   // ⌥⇧F flips it from the keyboard too
        Roll.FoldChanged += PaintFold;           // …and the host switches it with the active clip's track
        // Fold (specs/045): the scale's rows, or a Drum Rack's pads, and nothing else.
        _fold = SwitchRow(Loc.T("clip_editor.fold"), () => Roll.Folded, () => { Roll.SetFold(!Roll.Folded, user: true); PaintScale(); }, out _syncFold);
        // Keep drawn notes in the scale (US5): unavailable while the clip has no scale.
        _keep = SwitchRow(Loc.T("clip_tools.keep_in_scale"), () => ClipToolPrefs.KeepInScale,
            () => ClipToolPrefs.SetKeepInScale(!ClipToolPrefs.KeepInScale), out _syncKeep);
        return new StackPanel { Spacing = 8, Children = { sw, Pair(key, mode), _keep, _fold, _dropOutOfScale } };
    }

    private Action _syncKeep = () => { };
    private Control _keep = null!;

    private Action _syncFold = () => { };
    private Control _fold = null!;
    private readonly ToggleButton _foldButton = new()
    {
        Content = new Glyph(GlyphKind.FoldNotes, 16), Padding = new Thickness(7, 0), Classes = { "chip", "flat" },
    };

    private Control FoldControl()
    {
        MidiToolbarHelp.Attach(_foldButton, name: Loc.T("clip_editor.fold"));
        _foldButton.Click += (_, _) => { Roll.SetFold(!Roll.Folded, user: true); PaintScale(); };
        return _foldButton;
    }

    private void PaintFold()
    {
        _syncFold();
        string what = Roll.FoldShowsPads ? Loc.T("clip_editor.only_the_pads") : Roll.ScaleOn ? Loc.T("clip_editor.only_the_scales_notes") : Loc.T("clip_editor.only_the_notes_in_use");
        string tip = MenuKit.Keys(Loc.F("clip_editor.fold_show_f", what));
        if (Roll.FoldHasNothing) tip += Roll.FoldShowsPads ? "\nThe rack has no pads yet" : "\nSet a scale or add notes to fold";
        ToolTip.SetTip(_fold, tip);
        _foldButton.IsChecked = Roll.Folded;
        ToolTip.SetTip(_foldButton, tip);
    }

    private void PaintScale()
    {
        _syncScale();
        _keyText.Text = PianoRollView.KeyNames[Roll.ScaleRoot];
        _modeText.Text = PianoRollView.ScaleNames[Roll.ScaleIndex];
        var ink = Roll.ScaleOn ? NotaPalette.TextPrimary : NotaPalette.TextDisabled;
        _keyText.Foreground = ink;
        _modeText.Foreground = ink;
        _chipSwitch.IsChecked = Roll.ScaleOn;
        _chipText.Text = $"{PianoRollView.KeyNames[Roll.ScaleRoot]} {PianoRollView.ScaleNames[Roll.ScaleIndex]}";
        _chipText.Foreground = Roll.ScaleOn ? NotaPalette.TextPrimary : NotaPalette.TextTertiary;
        _dropOutOfScale.IsEnabled = Roll.HasOutOfScaleNotes;
        _syncKeep();
        Inactive.Set(_keep, !Roll.ScaleOn);
        PaintFold();
    }

    // ---- envelope overlay: a wash over the notes, the curve, a target picker ----------
    private sealed class EnvOverlay : UserControl
    {
        private static readonly string[] Targets = { Loc.T("common.velocity"), Loc.T("common.volume") };
        private readonly Nota.Engine.Track _track;
        private readonly int _clipIndex;
        private readonly EnvCanvas _canvas;
        private readonly TextBlock _targetText;
        private MidiEnvelopeKind _target = MidiEnvelopeKind.Velocity;

        public EnvOverlay(PianoRollView roll, Nota.Engine.Track track, int clipIndex, double lengthBeats)
        {
            _track = track; _clipIndex = clipIndex;
            _canvas = new EnvCanvas(roll, lengthBeats) { Committed = OnCommitted };
            _targetText = new TextBlock { Text = Targets[0], FontSize = NotaType.Body, Foreground = NotaPalette.TextPrimary, VerticalAlignment = VerticalAlignment.Center };

            var chip = new Border
            {
                Height = 22, Background = NotaPalette.Panel, BorderBrush = NotaPalette.BorderDefault, BorderThickness = new Thickness(1),
                CornerRadius = NotaRadius.Field, Padding = new Thickness(8, 0), Margin = new Thickness(10, 8, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 10,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = Loc.T("clip_editor.env"), FontSize = 8.5, FontWeight = FontWeight.Medium,
                            Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center,
                        },
                        _targetText,
                        new Glyph(GlyphKind.ChevronDown, 8) { Foreground = NotaPalette.TextDisabled, VerticalAlignment = VerticalAlignment.Center },
                    },
                },
            };
            chip.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(chip).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                ShowMenu(chip, Targets, _target == MidiEnvelopeKind.Volume ? 1 : 0, i =>
                {
                    _target = i == 1 ? MidiEnvelopeKind.Volume : MidiEnvelopeKind.Velocity;
                    _targetText.Text = Targets[i];
                    Load();
                });
            };
            ToolTip.SetTip(chip, Loc.T("clip_editor.click_to_add_a_point_2"));
            Content = new Grid
            {
                Children =
                {
                    new Border { Background = NotaPalette.Wash(NotaPalette.BgSunken, 0xB3), IsHitTestVisible = false },
                    _canvas,
                    chip,
                },
            };
            Load();
        }

        public void SetLength(double lengthBeats) => _canvas.SetLength(lengthBeats);

        /// <summary>Editor beat where this clip starts (several clips open; 0 for one).</summary>
        public double Offset { get => _canvas.Offset; init => _canvas.Offset = value; }

        private void Load()
        {
            if (!_track.IsAvailable) return;
            var pts = _track.Clips.GetMidiEnvelope(_clipIndex, _target);
            var b = new double[pts.Length]; var v = new double[pts.Length]; var c = new float[pts.Length];
            for (int i = 0; i < pts.Length; i++) { b[i] = pts[i].Beat; v[i] = pts[i].Value; c[i] = pts[i].Curve; }
            _canvas.SetPoints(b, v, c);
        }

        private void OnCommitted(double[] beats, double[] values, float[] curves)
        {
            if (!_track.IsAvailable || !_track.Clips.TryGetSnapshot(_clipIndex, out var clip) || clip.Kind != ClipKind.Midi) return;
            var pts = new Nota.Engine.AutomationPoint[beats.Length];
            for (int i = 0; i < beats.Length; i++) pts[i] = new Nota.Engine.AutomationPoint(beats[i], (float)values[i], curves[i]);
            _track.Clips.SetMidiEnvelope(_clipIndex, _target, pts);
        }
    }

    private sealed class EnvPt { public double Beat; public double Val; public float Curve; }

    // Custom-drawn envelope editor (0..1 over clip-local beats) on the roll's beat axis.
    // Points carry a per-segment curve (M9-D): drag a point to move it, drag a segment
    // line to bend it, right-click/double-click a point or segment to delete / reset to
    // linear. A brass line; nodes in Ink 3 ringed with the well, the one in hand in brass.
    private sealed class EnvCanvas : Control
    {
        private static readonly IPen EnvPen = new Pen(NotaPalette.VizInk, 1.8);      // the curve at rest: neutral
        private static readonly IBrush NodeFill = NotaPalette.TextSecondary;
        private static readonly IBrush NodeHot = NotaPalette.Accent;
        private static readonly IPen NodeRing = new Pen(NotaPalette.BgSunken, 2);
        private static readonly IBrush EmptyInk = NotaPalette.TextTertiary;
        private readonly PianoRollView _roll;
        private readonly System.Collections.Generic.List<EnvPt> _pts = new();
        private double _clipBeats;
        private int _drag = -1, _hover = -1;
        private EnvPt? _bend;
        private const double HandlePx = 7;

        public Action<double[], double[], float[]>? Committed;
        public EnvCanvas(PianoRollView roll, double clipBeats)
        {
            _roll = roll;
            _clipBeats = Math.Max(1e-6, clipBeats);
            Background = Brushes.Transparent;   // take the pointer across the whole grid
        }

        public IBrush? Background { get; init; }

        // The clip was trimmed/stretched in the arrangement: re-span the beat axis. Points keep
        // their beats (the engine clamps them to the new length), so only the mapping changes.
        public void SetLength(double clipBeats)
        {
            double v = Math.Max(1e-6, clipBeats);
            if (Math.Abs(v - _clipBeats) < 1e-9) return;
            _clipBeats = v;
            InvalidateVisual();
        }

        public void SetPoints(double[] beats, double[] values, float[] curves)
        {
            _pts.Clear();
            for (int i = 0; i < beats.Length; i++) _pts.Add(new EnvPt { Beat = beats[i], Val = values[i], Curve = curves[i] });
            InvalidateVisual();
        }

        /// <summary>Editor beat of the clip's beat 0 (specs/029).</summary>
        public double Offset { get; set; }
        private double BeatToX(double beat, double w) => _roll.BeatToX(beat + Offset);
        private double XToBeat(double x, double w) => Math.Clamp(_roll.XToBeat(x) - Offset, 0, _clipBeats);
        private static double ValToY(double v, double h) { double pad = 6; return pad + (1 - Math.Clamp(v, 0, 1)) * (h - 2 * pad); }
        private static double YToVal(double y, double h) { double pad = 6; return Math.Clamp((h - pad - y) / Math.Max(1, h - 2 * pad), 0, 1); }
        private static double Shape(double t, float curve) => Nota.Application.Editing.AutomationCurve.Shape(t, curve);

        private int HitPoint(double x, double y, double w, double h)
        {
            for (int i = 0; i < _pts.Count; i++)
                if (Math.Abs(BeatToX(_pts[i].Beat, w) - x) <= HandlePx && Math.Abs(ValToY(_pts[i].Val, h) - y) <= HandlePx) return i;
            return -1;
        }
        // The left point of the segment whose (curved) line is under (x,y), or null.
        private EnvPt? HitSegment(double x, double y, double w, double h)
        {
            var ord = Sorted();
            var pts = ord.ConvertAll(q => new Nota.Application.Editing.BendPoint(q.Beat, q.Val, q.Curve));
            int k = Nota.Application.Editing.SegmentBend.Hit(pts, x, y, b => BeatToX(b, w), xx => XToBeat(xx, w), v => ValToY(v, h));
            return k >= 0 ? ord[k] : null;
        }
        private System.Collections.Generic.List<EnvPt> Sorted()
        {
            var ord = new System.Collections.Generic.List<EnvPt>(_pts);
            ord.Sort((a, b) => a.Beat.CompareTo(b.Beat));
            return ord;
        }
        private void Commit()
        {
            _pts.Sort((a, b) => a.Beat.CompareTo(b.Beat));
            var beats = new double[_pts.Count]; var vals = new double[_pts.Count]; var curves = new float[_pts.Count];
            for (int i = 0; i < _pts.Count; i++) { beats[i] = _pts[i].Beat; vals[i] = _pts[i].Val; curves[i] = _pts[i].Curve; }
            Committed?.Invoke(beats, vals, curves);
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            double w = Bounds.Width, h = Bounds.Height;
            var p = e.GetPosition(this);
            bool right = e.GetCurrentPoint(this).Properties.IsRightButtonPressed;
            int hit = HitPoint(p.X, p.Y, w, h);
            if (hit >= 0)
            {
                if (right || e.ClickCount == 2) { _pts.RemoveAt(hit); Commit(); InvalidateVisual(); }
                else { _drag = hit; e.Pointer.Capture(this); }
                e.Handled = true;
                return;
            }
            // On a segment line? Bend it (or reset its curve).
            if (HitSegment(p.X, p.Y, w, h) is { } seg)
            {
                if (right || e.ClickCount == 2) { seg.Curve = 0f; Commit(); InvalidateVisual(); }
                else { _bend = seg; e.Pointer.Capture(this); }
                e.Handled = true;
                return;
            }
            if (right) return;
            var np = new EnvPt { Beat = XToBeat(p.X, w), Val = YToVal(p.Y, h) };   // add + grab
            _pts.Add(np);
            _drag = _pts.IndexOf(np);
            e.Pointer.Capture(this);
            e.Handled = true;
            InvalidateVisual();
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e) => _roll.RouteWheel(e, e.GetPosition(this).X);

        protected override void OnPointerExited(PointerEventArgs e)
        {
            if (_hover != -1) { _hover = -1; InvalidateVisual(); }
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            var p = e.GetPosition(this);
            if (_drag < 0 && _bend is null)
            {
                int hv = HitPoint(p.X, p.Y, Bounds.Width, Bounds.Height);
                if (hv != _hover) { _hover = hv; InvalidateVisual(); }
            }
            if (_drag >= 0)
            {
                _pts[_drag].Beat = XToBeat(p.X, Bounds.Width);
                _pts[_drag].Val = YToVal(p.Y, Bounds.Height);
                InvalidateVisual();
            }
            else if (_bend is { } bl)
            {
                // Bend so the segment midpoint reaches the pointer value (M9-D law).
                var ord = Sorted();
                int k = ord.IndexOf(bl);
                if (k < 0 || k + 1 >= ord.Count) return;
                bl.Curve = Nota.Application.Editing.SegmentBend.Bend(bl.Val, ord[k + 1].Val, YToVal(p.Y, Bounds.Height));
                InvalidateVisual();
            }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            if (_drag < 0 && _bend is null) return;
            _drag = -1; _bend = null; e.Pointer.Capture(null); Commit();
        }

        public override void Render(DrawingContext ctx)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (Background is not null) ctx.FillRectangle(Background, new Rect(0, 0, w, h));
            if (_pts.Count == 0)   // empty state: one Ink 5 line
            {
                var ft = new NotaFormattedText(Loc.T("clip_editor.click_to_add_a_point"), NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.Sans, NotaType.Body, EmptyInk);
                ctx.DrawText(ft, new Point((w - ft.Width) / 2, (h - ft.Height) / 2));
                return;
            }
            if (_pts.Count == 0) return;
            var ord = Sorted();
            var pen = EnvPen;
            double fy = ValToY(ord[0].Val, h);
            ctx.DrawLine(pen, new Point(Math.Max(0, BeatToX(0, w)), fy), new Point(BeatToX(ord[0].Beat, w), fy));
            for (int i = 1; i < ord.Count; i++)
            {
                var a = ord[i - 1]; var b = ord[i];
                double ax = BeatToX(a.Beat, w), ay = ValToY(a.Val, h), bx = BeatToX(b.Beat, w), by = ValToY(b.Val, h);
                if (a.Curve == 0f) { ctx.DrawLine(pen, new Point(ax, ay), new Point(bx, by)); continue; }
                Point prev = new(ax, ay);
                int steps = Nota.Application.Editing.AutomationCurve.DrawSteps(bx - ax);
                for (int s = 1; s <= steps; s++)
                {
                    double tt = s / (double)steps;
                    double vy = a.Val + (b.Val - a.Val) * Shape(tt, a.Curve);
                    Point cur = new(ax + (bx - ax) * tt, ValToY(vy, h));
                    ctx.DrawLine(pen, prev, cur); prev = cur;
                }
            }
            double ly = ValToY(ord[^1].Val, h);
            ctx.DrawLine(pen, new Point(BeatToX(ord[^1].Beat, w), ly), new Point(Math.Min(w, BeatToX(_clipBeats, w)), ly));
            for (int i = 0; i < _pts.Count; i++)
            {
                var p = _pts[i];
                bool hot = i == _drag || i == _hover;
                ctx.DrawEllipse(hot ? NodeHot : NodeFill, NodeRing, new Point(BeatToX(p.Beat, w), ValToY(p.Val, h)), 4.5, 4.5);
            }
        }
    }
}
