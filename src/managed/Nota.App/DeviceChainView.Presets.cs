// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — the presets behind each card's header (specs/159): the source its field, its
// menu and the preset panel share, and the panel itself, which outlives the card.

using System;
using System.Linq;
using Avalonia.Controls;
using Nota.App.Presets;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Presets;
using Nota.Engine;

namespace Nota.App;

public sealed partial class DeviceChainView
{
    private readonly PresetPanel _presetPanel;
    internal UserPresets? UserPresets { get; init; }

    private PresetServices PresetServices => new(_factory, _mixer, _history, _samples, UserPresets, s => StatusMessage?.Invoke(s));

    private DevicePresets? PresetsOf(int trackId, ShellSpec s) => _tracks.FindById(trackId) is not { } track ? null
        : new DevicePresets(PresetServices, track, SurfaceOf(s.Kind), s.DeviceIndex, s.PresetKind, s.Presets,
            () => ExtraFor(trackId, s.Kind, s.DeviceIndex),
            applied: () =>
            {
                // A kit or a rack preset brings other chains, and the pattern's rows with them.
                bool rack = s.IsInstrument && s.PresetKind is 3 or 4;
                if (rack) _rackSelChain = 0;
                if (rack || s.Presets is not null) Changed?.Invoke();
                Rebuild();
            })
        { Save = SaveOf(track, SurfaceOf(s.Kind), s.DeviceIndex) };

    // Save as… for the track on show, as in the device's menu. An instrument with nothing to save
    // (no parameters, no plug-in, no script) has none.
    private Action? SaveOf(Track track, PresetSurfaceKind surface, int index)
    {
        var d = track.Devices;
        if (track.Id != _trackId || surface == PresetSurfaceKind.Instrument
            && d.InstrumentKind is not (-1 or (int)InstrumentKind.Custom) && d.GetPluginParameterCount(-1) <= 0) return null;
        return () => PresetSaveRequested?.Invoke(surface, index);
    }

    // The presets again in the header's right-click menu.
    private static MenuItem PresetMenu(IPresetSource presets)
    {
        var menu = new MenuItem { Header = Loc.F("device_chain.shell.preset", presets.Title.Length > 0 ? presets.Title : Loc.T("device_chain.shell.init")), Icon = MenuKit.Icon(GlyphKind.List) };
        var prev = new MenuItem { Header = Loc.T("device_chain.shell.previous_preset"), Icon = MenuKit.Icon(GlyphKind.ChevronLeft) }; prev.Click += (_, _) => presets.Step(-1);
        var next = new MenuItem { Header = Loc.T("device_chain.shell.next_preset"), Icon = MenuKit.Icon(GlyphKind.ChevronRight) }; next.Click += (_, _) => presets.Step(+1);
        menu.Items.Add(prev); menu.Items.Add(next); menu.Items.Add(new Separator());
        var current = presets.Current(presets.Listed);
        foreach (var entry in presets.Listed)
        {
            var item = new MenuItem { Header = entry.Title, ToggleType = MenuItemToggleType.Radio, IsChecked = entry == current };
            item.Click += (_, _) => presets.Apply(entry);
            menu.Items.Add(item);
            if (entry.Id.Length == 0) menu.Items.Add(new Separator());   // Init, apart from the list
        }
        return menu;
    }
}
