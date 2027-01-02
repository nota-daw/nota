// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The nodes of LFO, Random and Steps (specs/170): a graph, the rows all three share, each one's own rows,
// the menus of units, Retrigger and warps, and Replace in every modulator's header.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

public sealed partial class ModularView
{
    /// <summary>The nodes of the cycle modulators, and Replace for every modulator.</summary>
    internal sealed class CycleNodes(ModularView view)
    {
        internal const double CycleGraphH = 64, CycleValueW = 42, LongLabelW = 92;
        internal readonly HashSet<string> _folded = new();   // like _expanded, for this session
        internal readonly Dictionary<ModulatorEndpoint, ModulatorShapeWindow> _shapeWindows = new();

        internal static bool Cycles(int kind) => (ModulatorKind)kind is ModulatorKind.Lfo or ModulatorKind.Random or ModulatorKind.Steps;

        // ---- one row ----------------------------------------------------------------

        /// <summary>A modulator's value as a row: its places on the bar, its text, and the field cables drive.</summary>
        internal sealed record ModRow(string Name, int Field, Func<double> Get, Action<double> Set, Func<double, string> Text)
        {
            /// <summary>Where a share of the modulated range sits on the bar.</summary>
            public Func<double, double>? Place { get; init; }
            public double? Default { get; init; }
            public Control? Label { get; init; }
            public double LabelWidth { get; init; } = 62;
            public bool Bipolar { get; init; }
            /// <summary>False for a value cables cannot drive.</summary>
            public bool Target { get; init; } = true;
            /// <summary>The fields an edit writes, when it is not just <see cref="Field"/>.</summary>
            public int[]? Writes { get; init; }
            public Action<ItemCollection>? Menu { get; init; }
        }

        internal Control ModulatorRow(int modId, ModRow r)
        {
            if (view.CurrentTrack is not { } track) return new Border();
            int t = track.Id;
            var target = new TargetRef(ModulatorTarget, modId, r.Field, view.LocalCvEndpoint(t, ModulatorTarget, modId));
            bool modulated = r.Target && view._targets.TargetState(t, target) is not null;
            int[] writes = r.Writes ?? [r.Field];
            bool lane = writes.Length == 1 && ModulatorFields.TryGet(track.Modulation.GetKindById(modId), writes[0], out _);
            var (set, begin, end) = lane ? LaneWriter(modId, writes[0], r.Set) : Undoable(FieldGesture(t, modId, writes), r.Set);
            var row = view.ParamRow(r.Name, r.Get(), r.Default, r.Text, set, begin, end, r.Get, out var bar,
                labelInk: modulated ? Text2 : null, modulated: modulated, labelControl: r.Label, labelWidth: r.LabelWidth, valueWidth: CycleValueW,
                context: r.Target ? c => view.ShowModulateMenu(c, ModulatorTarget, modId, r.Field, r.Name, more: r.Menu) : null);
            bar.Bipolar = r.Bipolar;
            if (lane) MidiLearn.Bind(bar, MidiTarget.ModulatorParam(t, modId, writes[0]), r.Name);
            if (!r.Target) return row;
            view._targets._rowTargets[row] = target;
            view._targets.FollowCables(bar, t, target, r.Place);
            return row;
        }

        private static (Action<double> Set, Action Begin, Action End) Undoable(MixGesture gesture, Action<double> set) =>
            (v => gesture.Change(v, set), gesture.Begin, gesture.End);

        // A field with an automation lane: a move by hand takes the lane over, and is its own undo step.
        private (Action<double> Set, Action Begin, Action End) LaneWriter(int modId, int field, Action<double> set)
        {
            bool open = false;
            void Begin() { open = true; view.Fields.Begin(modId, field); }
            void End() { view.Fields.End(modId, field); open = false; }
            return (v => { if (open) { set(v); return; } Begin(); set(v); End(); }, Begin, End);
        }

        internal MixGesture FieldGesture(int track, int modId, int[] fields) =>
            new(view._mixer, view._history, [.. fields.Select(f => MixGestureTarget.ModulatorParameter(track, modId, f))]);

        /// <summary>Writes fields as one undo step, then draws the node again.</summary>
        internal void SetFields(int modId, params (int Field, double Value)[] values)
        {
            if (view.CurrentTrack is not { } track) return;
            FieldGesture(track.Id, modId, [.. values.Select(v => v.Field)]).Change(() =>
            {
                foreach (var (field, value) in values) track.Modulation.SetFieldById(modId, field, (float)value);
            });
            view.QueueRebuild();
        }

        internal static string Percent(double v) => NotaNum.Pct(Math.Round(v * 100) / 100);

