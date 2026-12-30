// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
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
using Nota.Application.Editing;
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
    private readonly EditHistory? _history;
    private readonly TrackCollection? _tracks;
    internal MidiClipToolbar Toolbar { get; }
    private readonly ClipPropsView _props;
    private readonly MidiToolsView _tools;
    private readonly ClipSidePanel _panel;
    private readonly EnvelopePanel _envPanel;
    private readonly ClipStatusLine _status = new();
    private readonly ToggleButton _devicesToggle;
    private Action<int> _setTab = _ => { };
    private bool _envMode, _toolsActive;

    public ClipEditorView(PianoRollView roll, string clipName, double startBeat,
                          TrackCollection? tracks = null, int trackId = -1, int clipIndex = -1, double lengthBeats = 4,
                          Action<bool>? setTrackMode = null, ClipGeometry? geometry = null, EditHistory? history = null)
    {
        Roll = roll;
        _tracks = tracks;
        _history = history;
        _envPanel = new EnvelopePanel(() => _envOverlay?.Envelope);
        if (history is not null && trackId > 0 && clipIndex >= 0 && tracks?.FindById(trackId) is { } track)
        {
            _envOverlay = new EnvOverlay(roll, track, clipIndex, lengthBeats, history, PaintToolHint);
        }
        if (trackId > 0 && clipIndex >= 0 && tracks is not null) clipName = ClipName(trackId, clipIndex, clipName);

        // A clip with no start to move (a Session slot) takes its end on the ruler as its new length (#315).
        if (geometry is { Start: null, Resize: { } resize }) roll.EdgeTrim ??= new((_, _, length) => resize(length), StartMovable: false);
        // The side panel: Clip, Notes, Scale, Display, and Generate on its own. Generate's
        // preview runs only while its section is on screen, since its whole point is watching
        // the roll change while you turn a knob.
        _props = new ClipPropsView(roll, startBeat, ModeControl(roll, setTrackMode), geometry);
        _tools = new MidiToolsView(roll);
        _panel = new ClipSidePanel(ClipPanelKind.Midi,
        [
            .. _envPanel.Sections(() => _envMode),
            new ClipPanelSection(ClipPanelSections.Clip, Loc.T("common.clip"), GlyphKind.SectionClip, _props.ClipBody) { Secondary = _props.ClipSecondary },
            new ClipPanelSection(ClipPanelSections.Notes, Loc.T("clip_editor.notes"), GlyphKind.SectionNotes, _props.NotesBody) { Secondary = _props.NotesSecondary },
            new ClipPanelSection(ClipPanelSections.Scale, Loc.T("clip_editor.scale"), GlyphKind.SectionScale, ScaleSection()),
            new ClipPanelSection(ClipPanelSections.Display, Loc.T("clip_panel.display"), GlyphKind.SectionDisplay, DisplaySection()),
            new ClipPanelSection(ClipPanelSections.Generate, Loc.T("midi_tools.generate"), GlyphKind.SectionGenerate, _tools.Body) { Solo = true, SecondaryFrom = () => _tools.Secondary },
        ])
        { IsVisible = ClipPanelPrefs.Shown(ClipPanelKind.Midi) };
        _panel.HideRequested += () => ClipPanelPrefs.SetShown(ClipPanelKind.Midi, false);
        _panel.SectionsShown += SyncGenerate;
        _envPanel.Follow(_panel, ClipPanelKind.Midi);
        _panel.Relayout();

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
        _props.SummaryChanged += PaintToolHint;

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
        if (_history is null) return;
        double offset = Roll.Clips.EditorStart(Roll.Clips.Active);
        if (_envOverlay?.Follow(track, a, offset) != true)
        {
            // Another clip: its envelope, of the kind that was picked.
            _envOverlay?.Envelope.Cancel();
            _envOverlay = new EnvOverlay(Roll, track, a.ClipIndex, a.LengthBeats, _history, PaintToolHint, _envOverlay?.Envelope.Source!.Current ?? 0)
            {
                Offset = offset,
            };
            if (_envMode) Roll.SetOverlay(_envOverlay);
        }
        PaintToolHint();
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

    /// <summary>Drops an envelope drag in progress or a preview (Esc). False when there is none.</summary>
    public bool CancelGesture() => _envOverlay?.Envelope is { } envelope && (envelope.Cancel() || envelope.DropPreview());

    /// <summary>Shows the clip's envelope as it is now (undo, an edit elsewhere).</summary>
    public void ReloadEnvelope() => _envOverlay?.Envelope.Reload();

    private void ShowTab(bool envelopes)
    {
        if (envelopes && _envOverlay is null) { _setTab(0); return; }
        _envMode = envelopes;
        Roll.SetOverlay(envelopes ? _envOverlay : null);
        PaintToolHint();
        if (envelopes && _panel.IsShown(ClipPanelSections.Generate)) _panel.Pick(ClipPanelSections.Notes);
        _panel.Lead(ClipPanelSections.Points, envelopes);
    }

    // The status line's left side: the active tool's gestures, in the grid or in the lanes
    // under the pointer (specs/125, FR-002/US3 scenario 8).
    private void OnToolPrefs() { PaintToolHint(); _syncKeep(); }

    private void PaintToolHint()
    {
        var tool = PianoRollView.ActiveTool;
        _status.Hint = Roll.ExpressionHover is { } overNote ? ClipToolHints.Expression(tool, overNote)
            : Roll.PointerInLanes ? ClipToolHints.Lane(tool)
            : _envMode ? ClipToolHints.Envelope(tool, _envOverlay?.Envelope)
            : ClipToolHints.Notes(tool);
        _status.Info = _envMode && _envOverlay?.Envelope.Summary is { } selected ? selected : _props.Summary;
        _envPanel.Sync();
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

    // ---- envelope overlay: a wash over the notes, the curve, a target picker and Reset ----
    private sealed class EnvOverlay : UserControl
    {
        private readonly EnvCanvas _canvas;
        private readonly (int Track, int Clip) _clip;

        public EnvOverlay(PianoRollView roll, Nota.Engine.Track track, int clipIndex, double lengthBeats, EditHistory history, Action selectionChanged,
            int kind = 0)
        {
            _canvas = new EnvCanvas(roll, lengthBeats);
            _clip = (track.Id, clipIndex);
            Envelope.Source = new ClipEnvelopes(history, track, () => clipIndex, EnvelopeKind.Midi()) { Current = kind };
            var target = new TextBlock { Text = Envelope.Kind.Name, FontSize = NotaType.Body, Foreground = NotaPalette.TextPrimary, VerticalAlignment = VerticalAlignment.Center };

            var chip = new Border
            {
                Height = 22, Background = NotaPalette.Panel, BorderBrush = NotaPalette.BorderDefault, BorderThickness = new Thickness(1),
                CornerRadius = NotaRadius.Field, Padding = new Thickness(8, 0),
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
                        target,
                        new Glyph(GlyphKind.ChevronDown, 8) { Foreground = NotaPalette.TextDisabled, VerticalAlignment = VerticalAlignment.Center },
                    },
                },
            };
            chip.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(chip).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                EnvelopeMenus.ShowKinds(chip, Envelope, target);
            };
            ToolTip.SetTip(chip, Loc.T("clip_editor.pick_the_envelope"));
            var reset = EnvelopeMenus.ResetButton(Envelope);
            (reset.Height, reset.Background, reset.BorderBrush, reset.BorderThickness) = (22, NotaPalette.Panel, NotaPalette.BorderDefault, new Thickness(1));
            Content = new Grid
            {
                Children =
                {
                    new Border { Background = NotaPalette.Wash(NotaPalette.BgSunken, 0xB3), IsHitTestVisible = false },
                    _canvas,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(10, 8, 0, 0),
                        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                        Children = { chip, reset },
                    },
                },
            };
            Envelope.Reload();
            Envelope.SelectionChanged = selectionChanged;
        }

        public ClipEnvelopeEditor Envelope => _canvas.Envelope;

        public void SetLength(double lengthBeats) => _canvas.SetLength(lengthBeats);

        /// <summary>Editor beat where this clip starts (several clips open; 0 for one).</summary>
        public double Offset { get => _canvas.Offset; init => _canvas.Offset = value; }

        /// <summary>The same clip was loaded again: shows it where and as it is now. False for another clip.</summary>
        public bool Follow(Nota.Engine.Track track, OpenClip clip, double offset)
        {
            if (_clip != (track.Id, clip.ClipIndex)) return false;
            _canvas.Offset = offset;
            _canvas.SetLength(clip.LengthBeats);
            Envelope.Reload();
            return true;
        }
    }

    // The envelope (0..1 over clip-local beats) on the roll's beat axis; ClipEnvelopeEditor holds
    // and draws the points.
    private sealed class EnvCanvas : Control
    {
        private static readonly IPen EnvPen = new Pen(NotaPalette.VizInk, 1.8);      // the curve at rest: neutral
        private readonly PianoRollView _roll;
        private double _clipBeats;

        public EnvCanvas(PianoRollView roll, double clipBeats)
        {
            _roll = roll;
            _clipBeats = Math.Max(1e-6, clipBeats);
            Focusable = true;
            Envelope = new ClipEnvelopeEditor(this, Frame, () => PianoRollView.ActiveTool == EditTool.Draw ? EditTool.Draw : EditTool.Select)
            {
                Snap = beat => _roll.SnapBeat(beat + Offset) - Offset, GridStep = () => _roll.SnapStep,
                Playhead = () => _roll.DisplayPlayheadBeat - Offset is { } beat && beat >= 0 && beat <= _clipBeats ? beat : null,
                Ruler = () => new(Offset + (_roll.IsSessionSlot ? 0 : _roll.Clips.Origin), 1, _roll.Bpm?.Invoke() ?? 0, Meter.BeatsPerBar),
            };
        }

        public ClipEnvelopeEditor Envelope { get; }

        // The clip was trimmed/stretched in the arrangement: re-span the beat axis. Points keep
        // their beats (the engine clamps them to the new length), so only the mapping changes.
        public void SetLength(double clipBeats)
        {
            double v = Math.Max(1e-6, clipBeats);
            if (Math.Abs(v - _clipBeats) < 1e-9) return;
            _clipBeats = v;
            Envelope.Reload();   // points past the new end are no longer selected
            InvalidateVisual();
        }

        /// <summary>Editor beat of the clip's beat 0 (specs/029).</summary>
        public double Offset { get; set; }

        private EnvelopeFrame Frame() => new(b => _roll.BeatToX(b + Offset), x => Math.Clamp(_roll.XToBeat(x) - Offset, 0, _clipBeats),
            6, Bounds.Height - 6, Envelope.Kind.Min, Envelope.Kind.Max, _clipBeats);

        // Draw draws; the tools that act on notes select here.
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            Envelope.Press(e, PianoRollView.ActiveTool == EditTool.Draw ? EditTool.Draw : EditTool.Select);
            e.Handled = true;
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e) => _roll.RouteWheel(e, e.GetPosition(this).X);

        protected override void OnPointerExited(PointerEventArgs e) => Envelope.Hover(null);

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            if (!Envelope.Moved(e)) Envelope.Hover(e.GetPosition(this), e.KeyModifiers);
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e) => Envelope.Released(e);

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            Envelope.CaptureLost();
            base.OnPointerCaptureLost(e);
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            Envelope.Cancel();
            base.OnDetachedFromVisualTree(e);
        }

        public override void Render(DrawingContext ctx)
        {
            var area = new Rect(Bounds.Size);
            ctx.FillRectangle(Brushes.Transparent, area);   // take the pointer across the whole grid
            var f = Frame();
            Envelope.Draw(ctx, EnvPen, area, Math.Max(0, f.X(0)), Math.Min(area.Width, f.X(_clipBeats)));
        }
    }
}
