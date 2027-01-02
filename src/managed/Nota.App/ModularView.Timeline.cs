// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Where Modular meets the shown track's timeline (specs/164): the dock under the graph, the
// toolbar's key, the lane and the node that pick each other, and what a CV node's controls
// write while they are moved.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nota.App.Input;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

public sealed partial class ModularView
{
    /// <summary>The track's timeline under the graph, its key and its height.</summary>
    internal TimelineDock Lanes => field ??= new TimelineDock(this);

    private CvFields Fields => field ??= new CvFields(this);

    internal sealed class TimelineDock : Grid
    {
        private readonly ModularView view;

        public TimelineDock(ModularView modular)
        {
            view = modular;
            (RowDefinitions, IsVisible) = (new RowDefinitions("1,*"), false);
        }

        private const double MinGraphHeight = 140;

        private ToggleButton _key = null!;
        private ArrangementView.ModularTimeline? _timeline;
        private Action<bool, double>? _changed;
        private bool _shown;
        private double _height;

        public ToggleButton Key => _key;

        /// <summary>The graph leaves the keys alone: a shortcut is being picked, or the lanes have them.</summary>
        public bool KeysTaken => Keys.Capturing || _timeline is { HasKeys: true };

        /// <summary>Takes the timeline in. <paramref name="changed"/> hears of its key and its height.</summary>
        public void Attach(ArrangementView.ModularTimeline timeline, bool shown, double height, Action<bool, double> changed)
        {
            (_timeline, _shown, _height, _changed) = (timeline, shown, height, changed);
            if (!(double.IsFinite(height) && height > 0)) _height = ArrangementView.ModularTimeline.DefaultHeight;
            var seam = new Border { Background = NotaPalette.Seam };
            var grip = new Border { Height = 6, Margin = new Thickness(0, -3, 0, 0), VerticalAlignment = VerticalAlignment.Top, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.SizeNorthSouth) };
            ToolTip.SetTip(grip, Loc.T("modular.timeline.resize"));
            Grid.SetRow(timeline, 1);
            Grid.SetRowSpan(grip, 2);
            Children.AddRange([seam, timeline, grip]);

