// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The device tabs' Patch section (specs/127 T137): the custom devices the user saved, as
// browser rows on their kind's tab after Built-in and Plug-ins. A row is a built-in row for
// the custom kind that carries the saved device's id, so adding, dragging and favorites work
// as for any device, and the insert service gives the new device the saved source.

using Nota.Application;
using Nota.Application.Features;

namespace Nota.Presentation;

public sealed class SavedDeviceRows
{
    private readonly Action _changed;
    private ISavedDevices? _saved;
    private IReadOnlyList<BrowserItem> _rows = [];

    /// <param name="changed">Run after the rows changed (the browser rebuilds its device tabs).</param>
    public SavedDeviceRows(Action changed) => _changed = changed;

    /// <summary>Where the saved devices come from; set by the composition root.</summary>
    public ISavedDevices? Source
    {
        get => _saved;
        set
        {
            if (_saved is not null) _saved.SavedChanged -= Refresh;
            _saved = value;
            if (_saved is not null) _saved.SavedChanged += Refresh;
            Refresh();
        }
    }

    /// <summary>The saved rows on a device tab: 0 instruments, 1 audio effects, 2 MIDI effects.</summary>
    public IEnumerable<BrowserItem> For(int tab)
    {
        int kind = tab == 0 ? 2 : tab == 2 ? 1 : 0;
        return _rows.Where(r => KindOf(r) == kind);
    }

    /// <summary>Re-reads the saved devices (after a save, an import or a delete).</summary>
    public void Refresh()
    {
        _rows = _saved is not null && FeatureFlags.IsOn(FeatureFlags.Scripting) ? _saved.Saved().Select(Row).ToList() : [];
        _changed();
    }

    public static BrowserItem Row(SavedDeviceInfo d) => new()
    {
        Name = d.Name,
        SavedId = d.Id,
        Kind = d.Kind == 2 ? BrowserItemKind.BuiltinInstrument : d.Kind == 1 ? BrowserItemKind.BuiltinMidiEffect : BrowserItemKind.BuiltinEffect,
        BuiltinKind = d.Kind == 2 ? CustomDeviceKinds.Instrument : d.Kind == 1 ? CustomDeviceKinds.Midi : CustomDeviceKinds.Audio,
        Tip = d.Description,
    };

    private static int KindOf(BrowserItem row) =>
        row.Kind == BrowserItemKind.BuiltinInstrument ? 2 : row.Kind == BrowserItemKind.BuiltinMidiEffect ? 1 : 0;
}