        internal static ModRow LinearRow(ModulatorCollection mods, int id, string name, int field, double min, double max, Func<double, string> text) =>
            new(name, field, () => (mods.ReadFieldById(id, field) - min) / (max - min),
                n => mods.SetFieldById(id, field, (float)(min + n * (max - min))), n => text(min + n * (max - min)));

        // ---- the clock of a modulator ------------------------------------------------

        internal double BeatsPerSecond => Math.Max(view._transport.Bpm, 1) / 60;

        /// <summary>Steps or cycles a second, as its own Rate says.</summary>
        internal double StepsPerSecond(ModulatorCollection mods, int id) => RateUnitOf(mods, id) == RateUnit.Note
            ? BeatsPerSecond / Math.Max(mods.ReadFieldById(id, ModulatorFields.RateSyncBeats), 1e-6)
            : Math.Max(mods.ReadFieldById(id, ModulatorFields.RateHz), 1e-6);

        /// <summary>What a full turn of Phase is, in seconds: a cycle, a step, or the whole pattern of Steps.</summary>
        internal double TurnSeconds(ModulatorCollection mods, int id) =>
            (mods.GetKindById(id) == ModulatorKind.Steps ? Math.Max(1, mods.ReadFieldById(id, ModulatorFields.StepCount)) : 1) / StepsPerSecond(mods, id);

        internal static RateUnit RateUnitOf(ModulatorCollection mods, int id) => (RateUnit)(int)mods.ReadFieldById(id, ModulatorFields.RateUnit);

        internal static string TimeText(TimeUnit unit, double seconds) => unit == TimeUnit.Milliseconds
            ? NotaNum.Unit(seconds * 1000, "0", "ms") : NotaNum.Unit(seconds, "0.00", "s");

        internal static string RateText(RateUnit unit, double rate) => unit switch
        {
            RateUnit.Note => CycleUnits.Nearest(rate).Label,
            RateUnit.Milliseconds => TimeText(TimeUnit.Milliseconds, 1 / rate),
            RateUnit.Seconds => TimeText(TimeUnit.Seconds, 1 / rate),
            RateUnit.Pitch => CycleUnits.PitchName(rate),
            _ => NotaNum.Unit(rate, "0.00", "Hz"),
        };

        internal static string ModulatorShareText(ModulatorCollection mods, int id, int field, double share)
        {
            var kind = mods.GetKindById(id);
            double Of(double min, double max) => min + share * (max - min);
            string Ms(double max, double min = 0.1) => NotaNum.Unit(Of(min, max), "0", "ms");
            if (field >= ModulatorFields.WarpAmount)
            {
                var warps = mods.ReadShape(id)?.Warps;
                int at = field - ModulatorFields.WarpAmount;
                return warps is not null && at < warps.Count && IsBipolar(warps[at].Kind) ? CableTargets.SignedPercent(Of(-1, 1)) : Percent(share);
            }
            switch (field)
            {
                case ModulatorFields.RateHz:
                    var unit = RateUnitOf(mods, id);
                    return RateText(unit, CycleUnits.RateAt(unit == RateUnit.Note, share));
                case ModulatorFields.Phase: return NotaNum.Str(share * 360, "0") + "°";
                case ModulatorFields.Min or ModulatorFields.Max: return Percent(Of(-1, 1));
                case ModulatorFields.Depth: return kind == ModulatorKind.Math ? NotaNum.Str(Of(0, 2), "0.00") : Percent(share);
                case 6: return Ms(kind == ModulatorKind.Adsr ? 2000 : 500);
                case 7: return Ms(kind == ModulatorKind.Adsr ? 4000 : 2000, 1);
                case 8: return Ms(2000, 1);
                case 12: return NotaNum.Str(Of(-1, 1), "0.00");
                case ModulatorFields.SlideAfter or ModulatorFields.SlideBefore:
                    return (TimeUnit)(int)mods.ReadFieldById(id, field + 1) switch
                    {
                        TimeUnit.Own => Percent(share),
                        TimeUnit.Note => CycleUnits.NearestTime(Of(0, CycleUnits.LongestSlideBeats), CycleUnits.LongestSlideBeats).Label,
                        var time => TimeText(time, Of(0, CycleUnits.LongestSlideMs) / 1000),
                    };
                default: return Percent(share);
            }
        }

        // ---- the node ---------------------------------------------------------------

