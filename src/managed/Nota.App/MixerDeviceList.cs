// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Mixer Devices section (specs/142, issue #478): between the pan control and the fader,
// every track and return strip lists its MIDI effects, instrument and audio effects in
// signal-flow order, each with a switch bound to the device's existing bypass state. The
// instrument row is name-only (specs/142 clarify 2026-12-21). Double-clicking a row opens
// the device (Picked); the dashed "Add device" slot opens the Devices panel. The
// section is fixed-height and scrolls inside the strip; StripSection.Fit hides it first. Compact
// strips show the first audio effect only. Everything is a view over the engine: the
// switch writes the same calls the device chain's power button does, and Follow
// reconciles rows every UI tick, so undo, MCP and project load follow without a rebuild.

using System;
using System.Collections.Generic;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Collections;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Controllers;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

/// <summary>The Devices sections of the Mixer's strips. <paramref name="folded"/> tells whether a
/// track's strip is hidden, so its rows can wait.</summary>
internal sealed class MixerDeviceList(TrackCollection tracks, Func<int, bool> folded)
{
    /// <summary>Raised when a double-click on a device row asks to open that device, or a
    /// click on the "Add device" slot asks to open the Devices panel for the track. The
    /// host routes plug-ins to their editor and built-ins to the Devices panel.</summary>
    public event Action<DeviceAddress>? Picked;

    private enum StripDeviceKind { Midi, Instrument, Audio }

    private sealed class StripDeviceRow
    {
        public int TrackId;
        public StripDeviceKind Kind;
        public int Index = -1;                 // chain position at build time
        public long Identity;                  // effect id; instrument: InstrumentId (0 for plug-ins)
        public string Name = "";
        public bool IsPlugin;
        public bool HasSwitch => Kind != StripDeviceKind.Instrument;
        public bool? Bypassed;
        public TextBlock? NameText;
        public ToggleSwitch? Switch;
    }

    private sealed class StripDeviceSection
    {
        public int TrackId;
        public bool Compact;
        public Control Body = null!;
        public List<StripDeviceRow> Rows = new();   // regular form
        public StripDeviceRow? FirstAudio;           // compact form
    }

    private const double DeviceRowH = 18;
    private const double CompactDeviceRowH = 14;
    private const int VisibleDeviceRows = 3;

    // The track's chain as rows in signal-flow order: MIDI effects, instrument (if the
    // track has one), audio effects. A rack is one top-level device, hence one row.
    private List<StripDeviceRow> ReadChain(int trackId)
    {
        var rows = new List<StripDeviceRow>();
        if (tracks.FindById(trackId) is not { } track || !track.IsAvailable) return rows;
        var d = track.Devices;
        for (int i = 0; i < d.MidiEffectCount; i++)
            rows.Add(new StripDeviceRow
            {
                TrackId = trackId, Kind = StripDeviceKind.Midi, Index = i,
                Identity = (long)d.GetMidiEffectIdentity(i), Name = d.GetMidiEffectName(i),
                Bypassed = d.IsMidiEffectBypassed(i),
            });
        if (track.TryGetSnapshot(out var ti) && ti.Kind == TrackKind.Instrument)
        {
            string name = d.GetAudioEffectName(-1);
            if (name.Length > 0)
                rows.Add(new StripDeviceRow
                {
                    TrackId = trackId, Kind = StripDeviceKind.Instrument, Index = -1,
                    Identity = d.InstrumentId, Name = name, IsPlugin = d.InstrumentPluginId.Length > 0,
                });
        }
        for (int i = 0; i < d.AudioEffectCount; i++)
        {
            if (d.AudioEffectAt(i) is not { } effect) continue;
            var info = effect.GetInfo();
            rows.Add(new StripDeviceRow
            {
                TrackId = trackId, Kind = StripDeviceKind.Audio, Index = i,
                Identity = effect.Id, Name = info.Name ?? d.GetAudioEffectName(i),
                IsPlugin = info.PluginId is not null, Bypassed = d.IsAudioEffectBypassed(i),
            });
        }
        return rows;
    }

