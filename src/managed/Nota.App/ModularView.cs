// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Modular editor (mockup "Modular Editor.dc.html", variant 1a) — a signal-graph
// view of the selected track alongside Arrangement / Session / Mixer. Phase 1:
// the track's existing linear chain (MIDI FX → instrument → insert effects →
// track output) rendered as draggable nodes on a pannable/zoomable canvas
// with a dot grid, audio (Sage) + MIDI (Slate) edges, a minimap and a status
// bar. Value rows write straight through to the engine (same automation/live-follow
// plumbing as the Detail device cards). CV modulation, node reordering and the
// Global's project-wide addressed device graph is built in ModularView.Global.cs.
//
// Signal-type palette (mockup): audio = Sage, MIDI = Slate, CV = Brass.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Nota.App.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Engine;
using Nota.Presentation;
using Nota.Presentation.Devices;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class ModularView : UserControl
{
    // ---- palette --------------------------------------------------------
    private static readonly IBrush CanvasBg   = NotaPalette.CanvasBg;
    private static readonly IBrush Dot        = NotaPalette.SurfaceRaised;
    private static readonly IBrush Card       = NotaPalette.SurfaceCard;
    private static readonly IBrush Sunken     = NotaPalette.BgSunken;
    private static readonly IBrush Rail       = NotaPalette.SurfaceInset;
    private static readonly IBrush BorderDef   = NotaPalette.BorderDefault;
    private static readonly IBrush BorderInner = NotaPalette.SurfaceRaised;
    private static readonly IBrush BorderStrong = NotaPalette.BorderStrong;
    private static readonly IBrush BorderHover = NotaPalette.BorderStrong;
    private static readonly IBrush Text1      = NotaPalette.TextPrimary;
    private static readonly IBrush Text2      = NotaPalette.TextSecondary;
    private static readonly IBrush Text3      = NotaPalette.TextTertiary;
    private static readonly IBrush Text4      = NotaPalette.TextDisabled;
    private static readonly IBrush Brass      = NotaPalette.Accent;
    private static readonly IBrush BrassBright = NotaPalette.AccentBright;
    private static readonly IBrush OnAccent   = NotaPalette.TextOnAccent;
    private static readonly IBrush Sage       = NotaPalette.Sage;                  // audio
    private static readonly SolidColorBrush Slate = NotaPalette.Ink("#6D8FB5"); // MIDI (resolves to Steel); the instrument category
    private static readonly SolidColorBrush Mauve = NotaPalette.Ink("#9B7FA6"); // MIDI FX category
    private static readonly IBrush Success    = NotaPalette.Success;

    private const double NodeW = 214;
    private const double GapX  = 50;   // horizontal spacing between chained nodes
    private const double PortRow = 22; // height of one port row inside a node's port block
    private const double HeaderH = 34; // node header (style guide: 34, tinted by category)
    private const double PortPadTop = 2, PortPadBottom = 6;   // the port block, right under the header
    private const double ParamRowH = 18, ParamGap = 2;         // an expanded parameter row
    private const int ParamRowsShown = 8;                      // the list scrolls after eight

    private readonly Nota.Engine.TrackCollection _tracks;
    private readonly Nota.Engine.AudioIo _audio;
    private readonly Nota.Engine.MidiIo _midi;
    private readonly Nota.Engine.Mixer _mixer;
    private readonly Nota.Engine.Transport _transport;
    private readonly Nota.Engine.EditHistory _history;
    private readonly Action? _servicePluginLoads;
    private Nota.Engine.Track? TrackOf(int id) => id == _tracks.Master.Id ? _tracks.Master : _tracks.FindById(id);
    private Nota.Engine.Track? CurrentTrack => _trackId > 0 ? TrackOf(_trackId) : null;

    // toolbar / status widgets
    private readonly ToggleButton _trackBtn = Seg(Loc.T("common.track"), true);
    private readonly ToggleButton _globalBtn = Seg(Loc.T("modular.global"), false);
    private readonly TextBlock _zoomLabel = new() { Text = "100\u2009%", FontSize = 10, Foreground = Text3, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _status = new() { Text = "", FontSize = 10, Foreground = Text2, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _statusRight = new() { Text = "", FontSize = 10, Foreground = Text2, VerticalAlignment = VerticalAlignment.Center };

    // The track column beside the canvas is the arrangement's own header column (specs/095);
    // the host answers "which track's header is under this point" for cross-track CV drops.
    /// <summary>Host hook: the track (and its header card) under a window point, or null.</summary>
    public Func<Point, (int TrackId, Control Anchor)?>? TrackAtPoint { get; set; }
    /// <summary>A CV cable drag started (true) or ended (false) — the host lights the column.</summary>
    public event Action<bool>? ConnectHintChanged;
    /// <summary>A line for the status bar (why a node couldn't be added, …).</summary>
    public event Action<string>? StatusRequested;
    /// <summary>Global view (islands) is shown.</summary>
    public bool IsGlobal => _global;
    /// <summary>Track ↔ Global switched — the host hides or shows the header column.</summary>
    public event Action<bool>? GlobalChanged;
    public event Action? WindowRequested;
    public bool IsFloating => _floating;
    private bool _floating;
    private Button? _windowButton;
    internal void SetFloating(bool floating)
    {
        _floating = floating;
        if (_windowButton is null) return;
        _windowButton.Content = new Glyph(floating ? GlyphKind.DockIn : GlyphKind.PopOut, 16);
        ToolTip.SetTip(_windowButton, floating ? Loc.T("modular.dock_window") : Loc.T("modular.open_in_a_window"));
    }
    /// <summary>Nodes can be added: Track view with a track shown.</summary>
    public bool CanAddNodes => !_global && _trackId > 0;

    /// <summary>Raised when a browser item is dropped on the canvas (adds it to the current track).</summary>
    public event Action<BrowserItem>? ItemDropped;
    /// <summary>The track whose graph is shown (Track view); browser drops target it.</summary>
    public int TrackId => _trackId;
    private readonly Border _dropGlow = new()
    {
        BorderBrush = NotaPalette.Accent, BorderThickness = new Thickness(2), CornerRadius = NotaRadius.Field,
        Background = NotaPalette.AccentSubtle, IsVisible = false, IsHitTestVisible = false,
    };

    // canvas layers
    private readonly Canvas _world = new();                 // node host (transformed)
    private readonly GridLayer _grid;
    private readonly EdgeLayer _edges;
    private readonly MiniMap _mini;
    private readonly Panel _viewport = new() { ClipToBounds = true, Background = CanvasBg };
    // Shown on the canvas in Track view while no track is picked (an empty project).
    private readonly TextBlock _emptyHint = new()
    {
        Text = Loc.T("modular.pick_a_track_to_see"), Classes = { "Caption" }, IsVisible = false,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    // view transform: screen = world * _scale + _pan
    private double _scale = 1.0;
    private Vector _pan = new(0, 0);

    // pan-drag state
    private bool _panning;
    private Point _panStart;
    private Vector _panOrigin;
    private bool _spaceDown;

    private int _trackId = -1;
    private bool _global;   // Global view (islands) vs Track view (chain graph)
    private readonly List<GNode> _nodes = new();
    private readonly List<GEdge> _edgeList = new();
    private readonly List<Action> _liveKnobs = new();       // per-tick automation follow
    private readonly Dictionary<string, Point> _savedPos = new(); // node id → world pos (session-only)
    private double _pulse;
    private double _cvPhase;

    private readonly Nota.Application.Samples.SampleProvenance _samples;

    public ModularView(
        Nota.Engine.TrackCollection tracks,
        Nota.Engine.AudioIo audio,
        Nota.Engine.MidiIo midi,
        Nota.Engine.Mixer mixer,
        Nota.Engine.Transport transport,
        Nota.Engine.EditHistory history,
        Nota.Application.Samples.SampleProvenance? samples = null,
        Action? servicePluginLoads = null)
    {
        _tracks = tracks;
        _audio = audio;
        _midi = midi;
        _mixer = mixer;
        _transport = transport;
        _history = history;
        _samples = samples ?? new(tracks);
        _servicePluginLoads = servicePluginLoads;
        _grid = new GridLayer(this);
        _edges = new EdgeLayer(this);
        _mini = new MiniMap(this);

        _viewport.Children.Add(_grid);
        _viewport.Children.Add(_edges);
        _viewport.Children.Add(_world);
        _viewport.Children.Add(_emptyHint);

        // hint + minimap overlays (screen-space, not transformed)
        var hint = new TextBlock
        {
            Text = MenuKit.Keys(Loc.T("modular.drag_from_a_cv_out")),
            FontSize = 9, Foreground = Text4,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(14, 0, 0, 14),
        };
        hint.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
        _viewport.Children.Add(hint);
        _viewport.Children.Add(_mini);
        _edgeTip.Child = _edgeTipText;
        _edgeTipText.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
        _viewport.Children.Add(_edgeTip);
        _viewport.Children.Add(_dropGlow);

        // Accept instrument/effect/MIDI-FX/sample drops from the browser (targets the current track).
        DragDrop.SetAllowDrop(_viewport, true);
        DragDrop.AddDragOverHandler(_viewport, (_, e) =>
        {
            bool ok = BrowserView.IsModularNodeDrag ? CanAddNodes   // a Modular node (specs/095)
                    : BrowserView.IsAcceptableDrag(e) && _trackId > 0;
            e.DragEffects = ok ? DragDropEffects.Copy : DragDropEffects.None;
            _dropGlow.IsVisible = ok;
        });
        DragDrop.AddDragLeaveHandler(_viewport, (_, _) => _dropGlow.IsVisible = false);
        DragDrop.AddDropHandler(_viewport, (_, e) =>
        {
            _dropGlow.IsVisible = false;
            e.Handled = true;
            if (BrowserView.CurrentDrag is { Kind: BrowserItemKind.ModularNode } node)
            {
                // The node lands unconnected where it was dropped (specs/095).
                if (!CanAddNodes) { StatusRequested?.Invoke(Loc.T("modular.open_a_track_to_add_nodes")); return; }
                if (AddModulatorAt(node.BuiltinKind, e.GetPosition(_viewport)) >= 0)
                    StatusRequested?.Invoke(Loc.F("modular.node_added", node.Name));
                return;
            }
            foreach (var item in BrowserView.DroppedItems(e)) ItemDropped?.Invoke(item);
        });

        // Middle row: the canvas. The track column beside it is the arrangement's header
        // column, laid out by the host (specs/095).
        var root = new Grid
        {
            RowDefinitions = new RowDefinitions("34,*,22"),
            Children = { Toolbar(), Row(_viewport, 1), StatusBar() },
        };

        // A docked panel like the browser and the arrangement: square, no frame of its own.
        // ClipToBounds keeps the toolbar, the track rail and the status line inside it.
        var island = new Border
        {
            BorderThickness = new Thickness(0),
            ClipToBounds = true,
            Child = root,
        };
        island.BindResource(Border.CornerRadiusProperty, "Radius.Docked");
        island.BindResource(Border.BackgroundProperty, "Brush.SurfaceCard");
        island.BindResource(Border.BorderBrushProperty, "Brush.BorderDefault");
        Content = island;

        _zoomLabel.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
        _statusRight.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");

        _viewport.PointerPressed += OnViewportPressed;
        _viewport.PointerMoved += OnViewportMoved;
        _viewport.PointerReleased += OnViewportReleased;
        // On macOS the button-up can come after a lost pointer, and it goes first.
        _viewport.PointerCaptureLost += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => { _panning = false; CancelCable(); });
        _viewport.PointerWheelChanged += OnWheel;
        _viewport.PointerMoved += (_, e) => _pointerInViewport = e.GetPosition(_viewport);
        _viewport.PointerExited += (_, _) => _pointerInViewport = null;
        Focusable = true;
        KeyDown += OnKeyDown;
        KeyUp += OnKeyUp;
    }

    // ---- public API (mirrors DeviceChainView.Show / MixerView.Refresh) ---

    /// <summary>Point the graph at a track and rebuild it. A non-positive id means "no track"
    /// (the selected one was just deleted) and empties the canvas rather than leaving the
    /// removed track's nodes on screen still wired to a dead track id.</summary>
    public void Show(int trackId)
    {
        if (trackId <= 0) { _trackId = -1; Rebuild(); RefreshSidebar(); return; }
        bool changed = trackId != _trackId;
        _trackId = trackId;
        Rebuild();
        RefreshSidebar();
        if (changed && !_global) FitToScreen();
    }

    /// <summary>Show a track's graph from elsewhere (Show in Modular): Track view, that track.</summary>
    public void ShowTrack(int trackId)
    {
        if (_global) { _trackId = trackId; SetGlobal(false); FitToScreen(); return; }
        Show(trackId);
    }

    public void Refresh() { if (_global || _trackId > 0) Rebuild(); RefreshSidebar(); }

    /// <summary>The track Modular opens on when nothing is selected: the first track that is
    /// neither a group nor a return, or -1 for a project with none.</summary>
    public int FirstPatchableTrack()
    {
        for (int i = 0; i < _tracks.Count; i++)
            if (_tracks.TryGetSnapshot(i, out var ti) && ti.Kind is not (Nota.Engine.TrackKind.Group or Nota.Engine.TrackKind.Return))
                return ti.Id;
        return -1;
    }

    /// <summary>Raised when an island is opened in the Global view, so the host can select
    /// the track in the arrangement.</summary>
    public event Action<int>? TrackActivated;

    /// <summary>Switch to the Global (islands) view. Public for the debug seed hook.</summary>
    public void ShowGlobal() => SetGlobal(true);

    private void SetGlobal(bool global)
    {
        _trackBtn.IsChecked = !global;
        _globalBtn.IsChecked = global;
        if (_global == global) return;
        if (_global) _globalViewport = (_scale, _pan);
        _global = global;
        GlobalChanged?.Invoke(global);
        Rebuild();           // island / chain-node keys don't collide, so kept positions survive
        RefreshSidebar();
        if (global && _globalViewport is { } state) { _scale = state.Scale; _pan = state.Pan; ApplyTransform(); }
        else FitToScreen();
    }

    private void OpenTrack(int trackId)
    {
        TrackActivated?.Invoke(trackId);
        if (_global) { _trackId = trackId; SetGlobal(false); }
        else Show(trackId);   // already in Track view → just switch the graph
    }

    // ---- the empty-state hint (Track view with no track) -------------------
    private void RefreshSidebar()
    {
        _emptyHint.IsVisible = !_global && _trackId <= 0;   // the hint is Track view's; Global has islands
    }

    // ---- layout persistence (UI-only data; sidecar in the .nota bundle) ----
    private const string LayoutSidecar = "modular-layout.json";

    /// <summary>Persist node/island positions to the bundle sidecar. Runtime keys carry
    /// track ids; on disk they're doc-indices so they survive id reassignment.</summary>
    public void SaveLayout(string bundleDir)
    {
        SaveGlobalLayout(bundleDir);
        if (_savedPos.Count == 0 && _savedSize.Count == 0) return;
        var outMap = new Dictionary<string, double[]>();
        // [x, y] or, for a node with a chosen size, [x, y, size] (1 XS, 2 S, 3 L — specs/101); an
        // older Nota reads x, y and ignores the size.
        foreach (var (key, pt) in _savedPos)
            if (ToDocKey(key) is { } dk)
                outMap[dk] = _savedSize.TryGetValue(key, out var sz) && sz != ModularNodeSize.Unset
                    ? new[] { pt.X, pt.Y, (double)(int)sz } : new[] { pt.X, pt.Y };
        foreach (var (key, sz) in _savedSize)
            if (!_savedPos.ContainsKey(key) && sz != ModularNodeSize.Unset && ToDocKey(key) is { } dk
                && _nodes.FirstOrDefault(x => PosKey(x) == key) is { } node)
                outMap[dk] = new[] { node.World.X, node.World.Y, (double)(int)sz };
        if (outMap.Count == 0) return;
        try { System.IO.File.WriteAllText(System.IO.Path.Combine(bundleDir, LayoutSidecar), System.Text.Json.JsonSerializer.Serialize(outMap)); }
        catch { /* layout is cosmetic — never block a save */ }
    }

    public void LoadLayout(string bundleDir)
    {
        _savedPos.Clear();
        _savedSize.Clear();
        LoadGlobalLayout(bundleDir);
        var path = System.IO.Path.Combine(bundleDir, LayoutSidecar);
        if (!System.IO.File.Exists(path)) return;
        try
        {
            var map = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, double[]>>(System.IO.File.ReadAllText(path));
            if (map == null) return;
            foreach (var (dk, xy) in map)
                if (xy.Length >= 2 && FromDocKey(dk) is { } key)
                {
                    _savedPos[key] = new Point(xy[0], xy[1]);
                    // A third value is the node's size; anything else means "default".
                    if (xy.Length >= 3 && !key.StartsWith("isl:", StringComparison.Ordinal) && (int)xy[2] is var code and >= 1 and <= 3)
                        _savedSize[key] = (ModularNodeSize)code;
                }
        }
        catch { /* a corrupt sidecar just means default layout */ }
    }

    private string? ToDocKey(string key)   // "isl:{trackId}" / "{trackId}/{nodeId}" → doc-index form
    {
        if (key.StartsWith("isl:", StringComparison.Ordinal))
            return int.TryParse(key.AsSpan(4), out int tid) && DocIndexOf(tid) is var di && di >= 0 ? $"isl:{di}" : null;
        int s = key.IndexOf('/');
        if (s <= 0 || !int.TryParse(key.AsSpan(0, s), out int t)) return null;
        int d = DocIndexOf(t);
        return d < 0 ? null : $"{d}/{key[(s + 1)..]}";
    }

    private string? FromDocKey(string dk)
    {
        if (dk.StartsWith("isl:", StringComparison.Ordinal))
            return int.TryParse(dk.AsSpan(4), out int di) && TrackIdAt(di) is var tid && tid >= 0 ? $"isl:{tid}" : null;
        int s = dk.IndexOf('/');
        if (s <= 0 || !int.TryParse(dk.AsSpan(0, s), out int di2)) return null;
        int t = TrackIdAt(di2);
        return t < 0 ? null : $"{t}/{dk[(s + 1)..]}";
    }

    private int DocIndexOf(int trackId)
    {
        int n = _tracks.Count;
        for (int i = 0; i < n; i++) if (_tracks.TryGetSnapshot(i, out var ti) && ti.Id == trackId) return i;
        return -1;
    }
    private int TrackIdAt(int docIndex) => docIndex >= 0 && docIndex < _tracks.Count && _tracks.TryGetSnapshot(docIndex, out var ti) ? ti.Id : -1;

    /// <summary>Per-UI-tick: follow automation on the knobs and animate the playback pulse.</summary>
    public void Tick(bool playing)
    {
        if (_globalInspectorAccess is { IsCurrent: false }) Rebuild();
        PollGlobalTopology();
        PollGlobalActivity();
        for (int i = 0; i < _liveKnobs.Count; i++) _liveKnobs[i]();
        _cardRefresh.Tick();   // the device cards' knobs, then their graphs
        _pulse = playing ? (_pulse + 0.06) % 1.0 : 0;
        _cvPhase = (_cvPhase + 0.03) % 1.0;   // CV dash-flow runs even when stopped
        if (_edgeList.Count > 0) _edges.InvalidateVisual();
    }

    internal double Scale => _scale;
    internal Vector Pan => _pan;
    internal IReadOnlyList<GNode> Nodes => _nodes;
    internal IReadOnlyList<GEdge> EdgeList => _edgeList;
    internal double Pulse => _pulse;
    internal double CvPhase => _cvPhase;

    // ---- graph construction --------------------------------------------

    // Layout key for a node's saved position — scoped so "dev0" on different tracks
    // (and islands vs chain nodes) don't collide. Islands carry their track id in SlotIndex.
    private string PosKey(GNode n) => n.Global is not null ? n.Id : n.Slot == Slot.Island ? $"isl:{n.SlotIndex}" : $"{_trackId}/{n.Id}";

    private void Rebuild()
    {
        CancelCable();
        _globalRouteInspector?.Hide();
        // Positions are persisted on drag-end (EndNodeDrag), so no pre-save is needed here.
        if (_globalTools is not null) _globalTools.IsVisible = _global;
        _world.Children.Clear();
        _nodes.Clear();
        _edgeList.Clear();
        _liveKnobs.Clear();
        _cardRefresh.Clear();
        ClearParamUnderCable();
        _globalInspector?.Hide();
        ParamPickerPanel.CloseOpen();   // its list may name a device that just left the chain
        if (_global) { RebuildGlobal(); return; }
        if (_trackId <= 0 || CurrentTrack is not { } currentTrack) { _grid.InvalidateVisual(); _edges.InvalidateVisual(); _mini.InvalidateVisual(); return; }

        bool master = _trackId == _tracks.Master.Id;
        Nota.Engine.TrackSnapshot ti = default;
        bool known = !master && currentTrack.TryGetSnapshot(out ti);
        bool isInstrument = known && ti.Kind == Nota.Engine.TrackKind.Instrument;
        bool isGroup = master || known && ti.Kind == Nota.Engine.TrackKind.Group;   // group/Master sums into its own effect chain
        string trackName = master ? Loc.T("common.master") : currentTrack.Name;
        if (string.IsNullOrEmpty(trackName)) trackName = isInstrument ? Loc.F("modular.instrument", _trackId) : isGroup ? Loc.T("common.group") : Loc.F("common.audio_n", _trackId);

        // Pre-scan incoming CV links (this track) so each modulated param gets its own input
        // port on its node — built before the nodes so their port blocks know the count.
        var devices = currentTrack.Devices;
        var cv = _tracks.ReadCvTopology();
        var incoming = new List<(CvTopologyLink Link, int Port)>();
        _cvTargets.Clear();
        foreach (var link in cv.Links)
        {
            var target = link.Target;
            if (target.Track != _trackId || target.Chain >= 0) continue;
            var key = (CvTargetKind(target.Kind), target.Slot);
            if (!_cvTargets.TryGetValue(key, out var list)) { list = new List<string>(); _cvTargets[key] = list; }
            incoming.Add((link, list.Count));
            list.Add(ParamName(_trackId, key.Item1, target.Slot, target.Parameter));
        }

        double x = 40, y = 96;

        GNode? prevAudio = null;   // last node emitting audio (chain source)
        GNode? prevMidi = null;    // last node emitting MIDI

        // 1) MIDI FX chain (instrument tracks only) — before the instrument.
        int mfx = isInstrument ? devices.MidiEffectCount : 0;
        for (int i = 0; i < mfx; i++)
        {
            var n = MidiEffectNode(i, new Point(x, y));
            AddNode(n);
            if (prevMidi != null) _edgeList.Add(new GEdge(prevMidi, PortKind.Midi, n, PortKind.Midi));
            prevMidi = n;
            x = NextX(n, x, y);
        }

        // 2) Source: instrument (instrument track) or a clip/input node (audio track).
        if (isInstrument)
        {
            var inst = InstrumentNode(new Point(x, y), trackName);
            AddNode(inst);
            if (prevMidi != null) _edgeList.Add(new GEdge(prevMidi, PortKind.Midi, inst, PortKind.Midi));
            prevAudio = inst;
            x = NextX(inst, x, y);
        }
        else
        {
            // An audio track's clips / input, or the sum of a group's tracks.
            var src = SimpleNode("input", isGroup ? Loc.T("modular.tracks_in") : Loc.T("modular.audio_in"), Sage, new Point(x, y),
                audioIn: false, audioOut: true, midiIn: false, midiOut: false,
                badge: isGroup ? "GROUP" : "CLIPS", slot: Slot.Input);
            AddNode(src);
            prevAudio = src;
            x = NextX(src, x, y);
        }

        // 3) Insert-effect chain.
        int dc = devices.AudioEffectCount;
        for (int i = 0; i < dc; i++)
        {
            var n = DeviceNode(i, new Point(x, y));
            AddNode(n);
            if (prevAudio != null) _edgeList.Add(new GEdge(prevAudio, PortKind.Audio, n, PortKind.Audio));
            prevAudio = n;
            x = NextX(n, x, y);
        }

        // 4) Track output.
        // Same top as the chain, so the main audio cable into it runs straight (ports line up).
        var outNode = SimpleNode("output", Loc.T("modular.track_output"), Text1, new Point(x, y),
            audioIn: true, audioOut: false, midiIn: false, midiOut: false, badge: "MASTER", slot: Slot.Output);
        AddNode(outNode);
        if (prevAudio != null) _edgeList.Add(new GEdge(prevAudio, PortKind.Audio, outNode, PortKind.Audio));

        // Modulator nodes (Phase 3) — a row below the signal chain. Keyed by mod id so
        // CV links can find their source node.
        var modNodes = new Dictionary<int, GNode>();
        // Below the tallest chain node (a card can be taller than the old row allowance).
        double chainH = 0;
        foreach (var cn in _nodes) chainH = Math.Max(chainH, cn.View.DesiredSize.Height > 0 ? cn.View.DesiredSize.Height : 0);
        double mx = 40, my = y + Math.Max(300, chainH + 60);
        foreach (var mod in cv.Modulators)
        {
            if (mod.Endpoint.TrackId != _trackId) continue;
            var mn = ModulatorNode(mod, new Point(mx, my));
            AddNode(mn);
            modNodes[mod.Endpoint.Id] = mn;
            mx += NodeW + GapX;
        }

        foreach (var mn in modNodes.Values)
        {
            AddModInputEdge(mn, ModulatorInput.A, mn.InputA, modNodes);
            AddModInputEdge(mn, ModulatorInput.B, mn.InputB, modNodes);
        }

        // CV links (Phase 3/14): dashed brass edges. Source is a modulator node or,
        // for param → param links, the source device node.
        foreach (var (link, port) in incoming)
        {
            if (link.Source.Track != _trackId || link.Source.Chain >= 0) continue;
            var from = link.Source.Kind == CvObjectKind.Modulator
                ? modNodes.GetValueOrDefault(link.Source.Slot) : TrackCvNode(link.Source);
            if (from is null || TrackCvNode(link.Target) is not { } to || to == from) continue;
            string name = _cvTargets[(CvTargetKind(link.Target.Kind), link.Target.Slot)][port];
            _edgeList.Add(new GEdge(from, PortKind.Cv, to, PortKind.Cv)
            { LinkOwner = link.Source.Track, LinkIdentity = link.Identity, ToCvInput = port, Tip = $"{from.Title} → {to.Title}.{name}" });
        }

        int edges = _edgeList.Count;
        _status.Text = Loc.F("modular.pattern_n", trackName, Loc.F("modular.nodes", _nodes.Count), Loc.Plural("modular.edges", edges));
        var cfg = _audio.GetConfiguration();
        double ms = cfg.BufferFrames > 0 && cfg.SampleRate > 0 ? cfg.BufferFrames / cfg.SampleRate * 1000.0 : 0;
        _statusRight.Text = Loc.F("modular.khz_ms", _audio.SampleRate / 1000.0, cfg.BufferFrames, ms);

        // Re-apply selection to the surviving node (structural edits rebuild the nodes).
        if (_selId != null)
        {
            var s = _nodes.FirstOrDefault(x => x.Id == _selId);
            if (s != null) SelectNode(s); else _selId = null;
        }

        _grid.InvalidateVisual();
        _edges.InvalidateVisual();
        _mini.InvalidateVisual();
    }

    // Where the next chain node goes: after this one. A node the user placed in the chain row
    // pushes the rest right of it, so auto-placed nodes never land under a wider card (specs/101).
    private static double NextX(GNode n, double x, double rowY)
    {
        // A node counts as in the row when it overlaps the row's band vertically (not only when
        // its top is on the row): a card moved a little down still pushes what follows past it.
        if (n.View.DesiredSize.Height <= 0) n.View.Measure(Size.Infinity);
        double h = Math.Max(n.View.DesiredSize.Height, HeaderH);
        bool inRow = n.World.Y < rowY + RowBandH && n.World.Y + h > rowY;
        return (inRow ? Math.Max(x, n.World.X) : x) + n.NodeWidth + GapX;
    }

    // How tall the chain row is taken to be when deciding whether a placed node is in its way:
    // a Detail card body plus a node's header and port rows.
    private const double RowBandH = DeviceCardKit.CardH + HeaderH + 3 * PortRow;

    private void AddNode(GNode n)
    {
        if (n.Slot is Slot.Device or Slot.Instrument or Slot.MidiFx)
        {
            var (kind, device) = TargetOf(n);
            n.CvIdentity = LocalCvEndpoint(_trackId, kind, device);
        }
        if (_savedPos.TryGetValue(PosKey(n), out var p)) n.World = p;
        _nodes.Add(n);
        Canvas.SetLeft(n.View, n.World.X);
        Canvas.SetTop(n.View, n.World.Y);
        _world.Children.Add(n.View);
    }

    // ---- Global view (islands, mockup 1c) ------------------------------

    private const double IslandW = 460;

    private GNode IslandNode(int trackId, int trackIndex, Nota.Engine.TrackSnapshot ti)
    {
        var tr = TrackOf(trackId);
        string name = tr?.Name ?? "";
        if (string.IsNullOrEmpty(name)) name = Loc.F("common.track_n", trackId);
        var color = ArrangementView.TrackBrush(ArrangementView.EffectiveColorIndex(_tracks, trackId));
        bool inst = ti.Kind == Nota.Engine.TrackKind.Instrument;
        int mfx = inst ? tr?.Devices.MidiEffectCount ?? 0 : 0;
        int dev = tr?.Devices.AudioEffectCount ?? 0;
        int mods = tr?.Modulation.Count ?? 0;
        int cv = tr?.Modulation.CvLinkCount ?? 0;
        int nodes = mfx + 1 /* source */ + dev + mods + 1 /* out */;

        var n = new GNode($"isl{trackId}", name, color, new Point(40, 60)) { Slot = Slot.Island, SlotIndex = trackId };
        BuildIslandView(n, ti, nodes, dev, mods, cv);
        return n;
    }

    private void BuildIslandView(GNode n, Nota.Engine.TrackSnapshot ti, int nodeCount, int dev, int mods, int cv)
    {
        int trackId = n.SlotIndex;
        bool hasMods = mods > 0;
        double h = 2 + 30 + 54 + (hasMods ? 34 : 0) + 4;
        n.IslandHeight = h;

        var col = new Grid { RowDefinitions = new RowDefinitions(hasMods ? "2,30,54,34" : "2,30,54") };
        col.Children.Add(Row(new Border { Background = n.Stripe, CornerRadius = NotaRadius.Top(NotaRadius.CardValue) }, 0));

        // header
        var head = new DockPanel { LastChildFill = true, Margin = new Thickness(10, 0) };
        var meta = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(meta, Dock.Left);
        meta.Children.Add(new TextBlock { Text = n.Title, FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = Text1, VerticalAlignment = VerticalAlignment.Center });
        meta.Children.Add(new TextBlock { Text = Loc.F("modular.nodes_caps", nodeCount), FontSize = 9, FontWeight = FontWeight.SemiBold, Foreground = Text3, VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(meta);
        if (cv > 0)
        {
            var cvLabel = new TextBlock { Text = $"{cv} CV", FontSize = 9, FontWeight = FontWeight.SemiBold, Foreground = Brass, VerticalAlignment = VerticalAlignment.Center };
            cvLabel.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
            DockPanel.SetDock(cvLabel, Dock.Right);
            head.Children.Add(cvLabel);
        }
        var headBorder = new Border { Height = 30, Child = head, Background = Brushes.Transparent, BorderBrush = BorderDef, BorderThickness = new Thickness(0, 0, 0, 1) };
        col.Children.Add(Row(headBorder, 1));

        // collapsed pipe: [source] —bar— [N devices ▸] —bar— [Out]
        var devChain = TrackOf(trackId)?.Devices;
        string srcName = ti.Kind == Nota.Engine.TrackKind.Instrument
            ? ((devChain?.InstrumentKind ?? -1) >= 0 ? devChain!.GetAudioEffectName(-1) : Loc.T("common.instrument"))
            : Loc.T("modular.audio_in");
        var pipe = new Grid { Margin = new Thickness(10, 0), VerticalAlignment = VerticalAlignment.Center };
        if (dev > 0)
        {
            pipe.ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,*,Auto");
            var pill = IslandPill(Loc.Plural("modular.devices", dev));
            pill.PointerPressed += (_, e) => { OpenTrack(trackId); e.Handled = true; };
            Grid.SetColumn(pill, 2);
            pipe.Children.Add(IslandChip(srcName, n.Stripe, 0));
            pipe.Children.Add(Pipe(1));
            pipe.Children.Add(pill);
            pipe.Children.Add(Pipe(3));
            pipe.Children.Add(IslandChip(Loc.T("modular.out"), Text1, 4));
        }
        else
        {
            pipe.ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto");
            pipe.Children.Add(IslandChip(srcName, n.Stripe, 0));
            pipe.Children.Add(Pipe(1));
            pipe.Children.Add(IslandChip(Loc.T("modular.out"), Text1, 2));
        }
        col.Children.Add(Row(pipe, 2));

        // modulator chip row
        if (hasMods)
        {
            var mrow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(10, 0), VerticalAlignment = VerticalAlignment.Center };
            int show = Math.Min(mods, 4);
            var trackMods = TrackOf(trackId)?.Modulation;
            for (int i = 0; i < show; i++)
            {
                int id = trackMods?.GetIdAt(i) ?? 0;
                mrow.Children.Add(IslandChip(Loc.F("modular.lfo_caps_n", id), Brass, -1));
            }
            if (mods > show) mrow.Children.Add(new TextBlock { Text = $"+{mods - show}", FontSize = 9, Foreground = Text3, VerticalAlignment = VerticalAlignment.Center });
            col.Children.Add(Row(mrow, 3));
        }

        var frame = new Border
        {
            Width = IslandW, Height = h, Background = Rail,
            BorderBrush = BorderDef, BorderThickness = new Thickness(1), CornerRadius = NotaRadius.Card,
            Child = col,
        };
        if (n.Bypassed) frame.AttachedToVisualTree += (_, _) => Inactive.Set(col, true, interactive: true);
        n.View = frame;
        frame.PointerEntered += (_, _) => { if (!n.Selected) frame.BorderBrush = BorderHover; };
        frame.PointerExited += (_, _) => { if (!n.Selected) frame.BorderBrush = BorderDef; };
        headBorder.Cursor = new Cursor(StandardCursorType.SizeAll);
        headBorder.PointerPressed += (s, e) => BeginNodeDrag(n, headBorder, e);
        headBorder.PointerMoved += (s, e) => MoveNodeDrag(n, e);
        headBorder.PointerReleased += (s, e) => EndNodeDrag(n, e);
        headBorder.PointerCaptureLost += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => CancelNodeDrag(n));
    }

    private static Border IslandChip(string text, IBrush topColor, int column)
    {
        // Type accent as a 2px top border (matching the mockup's border-top stripe).
        var b = new Border
        {
            Height = 30, Background = Card, BorderBrush = topColor, BorderThickness = new Thickness(1, 2, 1, 1),
            CornerRadius = NotaRadius.Group, Padding = new Thickness(9, 0),
            Child = new TextBlock { Text = text, FontSize = 10, Foreground = Text1, VerticalAlignment = VerticalAlignment.Center },
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (column >= 0) Grid.SetColumn(b, column);
        return b;
    }

    private static Border IslandPill(string text)
    {
        var b = new Border
        {
            Height = 22, Background = Sunken, BorderBrush = BorderDef, BorderThickness = new Thickness(1),
            CornerRadius = NotaRadius.Group, Padding = new Thickness(9, 0), Cursor = new Cursor(StandardCursorType.Hand),
            Child = new TextBlock { Text = text, FontSize = 9, Foreground = Text2, VerticalAlignment = VerticalAlignment.Center },
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
        };
        return b;
    }

    private static Border Pipe(int column)
    {
        var b = new Border { Height = 6, Background = NotaPalette.Wash(NotaPalette.Sage, 0x8C), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(b, column);
        return b;
    }

    // ---- node builders --------------------------------------------------

    private GNode InstrumentNode(Point at, string trackName)
    {
        var dev = CurrentTrack?.Devices;
        int kind = dev?.InstrumentKind ?? -1;
        string name = kind >= 0 ? dev!.GetAudioEffectName(-1) : Loc.T("common.instrument");
        var n = new GNode($"inst", name, Slate, at)
        {
            AudioOut = true, MidiIn = true, CvIn = true, Slot = Slot.Instrument,   // params are CV targets
            Bypassed = dev?.IsAudioEffectBypassed(-1) ?? false,                     // -1: the instrument (#148)
        };
        n.CvInputLabels = CvInputsFor(1, -1);
        PrepareSize(n);
        if (n.Size == ModularNodeSize.XS) PopulateXs(n);   // the parameter rows are the XS node; S / L show the card
        BuildNodeView(n);
        return n;
    }

    private GNode DeviceNode(int index, Point at)
    {
        var dev = CurrentTrack?.Devices;
        string name = dev?.GetAudioEffectName(index) ?? "";
        bool bypassed = dev?.IsAudioEffectBypassed(index) ?? false;
        var n = new GNode($"dev{index}", name, Sage, at)
        {
            AudioIn = true, AudioOut = true, CvIn = true, Bypassed = bypassed, Slot = Slot.Device, SlotIndex = index,
            CvOut = _exposedParams.Any(p => p.track == _trackId && p.dev == index),   // exposed param → CV source
        };
        n.CvInputLabels = CvInputsFor(0, index);
        PrepareSize(n);
        if (n.Size == ModularNodeSize.XS) PopulateXs(n);   // the parameter rows are the XS node; S / L show the card
        BuildNodeView(n);
        return n;
    }

    private GNode MidiEffectNode(int index, Point at)
    {
        var dev = CurrentTrack?.Devices;
        string name = dev?.GetMidiEffectName(index) ?? "";
        bool bypassed = dev?.IsMidiEffectBypassed(index) ?? false;
        var n = new GNode($"mfx{index}", name, Mauve, at)
        {
            MidiIn = true, MidiOut = true, CvIn = true, Bypassed = bypassed, Slot = Slot.MidiFx, SlotIndex = index,   // params are CV targets
        };
        n.CvInputLabels = CvInputsFor(2, index);
        PrepareSize(n);
        if (n.Size == ModularNodeSize.XS) PopulateXs(n);   // the parameter rows are the XS node; S / L show the card
        BuildNodeView(n);
        return n;
    }

    private GNode SimpleNode(string id, string name, IBrush stripe, Point at,
        bool audioIn, bool audioOut, bool midiIn, bool midiOut, string badge, Slot slot)
    {
        var n = new GNode(id, name, stripe, at)
        {
            AudioIn = audioIn, AudioOut = audioOut, MidiIn = midiIn, MidiOut = midiOut, Badge = badge, Slot = slot,
        };
        BuildNodeView(n);
        return n;
    }

    // Params the user exposed as CV sources (per track). Transient UI state; a linked
    // source stays wired via its persisted CvLink regardless.
    private readonly HashSet<(int track, int dev, int param)> _exposedParams = new();

    private readonly HashSet<string> _expanded = new();

    // Per-node incoming CV targets on this track: (targetKind, device) → the modulated param
    // names, in link order. Built at the top of Rebuild; each entry becomes one CV input port.
    private readonly Dictionary<(int kind, int dev), List<string>> _cvTargets = new();
    private List<string> CvInputsFor(int kind, int dev)
        => _cvTargets.TryGetValue((kind, dev), out var l) ? l : _emptyLabels;
    private static readonly List<string> _emptyLabels = new();

    // Populate a node's visible param cells. Collapsed, a node shows only its CV-patched
    // params, so the card reflects what's being modulated; expanded (↕), it shows every
    // param with the patched ones kept on top. Records HiddenParamCount so the header knows
    // whether the expand affordance would actually reveal anything.
    private void PopulateParams(GNode n, int count, Func<int, bool> modulated, Func<int, Control> cell, Func<int, bool>? include = null)
    {
        var patched = new List<int>();
        var rest = new List<int>();
        for (int p = 0; p < count; p++)
            if (include?.Invoke(p) ?? true) (modulated(p) ? patched : rest).Add(p);
        foreach (int p in patched) n.Params.Add(cell(p));   // patched knobs first (at the top)
        bool expanded = _expanded.Contains(n.Id);
        if (expanded) foreach (int p in rest) n.Params.Add(cell(p));
        n.HiddenParamCount = expanded ? 0 : rest.Count;
    }
    private bool CanExpand(GNode n) => n.HiddenParamCount > 0;

    // The XS rows of a chain-device node (its parameters, patched ones first).
    private void PopulateXs(GNode n)
    {
        int t = _trackId, i = n.SlotIndex;
        n.Params.Clear();
        if (TrackOf(t) is not { } trackObj) return;
        var d = trackObj.Devices;
        var m = trackObj.Modulation;
        switch (n.Slot)
        {
            case Slot.Instrument:
                PopulateParams(n, d.GetPluginParameterCount(-1), p => m.IsParameterModulated(1, -1, p), InstrumentParam); break;
            case Slot.Device:
                var ports = _tracks.ReadCvParameterPorts(LocalCvPort(t, new(0, i, -1, LocalCvEndpoint(t, 0, i))));
                PopulateParams(n, ports.Length, p => m.IsDeviceParameterModulated(i, p),
                    p => DeviceParam(i, p), p => (ports[p] & CvParameterPort.Input) != 0);
                break;
            case Slot.MidiFx:
                PopulateParams(n, d.GetMidiEffectParameterCount(i), p => m.IsParameterModulated(2, i, p), p => MidiEffectParam(i, p)); break;
        }
    }

    // ---- param → knob cell (device/midi raw floats, instrument normalized) ----

    private static string Fmt(float v) => Math.Abs(v) >= 100
        ? v.ToString("0", NotaNum.Culture)
        : v.ToString("0.0", NotaNum.Culture);

    private Control DeviceParam(int device, int param)
    {
        if (CurrentTrack is not { } tr) return new Border();
        var dev = tr.Devices; var m = tr.Modulation;
        int t = _trackId, d = device, pp = param;
        string name = dev.GetAudioEffectParameterName(d, pp);
        float min = dev.GetAudioEffectParameterMin(d, pp), max = dev.GetAudioEffectParameterMax(d, pp);
        double span = Math.Max(1e-6, max - min);
        float val = dev.GetAudioEffectParameter(d, pp);
        bool modulated = m.IsDeviceParameterModulated(d, pp);
        bool exposed = _exposedParams.Contains((t, d, pp));
        string Text(double frac) => Fmt((float)(min + frac * span));
        var row = ParamRow(name, (val - min) / span, (dev.GetAudioEffectParameterDefault(d, pp) - min) / span, Text,
            frac => dev.SetAudioEffectParameter(d, pp, (float)(min + frac * span)),
            () => tr.Automation.BeginWrite(Nota.Engine.AutomationTarget.DeviceParameter, d, pp, ""),
            () => tr.Automation.EndWrite(Nota.Engine.AutomationTarget.DeviceParameter, d, pp, ""),
            () => (dev.GetAudioEffectParameter(d, pp) - min) / span,
            out var track,
            labelInk: exposed ? BrassBright : modulated ? Text2 : null, modulated: modulated,
            // Right-click → CV modulation menu (create / edit / remove a link).
            context: c => ShowModulateMenu(c, 0, d, pp, name));
        MidiLearn.Bind(track, MidiTarget.DeviceParam(t, d, pp), name);
        return row;
    }

    private Control MidiEffectParam(int index, int param)
    {
        if (CurrentTrack is not { } tr) return new Border();
        var dev = tr.Devices; var m = tr.Modulation;
        int t = _trackId, ix = index, pp = param;
        string name = dev.GetMidiEffectParameterName(ix, pp);
        float min = dev.GetMidiEffectParameterMin(ix, pp), max = dev.GetMidiEffectParameterMax(ix, pp);
        double span = Math.Max(1e-6, max - min);
        float val = dev.GetMidiEffectParameter(ix, pp);
        bool modulated = m.IsParameterModulated(2, ix, pp);
        string Text(double frac) => Fmt((float)(min + frac * span));
        var row = ParamRow(name, (val - min) / span, (dev.GetMidiEffectParameterDefault(ix, pp) - min) / span, Text,
            frac => dev.SetMidiEffectParameter(ix, pp, (float)(min + frac * span)), null, null,
            () => (dev.GetMidiEffectParameter(ix, pp) - min) / span,
            out var track, labelInk: modulated ? Text2 : null, modulated: modulated,
            context: c => ShowModulateMenu(c, 2, ix, pp, name));
        MidiLearn.Bind(track, MidiTarget.MidiDeviceParam(t, ix, pp), name);
        return row;
    }

    private Control InstrumentParam(int param)
    {
        if (CurrentTrack is not { } tr) return new Border();
        var dev = tr.Devices; var m = tr.Modulation;
        int t = _trackId, pp = param;
        string name = dev.GetPluginParameterName(-1, pp);
        string pid = dev.GetPluginParameterId(-1, pp);
        float val = dev.GetPluginParameter(-1, pp);   // normalized 0..1
        bool modulated = m.IsParameterModulated(1, -1, pp);
        // Instrument params are modulated by dragging a CV cable onto the node (no right-click menu).
        var row = ParamRow(name, val, dev.GetInstrumentParameterDefault(pp), frac => frac.ToString("0.00", NotaNum.Culture),
            frac => dev.SetPluginParameter(-1, pp, (float)frac),
            () => tr.Automation.BeginWrite(Nota.Engine.AutomationTarget.PluginParameter, -1, -1, pid),
            () => tr.Automation.EndWrite(Nota.Engine.AutomationTarget.PluginParameter, -1, -1, pid),
            () => dev.GetPluginParameter(-1, pp),
            out var track, labelInk: modulated ? Text2 : null, modulated: modulated);
        MidiLearn.Bind(track, MidiTarget.PluginParam(t, -1, pp), name);   // so a cable dropped on the row links it
        return row;
    }

    // One parameter as an 18px row (style guide, modular node): its name (10.5, ink 3) · a short
    // soft value bar · the value (11, ink 1), right-aligned in a fixed column. Everything a node's
    // knob did carries over: drag (automation gesture), double-click reset to the default,
    // ⌥-click / double-click the value to type one (ValueEntry), right-click menu (`context`, else
    // the parameter menu), live follow (`live`, skipped while dragged). A modulated parameter draws
    // its line in ink 2 instead of orange (the teal arc it replaces); `labelInk` tints the name
    // (orange for an exposed CV source, ink 2 for a modulated one). Without a tint the name lifts
    // to ink 2 while the value differs from its default, as the knob cell's label did.
    private Control ParamRow(string name, double norm0, double? def, Func<double, string> textAt, Action<double> set,
        Action? begin, Action? end, Func<double>? live, out SliderTrack track,
        IBrush? labelInk = null, bool modulated = false, Action<Control>? context = null, Control? labelControl = null)
    {
        if (def is { } dd && (double.IsNaN(dd) || double.IsInfinity(dd))) def = null;
        double? dflt = def is { } d0 ? Math.Clamp(d0, 0, 1) : null;
        SliderTrack? tr = null;
        var value = new TextBlock
        {
            FontFamily = NotaFonts.UiFamily, FontSize = NotaType.KnobValue, Foreground = Text1, TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center, Text = textAt(Math.Clamp(norm0, 0, 1)),
        };
        TextBlock? lbl = labelControl is null
            ? new TextBlock
            {
                Text = NotaText.Label(name), FontSize = NotaType.RowLabel, Foreground = labelInk ?? Text3,
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
            }
            : null;
        if (lbl is not null) ToolTip.SetTip(lbl, name);
        void PaintLabel(double n)
        {
            if (lbl is null) return;
            if (tr!.IsDim) { lbl.Foreground = Text4; return; }   // a bypassed node: ink 4, never faded
            if (labelInk is not null || dflt is not { } d) return;
            lbl.Foreground = Math.Abs(n - d) > 1e-4 ? Text2 : Text3;
        }
        void Apply(double n) { set(n); value.Text = textAt(n); PaintLabel(n); }
        tr = new SliderTrack
        {
            Height = 12, MinWidth = 20,
            Reset = dflt is { } r ? () => { tr!.Norm = r; Apply(r); } : null,
        };
        tr.Norm = norm0;
        if (modulated) tr.Ink = Text2;
        tr.Changed += Apply;
        if (begin is not null) tr.GestureBegin += begin;
        if (end is not null) tr.GestureEnd += end;
        var bar = tr;
        // Registered before ValueEntry's own menu, so a node's modulate menu wins (it adds Type value… itself).
        if (context is not null) bar.ContextRequested += (_, ev) => { context(bar); ev.Handled = true; };
        var field = new ValueField(name, () => bar.Norm, textAt, n => { bar.Norm = n; Apply(n); }, begin, end, dflt);
        ValueEntry.Attach(bar, field, value);
        if (live is not null)
            _liveKnobs.Add(() =>
            {
                if (bar.Dragging) return;
                double f = live();
                if (Math.Abs(f - bar.Norm) > 1e-3) { bar.Norm = f; value.Text = textAt(f); PaintLabel(f); }
            });
        PaintLabel(Math.Clamp(norm0, 0, 1));
        var grid = new Grid { Height = ParamRowH, ColumnDefinitions = new ColumnDefinitions("62,*,38"), ColumnSpacing = 8, Tag = bar };
        Control labelCell = labelControl ?? lbl!;
        labelCell.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(labelCell);
        Grid.SetColumn(bar, 1); grid.Children.Add(bar);
        Grid.SetColumn(value, 2); grid.Children.Add(value);
        track = bar;
        return grid;
    }

    // ---- modulators (Phase 3: LFO node + CV links) ---------------------

    /// <summary>Adds a modulator node to the shown track without connections: at
    /// <paramref name="viewportPoint"/> (a browser drop), else at the pointer when it is over the
    /// canvas, else in the middle of the view (the palette, a browser double-click). Returns its
    /// id, or -1.</summary>
    internal int AddModulatorAt(int kind, Point? viewportPoint = null)
    {
        if (CurrentTrack is not { } track) return -1;
        int id = track.Modulation.AddId((Nota.Engine.ModulatorKind)kind);
        if (id < 0) return -1;
        var scr = viewportPoint ?? _pointerInViewport ?? Center();
        _savedPos[$"{_trackId}/mod{id}"] = new Point((scr.X - _pan.X) / _scale - 60, (scr.Y - _pan.Y) / _scale - 28);
        Rebuild(); Changed?.Invoke();
        return id;
    }

    private Point? _pointerInViewport;

    private void RemoveModulatorNode(GNode n)
    {
        CurrentTrack?.Modulation.RemoveById(n.ModId);
        _savedPos.Clear();
        Rebuild(); Changed?.Invoke();
    }

    internal static (string title, string badge) ModKindLabel(int kind) => kind switch
    {
        1 => (Loc.T("modular.env"), "ENV"),
        2 => ("MIDI", "MIDI"),
        3 => ("ADSR", "ADSR"),
        4 => (Loc.T("modular.macro"), "MACRO"),
        5 => (Loc.T("modular.math"), "MATH"),
        6 => (Loc.T("modular.scope"), "SCOPE"),
        _ => ("LFO", "LFO"),
    };

    private GNode? TrackCvNode(CvPortAddress port) => _nodes.FirstOrDefault(n => n.CvIdentity == port.Identity
        && TargetOf(n) == (CvTargetKind(port.Kind), port.Slot));

    private static int CvTargetKind(CvObjectKind kind) => kind == CvObjectKind.Instrument ? 1 : kind == CvObjectKind.MidiEffect ? 2 : 0;

    private GNode ModulatorNode(CvTopologyModulator mod, Point at)
    {
        int modId = mod.Endpoint.Id, kind = (int)mod.Kind;
        var (title, badge) = ModKindLabel(kind);
        var n = new GNode($"mod{modId}", $"{title} {modId}", Brass, at)
        {
            Slot = Slot.Modulator, ModId = modId, ModKind = kind, CvOut = true, CvIn = kind == 6, Badge = badge,
            ModEndpoint = mod.Endpoint, InputA = mod.InputA, InputB = mod.InputB,
        };
        BuildModulatorView(n, modId, kind);
        return n;
    }

    private void BuildModulatorView(GNode n, int modId, int kind)
    {
        if (kind == 5) { BuildMathView(n, modId); return; }
        if (kind == 6) { BuildScopeView(n, modId); return; }

        // Header, the ports right under it (CV out on the first row, like every node), an
        // optional select row (waveform for LFO, MIDI source for MIDI→CV), then the value rows.
        var col = new StackPanel();
        var headBorder = n.Global is { } global ? GlobalHeader(n, global) : NodeHeader(n);
        col.Children.Add(headBorder);
        col.Children.Add(PortsBlock(n));

        Control list;
        if (kind == 4)   // Macro: one manual value (it is the CV output)
        {
            list = ParamList(ModFieldCell(Loc.T("modular.macro"), modId, 4, 0f, 1f, v => (v * 100).ToString("0", NotaNum.Culture) + " %"));
        }
        else if (kind == 3)   // ADSR: Attack / Decay / Sustain / Release (+ Depth)
        {
            list = ParamList(
                ModFieldCell(Loc.T("common.attack"), modId, 6, 0.1f, 2000f, v => v.ToString("0", NotaNum.Culture) + " ms"),
                ModFieldCell(Loc.T("common.decay"), modId, 8, 1f, 2000f, v => v.ToString("0", NotaNum.Culture) + " ms"),
                ModFieldCell(Loc.T("common.sustain"), modId, 9, 0f, 1f, v => (v * 100).ToString("0", NotaNum.Culture) + " %"),
                ModFieldCell(Loc.T("common.release"), modId, 7, 1f, 4000f, v => v.ToString("0", NotaNum.Culture) + " ms"),
                ModFieldCell(Loc.T("modular.depth"), modId, 4, 0f, 1f, v => (v * 100).ToString("0", NotaNum.Culture) + " %"));
        }
        else if (kind == 1)   // envelope follower: Attack / Release / Depth
        {
            list = ParamList(
                ModFieldCell(Loc.T("common.attack"), modId, 6, 0.1f, 500f, v => v.ToString("0", NotaNum.Culture) + " ms"),
                ModFieldCell(Loc.T("common.release"), modId, 7, 1f, 2000f, v => v.ToString("0", NotaNum.Culture) + " ms"),
                ModFieldCell(Loc.T("modular.depth"), modId, 4, 0f, 1f, v => (v * 100).ToString("0", NotaNum.Culture) + " %"));
        }
        else if (kind == 2)   // MIDI→CV: source select + Smooth / Depth
        {
            col.Children.Add(MidiSourceRow(modId));
            list = ParamList(
                ModFieldCell(Loc.T("modular.smooth"), modId, 6, 0.1f, 500f, v => v.ToString("0", NotaNum.Culture) + " ms"),
                ModFieldCell(Loc.T("modular.depth"), modId, 4, 0f, 1f, v => (v * 100).ToString("0", NotaNum.Culture) + " %"));
        }
        else   // LFO: waveform, then Rate (with its Sync / Free toggle) / Depth / Phase
        {
            col.Children.Add(WaveSyncRow(modId));
            list = ParamList(
                ModRateCell(modId),
                ModFieldCell(Loc.T("modular.depth"), modId, 4, 0f, 1f, v => (v * 100).ToString("0", NotaNum.Culture) + "\u2009%"),
                ModFieldCell(Loc.T("modular.phase"), modId, 5, 0f, 1f, v => (v * 360).ToString("0", NotaNum.Culture) + "°"));
        }
        // Under a rule, unless the select row above already drew one.
        col.Children.Add(kind is 0 or 2 ? list : Ruled(list));
        WrapFrame(n, col, headBorder);
    }

    private static Control Ruled(Control c) => new Border { Child = c, BorderBrush = Divider, BorderThickness = new Thickness(0, 1, 0, 0) };

    private static readonly string[] MathOpNames = { Loc.T("modular.add_2"), Loc.T("modular.subtract"), Loc.T("modular.multiply"), Loc.T("modular.invert"), Loc.T("modular.scale"), Loc.T("common.min"), Loc.T("modular.max") };

    private void BuildMathView(GNode n, int modId)
    {
        var col = new StackPanel();
        var headBorder = n.Global is { } global ? GlobalHeader(n, global) : NodeHeader(n);
        col.Children.Add(headBorder);
        col.Children.Add(PortsBlock(n));   // A / B CV inputs (drag a cable in) + CV out
        var list = (Panel)ParamList(
            ModFieldCell(Loc.T("modular.gain"), modId, 4, 0f, 2f, v => v.ToString("0.00", NotaNum.Culture)),
            ModFieldCell(Loc.T("modular.offset"), modId, 12, -1f, 1f, v => v.ToString("0.00", NotaNum.Culture)));
        list.Children.Insert(0, MathLabeledRow("Op", MathOpCombo(modId)));
        col.Children.Add(Ruled(list));
        WrapFrame(n, col, headBorder);
    }

    private static Control MathLabeledRow(string label, Control field)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("62,*"), ColumnSpacing = 8, Margin = new Thickness(0, 0, 0, 2) };
        var lbl = new TextBlock { Text = label, FontSize = NotaType.RowLabel, Foreground = Text3, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(lbl);
        Grid.SetColumn(field, 1); grid.Children.Add(field);
        return grid;
    }

    private Control MathOpCombo(int modId)
    {
        var mods = CurrentTrack?.Modulation;
        var combo = new ComboBox { FontSize = NotaType.KnobValue, HorizontalAlignment = HorizontalAlignment.Stretch, Height = 22 };
        foreach (var s in MathOpNames) combo.Items.Add(s);
        combo.SelectedIndex = Math.Clamp((int)Math.Round(mods?.ReadFieldById(modId, 0) ?? 0f), 0, MathOpNames.Length - 1);
        combo.SelectionChanged += (_, _) => { if (combo.SelectedIndex >= 0 && mods is not null) { mods.SetFieldById(modId, 0, combo.SelectedIndex); Rebuild(); } };
        return combo;
    }

    private static readonly string[] MidiSourceNames = { Loc.T("modular.vel"), Loc.T("common.gate"), Loc.T("modular.note") };

    private Control MidiSourceRow(int modId)
    {
        var mods = CurrentTrack?.Modulation;
        var seg = DeviceCardKit.Segments(MidiSourceNames, () => (int)Math.Round(mods?.ReadFieldById(modId, 0) ?? 0f),   // field 0 = source select
            i => { mods?.SetFieldById(modId, 0, i); Rebuild(); }, out _, fill: true);
        return SelectRow(seg);
    }

    // A modulator's select row (waveform / MIDI source) between the ports and the value rows.
    private static Control SelectRow(Control seg) => new Border
    {
        Child = seg, Padding = new Thickness(10, 6, 10, 0), BorderBrush = Divider, BorderThickness = new Thickness(0, 1, 0, 0),
    };

    // The value rows of a node: 18px each, under a thin rule.
    private static Control ParamList(params Control[] rows)
    {
        var stack = new StackPanel { Spacing = ParamGap, Margin = new Thickness(10, 6, 10, 6) };
        foreach (var r in rows) stack.Children.Add(r);
        return stack;
    }

    private static readonly string[] WaveNames = { Loc.T("modular.sine"), Loc.T("modular.tri"), Loc.T("modular.saw"), Loc.T("modular.sqr"), Loc.T("modular.rnd") };

    // LFO waveform selector. The Sync/Free toggle sits on the Rate row (ModRateCell).
    private Control WaveSyncRow(int modId)
    {
        var mods = CurrentTrack?.Modulation;
        var seg = DeviceCardKit.Segments(WaveNames, () => (int)Math.Round(mods?.ReadFieldById(modId, 0) ?? 0f),
            i => { mods?.SetFieldById(modId, 0, i); Rebuild(); }, out _, fill: true, padX: 3);
        return SelectRow(seg);
    }

    // A compact Sync/Free toggle beside the Rate row's name.
    private Border SyncToggle(int modId, bool synced) =>
        ToggleLabel(synced ? Loc.T("modular.sync") : Loc.T("modular.free"), null, () => { CurrentTrack?.Modulation.SetFieldById(modId, 1, synced ? 0f : 1f); Rebuild(); });

    // A small clickable label chip (Sync/Free, the Scope's ms/Sync).
    private static Border ToggleLabel(string text, string? tip, Action onClick)
    {
        var b = new Border
        {
            Height = 16, CornerRadius = NotaRadius.Switch, Padding = new Thickness(5, 0),
            Background = NotaPalette.Well, Cursor = new Cursor(StandardCursorType.Hand), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = text, FontSize = 10, Foreground = Text2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        if (tip is not null) ToolTip.SetTip(b, tip);
        b.PointerPressed += (_, e) => { if (!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed) return; onClick(); e.Handled = true; };
        return b;
    }

    // A modulator field as a value row (0..1 bar → [min,max] field value).
    private Control ModFieldCell(string label, int modId, int field, float min, float max, Func<double, string> fmt)
    {
        var mods = CurrentTrack?.Modulation;
        double span = Math.Max(1e-6, max - min);
        float v0 = mods?.ReadFieldById(modId, field) ?? min;
        return ParamRow(label, (v0 - min) / span, null, frac => fmt((float)(min + frac * span)),
            frac => mods?.SetFieldById(modId, field, (float)(min + frac * span)), null, null,
            () => ((mods?.ReadFieldById(modId, field) ?? min) - min) / span, out _);
    }

    // Rate row: musical divisions when synced, Hz when free. The Sync/Free toggle sits beside its name.
    private Control ModRateCell(int modId)
    {
        var mods = CurrentTrack?.Modulation;
        bool synced = (mods?.ReadFieldById(modId, 1) ?? 0f) > 0.5f;
        int field = synced ? 3 : 2;
        float min = synced ? 0.0625f : 0.01f, max = synced ? 4f : 20f;
        Func<double, string> fmt = synced ? DivisionLabel : v => v.ToString("0.00", NotaNum.Culture) + "\u2009Hz";
        double span = Math.Max(1e-6, max - min);
        float v0 = mods?.ReadFieldById(modId, field) ?? min;
        var label = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 4,
            Children = { new TextBlock { Text = Loc.T("modular.rate"), FontSize = NotaType.RowLabel, Foreground = Text3, VerticalAlignment = VerticalAlignment.Center }, SyncToggle(modId, synced) },
        };
        return ParamRow(Loc.T("modular.rate"), (v0 - min) / span, null, frac => fmt((float)(min + frac * span)),
            frac => mods?.SetFieldById(modId, field, (float)(min + frac * span)), null, null,
            () => ((mods?.ReadFieldById(modId, field) ?? min) - min) / span, out _, labelControl: label);
    }

    private static string DivisionLabel(double beats)
    {
        if (beats >= 3.5) return Loc.T("common.1_bar");
        int denom = (int)Math.Round(4.0 / Math.Max(0.0625, beats));
        return "1/" + Math.Clamp(denom, 1, 64);
    }

    // Right-click a param knob: create / edit / remove a CV link (same or cross-track).
    // targetKind: 0 device, 1 instrument (device = -1), 2 MIDI-FX (device = chain index).
    private void ShowModulateMenu(Control anchor, int targetKind, int device, int param, string paramName)
    {
        var flyout = new MenuFlyout();
        flyout.Items.Add(MenuKit.Header(paramName, null, Loc.T("modular.parameter")));
        flyout.Items.Add(new Separator());
        // Type value… / Reset to default first, as on every parameter (specs/035).
        foreach (var c in ValueEntry.MenuItems(anchor)) flyout.Items.Add(c);
        if (flyout.Items.Count > 2) flyout.Items.Add(new Separator());

        int t = _trackId;
        var target = new TargetRef(targetKind, device, param, LocalCvEndpoint(t, targetKind, device));
        PopulateModulateItems(flyout.Items, flyout.Hide, anchor, t, target, paramName, _tracks.ReadCvTopology());
        flyout.ShowAt(anchor, showAtPointer: true);
    }

    private void PopulateModulateItems(ItemCollection items, Action hideFlyout, Control anchor, int t, TargetRef target, string paramName, CvTopology cv)
    {
        // Already modulated? Offer edit + remove (the link may be owned by another track);
        // Remove goes last, in the destructive group.
        MenuItem? remove = null;
        var capabilities = _tracks.ReadCvParameterPort(LocalCvPort(t, target));
        var link = cv.Links.FirstOrDefault(l => l.Target.Track == t && l.Target.Chain < 0
            && CvTargetKind(l.Target.Kind) == target.Kind && l.Target.Slot == target.Device && l.Target.Parameter == target.Param);
        if (link.Identity != 0 && TrackOf(link.Source.Track) is { } owner)
        {
            bool cross = link.Source.Track != link.Target.Track;
            string srcLabel = link.Source.Kind == CvObjectKind.Modulator
                ? Loc.F("modular.lfo_caps_n", link.Source.Slot)
                : owner.Devices.GetAudioEffectParameterName(link.Source.Chain < 0 ? link.Source.Slot : link.Source.Rack,
                    link.Source.Parameter);
            var edit = new MenuItem { Header = Loc.F("modular.edit_modulation", srcLabel + (cross ? " (" + TrackName(owner.Id) + ")" : "")) };
            edit.Click += (_, _) => ShowLinkEditor(anchor, owner.Id, link.Identity, srcLabel);
            items.Add(edit);
            remove = MenuKit.Danger(Loc.T("modular.remove_modulation"), null,
                () => RemoveTrackCv(owner.Id, link.Identity));
        }
        else if ((capabilities & CvParameterPort.Input) != 0)
            AddCvSourceMenuItems(items, hideFlyout, anchor, t, target, paramName, cv);

        // Expose toggle — only device params can be CV sources (param source is device-only).
        if ((capabilities & CvParameterPort.Output) != 0)
        {
            items.Add(new Separator());
            bool exposed = _exposedParams.Contains((t, target.Device, target.Param));
            var ex = new MenuItem { Header = exposed ? Loc.T("modular.unexpose_cv_output") : Loc.T("modular.expose_as_cv_output") };
            ex.Click += (_, _) => { if (!_exposedParams.Remove((t, target.Device, target.Param))) _exposedParams.Add((t, target.Device, target.Param)); Rebuild(); };
            items.Add(ex);
        }

        if (remove is not null)
        {
            items.Add(new Separator());
            items.Add(remove);
        }
    }

    private void AddCvSourceMenuItems(ItemCollection items, Action hideFlyout, Control anchor, int t, TargetRef target, string paramName, CvTopology cv)
    {
        int sources = 0;
        // Same-track modulators.
        foreach (var mod in cv.Modulators.Where(m => m.Endpoint.TrackId == t))
        {
            var mi = new MenuItem { Header = Loc.F("modular.modulate_with", ModKindLabel((int)mod.Kind).title, mod.Endpoint.Id) };
            mi.Click += (_, _) => LinkModulator(mod.Endpoint, t, target);
            items.Add(mi); sources++;
        }
        // Exposed parameters on this track as sources (param → param), and other tracks'
        // modulators (cross-track; the link is owned by the source track): each opens the
        // searchable picker rather than a submenu that can outgrow the screen (FR-002a).
        if (ParamSourceEntries(target.Kind, target.Device, target.Param).Count > 0)
        {
            var mi = new MenuItem { Header = Loc.T("modular.modulate_from_a_parameter") + "…" };
            mi.Click += (_, _) => { hideFlyout(); ShowParamSourcePicker(anchor, target.Kind, target.Device, target.Param, paramName, target.Identity); };
            items.Add(mi); sources++;
        }
        if (cv.Modulators.Any(m => m.Endpoint.TrackId != t))
        {
            var mi = new MenuItem { Header = Loc.T("modular.modulate_from_another_track") + "…" };
            mi.Click += (_, _) => { hideFlyout(); ShowCrossSourcePicker(anchor, target.Kind, target.Device, target.Param, paramName, target.Identity); };
            items.Add(mi); sources++;
        }
        if (sources == 0)
            items.Add(new MenuItem { Header = Loc.T("modular.add_an_lfo_expose_a"), IsEnabled = false });
    }

    private string TrackName(int trackId)
    {
        string nm = TrackOf(trackId)?.Name ?? "";
        return string.IsNullOrEmpty(nm) ? Loc.F("common.track_n", trackId) : nm;
    }

    // CV-link depth + mode popover (mockup 1d). The link is owned by ownerTrack.
    // Open the depth/mode popover for the CV edge (P1 #16), anchored at the pointer.
    internal void EditCvEdge(GEdge e)
    {
        if (!e.IsCv) return;
        if (e.LinkOwner >= 0) { ShowLinkEditor(_edges, e.LinkOwner, e.LinkIdentity, e.Tip, atPointer: true); return; }
        if (e.ModInput is not null) ShowModInputEditor(e);
    }

    // Small popover for a modulator→modulator input edge (Math A/B, Scope in): no
    // depth/mode to tune, just a disconnect button (clears the target's input field).
    private void ShowModInputEditor(GEdge e)
    {
        var title = new TextBlock { Text = e.Tip, FontSize = 9, FontWeight = FontWeight.SemiBold, Foreground = Text3, TextWrapping = TextWrapping.Wrap };
        var flyout = new Flyout { Placement = Avalonia.Controls.PlacementMode.Pointer };
        var remove = new Button { Content = Loc.T("modular.remove_connection"), FontSize = 10, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        remove.Click += (_, _) => { flyout.Hide(); RemoveModInputEdge(e); };
        flyout.Content = new StackPanel { Spacing = 8, Width = 200, Children = { title, remove } };
        flyout.ShowAt(_edges);
    }

    private bool ApplyModInput(
        ModulatorEndpoint target, ModulatorInput port, ModulatorEndpoint expected, ModulatorEndpoint source)
    {
        var result = TrackOf(target.TrackId)?.Modulation.EditInput(target, port, expected, source)
            ?? ModulatorInputResult.Stale;
        if (result == ModulatorInputResult.Unchanged) return true;
        if (result != ModulatorInputResult.Changed)
        {
            _status.Text = result == ModulatorInputResult.Stale
                ? Loc.T("modular.global_endpoint_changed")
                : Loc.T("modular.global_local_mod_input");
            return false;
        }
        _selectedEdge = null;
        Rebuild();
        Changed?.Invoke();
        return true;
    }

    private void AddModInputEdge(
        GNode target, ModulatorInput port, ModulatorEndpoint source, Dictionary<int, GNode> nodes)
    {
        if (nodes.TryGetValue(source.Id, out var from) && from != target)
            _edgeList.Add(GEdge.ForModInput(from, target, port));
    }

    private bool RemoveModInputEdge(GEdge edge)
    {
        if (edge.ModInput is not { } port) return false;
        var target = edge.Global?.To.ModEndpoint ?? edge.To.ModEndpoint;
        var source = edge.Global?.From.ModEndpoint ?? edge.From.ModEndpoint;
        return ApplyModInput(target, port, source, ModulatorEndpoint.Disconnected);
    }

    // The CV link popover's value read-out and mode chips.
    private static TextBlock MonoValue(string s)
    {
        var t = new TextBlock { Text = s, FontSize = 9, Foreground = Text1, HorizontalAlignment = HorizontalAlignment.Center };
        t.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
        return t;
    }

    private static Border SegChip(string text, bool active, Action onClick)
    {
        var b = new Border
        {
            Height = 20, MinWidth = 30, CornerRadius = NotaRadius.Cell,
            BorderBrush = active ? NotaPalette.Accent : NotaPalette.Seam, BorderThickness = new Thickness(1),
            Background = active ? NotaPalette.Accent : NotaPalette.SurfaceRaised,
            Padding = new Thickness(6, 0), Cursor = new Cursor(StandardCursorType.Hand),
            Child = new TextBlock { Text = text, FontSize = 9, FontWeight = FontWeight.SemiBold, Foreground = active ? NotaPalette.TextOnAccent : Text2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        b.PointerPressed += (_, e) => { onClick(); e.Handled = true; };
        return b;
    }

    private void RemoveTrackCv(int owner, ulong identity)
    {
        if (TrackOf(owner)?.Modulation.RemoveRoutingCv(identity) != true) return;
        _selectedEdge = null; Rebuild(); Changed?.Invoke();
    }

    private void ShowLinkEditor(Control anchor, int ownerTrack, ulong identity, string titleText, bool atPointer = false)
    {
        if (TrackOf(ownerTrack)?.Modulation is not { } mods || mods.ReadCvRoute(identity) is not { } route) return;
        var title = new TextBlock { Text = titleText, FontSize = 9, FontWeight = FontWeight.SemiBold, Foreground = Text3, TextWrapping = TextWrapping.Wrap };

        var depth = new Slider { Minimum = -1, Maximum = 1, Value = route.Depth, Width = 180, SmallChange = 0.05, LargeChange = 0.2 };
        var depthVal = MonoValue(((int)Math.Round(route.Depth * 100)) + "\u2009%");
        depth.PropertyChanged += (_, ev) => { if (ev.Property == Slider.ValueProperty) { mods.SetRoutingCvDepth(identity, (float)depth.Value); depthVal.Text = ((int)Math.Round(depth.Value * 100)) + "\u2009%"; } };
        var depthRow = new DockPanel { LastChildFill = true };
        var dl = new TextBlock { Text = Loc.T("modular.depth"), FontSize = 8, FontWeight = FontWeight.SemiBold, Foreground = Text3, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        DockPanel.SetDock(dl, Dock.Left); DockPanel.SetDock(depthVal, Dock.Right);
        depthRow.Children.Add(dl); depthRow.Children.Add(depthVal); depthRow.Children.Add(depth);

        var modeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3 };
        var modeNames = new[] { Loc.T("modular.add_2"), Loc.T("modular.multiply"), Loc.T("modular.override") };
        var chips = new Border[3];
        void SyncModes(int sel) { for (int i = 0; i < 3; i++) { bool on = i == sel; chips[i].Background = on ? NotaPalette.Accent : Brushes.Transparent; chips[i].BorderBrush = on ? NotaPalette.Accent : BorderStrong; ((TextBlock)chips[i].Child!).Foreground = on ? BrassBright : Text2; } }
        for (int i = 0; i < 3; i++)
        {
            int mode = i;
            chips[i] = SegChip(modeNames[i], i == route.Mode, () => { mods.SetRoutingCvMode(identity, mode); SyncModes(mode); });
            modeRow.Children.Add(chips[i]);
        }

        var flyout = new Flyout { Placement = atPointer ? Avalonia.Controls.PlacementMode.Pointer : Avalonia.Controls.PlacementMode.Bottom };
        var remove = new Button { Content = Loc.T("modular.remove_modulation"), FontSize = 10, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        remove.Click += (_, _) => { flyout.Hide(); RemoveTrackCv(ownerTrack, identity); };

        var panel = new StackPanel { Spacing = 8, Width = 220, Children = { title, depthRow, new TextBlock { Text = Loc.T("modular.mode"), FontSize = 8, FontWeight = FontWeight.SemiBold, Foreground = Text3 }, modeRow, remove } };
        flyout.Content = panel;
        flyout.ShowAt(anchor);
    }

    // ---- node visual ----------------------------------------------------
    //
    // A node (style guide, "Modular node"): a raised card 214 wide, corner 7, with the device
    // card's thin outline and light top edge. The 34px header is tinted with the node's category
    // (blue instrument, green audio effect, violet MIDI effect, a light orange wash for a
    // modulator, grey for the track's fixed in / out) and goes plain grey when bypassed. Under it
    // sit the ports, inputs left and outputs right on the card edges, so the first row is at the
    // same height on every node and the main cable runs straight; then the parameter rows.
    // Selected is a thin orange outline; hover a quieter one.

    private static readonly IBrush Divider = NotaPalette.GridBar;          // lines inside a node
    private static readonly IBrush GreyHead = NotaPalette.Wash(NotaPalette.TextTertiary, 0x1A);
    private static readonly IBrush GreyHeadEdge = NotaPalette.Wash(NotaPalette.TextTertiary, 0x30);

    private static SolidColorBrush? Category(GNode n) => n.Slot switch
    {
        Slot.Instrument => Slate,
        Slot.Device => NotaPalette.Sage,
        Slot.MidiFx => Mauve,
        Slot.Modulator => NotaPalette.Accent,
        _ => null,   // the track's own in / out: grey
    };

    private static IBrush HeaderFill(GNode n)
    {
        if (n.Bypassed) return NotaPalette.SurfaceCard;
        if (Category(n) is not { } c) return GreyHead;
        return NotaPalette.Wash(c, n.Slot == Slot.Modulator ? (byte)0x28 : (byte)0x3D);   // 24 % (16 % for the orange)
    }

    private static IBrush HeaderEdge(GNode n)
    {
        if (n.Bypassed) return Divider;
        if (Category(n) is not { } c) return GreyHeadEdge;
        return NotaPalette.Wash(c, n.Slot == Slot.Modulator ? (byte)0x4C : (byte)0x66);
    }

    // Builds the 34px header (power switch or status dot · title · badge / actions). The
    // returned Border is the drag handle; WrapFrame wires it.
    private Border NodeHeader(GNode n)
    {
        var title = new TextBlock
        {
            Text = n.Title, FontSize = NotaType.Name, FontWeight = FontWeight.SemiBold, Foreground = n.Bypassed ? Text3 : Text1,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var head = new DockPanel { LastChildFill = true, Margin = new Thickness(10, 0) };
        // On / off: a power switch on every device (the instrument too); the track's own in / out
        // can't be switched off and shows a green dot; a modulator a dot in the CV colour.
        Control lead;
        if (n.IsChainDevice || n.Slot == Slot.Instrument)
        {
            bool inst = n.Slot == Slot.Instrument;
            var power = new SwitchTrack { IsOn = !n.Bypassed, Cursor = new Cursor(StandardCursorType.Hand) };
            ToolTip.SetTip(power, (inst
                ? (n.Bypassed ? Loc.T("device_chain.shell.off_click_to_turn_the") : Loc.T("device_chain.shell.on_click_to_turn_the"))
                : (n.Bypassed ? Loc.T("device_chain.bypassed_click_to_enable") : Loc.T("device_chain.active_click_to_bypass"))) + " (B)");
            power.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(power).Properties.IsLeftButtonPressed) return;
                e.Handled = true;   // not a header drag
                ToggleBypass(n);
            };
            lead = power;
        }
        else
        {
            lead = new Border
            {
                Width = 6, Height = 6, CornerRadius = NotaRadius.Fine, VerticalAlignment = VerticalAlignment.Center,
                Background = n.Slot == Slot.Modulator ? NotaPalette.Accent : Success,
            };
        }
        lead.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(lead, Dock.Left);
        head.Children.Add(lead);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        if (HasCard(n)) actions.Children.Add(SizeChip(n));   // XS · S · L (specs/101)
        if (n.IsChainDevice)
        {
            // Only offer expand when there are more params than the node shows.
            if (n.Size == ModularNodeSize.XS && (CanExpand(n) || _expanded.Contains(n.Id))) actions.Children.Add(ExpandGlyph(n));
            // A bin, not ×: an × reads as "close", and closing the opened knobs deleted the device (#261).
            actions.Children.Add(HeaderGlyph(GlyphKind.Trash, Text3, Loc.T("modular.delete"), () => DeleteNode(n)));
        }
        else if (n.Slot == Slot.Instrument)
        {
            if (n.Size == ModularNodeSize.XS && (CanExpand(n) || _expanded.Contains(n.Id))) actions.Children.Add(ExpandGlyph(n));
        }
        else if (n.Slot == Slot.Modulator)
        {
            actions.Children.Add(BadgeText(string.IsNullOrEmpty(n.Badge) ? Loc.T("modular.lfo_caps") : n.Badge));
            if (n.IsScopeNode)
            {
                // Opens on release: opened on the press, the release raises the main window over it (macOS).
                var pop = HeaderGlyph(GlyphKind.PopOut, Text3, Loc.T("modular.open_in_a_window"), () => { });
                pop.PointerReleased += (_, e) => { OpenScopeWindow(n.ModEndpoint, pop); e.Handled = true; };
                actions.Children.Add(pop);
            }
            actions.Children.Add(HeaderGlyph(GlyphKind.Trash, Text3, Loc.T("modular.delete"), () => RemoveModulatorNode(n)));
        }
        else if (!string.IsNullOrEmpty(n.Badge))
            actions.Children.Add(BadgeText(n.Badge));
        // A fixed node (instrument, track in / out) shows a lock: it can't be deleted (#261).
        if (FixedReason(n) is not null) actions.Children.Add(LockGlyph(n));
        if (actions.Children.Count > 0)
        {
            DockPanel.SetDock(actions, Dock.Right);
            head.Children.Add(actions);
        }
        head.Children.Add(title);
        // Transparent-backed so the whole strip is hit-testable for the drag, not just the glyphs.
        var border = new Border
        {
            Height = HeaderH, Child = head, Background = HeaderFill(n), BorderBrush = HeaderEdge(n),
            BorderThickness = new Thickness(0, 0, 0, 1), CornerRadius = NotaRadius.Top(NotaRadius.GroupValue),
        };
        // The fixed nodes (instrument, track in / out) say why they can't be deleted (#261): the lock
        // glyph, and the same reason on the whole header.
        if (FixedReason(n) is { } why) ToolTip.SetTip(border, why);
        return border;
    }

    private static Control LockGlyph(GNode n)
    {
        var g = new Glyph(GlyphKind.Lock, 9) { Foreground = Text3, VerticalAlignment = VerticalAlignment.Center };
        var b = new Border { Width = 16, Height = 16, Background = Brushes.Transparent, Child = g, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(b, FixedReason(n));
        return b;
    }

    private static TextBlock BadgeText(string badge) => new()
    {
        Text = NotaText.Label(badge), FontSize = 10, Foreground = Text3, VerticalAlignment = VerticalAlignment.Center,
    };

    // Wraps a node's column in the card + wires hover and header-drag. The card clips its own
    // content; the port dots and the outline ring sit on top of it, unclipped, so the dots can
    // straddle the card edge.
    private void WrapFrame(GNode n, Control col, Border headBorder)
    {
        var inner = new Border { CornerRadius = NotaRadius.Group, ClipToBounds = true, Child = col };
        var card = new Border { Background = NotaPalette.SurfaceRaised, CornerRadius = NotaRadius.Group, Child = inner };
        card.BindResource(Border.BoxShadowProperty, "Shadow.Card");   // the device card's outline + light top edge
        var ring = new Border
        {
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(NotaRadius.GroupValue + 1), Margin = new Thickness(-1),
            IsHitTestVisible = false, IsVisible = false,
        };
        var frame = new Border { Child = new Panel { Children = { card, PortDots(n), ring } } };
        if (n.Size == ModularNodeSize.XS) frame.Width = n.Global is not null ? n.Width : NodeW; else frame.MinWidth = NodeW;
        frame.SizeChanged += (_, e) =>
        {
            if (n.Slot == Slot.Island || Math.Abs(e.NewSize.Width - n.Width) < 0.5) return;
            n.Width = e.NewSize.Width;
            _edges.InvalidateVisual(); _mini.InvalidateVisual();
        };
        n.View = frame;
        n.Ring = ring;
        frame.PointerEntered += (_, _) => { n.Hover = true; PaintOutline(n); };
        frame.PointerExited += (_, _) => { n.Hover = false; PaintOutline(n); };
        headBorder.Cursor = new Cursor(StandardCursorType.SizeAll);
        headBorder.PointerPressed += (s, e) => BeginNodeDrag(n, headBorder, e);
        headBorder.PointerMoved += (s, e) => MoveNodeDrag(n, e);
        headBorder.PointerReleased += (s, e) => EndNodeDrag(n, e);
        headBorder.PointerCaptureLost += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => CancelNodeDrag(n));
    }

    // The outline: orange when selected (or a valid drop target while wiring), a quiet line on
    // hover, otherwise none (the card's own seam outline shows). Islands keep their bordered frame.
    private void PaintOutline(GNode n)
    {
        if (n.Ring is { } ring)
        {
            bool target = _connecting && (_globalConnectFrom is not null ? IsGlobalMainTarget(n) : IsConnectTarget(n));
            ring.IsVisible = n.Selected || n.Hover || target;
            ring.BorderBrush = target ? BrassBright : n.Selected ? NotaPalette.Accent : BorderHover;
            // State changes colour only, never the outline's width (DESIGN.md).
            ring.BorderThickness = new Thickness(1);
            ring.Margin = new Thickness(-1);
            ring.CornerRadius = new CornerRadius(NotaRadius.GroupValue + 1);
            return;
        }
        if (n.View is Border b)
        {
            b.BorderBrush = n.Selected ? n.Stripe : n.Hover ? BorderHover : BorderDef;
            b.BorderThickness = new Thickness(1);
        }
    }

    private void BuildNodeView(GNode n)
    {
        // S / L: the device's Detail card body under the ports (specs/101). One that can't be built
        // here falls back to XS — with its parameter rows — before the header (and its size chip
        // and chevron) is drawn.
        Control? card = null;
        if (n.Size != ModularNodeSize.XS && (card = BuildCardBody(n)) is null)
        {
            n.Size = ModularNodeSize.XS;
            PopulateXs(n);
        }
        var col = new StackPanel();
        var headBorder = n.Global is { } global ? GlobalHeader(n, global) : NodeHeader(n);
        col.Children.Add(headBorder);
        // The ports come straight after the header, so their first row is level on every node.
        col.Children.Add(PortsBlock(n));
        if (n.Global is { } descriptor) col.Children.Add(GlobalDescription(descriptor));
        if (card is not null) col.Children.Add(card);
        else if (n.Params.Count > 0) col.Children.Add(ParamsBlock(n));
        // An opened node says how to close it: a strip under it, as well as the header chevron and Esc (#261).
        if (n.Size == ModularNodeSize.XS && _expanded.Contains(n.Id)) col.Children.Add(CollapseStrip(n));
        WrapFrame(n, col, headBorder);
        if (n.Size != ModularNodeSize.XS)
        {
            // A card node is as wide as its card: measure it now for the default layout, then
            // follow its real width so the output ports and cables stay on its right edge.
            n.View.Measure(Size.Infinity);
            n.Width = Math.Max(NodeW, n.View.DesiredSize.Width);
        }
    }

    // The parameter rows under the ports. More than eight scroll, with a caption saying so.
    private Control ParamsBlock(GNode n)
    {
        var stack = new StackPanel { Spacing = ParamGap };
        foreach (var p in n.Params) stack.Children.Add(p);
        if (n.Bypassed)
        {
            // Bypassed stays playable but draws its rows in ink 4 (no opacity for state).
            foreach (var p in n.Params)
                if (p is Grid g && g.Tag is SliderTrack t)
                {
                    t.IsDim = true;
                    foreach (var tb in g.Children.OfType<TextBlock>()) tb.Foreground = Text4;
                    foreach (var tb in g.Children.OfType<Panel>().SelectMany(x => x.Children.OfType<TextBlock>())) tb.Foreground = Text4;
                }
        }
        var body = new StackPanel { Margin = new Thickness(10, 6, 10, 6) };
        if (n.Params.Count > ParamRowsShown)
        {
            // A gutter for the scroll bar, so it never sits over the values.
            body.Margin = new Thickness(10, 6, 4, 6);
            stack.Margin = new Thickness(0, 0, 6, 0);
            body.Children.Add(new ScrollViewer
            {
                Content = stack, MaxHeight = ParamRowsShown * ParamRowH + (ParamRowsShown - 1) * ParamGap,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            });
            body.Children.Add(new TextBlock
            {
                Text = Loc.F("modular.rows_shown_scroll_for_more", ParamRowsShown, n.Params.Count), FontSize = 10, Foreground = Text4, Margin = new Thickness(0, 4, 0, 0),
            });
        }
        else body.Children.Add(stack);
        return new Border { Child = body, BorderBrush = Divider, BorderThickness = new Thickness(0, 1, 0, 0) };
    }

    private Control CollapseStrip(GNode n)
    {
        var text = new TextBlock { Text = Loc.T("modular.show_fewer"), FontSize = 10, Foreground = Text3, VerticalAlignment = VerticalAlignment.Center };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, HorizontalAlignment = HorizontalAlignment.Center,
            Children = { new Glyph(GlyphKind.ChevronUp, 8) { Foreground = Text3, VerticalAlignment = VerticalAlignment.Center }, text } };
        var strip = new Border
        {
            Height = 22, Background = Brushes.Transparent, BorderBrush = Divider, BorderThickness = new Thickness(0, 1, 0, 0),
            Cursor = new Cursor(StandardCursorType.Hand), Child = row,
        };
        ToolTip.SetTip(strip, Loc.T("modular.hide_the_parameters_that_arent"));
        strip.PointerEntered += (_, _) => text.Foreground = Text1;
        strip.PointerExited += (_, _) => text.Foreground = Text3;
        strip.PointerPressed += (_, e) => { if (!e.GetCurrentPoint(strip).Properties.IsLeftButtonPressed) return; ToggleExpand(n); e.Handled = true; };
        return strip;
    }

    private static IBrush PortColor(PortKind k) => k switch { PortKind.Audio => Sage, PortKind.Midi => Slate, _ => Brass };

    // The port labels, one row per input / output pair (inputs left, outputs right). The dots
    // themselves are drawn by PortDots on the card edges, at GNode.PortY.
    private static Control PortsBlock(GNode n)
    {
        var ins = n.Inputs(); var outs = n.Outputs();
        int rows = Math.Max(ins.Count, outs.Count);
        var stack = new StackPanel { Margin = new Thickness(0, PortPadTop, 0, PortPadBottom) };
        for (int i = 0; i < rows; i++)
        {
            var grid = new Grid { Height = PortRow, Margin = new Thickness(12, 0) };
            if (i < ins.Count) grid.Children.Add(PortLabel(ins[i].label, HorizontalAlignment.Left));
            if (i < outs.Count) grid.Children.Add(PortLabel(outs[i].label, HorizontalAlignment.Right));
            stack.Children.Add(grid);
        }
        return stack;
    }

    private static TextBlock PortLabel(string text, HorizontalAlignment side) => new()
    {
        Text = text, FontSize = 10, Foreground = Text3, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = side,
        TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = NodeW / 2 - 16,
    };

    // The port dots on the card edges: round audio, square MIDI, diamond CV, each ringed in the
    // card colour. A modulator's CV out is a grab handle for wiring a CV link (P1 #13).
    private Control PortDots(GNode n)
    {
        // Inputs on the left edge; outputs on a zero-width canvas pinned to the right edge, so they
        // follow a card node's width.
        var left = new Canvas { IsHitTestVisible = true };
        var right = new Canvas { IsHitTestVisible = true, Width = 0, HorizontalAlignment = HorizontalAlignment.Right };
        var ins = n.Inputs(); var outs = n.Outputs();
        for (int i = 0; i < ins.Count; i++) AddDot(left, ins[i].kind, 0, n.PortY(i), null);
        for (int i = 0; i < outs.Count; i++)
        {
            int output = i;
            Action<PointerPressedEventArgs>? press = n.Slot == Slot.Modulator && outs[i].kind == PortKind.Cv ? e => BeginConnect(n, e) : null;
            if (CanStartGlobalMain(n, output)) press = e => BeginGlobalMain(n, output, e);
            string? tip = n.Global is { } global ? GlobalPatchHint(global.Ports.Where(p => p.Output).ElementAt(output).Purpose) : null;
            AddDot(right, outs[i].kind, 0, n.PortY(i), press, tip);
        }
        return new Panel { Children = { left, right } };

        void AddDot(Canvas canvas, PortKind kind, double x, double y, Action<PointerPressedEventArgs>? onPress, string? tip = null)
        {
            bool cv = kind == PortKind.Cv;
            double d = cv ? 9 : 10;
            var dot = new Border
            {
                Width = d, Height = d, Background = PortColor(kind), BorderBrush = NotaPalette.SurfaceRaised, BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(kind == PortKind.Audio ? d / 2 : kind == PortKind.Midi ? 2 : 1),
                IsHitTestVisible = false,
            };
            if (cv) { dot.RenderTransform = new RotateTransform(45); dot.RenderTransformOrigin = RelativePoint.Center; }
            Control c = dot;
            double size = d;
            if (onPress != null)
            {
                // A larger hit target, centred on the dot.
                dot.HorizontalAlignment = HorizontalAlignment.Center; dot.VerticalAlignment = VerticalAlignment.Center;
                var hit = new Border { Width = 18, Height = 18, Background = Brushes.Transparent, Child = dot, Cursor = new Cursor(StandardCursorType.Cross) };
                ToolTip.SetTip(hit, tip ?? Loc.T("modular.drag_onto_a_node_to_modulate"));
                hit.PointerPressed += (_, e) => { onPress(e); e.Handled = true; };
                c = hit; size = 18;
            }
            Canvas.SetLeft(c, x - size / 2);
            Canvas.SetTop(c, y - size / 2);
            canvas.Children.Add(c);
        }
    }

    // ---- node dragging --------------------------------------------------

    private bool _nodeDrag;
    private bool _nodeMoved;
    private Point _nodeDragStart;
    private Point _nodeOrigin;
    private readonly Border _dropBar = new()
    {
        Width = 3, Background = NotaPalette.AccentBright, CornerRadius = NotaRadius.Field, IsHitTestVisible = false,
    };

    private void BeginNodeDrag(GNode n, Control captureTarget, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(captureTarget).Properties.IsLeftButtonPressed) return;
        if (e.ClickCount == 2 && n.Global is { } global) { OpenTrack(global.Address.Track); e.Handled = true; return; }
        // Double-click: expand a chain device, or open an island's track in Track view.
        if (e.ClickCount == 2 && (n.IsChainDevice || n.Slot == Slot.Instrument) && CanExpand(n)) { ToggleExpand(n); e.Handled = true; return; }
        if (e.ClickCount == 2 && n.Slot == Slot.Island) { OpenTrack(n.SlotIndex); e.Handled = true; return; }
        Focus();          // route B / ⌘D / Delete to this view
        SelectNode(n);
        _nodeDrag = true;
        _nodeMoved = false;
        _nodeDragStart = e.GetPosition(_viewport);
        _nodeOrigin = n.World;
        e.Pointer.Capture(captureTarget);
        e.Handled = true;
    }

    private void MoveNodeDrag(GNode n, PointerEventArgs e)
    {
        if (!_nodeDrag) return;
        var p = e.GetPosition(_viewport);
        var dWorld = (p - _nodeDragStart) / _scale;
        n.World = new Point(_nodeOrigin.X + dWorld.X, _nodeOrigin.Y + dWorld.Y);
        if (Math.Abs(dWorld.X) + Math.Abs(dWorld.Y) > 2) _nodeMoved = true;
        Canvas.SetLeft(n.View, n.World.X);
        Canvas.SetTop(n.View, n.World.Y);
        if (!_global && n.IsChainDevice && _nodeMoved) ShowDropBar(n);
        _edges.InvalidateVisual();
        _mini.InvalidateVisual();
    }

    private void EndNodeDrag(GNode n, PointerReleasedEventArgs e)
    {
        _nodeDrag = false;
        _world.Children.Remove(_dropBar);
        e.Pointer.Capture(null);

        // A drag that crosses a sibling reorders the chain (snaps back to auto-layout).
        if (!_global && n.IsChainDevice && _nodeMoved)
        {
            int target = LaneTarget(n);
            if (target != n.SlotIndex)
            {
                if (CurrentTrack?.Devices is { } d)
                {
                    if (n.Slot == Slot.MidiFx) d.MoveMidiEffect(n.SlotIndex, target);
                    else d.MoveAudioEffect(n.SlotIndex, target);
                }
                _savedPos.Clear();
                Rebuild(); Changed?.Invoke();
                return;
            }
        }
        _savedPos[PosKey(n)] = n.World;   // free reposition
    }

    // The pointer went away in the middle of a drag, or the graph was built again: nothing was dropped.
    private void CancelNodeDrag(GNode n)
    {
        if (!_nodeDrag) return;
        _nodeDrag = false;
        _world.Children.Remove(_dropBar);
        n.World = _nodeOrigin;
        Canvas.SetLeft(n.View, n.World.X);
        Canvas.SetTop(n.View, n.World.Y);
        _edges.InvalidateVisual();
        _mini.InvalidateVisual();
    }

    // Target index within the node's lane, from its current X among same-slot siblings.
    private int LaneTarget(GNode n)
    {
        double cx = n.World.X + n.NodeWidth / 2;
        int t = 0;
        foreach (var s in _nodes)
            if (s != n && s.Slot == n.Slot && s.World.X + s.NodeWidth / 2 < cx) t++;
        return t;
    }

    private void ShowDropBar(GNode n)
    {
        var others = _nodes.Where(x => x != n && x.Slot == n.Slot).OrderBy(x => x.World.X).ToList();
        _world.Children.Remove(_dropBar);
        if (others.Count == 0) return;
        int t = LaneTarget(n);
        double barX = t <= 0 ? others[0].World.X - GapX / 2
            : t >= others.Count ? others[^1].World.X + others[^1].NodeWidth + GapX / 2
            : (others[t - 1].World.X + others[t - 1].NodeWidth + others[t].World.X) / 2;
        double h = n.View.Bounds.Height > 0 ? n.View.Bounds.Height : 120;
        _dropBar.Height = h;
        Canvas.SetLeft(_dropBar, barX - 1.5);
        Canvas.SetTop(_dropBar, others[0].World.Y);
        _world.Children.Add(_dropBar);
    }

    // ---- connection drag (P1 #13): drag a modulator's CV-out onto a device node ----
    private bool _connecting;
    private ModulatorEndpoint _connectMod;
    private Point _connectStartWorld;
    private Point _connectCursor;   // viewport-space
    internal bool Connecting => _connecting;
    internal Point ConnectStartWorld => _connectStartWorld;
    internal Point ConnectCursor => _connectCursor;

    private void BeginConnect(GNode modNode, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_viewport).Properties.IsLeftButtonPressed) return;
        Focus();
        _connecting = true;
        _connectMod = modNode.ModEndpoint;
        _connectStartWorld = modNode.Anchor(PortKind.Cv, output: true);
        _connectCursor = e.GetPosition(_viewport);
        e.Pointer.Capture(_viewport);
        HighlightTargets(true);
        ConnectHintChanged?.Invoke(true);   // hint: drop on a track's header to modulate across tracks
        _edges.InvalidateVisual();
    }

    // Drops a cable without connecting it. Its source may not be in the graph that is shown next.
    private void CancelCable()
    {
        CancelGlobalMain();
        if (!_connecting) return;
        _connecting = false;
        HighlightTargets(false);
        ConnectHintChanged?.Invoke(false);   // clear the cross-track drop hint
        ClearParamUnderCable();
        _edges.InvalidateVisual();
    }

    private void FinishConnect(PointerReleasedEventArgs e)
    {
        var onControl = ParamControlAt(e.GetPosition(_viewport));
        CancelCable();
        e.Pointer.Capture(null);

        // Dropped on another track's header (the column beside the canvas) → wire the
        // modulator into a param on THAT track.
        if (TopLevel.GetTopLevel(this) is { } top && TrackAtPoint?.Invoke(e.GetPosition(top)) is var (otherTrack, anchor)
            && otherTrack != _trackId)
        { ShowCrossTrackPicker(anchor, otherTrack, _connectMod); return; }

        // Dropped right on a knob / parameter row: link that parameter, no picker (FR-001a).
        if (onControl is { } hit) { _edges.InvalidateVisual(); LinkModulator(_connectMod, _trackId, hit.target); return; }

        var scr = e.GetPosition(_viewport);
        var world = new Point((scr.X - _pan.X) / _scale, (scr.Y - _pan.Y) / _scale);
        GNode? target = null;
        for (int i = _nodes.Count - 1; i >= 0; i--)
        {
            var n = _nodes[i];
            if (!IsConnectTarget(n)) continue;
            double h = n.View.Bounds.Height > 0 ? n.View.Bounds.Height : 120;
            if (world.X >= n.World.X && world.X <= n.World.X + n.NodeWidth && world.Y >= n.World.Y && world.Y <= n.World.Y + h) { target = n; break; }
        }
        _edges.InvalidateVisual();
        if (target == null) return;
        if (target.IsMathNode || target.IsScopeNode)
        {
            bool b = target.IsMathNode &&
                Math.Abs(world.Y - target.MathInAnchor(true).Y) < Math.Abs(world.Y - target.MathInAnchor(false).Y);
            ApplyModInput(target.ModEndpoint, b ? ModulatorInput.B : ModulatorInput.A,
                b ? target.InputB : target.InputA, _connectMod);
        }
        else ShowTargetPicker(target, _connectMod);
    }

    // Nodes a CV cable can drop onto: insert effects, MIDI FX, the instrument, and Math inputs.
    private static bool IsConnectTarget(GNode n) => n.Slot is Slot.Device or Slot.MidiFx or Slot.Instrument || n.IsMathNode || n.IsScopeNode;

    // While wiring, outline valid target nodes in brass (thicker so it's obvious).
    private void HighlightTargets(bool _)
    {
        foreach (var n in _nodes)
            if (IsConnectTarget(n)) PaintOutline(n);   // reads _connecting
    }

    private string? _selId;
    private GEdge? _hoverEdge, _selectedEdge;
    private readonly Border _edgeTip = new()
    {
        Background = NotaPalette.SurfaceCard, BorderBrush = NotaPalette.BorderStrong, BorderThickness = new Thickness(1),
        CornerRadius = NotaRadius.Group, Padding = new Thickness(8, 5), IsVisible = false, IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
    };
    private readonly TextBlock _edgeTipText = new() { FontSize = 9, Foreground = NotaPalette.TextPrimary };

    internal void ShowEdgeTip(string text, Point screen)
    {
        _edgeTipText.Text = text;
        _edgeTip.Margin = new Thickness(screen.X + 12, screen.Y + 12, 0, 0);
        _edgeTip.IsVisible = true;
    }
    internal void HideEdgeTip() => _edgeTip.IsVisible = false;
    internal void SelectEdge(GEdge? e) { SelectNone(); _selectedEdge = e; _edges.InvalidateVisual(); }
    internal GEdge? HoverEdge { get => _hoverEdge; set { if (!ReferenceEquals(_hoverEdge, value)) { _hoverEdge = value; _edges.InvalidateVisual(); } } }
    internal GEdge? SelectedEdge => _selectedEdge;

    private void SelectNode(GNode sel)
    {
        _selId = sel.Id;
        _selectedEdge = null;
        foreach (var n in _nodes)
        {
            n.Selected = n == sel;
            PaintOutline(n);
        }
        if (_global) ApplyGlobalFilters();
    }

    // ---- node operations (Phase 2) -------------------------------------

    /// <summary>Raised after a structural chain edit (bypass/reorder/delete/duplicate)
    /// so the host can refresh the arrangement + detail panel.</summary>
    public event Action? Changed;

    private static Control HeaderGlyph(GlyphKind glyph, IBrush color, string tip, Action act)
    {
        var tb = new Glyph(glyph, 10) { Foreground = color };
        var b = new Border
        {
            Width = 18, Height = 18, CornerRadius = NotaRadius.Cell, Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand), Child = tb, VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTip.SetTip(b, tip);
        b.PointerEntered += (_, _) => b.Background = NotaPalette.Well;
        b.PointerExited += (_, _) => b.Background = Brushes.Transparent;
        b.PointerPressed += (_, e) => { act(); e.Handled = true; };   // Handled so header drag doesn't start
        return b;
    }

    // Nodes that belong to the track itself rather than its chain: they can't be deleted, and a
    // lock in the header says why (#261). Null for a node that can be deleted.
    private static string? FixedReason(GNode n) => n.Slot switch
    {
        Slot.Input => Loc.T("modular.fixed_the_tracks_clips_and"),
        Slot.Output => Loc.T("modular.fixed_the_chain_leaves_the"),
        Slot.Instrument => Loc.T("modular.fixed_the_tracks_instrument_takes"),
        _ => null,
    };

    private Control ExpandGlyph(GNode n)
    {
        bool open = _expanded.Contains(n.Id);
        return HeaderGlyph(open ? GlyphKind.ChevronUp : GlyphKind.ChevronDown, Text3,
            open ? Loc.T("modular.show_fewer_parameters_esc") : Loc.T("modular.show_all_parameters"), () => ToggleExpand(n));
    }

    private GNode? Selected() { foreach (var n in _nodes) if (n.Selected) return n; return null; }

    private void ToggleBypass(GNode n)
    {
        if (CurrentTrack?.Devices is not { } d) return;
        if (n.Slot == Slot.MidiFx) d.SetMidiEffectBypassed(n.SlotIndex, !d.IsMidiEffectBypassed(n.SlotIndex));
        else if (n.Slot == Slot.Device) d.SetAudioEffectBypassed(n.SlotIndex, !d.IsAudioEffectBypassed(n.SlotIndex));
        else if (n.Slot == Slot.Instrument) d.SetAudioEffectBypassed(-1, !d.IsAudioEffectBypassed(-1));   // -1: the instrument (#148)
        else return;
        Rebuild(); Changed?.Invoke();
    }

    private void ToggleExpand(GNode n)
    {
        if (!_expanded.Remove(n.Id)) _expanded.Add(n.Id);
        Rebuild();
    }

    private void DeleteNode(GNode n)
    {
        if (CurrentTrack?.Devices is not { } d) return;
        if (n.Slot == Slot.MidiFx) d.RemoveMidiEffect(n.SlotIndex);
        else if (n.Slot == Slot.Device) d.RemoveAudioEffect(n.SlotIndex);
        else return;
        _expanded.Remove(n.Id);
        _savedPos.Clear();   // indices shift → re-lay-out cleanly
        Rebuild(); Changed?.Invoke();
    }

    // A full clone (every param, state, bypass, sidechain) right after the node, as the device
    // chain's copy / paste makes — copying the state blob alone lost the params (#238).
    private void DuplicateNode(GNode n)
    {
        if (CurrentTrack?.Devices is not { } d) return;
        int ni = n.Slot == Slot.Device ? d.DuplicateAudioEffect(n.SlotIndex)
               : n.Slot == Slot.MidiFx ? d.DuplicateMidiEffect(n.SlotIndex) : -1;
        if (ni < 0) return;
        _savedPos.Clear();
        Rebuild(); Changed?.Invoke();
    }

    // ---- pan / zoom -----------------------------------------------------

    private void OnViewportPressed(object? sender, PointerPressedEventArgs e)
    {
        Focus();
        var pt = e.GetCurrentPoint(_viewport);
        bool onEmpty = e.Source == _viewport || e.Source == _grid || e.Source == _edges;
        if (pt.Properties.IsMiddleButtonPressed || (_spaceDown && pt.Properties.IsLeftButtonPressed) || onEmpty)
        {
            _panning = true;
            _panStart = pt.Position;
            _panOrigin = _pan;
            e.Pointer.Capture(_viewport);
            if (onEmpty) SelectNone();
        }
    }

    private void OnViewportMoved(object? sender, PointerEventArgs e)
    {
        if (_connecting) { _connectCursor = e.GetPosition(_viewport); if (_globalConnectFrom is null) TrackParamUnderCable(_connectCursor); _edges.InvalidateVisual(); return; }
        if (!_panning) return;
        var p = e.GetPosition(_viewport);
        _pan = _panOrigin + (p - _panStart);
        ApplyTransform();
    }

    private void OnViewportReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_globalConnectFrom is not null) { FinishGlobalMain(e); return; }
        if (_connecting) { FinishConnect(e); return; }
        _panning = false;
        e.Pointer.Capture(null);
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        bool zoomMod = e.KeyModifiers.HasFlag(KeyModifiers.Meta) || e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (zoomMod)
        {
            var cursor = e.GetPosition(_viewport);
            double factor = e.Delta.Y > 0 ? 1.1 : 1 / 1.1;
            ZoomAround(cursor, factor);
        }
        else
        {
            // plain wheel pans; shift swaps axes
            var d = e.Delta;
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) d = new Vector(d.Y, d.X);
            _pan += new Vector(d.X * 40, d.Y * 40);
            ApplyTransform();
        }
        e.Handled = true;
    }

    private void ZoomAround(Point screen, double factor)
    {
        double newScale = Math.Clamp(_scale * factor, _global ? 0.03 : 0.25, 2.5);
        factor = newScale / _scale;
        // keep the world point under the cursor fixed
        _pan = new Vector(
            screen.X - (screen.X - _pan.X) * factor,
            screen.Y - (screen.Y - _pan.Y) * factor);
        _scale = newScale;
        ApplyTransform();
    }

    private void ApplyTransform()
    {
        _world.RenderTransform = new TransformGroup
        {
            Children = { new ScaleTransform(_scale, _scale), new TranslateTransform(_pan.X, _pan.Y) },
        };
        _world.RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Relative);
        _zoomLabel.Text = $"{_scale * 100:0}\u2009%";
        _grid.InvalidateVisual();
        _edges.InvalidateVisual();
        _mini.InvalidateVisual();
    }

    private void FitToScreen()
    {
        // Deferred: viewport bounds may be 0 until first layout.
        Avalonia.Threading.Dispatcher.UIThread.Post(FitNow, Avalonia.Threading.DispatcherPriority.Background);
    }

    private void FitNow()
    {
        if (!_nodes.Any(n => n.View.IsVisible)) return;
        double vw = _viewport.Bounds.Width, vh = _viewport.Bounds.Height;
        if (vw < 10 || vh < 10) { FitToScreen(); return; }
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var n in _nodes.Where(n => n.View.IsVisible))
        {
            minX = Math.Min(minX, n.World.X); minY = Math.Min(minY, n.World.Y);
            maxX = Math.Max(maxX, n.World.X + n.NodeWidth); maxY = Math.Max(maxY, n.World.Y + n.View.Bounds.Height);
        }
        double gw = maxX - minX, gh = maxY - minY;
        if (gw < 1 || gh < 1) return;
        const double pad = 60;
        double s = Math.Min((vw - pad * 2) / gw, (vh - pad * 2) / gh);
        _scale = Math.Clamp(s, _global ? 0.03 : 0.25, 1.4);
        _pan = new Vector(
            (vw - gw * _scale) / 2 - minX * _scale,
            (vh - gh * _scale) / 2 - minY * _scale);
        ApplyTransform();
    }

    private void SelectNone()
    {
        _selId = null;
        _selectedEdge = null;
        foreach (var n in _nodes)
        {
            n.Selected = false;
            PaintOutline(n);
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (Keys.Capturing) return;
        var sel = Selected();
        bool delete = Keys.Owns(e, "edit.delete");
        // Space held pans the canvas — a fixed key, like a mouse gesture (specs/096 FR-011).
        if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.None) { _spaceDown = true; _viewport.Cursor = new Cursor(StandardCursorType.SizeAll); }
        else if (Keys.Owns(e, "modular.fit")) { FitNow(); e.Handled = true; }
        else if (Keys.Owns(e, "edit.duplicate") && sel is { IsChainDevice: true }) { DuplicateNode(sel); e.Handled = true; }
        else if (Keys.Owns(e, "modular.bypass") && sel is { IsChainDevice: true } or { Slot: Slot.Instrument }) { ToggleBypass(sel); e.Handled = true; }
        else if (Keys.Owns(e, "edit.cancel") && _globalConnectFrom is not null) { CancelGlobalMain(); e.Handled = true; }
        else if (delete && _selectedEdge is { Global.Kind: GlobalRouteKind.Cv } cv) { DisconnectGlobalCv(cv); e.Handled = true; }
        else if (delete && _selectedEdge is { Global.Kind: GlobalRouteKind.Main } main) { DisconnectGlobalMain(main); e.Handled = true; }
        else if (delete && _selectedEdge is { Global.Kind: GlobalRouteKind.Sidechain } key) { DisconnectGlobalSidechain(key); e.Handled = true; }
        else if (delete && _selectedEdge is { Global.Kind: GlobalRouteKind.Midi } midi) { DisconnectGlobalMidi(midi); e.Handled = true; }
        else if (delete && _selectedEdge is { Global.Kind: GlobalRouteKind.Send } send) { DisconnectGlobalSend(send); e.Handled = true; }
        else if (delete && _selectedEdge is { Global.Editable: false }) { _status.Text = Loc.T("modular.global_fixed_audio_chain"); e.Handled = true; }
        else if (delete && _selectedEdge is { IsCv: true, LinkOwner: >= 0 } ce)
        {
            RemoveTrackCv(ce.LinkOwner, ce.LinkIdentity); e.Handled = true;
        }
        else if (delete && _selectedEdge is { IsCv: true, ModInput: not null } me)
        {
            RemoveModInputEdge(me); e.Handled = true;
        }
        else if (delete && sel is { IsChainDevice: true }) { DeleteNode(sel); e.Handled = true; }
        else if (delete && sel is { Slot: Slot.Modulator }) { RemoveModulatorNode(sel); e.Handled = true; }
        else if (delete && sel is not null && FixedReason(sel) is { } why) { _status.Text = why; e.Handled = true; }
        else if (Keys.Owns(e, "edit.cancel") && _expanded.Count > 0) { _expanded.Clear(); Rebuild(); e.Handled = true; }
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space) { _spaceDown = false; _viewport.Cursor = Cursor.Default; }
    }

    // ---- chrome ---------------------------------------------------------

    private Control Toolbar()
    {
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        _trackBtn.Click += (_, _) => SetGlobal(false);
        _globalBtn.Click += (_, _) => SetGlobal(true);
        var seg = new Border
        {
            Background = Sunken, CornerRadius = NotaRadius.Group, Padding = new Thickness(2),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { _trackBtn, _globalBtn } },
        };
        // Nodes come from the browser's Modular tab and the palette (specs/095), not a toolbar menu.
        left.Children.Add(seg);
        left.Children.Add(GlobalToolbar());

        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        var zoomOut = ZoomBtn("−"); zoomOut.Click += (_, _) => ZoomAround(Center(), 1 / 1.15);
        var zoomIn = ZoomBtn("+"); zoomIn.Click += (_, _) => ZoomAround(Center(), 1.15);
        var zoomSeg = new Border
        {
            Background = Sunken, CornerRadius = NotaRadius.Group, Padding = new Thickness(2),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { zoomOut, zoomIn } },
        };
        var fit = Chip(Loc.T("modular.fit")); fit.Click += (_, _) => FitNow();
        right.Children.Add(zoomSeg);
        right.Children.Add(fit);
        right.Children.Add(_zoomLabel);
        _windowButton = new Button { Classes = { "ghost" }, Content = new Glyph(GlyphKind.PopOut, 16), Height = 26, Padding = new Thickness(5, 0) };
        _windowButton.Click += (_, _) => WindowRequested?.Invoke();
        ToolTip.SetTip(_windowButton, Loc.T("modular.open_in_a_window"));
        right.Children.Add(_windowButton);

        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Background = NotaPalette.SurfaceCard };
        var lb = new Border { Child = left, Padding = new Thickness(12, 0), BorderBrush = BorderDef, BorderThickness = new Thickness(0, 0, 0, 1) };
        var rb = new Border { Child = right, Padding = new Thickness(12, 0), BorderBrush = BorderDef, BorderThickness = new Thickness(0, 0, 0, 1) };
        Grid.SetColumn(rb, 1);
        bar.Children.Add(lb); bar.Children.Add(rb);
        return Row(bar, 0);
    }

    private Point Center() => new(_viewport.Bounds.Width / 2, _viewport.Bounds.Height / 2);

    private Control StatusBar()
    {
        var bar = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Background = Sunken,
        };
        var lb = new Border { Child = _status, Padding = new Thickness(12, 0), VerticalAlignment = VerticalAlignment.Center, BorderBrush = BorderDef, BorderThickness = new Thickness(0, 1, 0, 0) };
        var rb = new Border { Child = _statusRight, Padding = new Thickness(12, 0), VerticalAlignment = VerticalAlignment.Center, BorderBrush = BorderDef, BorderThickness = new Thickness(0, 1, 0, 0) };
        lb.Height = 22; rb.Height = 22;
        Grid.SetColumn(rb, 1);
        bar.Children.Add(lb); bar.Children.Add(rb);
        return Row(bar, 2);
    }

    private static ToggleButton Seg(string text, bool on) => new()
    {
        Content = text, IsChecked = on, Classes = { "seg" },
        FontSize = 11, Padding = new Thickness(10, 0), Height = 22,
        VerticalContentAlignment = VerticalAlignment.Center,
    };

    private static Button Chip(string text) => new()
    {
        Content = text, Classes = { "chip" }, FontSize = 11, Height = 28,
        Padding = new Thickness(9, 0), VerticalContentAlignment = VerticalAlignment.Center,
    };

    private static Button ZoomBtn(string text) => new()
    {
        // Padding must be 0 — the base Button style sets 14,0, which on a 24px-wide button
        // squeezes the +/− glyph out of view entirely.
        Content = text, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
        Foreground = Text2, Width = 24, Height = 22, FontSize = 14, Padding = new Thickness(0),
        HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
    };

    private static Control Row(Control c, int row) { Grid.SetRow(c, row); return c; }

    private int TrackIndex(int trackId)
    {
        int n = _tracks.Count;
        for (int i = 0; i < n; i++) if (_tracks.TryGetSnapshot(i, out var ti) && ti.Id == trackId) return i;
        return 0;
    }

    // ===================================================================
    //  Inner layers
    // ===================================================================

    internal enum PortKind { Audio, Midi, Cv }

    // Which part of the track chain a node maps to, for reorder/bypass/delete ops.
    internal enum Slot { Input, MidiFx, Instrument, Device, Output, Modulator, Island, Global }

    internal sealed class GNode
    {
        public string Id;
        public GlobalNode? Global;
        public string Title;
        public IBrush Stripe;
        public Point World;
        public Border View = null!;
        public Border? Ring;          // the outline drawn over the card (selected / hover / wiring target)
        public bool Hover;
        public readonly List<Control> Params = new();
        public bool AudioIn, AudioOut, MidiIn, MidiOut;
        public bool CvIn, CvOut;
        public bool Bypassed, Selected;
        public string Badge = "";
        public Slot Slot = Slot.Input;
        public int SlotIndex = -1;   // device / MIDI-FX index within its lane; track id for islands
        public int ModId = -1;       // modulator id (Slot.Modulator)
        public int ModKind = -1;     // modulator kind (Slot.Modulator)
        public ModulatorEndpoint ModEndpoint, InputA, InputB;
        public CvEndpointIdentity CvIdentity;
        public int HiddenParamCount; // unshown params (collapsed) → whether ↕ reveals anything
        public List<string> CvInputLabels = new();   // one CV input port per incoming CV link (param name)
        public double IslandHeight;  // explicit height for Global-view island layout
        public ModularNodeSize Size = ModularNodeSize.XS;   // chain devices: XS list or the S / L card (specs/101)
        public bool HasSmall;        // the device's card comes in S
        public double Width = NodeW; // laid-out width: NodeW at XS, the card's width at S / L

        // CV input rows this node draws: one per incoming link, or a single generic port when
        // nothing is patched yet (so the card still shows it accepts CV).
        public int CvInputRows => CvIn ? Math.Max(1, CvInputLabels.Count) : 0;

        /// <summary>True for nodes that map to a movable/removable chain device.</summary>
        public bool IsChainDevice => Slot == Slot.Device || Slot == Slot.MidiFx;

        /// <summary>Math node: has two CV inputs (A/B) wired from other modulators.</summary>
        public bool IsMathNode => Slot == Slot.Modulator && ModKind == 5;

        /// <summary>Scope node: one CV input (patch cable) monitored on an oscilloscope.</summary>
        public bool IsScopeNode => Slot == Slot.Modulator && ModKind == 6;

        // The two CV-in port anchors for a Math node (A above B on the left side).
        public Point MathInAnchor(bool b) => new(World.X, World.Y + PortY(b ? 1 : 0));

        // The ports, top to bottom. Inputs go down the left edge, outputs down the right; row i holds
        // input i and output i, so every node's first row (the main audio / MIDI port) is level.
        public List<(PortKind kind, string label)> Inputs()
        {
            if (Global is { } g) return g.Ports.Where(p => !p.Output).Select(p => (p.Signal, p.Label)).ToList();
            var l = new List<(PortKind, string)>();
            if (IsMathNode) { l.Add((PortKind.Cv, "A")); l.Add((PortKind.Cv, "B")); return l; }
            if (AudioIn) l.Add((PortKind.Audio, Loc.T("modular.audio_in")));
            if (MidiIn) l.Add((PortKind.Midi, Loc.T("modular.midi_in")));
            // One CV input per incoming link (labelled with the driven param), or a single generic
            // "CV" port while nothing is patched — only on a real CV target, so the graph never lies.
            for (int i = 0; i < CvInputRows; i++) l.Add((PortKind.Cv, i < CvInputLabels.Count ? CvInputLabels[i] : "CV"));
            return l;
        }

        public List<(PortKind kind, string label)> Outputs()
        {
            if (Global is { } g) return g.Ports.Where(p => p.Output).Select(p => (p.Signal, p.Label)).ToList();
            var l = new List<(PortKind, string)>();
            if (IsMathNode) { l.Add((PortKind.Cv, Loc.T("modular.cv_out"))); return l; }
            if (AudioOut) l.Add((PortKind.Audio, Loc.T("modular.audio_out")));
            if (MidiOut) l.Add((PortKind.Midi, Loc.T("modular.midi_out")));
            if (CvOut) l.Add((PortKind.Cv, Loc.T("modular.cv_out")));
            return l;
        }

        /// <summary>Centre of port row <paramref name="row"/>, from the node's top (the block sits right under the header).</summary>
        public double PortY(int row) => HeaderH + PortPadTop + row * PortRow + PortRow / 2;

        /// <summary>Laid-out width (islands are wider than chain nodes).</summary>
        public double NodeWidth => Slot == Slot.Island ? IslandW : Width;

        public GNode(string id, string title, IBrush stripe, Point world)
        { Id = id; Title = title; Stripe = stripe; World = world; }

        // Port anchor in world coordinates — the dot PortDots draws on the card edge.
        public Point IndexedAnchor(int row, bool output) => new(World.X + (output ? NodeWidth : 0), World.Y + PortY(row));

        public Point Anchor(PortKind kind, bool output, int cvInput = 0)
        {
            // Islands have no per-port rows — anchor cross-track CV edges at the side middles.
            if (Slot == Slot.Island)
            {
                double h = View.Bounds.Height > 0 ? View.Bounds.Height : 120;
                double hh = IslandHeight > 0 ? IslandHeight : h;
                return new Point(World.X + (output ? IslandW : 0), World.Y + hh / 2);
            }
            var ports = output ? Outputs() : Inputs();
            int idx = -1;
            for (int i = 0; i < ports.Count; i++)
                if (ports[i].kind == kind) { idx = i; break; }
            if (idx >= 0 && kind == PortKind.Cv && !output && !IsMathNode)
                idx = Math.Min(ports.Count - 1, idx + Math.Clamp(cvInput, 0, Math.Max(0, CvInputRows - 1)));
            if (idx < 0) idx = Math.Max(0, ports.Count - 1);
            return new Point(World.X + (output ? NodeWidth : 0), World.Y + PortY(idx));
        }
    }

    internal sealed class GEdge
    {
        public GNode From; public PortKind FromKind;
        public GNode To; public PortKind ToKind;
        public int LinkOwner = -1;
        public ulong LinkIdentity;
        public int ToMathInput = -1; // Math-input edge: 0 = A, 1 = B (anchors at that port)
        public int ToCvInput = -1;   // which CV input port on a regular target node this edge lands on
        public ModulatorInput? ModInput;
        public string Tip = "";
        public GlobalEdge? Global;
        public ulong? MidiSerial;
        public long MidiActiveUntil;
        public float? Activity; // null until this endpoint has an authoritative signal measurement
        public int FromPort = -1, ToPort = -1;
        public bool IsCv => FromKind == PortKind.Cv;
        public GEdge(GNode from, PortKind fromKind, GNode to, PortKind toKind)
        { From = from; FromKind = fromKind; To = to; ToKind = toKind; Tip = $"{from.Title} → {to.Title}"; }

        public static GEdge ForModInput(GNode from, GNode target, ModulatorInput port)
        {
            var edge = new GEdge(from, PortKind.Cv, target, PortKind.Cv) { ModInput = port };
            if (target.IsMathNode)
            {
                edge.ToMathInput = port == ModulatorInput.A ? 0 : 1;
                edge.Tip += $".{port}";
            }
            return edge;
        }
    }

    // Rolling CV oscilloscope for a Scope node. Fed a snapshot (oldest→newest)
    // each Tick; draws a brass trace over a zero line in the -1..1 CV range.
    private static readonly IBrush ScopeBg = NotaPalette.SurfaceDeep;

    private sealed class GridLayer : Control
    {
        private readonly ModularView _v;
        public GridLayer(ModularView v) { _v = v; IsHitTestVisible = false; }
        public override void Render(DrawingContext ctx)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w <= 0 || h <= 0) return;
            double step = 22 * _v._scale;
            if (step < 6) return;   // too dense to be useful
            double ox = _v._pan.X % step, oy = _v._pan.Y % step;
            double r = Math.Clamp(_v._scale, 0.6, 1.2);
            var brush = Dot;
            for (double y = oy; y < h; y += step)
                for (double x = ox; x < w; x += step)
                    ctx.DrawEllipse(brush, null, new Point(x, y), r, r);
        }
    }

    private sealed class EdgeLayer : Control
    {
        private readonly ModularView _v;
        public EdgeLayer(ModularView v)
        {
            _v = v; IsHitTestVisible = true;   // edges are selectable; empty areas fall through to pan
            PointerMoved += OnMoved;
            PointerPressed += OnPressed;
            PointerExited += (_, _) => { _v.HoverEdge = null; _v.HideEdgeTip(); };
        }

        // Bezier control points for an edge in screen space.
        private (Point a, Point c1, Point c2, Point b) Curve(GEdge e)
        {
            var a = ToScreen(e.FromPort >= 0 ? e.From.IndexedAnchor(e.FromPort, true) : e.From.Anchor(e.FromKind, output: true));
            var b = ToScreen(e.ToPort >= 0 ? e.To.IndexedAnchor(e.ToPort, false) : e.ToMathInput >= 0 ? e.To.MathInAnchor(e.ToMathInput == 1)
                                                 : e.To.Anchor(e.ToKind, output: false, e.ToCvInput < 0 ? 0 : e.ToCvInput));
            double dx = Math.Max(30, Math.Abs(b.X - a.X) * 0.5);
            return (a, new Point(a.X + dx, a.Y), new Point(b.X - dx, b.Y), b);
        }

        private static Point Bez(Point a, Point c1, Point c2, Point b, double t)
        {
            double u = 1 - t, w0 = u * u * u, w1 = 3 * u * u * t, w2 = 3 * u * t * t, w3 = t * t * t;
            return new Point(w0 * a.X + w1 * c1.X + w2 * c2.X + w3 * b.X,
                             w0 * a.Y + w1 * c1.Y + w2 * c2.Y + w3 * b.Y);
        }

        // Nearest edge to a screen point, if within the pick threshold.
        private GEdge? Pick(Point p, out Point at)
        {
            at = p;
            GEdge? best = null; double bestD = 14.0;   // px — generous band so the dashed cable is easy to grab
            foreach (var e in _v._edgeList)
            {
                if (!_v.GlobalEdgeVisible(e)) continue;
                var (a, c1, c2, b) = Curve(e);
                Point prev = a;
                for (int i = 1; i <= 40; i++)
                {
                    Point cur = Bez(a, c1, c2, b, i / 40.0);
                    double d = DistToSeg(p, prev, cur);
                    if (d < bestD) { bestD = d; best = e; at = cur; }
                    prev = cur;
                }
            }
            return best;
        }

        private static double DistToSeg(Point p, Point a, Point b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double len2 = dx * dx + dy * dy;
            double t = len2 <= 1e-9 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2, 0, 1);
            double cx = a.X + t * dx, cy = a.Y + t * dy;
            return Math.Sqrt((p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy));
        }

        private void OnMoved(object? s, PointerEventArgs e)
        {
            var edge = Pick(e.GetPosition(this), out _);
            _v.HoverEdge = edge;
            if (edge != null) { _v.ShowEdgeTip(edge.Tip, e.GetPosition(_v._viewport)); Cursor = new Cursor(StandardCursorType.Hand); }
            else { _v.HideEdgeTip(); Cursor = Cursor.Default; }
        }

        private void OnPressed(object? s, PointerPressedEventArgs e)
        {
            var edge = Pick(e.GetPosition(this), out _);
            if (edge == null) return;   // bubble to viewport → pan
            _v.Focus(); _v.SelectEdge(edge); e.Handled = true;
            if (edge.Global?.Kind == GlobalRouteKind.Cv) _v.ShowGlobalCvEditor(edge);
            else if (edge.IsCv) _v.EditCvEdge(edge);   // CV edges open their depth/mode popover
            else if (edge.Global?.Kind == GlobalRouteKind.Sidechain) _v.ShowGlobalSidechainEditor(edge);
            else if (edge.Global?.Kind == GlobalRouteKind.Midi) _v.ShowGlobalMidiEditor(edge);
            else if (edge.Global?.Kind is GlobalRouteKind.Main or GlobalRouteKind.Send) _v.ShowGlobalMainEditor(edge);
        }

        public override void Render(DrawingContext ctx)
        {
            // Fill the whole layer transparent so hit-testing covers it edge-to-edge. Without
            // this a bare Control is only hittable where it actually drew pixels — i.e. on the
            // dashes of a CV cable, so its gaps (and the animation) made edges hard to grab.
            // Pick() then decides within a generous band; empty clicks bubble through to pan.
            ctx.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

            foreach (var e in _v._edgeList)
            {
                if (!_v.GlobalEdgeVisible(e)) continue;
                var (a, c1, c2, b) = Curve(e);
                bool audio = e.FromKind == PortKind.Audio;
                bool cv = e.FromKind == PortKind.Cv;
                bool hot = ReferenceEquals(e, _v._selectedEdge) || ReferenceEquals(e, _v._hoverEdge);
                double sc = Math.Clamp(_v._scale, 0.6, 1.4);
                IBrush stroke = cv ? Brass : audio ? Sage : Slate;
                if (hot) stroke = cv ? BrassBright : Text1;   // lighter when hover/selected
                double width = ((cv ? 1.5 : audio ? 3 : 2) + (hot ? 1 : 0)) * sc;
                double opacity = 1.0;
                if (e.Global is null && audio && _v.Pulse > 0) opacity = 0.6 + 0.4 * (0.5 + 0.5 * Math.Sin(_v.Pulse * Math.PI * 2));
                if (e.Global is not null && e.Activity is { } activity && !hot)
                    opacity = 0.35 + 0.65 * Math.Clamp((20 * Math.Log10(Math.Max(1e-5, activity)) + 60) / 60, 0, 1);
                var pen = new Pen(stroke, width) { LineCap = PenLineCap.Round };
                if (cv) pen.DashStyle = new DashStyle(new double[] { 4, 4 }, -_v.CvPhase * 24);   // dash-flow
                var geo = new StreamGeometry();
                using (var g = geo.Open()) { g.BeginFigure(a, false); g.CubicBezierTo(c1, c2, b); g.EndFigure(false); }
                using (ctx.PushOpacity(opacity)) ctx.DrawGeometry(null, pen, geo);
            }

            // In-progress connection drag (P1 #13): a dashed brass rubber-band + target ring.
            if (_v._connecting)
            {
                var a = ToScreen(_v._connectStartWorld);
                var b = _v._connectCursor;
                var dragInk = _v._globalConnectPort is { } globalPort ? PortColor(globalPort.Signal) : BrassBright;
                var pen = new Pen(dragInk, 1.5) { LineCap = PenLineCap.Round, DashStyle = new DashStyle(new double[] { 4, 4 }, -_v.CvPhase * 24) };
                var geo = new StreamGeometry();
                using (var g = geo.Open())
                {
                    g.BeginFigure(a, false);
                    double dx = Math.Max(30, Math.Abs(b.X - a.X) * 0.5);
                    g.CubicBezierTo(new Point(a.X + dx, a.Y), new Point(b.X - dx, b.Y), b);
                    g.EndFigure(false);
                }
                ctx.DrawGeometry(null, pen, geo);
                ctx.DrawEllipse(null, new Pen(dragInk, 1.5), b, 7, 7);
            }
        }

        private Point ToScreen(Point world) => new(world.X * _v._scale + _v._pan.X, world.Y * _v._scale + _v._pan.Y);
    }

    private sealed class MiniMap : Control
    {
        private readonly ModularView _v;
        public MiniMap(ModularView v)
        {
            _v = v; IsHitTestVisible = false;
            Width = 160; Height = 100;
            HorizontalAlignment = HorizontalAlignment.Right;
            VerticalAlignment = VerticalAlignment.Bottom;
            Margin = new Thickness(0, 0, 14, 14);
        }

        public override void Render(DrawingContext ctx)
        {
            if (_v._nodes.Count == 0) return;
            var bg = NotaPalette.Wash(NotaPalette.BgSunken, 0xB2);
            ctx.DrawRectangle(bg, new Pen(BorderDef, 1), new Rect(0, 0, Width, Height), NotaRadius.CellValue, NotaRadius.CellValue);

            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var n in _v._nodes)
            {
                minX = Math.Min(minX, n.World.X); minY = Math.Min(minY, n.World.Y);
                maxX = Math.Max(maxX, n.World.X + n.NodeWidth); maxY = Math.Max(maxY, n.World.Y + (n.View.Bounds.Height > 0 ? n.View.Bounds.Height : 120));
            }
            double gw = maxX - minX, gh = maxY - minY;
            if (gw < 1 || gh < 1) return;
            const double pad = 8;
            double s = Math.Min((Width - pad * 2) / gw, (Height - pad * 2) / gh);
            double offX = (Width - gw * s) / 2, offY = (Height - gh * s) / 2;
            Point M(double wx, double wy) => new((wx - minX) * s + offX, (wy - minY) * s + offY);

            foreach (var n in _v._nodes)
            {
                var p = M(n.World.X, n.World.Y);
                double bw = n.NodeWidth * s, bh = (n.View.Bounds.Height > 0 ? n.View.Bounds.Height : 120) * s;
                var sc = ((ISolidColorBrush)n.Stripe).Color;
                var b = new SolidColorBrush(Color.FromArgb(0xB3, sc.R, sc.G, sc.B));
                ctx.DrawRectangle(b, null, new Rect(p.X, p.Y, bw, bh), NotaRadius.FineValue, NotaRadius.FineValue);
            }

            // viewport rectangle (world region currently visible)
            double vw = _v._viewport.Bounds.Width, vh = _v._viewport.Bounds.Height;
            if (vw > 1 && vh > 1)
            {
                double wx0 = (0 - _v._pan.X) / _v._scale, wy0 = (0 - _v._pan.Y) / _v._scale;
                double wx1 = (vw - _v._pan.X) / _v._scale, wy1 = (vh - _v._pan.Y) / _v._scale;
                var a = M(wx0, wy0); var c = M(wx1, wy1);
                var rect = new Rect(a, c).Intersect(new Rect(0, 0, Width, Height));
                ctx.DrawRectangle(null, new Pen(NotaPalette.Wash(NotaPalette.TextPrimary, 0x66), 1), rect, NotaRadius.SwitchValue, NotaRadius.SwitchValue);
            }
        }
    }
}