        internal void BuildCycleView(GNode n, int modId, ModulatorKind kind)
        {
            if (view.CurrentTrack?.Modulation is not { } mods) return;
            bool folded = _folded.Contains(view.PosKey(n));
            var col = new StackPanel();
            var head = view.NodeHeader(n);
            col.Children.Add(head);
            col.Children.Add(PortsBlock(n));

            CycleGraph graph = kind == ModulatorKind.Steps ? new StepsGraph(mods, modId) : new WaveGraph(mods, modId);
            graph.Height = CycleGraphH;
            graph.Margin = new Thickness(10, 0, 10, 6);
            view._liveKnobs.Add(graph.Update);
            if (kind == ModulatorKind.Lfo)
            {
                ToolTip.SetTip(graph, Loc.T("modular.shape_tip"));
                graph.DoubleTapped += (_, e) => { e.Handled = true; OpenShapeWindow(n.ModEndpoint, graph); };
            }
            col.Children.Add(graph);

            var rows = new List<Control>();
            int wave = (int)mods.ReadFieldById(modId, ModulatorFields.Choice);
            if (!folded && kind == ModulatorKind.Lfo)
            {
                col.Children.Add(WaveRow(mods, modId));
                if (wave == 6) rows.Add(ModulatorRow(modId, LinearRow(mods, modId, Loc.T("modular.position"), ModulatorFields.WavePosition, 0, 1, Percent) with { Default = 0 }));
            }
            if (!folded && kind == ModulatorKind.Steps)
            {
                bool gate = (int)mods.ReadFieldById(modId, ModulatorFields.StepMode) == 1;
                col.Children.Add(CycleSegments([Loc.T("modular.hold"), Loc.T("common.gate"), Loc.T("modular.trigger")],
                    () => (int)mods.ReadFieldById(modId, ModulatorFields.StepMode), i => SetFields(modId, (ModulatorFields.StepMode, i))));
                rows.Add(ModulatorRow(modId, LinearRow(mods, modId, Loc.T("modular.steps"), ModulatorFields.StepCount, 1, ModulatorShape.MaxSteps,
                    v => NotaNum.Str(v, "0")) with { Target = false, Default = 15.0 / 31 }));
                var length = ModulatorRow(modId, LinearRow(mods, modId, Loc.T("modular.gate_length"), ModulatorFields.GateLength, 0, 1, Percent) with { Default = 0.5 });
                if (!gate) TurnOff(length);
                rows.Add(length);
            }
            rows.Add(RateRow(mods, modId));
            if (!folded)
            {
                rows.Add(PhaseRow(mods, modId));
                rows.Add(RetriggerRow(mods, modId));
                double min = kind == ModulatorKind.Steps ? 0.5 : 0;
                rows.Add(ModulatorRow(modId, LinearRow(mods, modId, Loc.T("common.min"), ModulatorFields.Min, -1, 1, Percent)
                    with { Default = min, Writes = [ModulatorFields.Min, ModulatorFields.Max] }));
                rows.Add(ModulatorRow(modId, LinearRow(mods, modId, Loc.T("modular.max"), ModulatorFields.Max, -1, 1, Percent)
                    with { Default = 1, Writes = [ModulatorFields.Max, ModulatorFields.Min] }));
            }
            rows.Add(ModulatorRow(modId, LinearRow(mods, modId, Loc.T("modular.amount"), ModulatorFields.Depth, 0, 1, Percent) with { Default = 1 }));
            if (!folded && kind == ModulatorKind.Random)
            {
                rows.Add(SlideRow(mods, modId, Loc.T("modular.slide_after"), ModulatorFields.SlideAfter));
                rows.Add(SlideRow(mods, modId, Loc.T("modular.slide_before"), ModulatorFields.SlideBefore));
            }
            if (!folded && kind == ModulatorKind.Lfo)
            {
                var warps = mods.ReadShape(modId)?.Warps ?? [];
                for (int i = 0; i < warps.Count; i++) rows.Add(WarpRow(mods, modId, warps, i));
                if (warps.Count < ModulatorShape.MaxWarps) rows.Add(AddWarpButton(kind => AddWarp(mods, modId, kind, view.QueueRebuild)));
            }
            col.Children.Add(Ruled(ParamList([.. rows])));
            view.WrapFrame(n, col, head);
        }

        // A wavetable is picked in the shape window and is none of these.
        private Control WaveRow(ModulatorCollection mods, int modId)
        {
            int Wave() => (int)mods.ReadFieldById(modId, ModulatorFields.Choice);
            int Shown() => Wave() is var wave and <= 5 ? wave : -1;
            var strip = (Segments)DeviceCardKit.Segments(WaveNames[..6], Shown, i => { view.Fields.Set(modId, i); view.QueueRebuild(); },
                out var sync, fill: true, padX: 2);
            view._liveKnobs.Add(() => { if (strip.SelectedIndex != Shown()) sync(); });
            MidiLearn.Bind(strip, MidiTarget.ModulatorParam(view._trackId, modId, ModulatorFields.Choice), Loc.T("modular.waveform"));
            return new Border { Padding = new Thickness(10, 0, 10, 6), Child = strip };
        }