    // The first audio effect's row, for a compact strip. MIDI effects and the instrument
    // never show in compact form (specs/142 clarify Q3).
    private StripDeviceRow? FirstAudioRow(int trackId)
    {
        if (tracks.FindById(trackId) is not { } track || !track.IsAvailable) return null;
        var d = track.Devices;
        for (int i = 0; i < d.AudioEffectCount; i++)
        {
            if (d.AudioEffectAt(i) is not { } effect) continue;
            var info = effect.GetInfo();
            return new StripDeviceRow
            {
                TrackId = trackId, Kind = StripDeviceKind.Audio, Index = i, Identity = effect.Id,
                Name = info.Name ?? d.GetAudioEffectName(i), IsPlugin = info.PluginId is not null,
                Bypassed = d.IsAudioEffectBypassed(i),
            };
        }
        return null;
    }

    private readonly List<StripDeviceSection> _sections = new();

    /// <summary>Forgets the sections before the strips are built again.</summary>
    public void Clear() => _sections.Clear();

    /// <summary>A track's section, kept in step with its chain by <see cref="Follow"/>.</summary>
    public Control Build(int trackId, bool compact, double height)
    {
        var section = compact ? BuildCompactDevices(trackId, height) : BuildRegularDevices(trackId, height);
        _sections.Add(section);
        return section.Body;
    }

