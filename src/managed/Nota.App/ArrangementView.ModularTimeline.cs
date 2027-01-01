// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The timeline under Modular's graph (specs/164): the shown track's ruler, its clips to read and
// one lane per automated parameter, edited by the same AutoEditor as the Arrangement's lanes. It
// has its own zoom and scroll; the playhead, the edit cursor and the grid are the Arrangement's.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Nota.Application.Editing;
using Nota.Application.Localization;
using Nota.Application;
using Nota.Engine;
using Nota.Presentation.Arrangement;

namespace Nota.App;

public sealed partial class ArrangementView
{
    /// <summary>Modular's timeline, once the main window asked for it.</summary>
    internal ModularTimeline? ModularLanes { get; private set; }

    internal ModularTimeline CreateModularTimeline() => ModularLanes ??= new ModularTimeline(this);

    /// <summary>The editing keys act on automation: a track shows its lane, or Modular's timeline
    /// has the keyboard.</summary>
    internal bool AutomationKeys => ModularLanes is { HasKeys: true } || AutoShown.Any && _autoSelTrack is not { OwnLane: true };

    // One parameter has one address, whichever way it was found.
    private static AutomationAddress LaneKey(AutomationAddress a) => a.IsNested ? a with { ParamId = "" } : a.Target switch
    {
        AutomationTarget.PluginParameter => a with { ParamIndex = -1 },
        AutomationTarget.DeviceParameter or AutomationTarget.MidiEffectParameter or AutomationTarget.ModulatorParameter => a with { ParamId = "" },
        AutomationTarget.MidiController => a with { DeviceIndex = -1, ParamId = "" },
        AutomationTarget.Send => a with { ParamIndex = -1, ParamId = "" },
        _ => a with { DeviceIndex = -1, ParamIndex = -1, ParamId = "" },
    };

    internal static bool SameLane(AutomationAddress a, AutomationAddress b) => LaneKey(a) == LaneKey(b);

    /// <summary>The graph node a lane belongs to, by the id Modular gives it.</summary>
    internal static string NodeOf(AutomationAddress a) => a.Target switch
    {
        AutomationTarget.ModulatorParameter => $"mod{a.DeviceIndex}",
        _ when a.IsNested && a.DeviceIndex is > InstrumentRack.NestedRackBase and <= MidiEffectRack.AddressBase => $"mfx{MidiEffectRack.IndexFromAddress(a.DeviceIndex)}",
        AutomationTarget.MidiEffectParameter when !a.IsNested => $"mfx{a.DeviceIndex}",
        AutomationTarget.DeviceParameter or AutomationTarget.PluginParameter or AutomationTarget.MidiEffectParameter => a.DeviceIndex >= 0 ? $"dev{a.DeviceIndex}" : "inst",
        AutomationTarget.MidiController => "inst",
        _ => "output",
    };

    internal sealed class ModularTimeline : UserControl
    {
        private const double HeaderW = 196, RulerH = 24, ClipsH = 36, LaneH = 54;
        public const double MinHeightShown = RulerH + ClipsH + LaneH, DefaultHeight = RulerH + ClipsH + LaneH * 3;

        private readonly ArrangementView _o;
        private readonly LaneAxis _axis;
        private readonly Ruler _ruler;
        private readonly ClipStrip _clips;
        private readonly LanePlot _plot;
        private readonly PlayheadLine _playhead;
        private readonly StackPanel _headers = new();
        private readonly ScrollViewer _scroller;
        private readonly TextBlock _none = new() { FontSize = NotaType.Body, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = NotaPalette.TextTertiary };
        private readonly TextBlock _trackName = new() { FontSize = NotaType.TrackName, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly Border _trackCell;
        private readonly ToggleButton _all, _node;
        private readonly List<TrackVM> _rows = [];      // every lane of the track, in the order they came
        private readonly HashSet<TrackVM> _empty = [];   // lanes on show without points yet
        private readonly Dictionary<TrackVM, ulong> _deviceOf = [];   // the device each lane is on
        private List<TrackVM> _shown = [];              // those the filter lets through
        private readonly Dictionary<TrackVM, LaneHeader> _headerOf = [];
        private IReadOnlyList<ClipVM> _trackClips = [];
        private int _trackId = -1, _color;
        private TrackVM? _picked;
        private string? _nodeId;
        private bool _nodeOnly, _stale, _placed, _held, _wasPlaying;

        public ModularTimeline(ArrangementView o)
        {
            _o = o;
            _axis = new LaneAxis(o, new TimelineViewport(new Axis(o)));
            (_ruler, _clips, _plot, _playhead) = (new(this), new(this), new(this), new(this));

            var add = new Button { Classes = { "ghost" }, Content = new Glyph(GlyphKind.Plus, 14), Width = 22, Height = 20, Padding = new Thickness(0) };
            ToolTip.SetTip(add, Loc.T("modular.timeline.add"));
            add.Click += (_, _) => _o.ShowAutoTargetMenu(add, NewRow(new(_trackId, (AutomationTarget)(-1), -1, -1, ""), a => Show(a)));
            AddButton = add;
            _all = FilterCell(Loc.T("modular.timeline.all"), true);
            _node = FilterCell(Loc.T("modular.timeline.node"), false);
            ToolTip.SetTip(_node, Loc.T("modular.timeline.node_tip"));
            _all.Click += (_, _) => FilterByNode(false);
            _node.Click += (_, _) => FilterByNode(true);
            var filter = new Border
            {
                Background = NotaPalette.BgSunken, CornerRadius = NotaRadius.Group, Padding = new Thickness(1), VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { _all, _node } },
            };
            DockPanel.SetDock(filter, Dock.Right);
            var top = HeaderCell(new DockPanel { LastChildFill = false, Margin = new Thickness(8, 0), Children = { add, filter } });

            var clipsWord = new TextBlock { Text = Loc.T("modular.timeline.clips"), FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center };
            var nameRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(9, 0), Children = { _trackName, clipsWord } };
            Grid.SetColumn(clipsWord, 1);
            _trackCell = new Border { BorderThickness = new Thickness(3, 0, 0, 0), Child = nameRow };
            var clipCell = HeaderCell(_trackCell);