        internal static Control CycleSegments(string[] names, Func<int> current, Action<int> pick) => new Border
        {
            Padding = new Thickness(10, 0, 10, 6), Child = DeviceCardKit.Segments(names, current, pick, out _, fill: true, padX: 2),
        };

        internal static void TurnOff(Control row)
        {
            row.IsEnabled = false;
            if (row is not Grid { Tag: SliderTrack bar } grid) return;
            bar.IsDim = true;
            foreach (var text in grid.Children.OfType<TextBlock>()) text.Foreground = Text4;
        }

        // ---- rows with a unit -------------------------------------------------------

        internal Control RateRow(ModulatorCollection mods, int id)
        {
            var unit = RateUnitOf(mods, id);
            bool synced = unit == RateUnit.Note;
            int field = synced ? ModulatorFields.RateSyncBeats : ModulatorFields.RateHz;
            string name = Loc.T("modular.rate");
            return ModulatorRow(id, new ModRow(name, ModulatorFields.RateHz, () => CycleUnits.RateShare(synced, mods.ReadFieldById(id, field)),
                n => mods.SetFieldById(id, field, (float)CycleUnits.Snap(unit, CycleUnits.RateAt(synced, n))),
                n => RateText(unit, CycleUnits.Snap(unit, CycleUnits.RateAt(synced, n))))
            {
                Writes = [field], Label = UnitLabel(name, RateUnitName(unit), chip => ShowRateUnits(chip, mods, id)),
                Default = CycleUnits.RateShare(synced, synced ? DefaultRateBeats(mods.GetKindById(id)) : 1),
            });
        }

        internal static double DefaultRateBeats(ModulatorKind kind) => kind == ModulatorKind.Steps ? 0.25 : kind == ModulatorKind.Random ? 0.5 : 1;

        internal static string RateUnitName(RateUnit unit) => unit switch
        {
            RateUnit.Note => Loc.T("modular.note"), RateUnit.Hz => "Hz", RateUnit.Milliseconds => "ms", RateUnit.Seconds => "s", _ => Loc.T("modular.pitch"),
        };

        internal void ShowRateUnits(Control anchor, ModulatorCollection mods, int id)
        {
            double hz = Math.Clamp(StepsPerSecond(mods, id), CycleUnits.SlowestHz, CycleUnits.FastestHz);
            double beats = BeatsPerSecond / Math.Max(StepsPerSecond(mods, id), 1e-6);
            var now = RateUnitOf(mods, id);
            PickUnit(anchor, Enum.GetValues<RateUnit>().Select(u => (u == RateUnit.Seconds ? Loc.T("modular.seconds") : RateUnitName(u),
                RateText(u, u == RateUnit.Note ? beats : hz))), (int)now, i =>
            {
                var unit = (RateUnit)i;
                SetFields(id, (ModulatorFields.RateUnit, i), unit == RateUnit.Note
                    ? (ModulatorFields.RateSyncBeats, CycleUnits.Nearest(beats).Beats) : (ModulatorFields.RateHz, CycleUnits.Snap(unit, hz)));
            });
        }

