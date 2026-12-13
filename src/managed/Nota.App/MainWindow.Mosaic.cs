// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Mosaic around the window: the "Create multisample" preview (from a browser folder or
// files dropped on a Mosaic card), the pack presets the library writes for installed sample
// packs (the browser lists them under Nota Mosaic → Packs), and a missing pack's "Install".

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App;

public partial class MainWindow
{
    private void InitMosaic()
    {
        var packs = App.Services.GetService<IMosaicPacks>();
        if (packs is not null)
            packs.Changed += () => Dispatcher.UIThread.Post(() => _vm?.Browser.Rebuild(), DispatcherPriority.Background);
        MosaicInstrumentCard.CreateMultisampleRequested += (track, paths) => OpenMosaicCreate(paths, track);
        MosaicInstrumentCard.InstallPackRequested += _ => ShowPreferences(1);   // Downloads → Sample Packs
    }

    /// <summary>Opens the mapping preview for files / folders. With a Mosaic <paramref name="trackId"/>
    /// the first preset made also loads there; without one it lands on a new Mosaic track.</summary>
    private async void OpenMosaicCreate(IReadOnlyList<string> paths, int trackId)
    {
        var packs = App.Services.GetService<IMosaicPacks>();
        if (packs is null || _vm is null || paths.Count == 0) return;
        var win = new MosaicCreateWindow(packs, paths);
        await win.ShowDialog(this);
        if (win.Created.Count == 0) return;
        _vm.Browser.Rebuild();
        var (_, prog) = win.Created[0];
        var track = trackId > 0 ? Engine.Tracks.FindById(trackId) : null;
        if (track?.Devices.InstrumentKind != MosaicModel.Kind)
        {
            track = Engine.Tracks.AddInstrument(Nota.Engine.InstrumentKind.Mosaic);
            track.Clips.AddMidi(0.0, 4.0);
        }
        int t = track.Id;
        track.SetMosaicProgram(prog.Serialize());
        Timeline.Refresh();
        ShowDevices(t);
        _vm.StatusText = win.Created.Count == 1 ? Loc.F("main.mosaic.created_the_preset", prog.Name) : Loc.F("main.mosaic.created_presets_loaded", win.Created.Count, prog.Name);
    }
}