            var lanes = new Grid { ColumnDefinitions = new ColumnDefinitions($"{HeaderW},*"), VerticalAlignment = VerticalAlignment.Top, Children = { _headers, _plot } };
            Grid.SetColumn(_plot, 1);
            _scroller = new ScrollViewer { Content = lanes, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

            var root = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions($"{HeaderW},*"), RowDefinitions = new RowDefinitions($"{RulerH},{ClipsH},*"),
                Background = NotaPalette.BgSunken, ClipToBounds = true,
                Children = { top, _ruler, clipCell, _clips, _scroller, _none, _playhead },
            };
            Grid.SetColumn(_ruler, 1);
            Grid.SetRow(clipCell, 1);
            Grid.SetRow(_clips, 1); Grid.SetColumn(_clips, 1);
            Grid.SetRow(_scroller, 2); Grid.SetColumnSpan(_scroller, 2);
            Grid.SetRow(_none, 2); Grid.SetColumnSpan(_none, 2);
            Grid.SetColumn(_playhead, 1); Grid.SetRowSpan(_playhead, 3);
            Content = root;
            Focusable = true;
            _ruler.SizeChanged += (_, _) => { Place(); Redraw(); };
        }

        /// <summary>A lane was picked: its node, for Modular to select, and its parameter.</summary>
        public event Action<string, AutomationAddress>? LanePicked;

        internal Button AddButton { get; }
        internal IReadOnlyList<TrackVM> Shown => _shown;
        internal Control Plot => _plot;
        internal AutomationAddress? Picked => _picked?.AutoAddress is { } a ? LaneKey(a) : null;
        internal double Snap(double beat) => _axis.Snap(beat);
        internal TrackVM? PasteRow => HadKeys && _picked is { } row && _shown.Contains(row) ? row : null;
        internal bool HasKeys => IsKeyboardFocusWithin && IsEffectivelyVisible;

        /// <summary>It has the keyboard, or had it until a menu or the command palette opened.</summary>
        internal bool HadKeys => HasKeys || IsEffectivelyVisible && _lastFocused?.TryGetTarget(out var c) == true && (ReferenceEquals(c, this) || this.IsVisualAncestorOf(c));

        private static WeakReference<Control>? _lastFocused;

        static ModularTimeline() => GotFocusEvent.AddClassHandler<Control>((c, e) =>
        {
            if (ReferenceEquals(c, e.Source) && c is not (MenuItem or MenuBase) && c.FindAncestorOfType<CommandPaletteView>(includeSelf: true) is null)
                _lastFocused = new(c);
        });

        private static ToggleButton FilterCell(string text, bool on) => new()
        {
            Content = text, IsChecked = on, Classes = { "seg" }, FontSize = 10, Height = 16, Padding = new Thickness(8, 0), VerticalContentAlignment = VerticalAlignment.Center,
        };