        internal Control PhaseRow(ModulatorCollection mods, int id)
        {
            var unit = (TimeUnit)(int)mods.ReadFieldById(id, ModulatorFields.PhaseUnit);
            int field = unit == TimeUnit.Own ? ModulatorFields.Phase : unit == TimeUnit.Note ? ModulatorFields.PhaseBeats : ModulatorFields.PhaseMs;
            // A turn can change with Rate or the tempo while the row is shown, so it is read each time.
            double Turn() => unit switch { TimeUnit.Own => 1, TimeUnit.Note => TurnSeconds(mods, id) * BeatsPerSecond, _ => TurnSeconds(mods, id) * 1000 };
            double Value(double n) => unit == TimeUnit.Note ? CycleUnits.NearestTime(n * Turn(), Turn()).Beats : n * Turn();
            string name = Loc.T("modular.phase");
            return ModulatorRow(id, new ModRow(name, ModulatorFields.Phase, () => Math.Clamp(mods.ReadFieldById(id, field) / Turn(), 0, 1),
                n =>
                {
                    double value = Value(n);
                    mods.SetFieldById(id, ModulatorFields.Phase, (float)Math.Clamp(value / Turn(), 0, 1)); // what its lane records
                    if (unit != TimeUnit.Own) mods.SetFieldById(id, field, (float)value);
                },
                n => unit switch
                {
                    TimeUnit.Own => NotaNum.Str(n * 360, "0") + "°",
                    TimeUnit.Note => CycleUnits.NearestTime(n * Turn(), Turn()).Label,
                    _ => TimeText(unit, n * Turn() / 1000),
                })
            {
                Default = 0,
                Label = UnitLabel(name, TimeUnitName(unit, "°"), chip =>
                {
                    double turn = Math.Clamp(mods.ReadFieldById(id, field) / Turn(), 0, 1), seconds = TurnSeconds(mods, id);
                    ShowTimeUnits(chip, Loc.T("modular.degrees"), NotaNum.Str(turn * 360, "0") + "°", turn * seconds, unit, picked => SetFields(id,
                        (ModulatorFields.PhaseUnit, (int)picked), picked switch
                        {
                            TimeUnit.Own => (ModulatorFields.Phase, turn),
                            TimeUnit.Note => (ModulatorFields.PhaseBeats, turn * seconds * BeatsPerSecond),
                            _ => (ModulatorFields.PhaseMs, turn * seconds * 1000),
                        }));
                }),
            });
        }

        // Slides are short most of the time, so a time sits on its bar by the cube root.
        internal Control SlideRow(ModulatorCollection mods, int id, string name, int field)
        {
            var unit = (TimeUnit)(int)mods.ReadFieldById(id, field + 1);
            double longest = unit switch { TimeUnit.Own => 1, TimeUnit.Note => CycleUnits.LongestSlideBeats, _ => CycleUnits.LongestSlideMs };
            double Value(double n) => unit switch
            {
                TimeUnit.Own => n, TimeUnit.Note => CycleUnits.NearestTime(n * n * n * longest, longest).Beats, _ => n * n * n * longest,
            };
            double Place(double share) => unit == TimeUnit.Own ? share : Math.Cbrt(share);
            return ModulatorRow(id, new ModRow(name, field, () => Place(mods.ReadFieldById(id, field) / longest), n => mods.SetFieldById(id, field, (float)Value(n)),
                n => unit switch
                {
                    TimeUnit.Own => Percent(n), TimeUnit.Note => CycleUnits.NearestTime(Value(n), longest).Label, _ => TimeText(unit, Value(n) / 1000),
                })
            {
                Place = Place, Default = 0, LabelWidth = LongLabelW,
                Label = UnitLabel(name, TimeUnitName(unit, "%"), chip =>
                {
                    double own = mods.ReadFieldById(id, field), perSecond = StepsPerSecond(mods, id);
                    double seconds = unit switch { TimeUnit.Own => own / perSecond, TimeUnit.Note => own / BeatsPerSecond, _ => own / 1000 };
                    double share = Math.Clamp(seconds * perSecond, 0, 1);
                    ShowTimeUnits(chip, Loc.T("modular.of_a_step"), Percent(share), seconds, unit, picked => SetFields(id, (field + 1, (int)picked), (field, picked switch
                    {
                        TimeUnit.Own => share,
                        TimeUnit.Note => CycleUnits.NearestTime(seconds * BeatsPerSecond, CycleUnits.LongestSlideBeats).Beats,
                        _ => Math.Min(seconds * 1000, CycleUnits.LongestSlideMs),
                    })));
                }),
            });
        }

        internal static string TimeUnitName(TimeUnit unit, string own) => unit switch
        {
            TimeUnit.Own => own, TimeUnit.Note => Loc.T("modular.note"), TimeUnit.Milliseconds => "ms", _ => "s",
        };

        internal void ShowTimeUnits(Control anchor, string ownName, string ownText, double seconds, TimeUnit now, Action<TimeUnit> pick) => PickUnit(anchor,
            [
                (ownName, ownText), (Loc.T("modular.note"), CycleUnits.NearestTime(seconds * BeatsPerSecond, CycleUnits.LongestBeats).Label),
                ("ms", TimeText(TimeUnit.Milliseconds, seconds)), (Loc.T("modular.seconds"), TimeText(TimeUnit.Seconds, seconds)),
            ], (int)now, i => pick((TimeUnit)i));

        internal static void PickUnit(Control anchor, IEnumerable<(string Name, string Value)> units, int now, Action<int> pick) =>
            ShowPicks(anchor, units, now, i => { if (i != now) pick(i); });