    private StripDeviceSection BuildRegularDevices(int trackId, double height)
    {
        var scroll = new ScrollViewer
        {
            Height = VisibleDeviceRows * DeviceRowH,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new StackPanel(),
        };
        var dock = new DockPanel { Children = { scroll, AddSlot(trackId) } };
        DockPanel.SetDock(scroll, Dock.Top);
        var body = new Border
        {
            Height = height, BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 0, 0, 1),
            ClipToBounds = true, Child = dock,
        };
        var section = new StripDeviceSection { TrackId = trackId, Compact = false, Body = body };
        RebuildDeviceSection(section, scroll);
        return section;
    }

    // (Re)builds a regular section's rows from the live chain; the slot stays pinned.
    private void RebuildDeviceSection(StripDeviceSection section, ScrollViewer scroll)
    {
        var rowsPanel = scroll.Content as StackPanel ?? new StackPanel();
        scroll.Content = rowsPanel;
        rowsPanel.Children.Clear();
        section.Rows = ReadChain(section.TrackId);
        foreach (var row in section.Rows) rowsPanel.Children.Add(DeviceRow(row));
    }

    private StripDeviceSection BuildCompactDevices(int trackId, double height)
    {
        var body = new Border { Height = height, BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 0, 0, 1) };
        var section = new StripDeviceSection { TrackId = trackId, Compact = true, Body = body };
        RebuildCompact(section);
        return section;
    }

    // Compact: one 14 px row — the first audio effect, or a dashed slot when there is none.
    // The body stays 14 px whatever the toggle says (toggle-off keeps an empty slot), so
    // the meters of every strip stay level; only auto-hidden sections hide.
    private void RebuildCompact(StripDeviceSection section)
    {
        section.FirstAudio = FirstAudioRow(section.TrackId);
        (section.Body as Border)!.Child = section.FirstAudio is null ? DashedSlot(section.TrackId, "")
                                                       : CompactDeviceRow(section.FirstAudio);
    }

    // A regular row: the name, ellipsised, and the switch (except the instrument row).
    // Single clicks do nothing; a double-click outside the switch raises Picked.
    private Border DeviceRow(StripDeviceRow row)
    {
        var name = new TextBlock
        {
            Text = row.Name, FontSize = 9.5, Foreground = NotaPalette.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        ToolTip.SetTip(name, row.Name);
        row.NameText = name;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 5 };
        grid.Children.Add(name);
        if (row.HasSwitch)
        {
            var sw = new ToggleSwitch(!row.Bypassed ?? true) { VerticalAlignment = VerticalAlignment.Center };
            sw.Changed += on => SetDeviceBypassed(row, !on);
            Grid.SetColumn(sw, 1);
            grid.Children.Add(sw);
            row.Switch = sw;
        }
        var body = new Border
        {
            Height = DeviceRowH, Background = Brushes.Transparent, Padding = new Thickness(7, 0), CornerRadius = NotaRadius.Cell,
            Cursor = new Cursor(StandardCursorType.Hand), Child = grid,
        };
        body.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(body).Properties.IsLeftButtonPressed || e.ClickCount != 2) return;
            e.Handled = true;
            Pick(row);
        };
        PaintDeviceRow(row);
        return body;
    }

    private Border CompactDeviceRow(StripDeviceRow row)
    {
        var name = new TextBlock
        {
            Text = row.Name, FontSize = 8, Foreground = NotaPalette.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        ToolTip.SetTip(name, row.Name);
        row.NameText = name;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 3 };
        grid.Children.Add(name);
        var sw = new ToggleSwitch(!row.Bypassed ?? true) { VerticalAlignment = VerticalAlignment.Center };
        sw.Changed += on => SetDeviceBypassed(row, !on);
        Grid.SetColumn(sw, 1);
        grid.Children.Add(sw);
        row.Switch = sw;
        var body = new Border
        {
            Height = CompactDeviceRowH, Background = Brushes.Transparent, Padding = new Thickness(MixerView.CompactInset, 0),
            Cursor = new Cursor(StandardCursorType.Hand), Child = grid,
        };
        body.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(body).Properties.IsLeftButtonPressed || e.ClickCount != 2) return;
            e.Handled = true;
            Pick(row);
        };
        PaintDeviceRow(row);
        return body;
    }

    private static FocusSection FocusSectionFor(StripDeviceKind kind) => kind switch
    {
        StripDeviceKind.Midi => FocusSection.Midi,
        StripDeviceKind.Instrument => FocusSection.Instrument,
        _ => FocusSection.Audio,
    };

    // The pinned dashed "Add device" slot (regular). Click opens the Devices panel.
    private Border AddSlot(int trackId)
    {
        var slot = DashedSlot(trackId, Loc.T("mixer.add_device"));
        slot.Height = DeviceRowH;
        slot.Margin = new Thickness(4, 0, 4, 4);
        return slot;
    }

    // A compact strip has no room for the label: its slot carries it as a tooltip.
    private Border DashedSlot(int trackId, string label)
    {
        var face = new Grid();
        face.Children.Add(new Rectangle
        {
            Stroke = NotaPalette.BorderStrong, StrokeThickness = 1, StrokeDashArray = new AvaloniaList<double> { 3, 2.5 },
            RadiusX = NotaRadius.Cell.TopLeft, RadiusY = NotaRadius.Cell.TopLeft,
        });
        if (label.Length > 0)
            face.Children.Add(new TextBlock
            {
                Text = "+ " + label, FontSize = 9, Foreground = NotaPalette.TextTertiary,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            });
        var slot = new Border
        {
            Height = CompactDeviceRowH, Background = Brushes.Transparent, CornerRadius = NotaRadius.Cell,
            Cursor = new Cursor(StandardCursorType.Hand), Child = face,
        };
        if (label.Length == 0) ToolTip.SetTip(slot, Loc.T("mixer.add_device"));
        slot.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(slot).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            // Sentinel: Index -2 = "add" (the host opens the Devices panel only).
            Picked?.Invoke(new DeviceAddress(trackId, FocusSection.Audio, -2));
        };
        return slot;
    }

    // Where the row's device is now: the chain can change between two ticks, so a click goes by
    // identity, never by the row's old place. Null when the device is gone.
    private (DeviceChain Devices, int Index)? Locate(StripDeviceRow row)
    {
        if (tracks.FindById(row.TrackId) is not { } track || !track.IsAvailable) return null;
        var d = track.Devices;
        if (row.Kind == StripDeviceKind.Instrument) return d.InstrumentId == row.Identity ? (d, -1) : null;
        bool midi = row.Kind == StripDeviceKind.Midi;
        int count = midi ? d.MidiEffectCount : d.AudioEffectCount;
        for (int i = 0; i < count; i++)
            if ((midi ? (long)d.GetMidiEffectIdentity(i) : d.GetAudioEffectId(i)) == row.Identity) return (d, i);
        return null;
    }

    private void Pick(StripDeviceRow row)
    {
        if (Locate(row) is { } at) Picked?.Invoke(new DeviceAddress(row.TrackId, FocusSectionFor(row.Kind), at.Index));
    }

    // Flip: the same engine call the device chain's power button makes.
    private void SetDeviceBypassed(StripDeviceRow row, bool bypassed)
    {
        if (Locate(row) is not { } at) return;
        try
        {
            if (row.Kind == StripDeviceKind.Midi) at.Devices.SetMidiEffectBypassed(at.Index, bypassed);
            else if (row.Kind == StripDeviceKind.Audio) at.Devices.SetAudioEffectBypassed(at.Index, bypassed);
        }
        catch { return; }   // the chain changed under the flip
        row.Bypassed = bypassed;
        PaintDeviceRow(row);
    }

    // Bypassed dims only the name; the switch reads state by colour and position. The
    // instrument row never dims.
    private static void PaintDeviceRow(StripDeviceRow row)
    {
        if (row.NameText is not null)
            row.NameText.Foreground = row.Bypassed == true ? NotaPalette.TextDisabled : NotaPalette.TextSecondary;
        if (row.Switch is not null && row.Bypassed is not null)
            row.Switch.IsOn = !row.Bypassed.Value;
    }

    // Names are the costly part of a chain read (a string per device), and a device seldom
    // changes its name in place, so they are compared on every NameTicks-th tick only.
    private const int NameTicks = 16;
    private int _deviceTick;

    // Every UI tick while the sections show: reconcile each visible section with the live chain. An added, removed or
    // moved device rebuilds the section; a bypass-only change just repaints the row. Hidden
    // sections and folded strips read nothing and catch up once they are shown again.
    public void Follow(bool shown)
    {
        if (!shown) return;
        bool names = _deviceTick++ % NameTicks == 0;
        foreach (var section in _sections)
        {
            if (folded(section.TrackId)) continue;
            if (section.Compact) FollowCompact(section, names);
            else FollowRegular(section, names);
        }
    }

    // Whether the section still shows the chain's devices in their order, by identity alone.
    private bool SameDevices(StripDeviceSection section)
    {
        if (tracks.FindById(section.TrackId) is not { } track || !track.IsAvailable) return section.Rows.Count == 0;
        var d = track.Devices;
        int midi = 0, audio = 0;
        foreach (var row in section.Rows)
        {
            long now = row.Kind switch
            {
                StripDeviceKind.Midi => (long)d.GetMidiEffectIdentity(row.Index),
                StripDeviceKind.Instrument => d.InstrumentId,
                _ => d.GetAudioEffectId(row.Index),
            };
            if (now != row.Identity) return false;
            if (row.Kind == StripDeviceKind.Midi) midi++;
            else if (row.Kind == StripDeviceKind.Audio) audio++;
        }
        return midi == d.MidiEffectCount && audio == d.AudioEffectCount;
    }

    private void FollowRegular(StripDeviceSection section, bool names)
    {
        if (section.Body is not Border border || border.Child is not DockPanel dock || dock.Children[0] is not ScrollViewer scroll) return;
        if (!SameDevices(section) || (names && ChainSignature(ReadChain(section.TrackId)) != ChainSignature(section.Rows)))
        {
            RebuildDeviceSection(section, scroll);
            return;
        }
        if (section.Rows.Count == 0 || tracks.FindById(section.TrackId) is not { } track) return;
        var d = track.Devices;
        foreach (var row in section.Rows)
        {
            if (!row.HasSwitch) continue;
            bool bypassed = row.Kind == StripDeviceKind.Midi ? d.IsMidiEffectBypassed(row.Index) : d.IsAudioEffectBypassed(row.Index);
            if (bypassed == row.Bypassed) continue;
            row.Bypassed = bypassed;
            PaintDeviceRow(row);
        }
    }

    private void FollowCompact(StripDeviceSection section, bool names)
    {
        var d = tracks.FindById(section.TrackId) is { IsAvailable: true } track ? track.Devices : null;
        int count = d?.AudioEffectCount ?? 0;
        if (section.FirstAudio is not { } row)
        {
            if (count > 0) RebuildCompact(section);
            return;
        }
        if (d is null || row.Index >= count || d.GetAudioEffectId(row.Index) != row.Identity
            || (names && FirstAudioRow(section.TrackId)?.Name != row.Name))
        {
            RebuildCompact(section);
            return;
        }
        bool bypassed = d.IsAudioEffectBypassed(row.Index);
        if (bypassed == row.Bypassed) return;
        row.Bypassed = bypassed;
        PaintDeviceRow(row);
    }

    private static string ChainSignature(List<StripDeviceRow> rows)
    {
        var sb = new StringBuilder();
        foreach (var r in rows)
        {
            sb.Append((int)r.Kind).Append(':').Append(r.Identity).Append(':').Append(r.Index)
              .Append(':').Append(r.Name).Append(';');
        }
        return sb.ToString();
    }
}