            (double Y, double Height)? drag = null;
            grip.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed) return;
                drag = (e.GetPosition(view).Y, Height);
                e.Pointer.Capture(grip);
                e.Handled = true;
            };
            grip.PointerMoved += (_, e) =>
            {
                if (drag is not { } d) return;
                _height = d.Height + d.Y - e.GetPosition(view).Y;
                Fit();
                _height = Height;
            };
            grip.PointerReleased += (_, e) => e.Pointer.Capture(null);
            grip.PointerCaptureLost += (_, _) =>
            {
                if (drag is null) return;
                drag = null;
                _changed?.Invoke(_shown, _height);
            };
            view.SizeChanged += (_, _) => Fit();

            timeline.LanePicked += (node, _) =>
            {
                if (view._nodes.Find(n => n.Id == node) is { } n) view.SelectNode(n);
                Highlight();
            };
            Fit();
            Sync();
        }

        // A small window keeps part of the graph in sight; the chosen height comes back with the room.
        private void Fit()
        {
            double room = view.Bounds.Height > 0 ? view.Bounds.Height - 34 - 22 - MinGraphHeight : double.PositiveInfinity;
            Height = Math.Max(ArrangementView.ModularTimeline.MinHeightShown, Math.Min(_height, room));
        }

        public ToggleButton Chip()
        {
            _key = new ToggleButton
            {
                Classes = { "chip" }, FontSize = 11, Height = 28, Padding = new Thickness(9, 0), VerticalContentAlignment = VerticalAlignment.Center,
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new Glyph(GlyphKind.Automation, 14), new TextBlock { Text = Loc.T("modular.timeline"), VerticalAlignment = VerticalAlignment.Center } } },
            };
            ToolTip.SetShowOnDisabled(_key, true);
            _key.Click += (_, _) => Show(_key.IsChecked == true);
            return _key;
        }

        public void Show(bool on)
        {
            _shown = on;
            Sync();
            _changed?.Invoke(on, _height);
        }

        /// <summary>Show / Re-enable / Delete automation for a control here. Modular opens its own menu
        /// on device parameters, so it asks for these items itself.</summary>
        public Func<Control, MidiTarget, List<Control>>? AutomationItems { private get; set; }

        /// <summary>The CV items of a device parameter here, for the menu the window opens on it.</summary>
        public void AddModulateItems(Control bound, MenuFlyout menu)
        {
            if (MidiLearn.GetBinding(bound) is not { } binding) return;
            var node = bound.GetSelfAndVisualAncestors().Select(a => view._nodes.FirstOrDefault(n => n.View == a)).FirstOrDefault(n => n is not null);
            if (node is not null && binding.Target is { Kind: MidiTargetKind.ModulatorParam, ParamIndex: not ModulatorFields.Choice } field)
            {
                // Rate is one target in either unit.
                int into = field.ParamIndex == ModulatorFields.RateSyncBeats ? ModulatorFields.RateHz : field.ParamIndex;
                menu.Items.Add(new Separator());
                view.PopulateModulateItems(menu.Items, menu.Hide, bound, view._trackId,
                    new(ModulatorTarget, field.DeviceIndex, into, view.LocalCvEndpoint(view._trackId, ModulatorTarget, field.DeviceIndex)),
                    ModularView.CableTargets.ModulatorFieldName(view.CurrentTrack!.Modulation, field.DeviceIndex, into), view._tracks.ReadCvTopology());
                return;
            }
            if (node is null || view.ResolveRaw(binding.Target, node) is not { } at || at.Kind == 1) return;   // the instrument is patched by dragging
            menu.Items.Add(new Separator());
            view.PopulateModulateItems(menu.Items, menu.Hide, bound, view._trackId, new(at.Kind, at.Device, at.Param, at.Identity),
                view.ParamName(view._trackId, at.Kind, at.Device, at.Param), view._tracks.ReadCvTopology());
        }

        /// <summary>A device parameter's menu in Modular: the automation items around the CV ones that
        /// <paramref name="modulate"/> adds, with Delete automation last.</summary>
        public void WithAutomation(ItemCollection items, Control anchor, (int Kind, int Device, int Param) target, Action modulate)
        {
            var bound = MidiLearn.GetBinding(anchor)?.Target ?? (target.Kind == 2
                ? MidiTarget.MidiDeviceParam(view._trackId, target.Device, target.Param)
                : MidiTarget.DeviceParam(view._trackId, target.Device, target.Param));
            var automation = AutomationItems?.Invoke(anchor, bound) ?? [];
            foreach (var item in automation)
                if (item.Name is not ("reset" or "delete")) items.Add(item);   // the menu has its own Reset
            if (automation.Count > 0) items.Add(new Separator());
            modulate();
            if (automation.Find(i => i.Name == "delete") is not { } delete) return;
            items.Add(new Separator());
            items.Add(delete);
        }

        public void Sync()
        {
            if (_timeline is not { } timeline) return;
            _key.IsEnabled = !view._global;
            _key.IsChecked = _shown && !view._global;
            ToolTip.SetTip(_key, view._global ? Loc.T("modular.timeline.global_tip") : Loc.T("modular.timeline.tip"));
            timeline.IsVisible = IsVisible = _shown && !view._global && view._trackId > 0;
            timeline.ShowTrack(view._global ? -1 : view._trackId);
            Dispatcher.UIThread.Post(Highlight, DispatcherPriority.Background);   // once the nodes are drawn again
        }

        /// <summary>"Show automation" on a control in Modular: its lane, here. False for any other.</summary>
        public bool ShowAutomation(Control control, AutomationAddress address)
        {
            if (_timeline is not { } timeline || view._global || address.TrackId != view._trackId || !view.IsVisualAncestorOf(control)) return false;
            if (!_shown) Show(true);
            timeline.Show(address);
            return true;
        }

        /// <summary>The node selected in the graph, or none.</summary>
        public void NodeSelected(string? id)
        {
            if (id is null || !view._global) _timeline?.SetNode(id);
            Highlight();
        }

        // The control whose lane is picked wears the soft tint.
        private void Highlight()
        {
            var picked = _timeline is { IsVisible: true, Picked: { } lane } ? lane : (AutomationAddress?)null;
            foreach (var row in view._world.GetVisualDescendants().OfType<Grid>())
                if (row.Tag is SliderTrack bar)
                    row.Background = picked is { } p && AutomationAddress.Of(bar, view._tracks) is { } a && ArrangementView.SameLane(a, p) ? NotaPalette.AccentSoft : null;
        }
    }

    /// <summary>A CV node's fields: written as one gesture, followed like knobs.</summary>
    private sealed class CvFields(ModularView view)
    {
        public void Begin(int modId, int field) => view.CurrentTrack?.Automation.BeginWrite(AutomationTarget.ModulatorParameter, modId, field, "");
        public void End(int modId, int field) => view.CurrentTrack?.Automation.EndWrite(AutomationTarget.ModulatorParameter, modId, field, "");

        public void Set(int modId, int choice)
        {
            Begin(modId, ModulatorFields.Choice);
            view.CurrentTrack?.Modulation.SetFieldById(modId, ModulatorFields.Choice, choice);
            End(modId, ModulatorFields.Choice);
        }

        private static readonly string[] MathOpNames = { Loc.T("modular.add_2"), Loc.T("modular.subtract"), Loc.T("modular.multiply"), Loc.T("modular.invert"), Loc.T("modular.scale"), Loc.T("common.min"), Loc.T("modular.max") };

        public Control MathOpCombo(int modId)
        {
            var mods = view.CurrentTrack?.Modulation;
            var combo = new ComboBox { FontSize = NotaType.KnobValue, HorizontalAlignment = HorizontalAlignment.Stretch, Height = 22 };
            foreach (var s in MathOpNames) combo.Items.Add(s);
            combo.SelectedIndex = Math.Clamp((int)Math.Round(mods?.ReadFieldById(modId, 0) ?? 0f), 0, MathOpNames.Length - 1);
            int Current() => Math.Clamp((int)Math.Round(mods?.ReadFieldById(modId, 0) ?? 0f), 0, MathOpNames.Length - 1);
            combo.SelectionChanged += (_, _) => { if (combo.SelectedIndex >= 0 && combo.SelectedIndex != Current()) Set(modId, combo.SelectedIndex); };
            view._liveKnobs.Add(() => { if (!combo.IsDropDownOpen && combo.SelectedIndex != Current()) combo.SelectedIndex = Current(); });
            MidiLearn.Bind(combo, MidiTarget.ModulatorParam(view._trackId, modId, ModulatorFields.Choice), Loc.T("modular.operation"));
            return combo;
        }

        // The waveform or the MIDI source: follows its automation like a knob.
        public Control ChoiceRow(int modId, string[] names, string name, double padX)
        {
            var mods = view.CurrentTrack?.Modulation;
            int Current() => (int)Math.Round(mods?.ReadFieldById(modId, ModulatorFields.Choice) ?? 0f);
            var strip = (Segments)DeviceCardKit.Segments(names, Current, i => Set(modId, i), out var sync, fill: true, padX: padX);
            view._liveKnobs.Add(() => { if (strip.SelectedIndex != Current()) sync(); });
            MidiLearn.Bind(strip, MidiTarget.ModulatorParam(view._trackId, modId, ModulatorFields.Choice), name);
            return SelectRow(strip);
        }
    }
}