        private static Border HeaderCell(Control child) => new()
        {
            Background = NotaPalette.SurfaceCard, BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 0, 1, 1), Child = child,
        };

        // ---- what it shows ---------------------------------------------------

        public void ShowTrack(int trackId)
        {
            if (trackId == _trackId) { Reload(); return; }
            CancelGesture();
            _trackId = trackId;
            if (_o._autoSelTrack is { OwnLane: true }) _o.ClearAutoSelection();
            _rows.Clear(); _empty.Clear(); _deviceOf.Clear();
            _picked = null;
            Reload();
        }

        /// <summary>The node selected in the graph, which the Node filter follows.</summary>
        public void SetNode(string? id)
        {
            if (_nodeId == id) return;
            _nodeId = id;
            if (_picked is { } p && NodeOf(p.AutoAddress) != id) _picked = null;
            Arrange();
        }

        public void FilterByNode(bool on)
        {
            (_all.IsChecked, _node.IsChecked, _nodeOnly) = (!on, on, on);
            Arrange();
        }

        /// <summary>Brings the lane of <paramref name="address"/> up, adding it when the track has none.</summary>
        public void Show(AutomationAddress address)
        {
            var key = LaneKey(address);
            if (key.TrackId != _trackId) return;
            if (_rows.Find(r => LaneKey(r.AutoAddress) == key) is not { } row)
            {
                _rows.Add(row = NewRow(address, a => Show(a)));
                _empty.Add(row);
            }
            Pick(row);
            Reload();
            Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (_headerOf.TryGetValue(row, out var h)) h.BringIntoView(); }, Avalonia.Threading.DispatcherPriority.Background);
        }

        private TrackVM NewRow(AutomationAddress a, Action<AutomationAddress> picked)
        {
            var row = new TrackVM
            {
                Id = _trackId, AutoTarget = a.Target, AutoDeviceIndex = a.DeviceIndex, AutoParamIndex = a.ParamIndex, AutoParamId = a.ParamId,
                AutoChain = a.Chain, AutoSlot = a.Slot, AutoLane = -1, Picked = picked,
            };
            Describe(row);
            if ((_trackId == _o._engine?.MasterTrackId ? _o._engine.MasterTrack : _o._engine?.Tracks.FindById(_trackId)) is { } track)
                _deviceOf[row] = DeviceId(track, a);
            return row;
        }

        private void Describe(TrackVM row)
        {
            if (_o._engine is not { } engine) return;
            if (_trackId == engine.MasterTrackId) { (row.Volume, row.Pan) = (engine.Mixer.MasterVolume, engine.Mixer.MasterPan); return; }
            if (engine.Tracks.FindById(_trackId) is not { } track || !track.TryGetSnapshot(out var ti)) return;
            (row.Volume, row.Pan, row.IsInstrument, row.IsGroup, row.IsReturn) =
                (ti.Volume, ti.Pan, ti.Kind == TrackKind.Instrument, ti.Kind == TrackKind.Group, ti.Kind == TrackKind.Return);
        }

        /// <summary>Reads the track's lanes again. Rows keep their place and identity, so what is
        /// picked, selected or dragged stays; a live gesture puts it off.</summary>
        public void Reload()
        {
            if (!IsVisible) return;
            if (_plot.IsGesturing) { _stale = true; return; }
            _stale = false;
            if (_o._engine is not { } engine || (_trackId == engine.MasterTrackId ? engine.MasterTrack : engine.Tracks.FindById(_trackId)) is not { } track)
            {
                _rows.Clear(); _trackClips = [];
                Arrange();
                return;
            }

            bool master = _trackId == engine.MasterTrackId;
            _trackName.Text = master ? Loc.T("common.master") : track.TryGetSnapshot(out var ti) ? TrackNames.Of(engine.Tracks, ti) : track.Name;
            _color = master ? -1 : EffectiveColorIndex(engine.Tracks, _trackId);
            _trackCell.BorderBrush = master ? NotaPalette.TextTertiary : TrackBrush(_color);
            _trackClips = _o.ClipsAsShown.GetValueOrDefault(_trackId) ?? [];

            SyncRows(engine.Mixer, track, master);
            foreach (var row in _rows)
            {
                Describe(row);
                _o.LoadAutoPoints(row);
            }
            if (_picked is not null && !_rows.Contains(_picked)) _picked = null;
            Arrange();
        }

        // One row per lane with points, and per empty lane still on show.
        private void SyncRows(Mixer mixer, Nota.Engine.Track track, bool master)
        {
            FollowDevices(track);
            var live = new Dictionary<AutomationAddress, AutomationAddress>();
            foreach (var l in LaneSnapshot.Read(track.Automation))
                if (l.Info.PointCount > 0)
                {
                    AutomationAddress a = new(_trackId, l.Info.Target, l.Info.DeviceIndex, l.Info.ParameterIndex, l.ParamId ?? "", l.Chain, l.Slot);
                    live.TryAdd(LaneKey(a), a);
                }
            if (master && mixer.HasMasterVolumeAutomation)
                live.TryAdd(new(_trackId, AutomationTarget.Volume, -1, -1, ""), new(_trackId, AutomationTarget.Volume, -1, -1, ""));
            _empty.RemoveWhere(r => !_rows.Contains(r) || live.ContainsKey(LaneKey(r.AutoAddress)) || r.AutoTarget == AutomationTarget.ModulatorParameter
                && !ModulatorFields.TryGet(track.Modulation.GetKindById(r.AutoDeviceIndex), r.AutoParamIndex, out _));
            _rows.RemoveAll(r => !live.ContainsKey(LaneKey(r.AutoAddress)) && !_empty.Contains(r));
            foreach (var (key, address) in live)
                if (!_rows.Exists(r => LaneKey(r.AutoAddress) == key)) _rows.Add(NewRow(address, a => Show(a)));
        }

        // The rows the filter shows, their headers, and the line that stands in for none.
        private void Arrange()
        {
            _shown = _nodeOnly ? _rows.FindAll(r => NodeOf(r.AutoAddress) == _nodeId) : [.. _rows];
            if (_o._autoSelTrack is { OwnLane: true } sel && !_shown.Contains(sel)) _o.ClearAutoSelection();   // the keys act on what is on show
            foreach (var gone in _headerOf.Keys.Except(_rows).ToList()) _headerOf.Remove(gone);
            _headers.Children.Clear();
            foreach (var row in _shown)
            {
                if (!_headerOf.TryGetValue(row, out var header)) _headerOf[row] = header = new LaneHeader(this, row);
                header.Sync();
                _headers.Children.Add(header);
            }
            _plot.Height = _shown.Count * LaneH;
            _scroller.IsVisible = _shown.Count > 0;
            _none.IsVisible = _shown.Count == 0;
            _none.Text = _rows.Count > 0 ? Loc.T("modular.timeline.none_on_node") : Loc.T("modular.timeline.none");
            Place();
            Redraw();
        }

        private void Pick(TrackVM row)
        {
            _picked = row;
            if (!ReferenceEquals(_o._autoSelTrack, row)) _o.ClearAutoSelection();   // the keys act on the picked lane
            var address = LaneKey(row.AutoAddress);
            if (_nodeOnly && NodeOf(address) != _nodeId) FilterByNode(false);
            _nodeId = NodeOf(address);
            LanePicked?.Invoke(_nodeId, address);
            foreach (var h in _headerOf.Values) h.Sync();
            _plot.InvalidateVisual();
        }

        private void Delete(TrackVM row)
        {
            var key = LaneKey(row.AutoAddress);
            _empty.Remove(row);
            if (row.AutoPoints.Count > 0) _o.AutomationMenu?.Delete(key);
            Reload();
        }

        /// <summary>The same lane can be on screen twice, in the Arrangement and here: an edit in one
        /// is read back by the other.</summary>
        public void LaneEdited(TrackVM edited)
        {
            if (!edited.OwnLane) { if (edited.Id == _trackId) Reload(); return; }
            if (edited.AutoPoints.Count == 0) _empty.Add(edited);   // stays on show until it is put away
            if (_o.AutomationRow(edited.Id) is not { } row || !_o.AutoShown.Shows(row.Id) || LaneKey(row.AutoAddress) != LaneKey(edited.AutoAddress)) return;
            _o.LoadAutoPoints(row);
            _o._lanes.InvalidateVisual();
            _o._footerLanes.InvalidateVisual();
        }

        // Lanes follow their device wherever the chain was edited, and after an undo. One whose device
        // is gone leaves, so that its place in the chain never stands for another device.
        private void FollowDevices(Nota.Engine.Track track)
        {
            foreach (var row in _rows.ToList())
            {
                ulong id = _deviceOf.GetValueOrDefault(row);
                var a = row.AutoAddress;
                if (id == 0 || DeviceId(track, a) == id) continue;
                if (a.Target == AutomationTarget.Send)   // its return moved to another bus, or is gone
                {
                    int bus = _o._engine!.Tracks.GetReturnIndex((int)id);
                    if (bus < 0) _rows.Remove(row); else row.AutoDeviceIndex = bus;
                    continue;
                }
                bool midiRack = a.IsNested && a.DeviceIndex <= -1000;
                int count = midiRack || !a.IsNested && a.Target == AutomationTarget.MidiEffectParameter ? track.Devices.MidiEffectCount : track.Devices.AudioEffectCount;
                int at = Enumerable.Range(0, count).Select(i => midiRack ? -1000 - i : i)
                    .FirstOrDefault(i => DeviceId(track, a with { DeviceIndex = i }) == id, int.MinValue);
                if (at == int.MinValue) _rows.Remove(row); else row.AutoDeviceIndex = at;
            }
            foreach (var gone in _deviceOf.Keys.Except(_rows).ToList()) _deviceOf.Remove(gone);
        }

        // The device an address names (a send: its return's track), or 0 when it names none.
        private ulong DeviceId(Nota.Engine.Track track, AutomationAddress a)
        {
            if (a.IsNested)
                return a.Slot <= -1000 ? track.GetRoutingObjectId(a.DeviceIndex, a.Chain, 2, -1000 - a.Slot)
                    : track.GetRoutingObjectId(a.DeviceIndex, a.Chain, a.Slot < 0 ? 0 : 1, a.Slot);
            return a.Target switch
            {
                AutomationTarget.MidiEffectParameter => track.GetRoutingObjectId(-1, -1, 2, a.DeviceIndex),
                AutomationTarget.DeviceParameter or AutomationTarget.PluginParameter => track.GetRoutingObjectId(-1, -1, a.DeviceIndex < 0 ? 0 : 1, a.DeviceIndex),
                AutomationTarget.Send => (ulong)Math.Max(0, SendControl.ReturnOnBus(_o._engine!.Tracks, a.DeviceIndex)),
                _ => 0,
            };
        }

        // ---- time ------------------------------------------------------------

        private double PlotWidth => _ruler.Bounds.Width;

        // It opens where the Arrangement is, then goes its own way.
        private void Place()
        {
            if (PlotWidth <= 0) return;
            if (!_placed) { _placed = true; _axis.Viewport.Show(_o._viewport.PixelsPerBeat, _o._viewport.ScrollBeats); }
            _axis.Viewport.Fit(_o._totalBeats, PlotWidth);
        }

        public void Redraw()
        {
            if (!IsEffectivelyVisible) return;
            _ruler.InvalidateVisual(); _clips.InvalidateVisual(); _plot.InvalidateVisual(); _playhead.InvalidateVisual();
        }

        private void Wheel(PointerWheelEventArgs e, double x, bool strip)
        {
            if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
                _axis.Viewport.ZoomAt(WheelInput.ZoomFactor(e.Delta.Y, 1.25), _axis.XToBeat(x));
            else
            {
                double? delta = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? e.Delta.X
                    : strip || (e.KeyModifiers & KeyModifiers.Shift) != 0 ? e.Delta.Y : null;
                if (delta is not { } d) return;   // vertical: the lanes scroll
                _axis.Viewport.ScrollBy(-WheelInput.Pixels(d) / _axis.Viewport.PixelsPerBeat);
                _held = true;
            }
            Place();
            Redraw();
            e.Handled = true;
        }

        /// <summary>The playhead moved. With Follow on, the view turns a page when it runs out of
        /// sight, until the user scrolls away; the next Play picks it up again.</summary>
        public void PlayheadMoved(bool playing)
        {
            if (!IsEffectivelyVisible) return;
            if (playing && !_wasPlaying) _held = false;
            _wasPlaying = playing;
            double x = _axis.BeatToX(_o._displayPlayheadBeats);
            if (playing && _o.FollowPlayhead && !_held && !_plot.IsGesturing && PlotWidth > 0 && (x < 0 || x > PlotWidth)
                && _axis.Viewport.ScrollTo(_axis.Viewport.ScrollFor(_o._displayPlayheadBeats, 24))) Redraw();
            _playhead.InvalidateVisual();
        }

        /// <summary>From the ~30 Hz tick: the headers' live values, and the level line of an empty lane.</summary>
        public void Tick()
        {
            if (!IsEffectivelyVisible) return;
            bool level = false;
            foreach (var row in _shown)
            {
                Describe(row);
                if (_headerOf.TryGetValue(row, out var h)) level |= h.SyncValue() && row.AutoPoints.Count == 0;
            }
            if (level) _plot.InvalidateVisual();
        }

        // What the parameter has now: its curve's value, or its own where the curve does not lead.
        private float ValueNow(TrackVM row)
            => row.AutoPoints.Count == 0 || AutomationMarkers.IsOverridden(row.AutoAddress) ? _o.AutoCurrent(row)
                : (float)AutomationRangeShift.ValueAt([.. row.AutoPoints.OrderBy(p => p.Beat).Select(p => new AutomationPoint(p.Beat, p.Value, p.Curve))], Math.Max(0, _o._playheadBeats));

        private string Where(double beat)
        {
            double perBar = _o._beatsPerBar;
            int bar = _o._meterGrid?.BarAtBeat(beat + 1e-6) ?? (int)Math.Floor((beat + 1e-6) / perBar);
            double inBar = beat - (_o._meterGrid?.BeatAtBar(bar) ?? bar * perBar);
            return $"{bar + 1}.{(int)Math.Floor(inBar + 1e-6) + 1}";
        }

        internal bool CancelGesture()
        {
            if (!_plot.Cancel()) return false;
            Reload();
            return true;
        }

        private static string Number(double v, double span)
            => span >= 100 ? NotaNum.Str(v, "0") : span >= 10 ? NotaNum.Str(v, "0.0") : NotaNum.Str(v, "0.00");

        private string Value(TrackVM row, float v)
        {
            if (row.AutoTarget == AutomationTarget.ModulatorParameter) return ModulatorText.Value(_o._cvLanes.KindOf(row), row.AutoParamIndex, v);
            var (min, max) = _o.AutoRange(row);
            if (_o.AutoSteps(row) is var n and >= 2 && _o.AutoStepText(row, (int)Math.Round((v - min) / (max - min) * (n - 1))) is { Length: > 0 } level) return level;
            if (row.AutoChain >= 0) return Number(v, max - min);
            return row.AutoTarget switch
            {
                AutomationTarget.Volume => NotaNum.GainDb(v) + "\u2009dB",
                AutomationTarget.Pan => NotaNum.Pan(v),
                AutomationTarget.Tempo => NotaNum.Bpm(v),
                AutomationTarget.PluginParameter => NotaNum.Pct(v),
                AutomationTarget.MidiController => NotaNum.Str(v * 127, "0"),
                _ => Number(v, max - min),
            };
        }

        private (string Parameter, string Owner) Names(TrackVM row)
        {
            if (_o.AutomationDevices(row) is not { } devices || _o._engine?.Tracks.FindById(row.Id) is not { } track) return (row.AutoLabel, "");
            string owner = _trackName.Text ?? "";
            if (row.AutoChain >= 0)
            {
                string label = NestedLaneLabel(track, new(row.AutoTarget, row.AutoDeviceIndex, row.AutoParamIndex, 0), row.AutoChain, row.AutoSlot);
                int cut = label.LastIndexOf(" · ", StringComparison.Ordinal);
                return cut < 0 ? (label, "") : (label[(cut + 3)..], label[..cut]);
            }
            int d = row.AutoDeviceIndex, p = row.AutoParamIndex;
            return row.AutoTarget switch
            {
                AutomationTarget.Volume => (Loc.T("common.volume"), owner),
                AutomationTarget.Pan => (Loc.T("common.pan"), owner),
                AutomationTarget.Tempo => (Loc.T("tempo.target"), owner),
                AutomationTarget.MidiController => (MidiController.Label(p), owner),
                AutomationTarget.ModulatorParameter => (ModulatorText.Field(_o._cvLanes.KindOf(row), p), ModulatorText.Node(_o._cvLanes.KindOf(row), d)),
                AutomationTarget.MidiEffectParameter => (devices.GetMidiEffectParameterName(d, p), devices.GetMidiEffectName(d)),
                AutomationTarget.PluginParameter => (PluginParamNameById(devices, d, row.AutoParamId), devices.GetAudioEffectName(d)),
                _ => (devices.GetAudioEffectParameterName(d, p), devices.GetAudioEffectName(d)),
            };
        }

        // ---- a lane's header -------------------------------------------------

        private sealed class LaneHeader : Border
        {
            private readonly ModularTimeline _t;
            private readonly TrackVM _row;
            private readonly TextBlock _name = new() { FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 104 };
            private readonly TextBlock _owner = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(12, 27, 70, 0), VerticalAlignment = VerticalAlignment.Top };
            private readonly TextBlock _value = new() { FontFamily = NotaFonts.ValuesFamily, FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 9, 10, 0) };
            private readonly Button _trash = new() { Classes = { "ghost" }, Content = new Glyph(GlyphKind.Trash, 12), Width = 20, Height = 18, Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 6, 5), IsVisible = false };
            private readonly Button _back = new() { Classes = { "chip", "lit" }, Content = Loc.T("modular.timeline.reenable"), FontSize = NotaType.Caption, Height = 18, MinHeight = 0, Padding = new Thickness(6, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 6, 5), IsVisible = false };

            public LaneHeader(ModularTimeline t, TrackVM row)
            {
                (_t, _row) = (t, row);
                (Height, BorderBrush, BorderThickness) = (LaneH, NotaPalette.Seam, new Thickness(0, 0, 1, 1));
                var target = new Button
                {
                    Classes = { "ghost" }, Padding = new Thickness(4, 0), Height = 18, MinHeight = 0, Margin = new Thickness(8, 6, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                    Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _name, new Glyph(GlyphKind.CaretDown, 8) { VerticalAlignment = VerticalAlignment.Center } } },
                };
                ToolTip.SetTip(target, Loc.T("modular.timeline.pick"));
                ToolTip.SetTip(_trash, Loc.T("automation.menu.delete"));
                target.Click += (_, _) => { _t.Pick(_row); _t._o.ShowAutoTargetMenu(target, _row); };
                _trash.Click += (_, _) => _t.Delete(_row);
                _back.Click += (_, _) => _t._o.AutomationMenu?.Reenable(_row.AutoAddress);
                Child = new Grid { Children = { target, _owner, _value, _trash, _back } };
                PointerPressed += (_, e) =>
                {
                    _t.Focus();
                    _t.Pick(_row);
                    if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed) _t._o.ShowAutoTargetMenu(this, _row);
                    e.Handled = true;
                };
                PointerEntered += (_, _) => Keys();
                PointerExited += (_, _) => Keys();
            }

            private bool Overridden => _row.AutoPoints.Count > 0 && AutomationMarkers.IsOverridden(_row.AutoAddress);

            private void Keys() => (_back.IsVisible, _trash.IsVisible) = (Overridden, !Overridden && IsPointerOver);

            public void Sync()
            {
                (_name.Text, _owner.Text) = _t.Names(_row);
                _row.AutoLabel = _name.Text;
                ToolTip.SetTip(_name, _name.Text);
                Background = ReferenceEquals(_t._picked, _row) ? NotaPalette.TrackHeaderSelected : NotaPalette.SurfaceCard;
                Keys();
                SyncValue();
            }

            /// <summary>True when the value it shows changed.</summary>
            public bool SyncValue()
            {
                if (_back.IsVisible != Overridden) Keys();
                string text = _t.Value(_row, _t.ValueNow(_row));
                if (_value.Text == text) return false;
                _value.Text = text;
                return true;
            }
        }

        // ---- the lanes ---------------------------------------------------------

        private sealed class LanePlot : Control, IAutoRows
        {
            private readonly ModularTimeline _t;
            private readonly AutoEditor _auto;
            private static readonly IPen RowPen = new Pen(NotaPalette.Seam, 1);

            public LanePlot(ModularTimeline t) { _t = t; ClipToBounds = true; VerticalAlignment = VerticalAlignment.Top; _auto = new AutoEditor(t._o, this, t._axis); }

            Control IAutoRows.Owner => this;
            int IAutoRows.RowAtY(double y) => y >= 0 && (int)(y / LaneH) is var i && i < _t._shown.Count ? i : -1;
            TrackVM IAutoRows.TrackAt(int i) => _t._shown[i];
            int IAutoRows.IndexOf(TrackVM t) => _t._shown.IndexOf(t);
            double IAutoRows.Top(int i) => i * LaneH;
            double IAutoRows.Height(int i) => LaneH;
            bool IAutoRows.Editable(int i) => true;
            (int lo, int hi) IAutoRows.VisibleRange => (0, _t._shown.Count - 1);

            public bool IsGesturing => _auto.IsActive;
            public bool Cancel() => _auto.IsActive && _auto.Cancel();

            protected override void OnPointerWheelChanged(PointerWheelEventArgs e) => _t.Wheel(e, e.GetPosition(this).X, strip: false);

            protected override void OnPointerPressed(PointerPressedEventArgs e)
            {
                _t.Focus();
                int i = ((IAutoRows)this).RowAtY(e.GetPosition(this).Y);
                if (i < 0) return;
                var row = _t._shown[i];
                if (!ReferenceEquals(_t._picked, row)) _t.Pick(row);
                _auto.AutoPointerPressed(e);
                e.Handled = true;
            }

            protected override void OnPointerMoved(PointerEventArgs e) => _auto.AutoPointerMoved(e);

            protected override void OnPointerReleased(PointerReleasedEventArgs e)
            {
                _auto.AutoPointerReleased(e);
                _t._o.ThawTempoAxis();   // a Tempo drag held the axis still
                if (_t._stale) _t.Reload();
                InvalidateVisual();
            }

            protected override void OnPointerExited(PointerEventArgs e) { _auto.ClearHover(); base.OnPointerExited(e); }

            protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
            {
                base.OnPointerCaptureLost(e);
                if (_t._stale && !IsGesturing) _t.Reload();
            }

            public override void Render(DrawingContext ctx)
            {
                double w = Bounds.Width, h = Bounds.Height;
                ctx.FillRectangle(NotaPalette.BgSunken, new Rect(0, 0, w, h));
                for (int i = 0; i < _t._shown.Count; i++)
                    if (ReferenceEquals(_t._shown[i], _t._picked)) ctx.FillRectangle(NotaPalette.LaneSelected, new Rect(0, i * LaneH, w, LaneH));
                _t._axis.DrawGrid(ctx, w, h);
                _t.DrawLoop(ctx, w, h);
                for (int i = 1; i <= _t._shown.Count; i++) ctx.DrawLine(RowPen, new Point(0, i * LaneH - 0.5), new Point(w, i * LaneH - 0.5));
                _auto.DrawAutomation(ctx, w);
                for (int i = 0; i < _t._shown.Count; i++)
                    if (_auto.ActivePoint(_t._shown[i]) is { } p) DrawTip(ctx, _t._shown[i], i, p, w);
            }

            // The point under the pointer says its value and its place.
            private void DrawTip(DrawingContext ctx, TrackVM row, int i, AutoPt p, double w)
            {
                var ft = new NotaFormattedText($"{_t.Value(row, p.Value)} · {_t.Where(p.Beat)}", System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, NotaFonts.SansMedium, 10, NotaPalette.TextPrimary);
                var at = _auto.PointOf(row, i, p);
                double bw = ft.Width + 14, bh = ft.Height + 6, x = at.X + 12 + bw > w ? at.X - 12 - bw : at.X + 12;
                var box = new Rect(x, Math.Clamp(at.Y - bh - 4, i * LaneH + 2, (i + 1) * LaneH - bh - 2), bw, bh);
                ctx.DrawRectangle(NotaPalette.SurfaceRaised, RowPen, box, NotaRadius.CellValue, NotaRadius.CellValue);
                ctx.DrawText(ft, new Point(box.X + 7, box.Y + 3));
            }
        }

        private void DrawLoop(DrawingContext ctx, double w, double h)
        {
            if (!_o._loopActive || _o._loopE <= _o._loopS) return;
            double x0 = Math.Max(0, _axis.BeatToX(_o._loopS)), x1 = Math.Min(w, _axis.BeatToX(_o._loopE));
            if (x1 > x0) ctx.FillRectangle(LoopBand, new Rect(x0, 0, x1 - x0, h));
        }

        // ---- ruler, clips, playhead ----------------------------------------------

        private sealed class Ruler : Control
        {
            private readonly ModularTimeline _t;
            public Ruler(ModularTimeline t) { _t = t; ClipToBounds = true; Cursor = new Cursor(StandardCursorType.Hand); }

            protected override void OnPointerWheelChanged(PointerWheelEventArgs e) => _t.Wheel(e, e.GetPosition(this).X, strip: true);

            protected override void OnPointerPressed(PointerPressedEventArgs e)
            {
                if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
                _t.Focus();
                e.Pointer.Capture(this);
                Seek(e);
            }
            protected override void OnPointerMoved(PointerEventArgs e) { if (ReferenceEquals(e.Pointer.Captured, this)) Seek(e); }
            protected override void OnPointerReleased(PointerReleasedEventArgs e) => e.Pointer.Capture(null);

            private void Seek(PointerEventArgs e)
            {
                _t._o.SeekTo(Math.Max(0, _t._axis.XToBeat(Math.Clamp(e.GetPosition(this).X, 0, Bounds.Width))), _t._axis.Snap);
                e.Handled = true;
            }

            public override void Render(DrawingContext ctx)
            {
                double w = Bounds.Width, h = Bounds.Height;
                var (o, axis) = (_t._o, _t._axis);
                ctx.FillRectangle(ChromeBg, new Rect(0, 0, w, h));
                _t.DrawLoop(ctx, w, h);
                double perBar = o.TempoAxis ? o.TempoBarLength : o._beatsPerBar;
                double BarBeat(int bar) => o._meterGrid?.BeatAtBar(bar) ?? bar * perBar;
                double from = axis.XToBeat(0);
                int first = o._meterGrid?.BarAtBeat(from) ?? (int)Math.Floor(from / perBar);
                double barPx = axis.BeatToX(BarBeat(first + 1)) - axis.BeatToX(BarBeat(first));
                int every = 1;
                while (barPx * every < 40 && every < 1024) every *= 2;
                bool time = RulerDisplay.ShowTime && o._engine is not null;
                for (int bar = first; ; bar++)
                {
                    double beat = BarBeat(bar), x = axis.BeatToX(beat);
                    if (x > w) break;
                    bool named = bar % every == 0;
                    if (!named && barPx < 6) continue;
                    if (x >= 0) ctx.DrawLine(BarPen, new Point(x, h - (named ? 9 : 5)), new Point(x, h));
                    if (!named) continue;
                    string text = time ? RulerLabels.Time(o._engine!.Transport.BeatToSeconds(beat), 1, NotaNum.Culture) : (bar + 1).ToString(NotaNum.Culture);
                    var ft = new NotaFormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, NotaFonts.Measure, NotaType.Axis, RulerText);
                    ctx.DrawText(ft, new Point(x + 3, 3));
                }
                ctx.DrawLine(BarPen, new Point(0, h - 0.5), new Point(w, h - 0.5));
            }
        }

        private sealed class ClipStrip : Control
        {
            private readonly ModularTimeline _t;
            public ClipStrip(ModularTimeline t) { _t = t; ClipToBounds = true; }

            protected override void OnPointerWheelChanged(PointerWheelEventArgs e) => _t.Wheel(e, e.GetPosition(this).X, strip: false);

            public override void Render(DrawingContext ctx)
            {
                double w = Bounds.Width, h = Bounds.Height;
                ctx.FillRectangle(NotaPalette.BgSunken, new Rect(0, 0, w, h));
                _t._axis.DrawGrid(ctx, w, h);
                _t.DrawLoop(ctx, w, h);
                var (_, edge, tint, content) = ClipColors(Math.Max(0, _t._color));
                foreach (var c in _t._trackClips)
                {
                    double x0 = _t._axis.BeatToX(c.StartBeat), x1 = _t._axis.BeatToX(c.StartBeat + c.LengthBeats);
                    if (x1 < 0 || x0 > w || c.LengthBeats <= 0) continue;
                    var box = new Rect(x0 + 0.5, 2, Math.Max(2, x1 - x0 - 1), h - 5);
                    ctx.DrawRectangle(tint, edge, box, NotaRadius.FieldValue, NotaRadius.FieldValue);
                    using (ctx.PushClip(box.Deflate(1)))
                    {
                        Draw(ctx, c, new Rect(box.X, 15, box.Width, h - 20), content, w);
                        if (box.Width < 24) continue;
                        var ft = new NotaFormattedText(c.DisplayName(_t._trackName.Text ?? ""), System.Globalization.CultureInfo.InvariantCulture,
                            FlowDirection.LeftToRight, NotaFonts.SansMedium, NotaType.ClipName, NotaPalette.TextPrimary);
                        ctx.DrawText(ft, new Point(Math.Max(0, box.X) + 6, 3));
                    }
                }
                ctx.DrawLine(BeatPen, new Point(0, h - 0.5), new Point(w, h - 0.5));
            }

            // Its notes or its wave, one pass over the clip: enough to find your place by.
            private void Draw(DrawingContext ctx, ClipVM c, Rect r, IBrush ink, double w)
            {
                double period = c.ArrangementLoop is { } loop && loop.End > loop.Begin ? loop.End - loop.Begin : 0;
                if (c.Notes is { Length: > 0 } notes)
                {
                    int lo = notes.Min(n => n.Pitch), hi = notes.Max(n => n.Pitch);
                    double step = Math.Min(3, r.Height / (hi - lo + 1));
                    double origin = period > 0 ? c.ArrangementLoop!.Value.Begin - c.ArrangementLoop.Value.Offset : 0;
                    double from = Math.Max(0, _t._axis.XToBeat(0) - c.StartBeat), to = Math.Min(c.LengthBeats, _t._axis.XToBeat(w) - c.StartBeat);
                    foreach (var n in notes)
                    {
                        double at = n.StartBeat - origin;
                        if (period > 0) at += Math.Max(0, Math.Floor((from - at - n.LengthBeats) / period)) * period;
                        for (; at < to; at += period)
                        {
                            if (at >= 0)
                            {
                                double x = _t._axis.BeatToX(c.StartBeat + at), end = _t._axis.BeatToX(c.StartBeat + Math.Min(c.LengthBeats, at + n.LengthBeats));
                                ctx.FillRectangle(ink, new Rect(x, r.Bottom - (n.Pitch - lo + 1) * step, Math.Max(1.5, end - x), Math.Max(1, step - 0.5)));
                            }
                            if (period <= 0) break;
                        }
                    }
                    return;
                }
                if (c.Peaks is not { } peaks || c.PeakCount <= 0) return;
                double mid = r.Center.Y, half = r.Height / 2;
                for (double x = Math.Max(0, Math.Floor(r.X)); x < Math.Min(w, r.Right); x++)
                {
                    int a = Math.Clamp((int)((x - r.X) / r.Width * c.PeakCount), 0, c.PeakCount - 1), b = Math.Clamp((int)((x + 1 - r.X) / r.Width * c.PeakCount), a + 1, c.PeakCount);
                    float min = 0, max = 0;
                    for (int i = a; i < b; i++) { min = Math.Min(min, peaks[i * 2]); max = Math.Max(max, peaks[i * 2 + 1]); }
                    double top = mid - Math.Min(1, max * c.Gain) * half, bottom = mid - Math.Max(-1, min * c.Gain) * half;
                    ctx.FillRectangle(ink, new Rect(x, top, 1, Math.Max(1, bottom - top)));
                }
            }
        }

        // Over everything, so a moving playhead repaints one line.
        private sealed class PlayheadLine : Control
        {
            private readonly ModularTimeline _t;
            public PlayheadLine(ModularTimeline t) { _t = t; IsHitTestVisible = false; ClipToBounds = true; }

            public override void Render(DrawingContext ctx)
            {
                double w = Bounds.Width, h = Bounds.Height;
                _t._o.EditCursor.DrawLine(ctx, _t._axis.BeatToX, w, h);
                double x = _t._axis.BeatToX(_t._o._displayPlayheadBeats);
                if (x >= 0 && x <= w) ctx.DrawLine(PlayheadPen, new Point(x, 0), new Point(x, h));
            }
        }
    }
}