        /// <summary>A short menu of choices: the current one checked, each with a quiet word about it.</summary>
        internal static void ShowPicks(Control anchor, IEnumerable<(string Name, string Note)> picks, int now, Action<int> pick)
        {
            var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
            int i = 0;
            foreach (var (name, note) in picks)
            {
                int at = i++;
                var item = MenuKit.ValueItem(name, at == now ? GlyphKind.Check : null, note);
                item.Click += (_, _) => pick(at);
                flyout.Items.Add(item);
            }
            flyout.ShowAt(anchor);
        }

        internal static Control UnitLabel(string name, string unit, Action<Control> open)
        {
            var chip = PickChip(unit, 16, open);
            return new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 4,
                Children = { new TextBlock { Text = name, FontSize = NotaType.RowLabel, Foreground = Text3, VerticalAlignment = VerticalAlignment.Center }, chip },
            };
        }

        /// <summary>A word with a caret that opens a menu.</summary>
        internal static Border PickChip(string text, double height, Action<Control> open, bool plain = false, bool stretch = false)
        {
            var word = new TextBlock { Text = text, FontSize = 10, Foreground = plain ? Text3 : Text2, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var caret = new Glyph(GlyphKind.ChevronDown, 7) { Foreground = Text3, VerticalAlignment = VerticalAlignment.Center };
            var inside = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(caret, Dock.Right);
            caret.Margin = new Thickness(2, 0, 0, 0);
            inside.Children.Add(caret);
            inside.Children.Add(word);
            IBrush ground = plain ? Brushes.Transparent : NotaPalette.Well;
            var chip = new Border
            {
                Height = height, Padding = new Thickness(5, 0, 3, 0), CornerRadius = stretch ? NotaRadius.Cell : NotaRadius.Switch, Background = ground, Child = inside,
                Cursor = new Cursor(StandardCursorType.Hand), VerticalAlignment = VerticalAlignment.Center, Focusable = true,
                HorizontalAlignment = stretch ? HorizontalAlignment.Stretch : HorizontalAlignment.Left,
            };
            chip.PointerEntered += (_, _) => { chip.Background = NotaPalette.Well; word.Foreground = Text1; };
            chip.PointerExited += (_, _) => { chip.Background = ground; word.Foreground = plain ? Text3 : Text2; };
            chip.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(chip).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                open(chip);
            };
            chip.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) { e.Handled = true; open(chip); } };
            return chip;
        }

        internal Control RetriggerRow(ModulatorCollection mods, int id)
        {
            int now = (int)mods.ReadFieldById(id, ModulatorFields.Retrigger);
            (string Name, string Note)[] modes =
            [
                (Loc.T("common.off"), Loc.T("modular.retrigger_off")), (Loc.T("modular.note"), Loc.T("modular.retrigger_note")),
                (Loc.T("modular.note_random_phase"), Loc.T("modular.retrigger_random")), (Loc.T("modular.song"), Loc.T("modular.retrigger_song")),
            ];
            var pick = PickChip(modes[Math.Clamp(now, 0, 3)].Name, ParamRowH,
                chip => ShowPicks(chip, modes, now, i => { if (i != now) SetFields(id, (ModulatorFields.Retrigger, i)); }), stretch: true);
            var grid = new Grid { Height = ParamRowH, ColumnDefinitions = new ColumnDefinitions("62,*"), ColumnSpacing = 8 };
            grid.Children.Add(new TextBlock { Text = Loc.T("modular.retrigger"), FontSize = NotaType.RowLabel, Foreground = Text3, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(pick, 1);
            grid.Children.Add(pick);
            return grid;
        }

        // ---- warps ------------------------------------------------------------------

        internal static bool IsBipolar(ModulatorWarpKind kind) => kind is ModulatorWarpKind.Bend or ModulatorWarpKind.Skew;

        internal static string WarpKindName(ModulatorWarpKind kind) => kind switch
        {
            ModulatorWarpKind.Bend => Loc.T("modular.warp_bend"), ModulatorWarpKind.Skew => Loc.T("modular.warp_skew"),
            ModulatorWarpKind.Mirror => Loc.T("modular.warp_mirror"), ModulatorWarpKind.Fold => Loc.T("modular.warp_fold"),
            ModulatorWarpKind.Sync => Loc.T("modular.sync"), ModulatorWarpKind.Quantize => Loc.T("modular.warp_quantize"), _ => Loc.T("modular.smooth"),
        };

        internal static string WarpKindTip(ModulatorWarpKind kind) => kind switch
        {
            ModulatorWarpKind.Bend => Loc.T("modular.warp_tip_bend"), ModulatorWarpKind.Skew => Loc.T("modular.warp_tip_skew"),
            ModulatorWarpKind.Mirror => Loc.T("modular.warp_tip_mirror"), ModulatorWarpKind.Fold => Loc.T("modular.warp_tip_fold"),
            ModulatorWarpKind.Sync => Loc.T("modular.warp_tip_sync"), ModulatorWarpKind.Quantize => Loc.T("modular.warp_tip_quantize"), _ => Loc.T("modular.warp_tip_smooth"),
        };

        /// <summary>"Bend", and "Bend 2" for the second one.</summary>
        internal static string WarpName(IReadOnlyList<ModulatorWarp> warps, int at)
        {
            int nth = warps.Take(at + 1).Count(w => w.Kind == warps[at].Kind);
            return WarpKindName(warps[at].Kind) + (nth > 1 ? $" {nth}" : "");
        }

        internal Control WarpRow(ModulatorCollection mods, int id, IReadOnlyList<ModulatorWarp> warps, int at)
        {
            bool bipolar = IsBipolar(warps[at].Kind);
            return ModulatorRow(id, LinearRow(mods, id, WarpName(warps, at), ModulatorFields.WarpAmount + at, bipolar ? -1 : 0, 1, bipolar ? CableTargets.SignedPercent : Percent) with
            {
                Bipolar = bipolar, Default = bipolar ? 0.5 : 0,
                Menu = items =>
                {
                    items.Add(new Separator());
                    items.Add(MenuKit.Danger(Loc.T("modular.remove_warp"), GlyphKind.Trash, () => RemoveWarp(mods, id, at, view.QueueRebuild)));
                },
            });
        }

        internal static Control AddWarpButton(Action<ModulatorWarpKind> add)
        {
            var text = new TextBlock { Text = Loc.T("modular.add_warp"), FontSize = NotaType.RowLabel, Foreground = Text3, VerticalAlignment = VerticalAlignment.Center };
            var plus = new Glyph(GlyphKind.Plus, 8) { Foreground = Text3, VerticalAlignment = VerticalAlignment.Center };
            var button = new Border
            {
                Height = ParamRowH, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), HorizontalAlignment = HorizontalAlignment.Left,
                Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Children = { plus, text } },
            };
            button.PointerEntered += (_, _) => text.Foreground = plus.Foreground = Text1;
            button.PointerExited += (_, _) => text.Foreground = plus.Foreground = Text3;
            button.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(button).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                ShowWarpKinds(button, -1, add);
            };
            return button;
        }

        internal static void ShowWarpKinds(Control anchor, int now, Action<ModulatorWarpKind> pick) => ShowPicks(anchor,
            Enum.GetValues<ModulatorWarpKind>().Select(k => (WarpKindName(k), WarpKindTip(k))), now,
            i => pick((ModulatorWarpKind)i));

        // A new warp changes the sound at once, so that it can be heard and then set.
        internal static void AddWarp(ModulatorCollection mods, int id, ModulatorWarpKind kind, Action done)
        {
            if (mods.ReadShape(id) is not { } shape) return;
            float amount = kind is ModulatorWarpKind.Quantize or ModulatorWarpKind.Smooth ? 0.3f : 0.25f;
            mods.SetShape(id, shape with { Warps = [.. shape.Warps, new(kind, amount)] }, [.. Enumerable.Range(0, shape.Warps.Count), -1]);
            done();
        }

        internal static void RemoveWarp(ModulatorCollection mods, int id, int at, Action done)
        {
            if (mods.ReadShape(id) is not { } shape || at >= shape.Warps.Count) return;
            int[] kept = [.. Enumerable.Range(0, shape.Warps.Count).Where(i => i != at)];
            mods.SetShape(id, shape with { Warps = [.. kept.Select(i => shape.Warps[i])] }, kept);
            done();
        }

        // ---- header: fold, replace, the shape window -----------------------------------

        /// <summary>What a modulator's header has beside its bin.</summary>
        internal void AddHeaderActions(Panel actions, GNode n)
        {
            if (n.IsMathNode || n.IsScopeNode) actions.Children.Add(BadgeText(n.Badge));
            else actions.Children.Add(KindChip(n));
            if (n.ModKind == (int)ModulatorKind.Lfo)
            {
                var shape = HeaderGlyph(GlyphKind.PopOut, Text3, Loc.T("modular.open_shape"), () => { });
                shape.PointerReleased += (_, e) => { OpenShapeWindow(n.ModEndpoint, shape); e.Handled = true; };
                actions.Children.Add(shape);
            }
            if (Cycles(n.ModKind)) actions.Children.Add(FoldGlyph(n));
            if (n.IsScopeNode)
            {
                // Opens on release: opened on the press, the release raises the main window over it (macOS).
                var pop = HeaderGlyph(GlyphKind.PopOut, Text3, Loc.T("modular.open_in_a_window"), () => { });
                pop.PointerReleased += (_, e) => { view.OpenScopeWindow(n.ModEndpoint, pop); e.Handled = true; };
                actions.Children.Add(pop);
            }
        }

        internal Control FoldGlyph(GNode n)
        {
            bool folded = _folded.Contains(view.PosKey(n));
            return HeaderGlyph(folded ? GlyphKind.ChevronDown : GlyphKind.ChevronUp, Text3, folded ? Loc.T("modular.unfold") : Loc.T("modular.fold"), () =>
            {
                if (!_folded.Remove(view.PosKey(n))) _folded.Add(view.PosKey(n));
                view.Rebuild();
            });
        }

        internal Control KindChip(GNode n)
        {
            var chip = PickChip(ModKindLabel(n.ModKind).title, 18, c => ShowReplaceMenu(c, n.ModEndpoint), plain: true);
            ToolTip.SetTip(chip, Loc.T("modular.replace_tip"));
            return chip;
        }

        internal static string KindName(ModulatorKind kind) => kind switch
        {
            ModulatorKind.EnvelopeFollower => Loc.T("modular.envelope_follower"), ModulatorKind.MidiToCv => "MIDI → CV", _ => ModKindLabel((int)kind).title,
        };

        internal void ShowReplaceMenu(Control anchor, ModulatorEndpoint modulator)
        {
            if (view.TrackOf(modulator.TrackId)?.Modulation is not { } mods || mods.GetEndpoint(modulator.Id) != modulator) return;
            var now = mods.GetKindById(modulator.Id);
            var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
            IEnumerable<Control> Kinds(params ModulatorKind[] kinds) => kinds.Select(k =>
                (Control)MenuKit.Item(KindName(k), k == now ? GlyphKind.Check : null, () => ReplaceModulator(modulator, k)));
            ModulatorKind[] cycle = [ModulatorKind.Lfo, ModulatorKind.Random, ModulatorKind.Steps];
            ModulatorKind[] others = [ModulatorKind.EnvelopeFollower, ModulatorKind.MidiToCv, ModulatorKind.Adsr, ModulatorKind.Macro];
            bool keeps = cycle.Contains(now);
            static Control Needs(ModulatorKind kind, string why)
            {
                var item = MenuKit.ValueItem(KindName(kind), null, why);
                item.IsEnabled = false;
                return item;
            }
            MenuKit.AddGroups(flyout.Items,
                [CableTargets.MenuHeading(keeps ? Loc.T("modular.replace_keeping_cycle") : Loc.T("modular.replace_keeping_cables")), .. Kinds(keeps ? cycle : [.. others, .. cycle])],
                keeps ? [CableTargets.MenuHeading(Loc.T("modular.replace_keeping_cables")), .. Kinds(others)] : null,
                [Needs(ModulatorKind.Math, Loc.T("modular.needs_a_and_b")), Needs(ModulatorKind.Scope, Loc.T("modular.needs_an_input"))]);
            flyout.ShowAt(anchor);
        }

        internal void ReplaceModulator(ModulatorEndpoint modulator, ModulatorKind kind)
        {
            if (view.TrackOf(modulator.TrackId)?.Modulation is not { } mods || mods.GetEndpoint(modulator.Id) != modulator || mods.GetKindById(modulator.Id) == kind) return;
            int lost = mods.Replace(modulator.Id, kind);
            if (lost < 0) return;
            view.Rebuild(); view.Changed?.Invoke();
            if (lost > 0) view._status.Text = Loc.Plural("modular.replace_removed", lost);
        }

        internal void OpenShapeWindow(ModulatorEndpoint modulator, Control anchor)
        {
            if (_shapeWindows.TryGetValue(modulator, out var open)) { open.Activate(); return; }
            if (view.TrackOf(modulator.TrackId) is not { } track) return;
            var window = new ModulatorShapeWindow(track, modulator, view._history, view._mixer,
                CableTargets.ModulatorName(track.Modulation, modulator.Id) + " · " + view.TrackName(modulator.TrackId), view.QueueRebuild);
            _shapeWindows[modulator] = window;
            window.Closed += (_, _) => _shapeWindows.Remove(modulator);
            // After the click has finished, owned by the window that holds the node.
            var owner = TopLevel.GetTopLevel(anchor) as Window;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => { window.ShowOver(owner); window.Activate(); }, Avalonia.Threading.DispatcherPriority.Background);
        }

        internal IReadOnlyCollection<ModulatorShapeWindow> ShapeWindows => _shapeWindows.Values;
    }
}
