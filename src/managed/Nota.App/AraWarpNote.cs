// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The line in the audio clip editor's Warp section that says a plug-in stretches the clip, or can't
// (specs/155). Nota's stretch modes hide when they have no part in it.

using Avalonia.Controls;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

internal sealed class AraWarpNote : TextBlock
{
    private readonly Control _modes;
    private int _revision;

    protected override System.Type StyleKeyOverride => typeof(TextBlock);

    /// <param name="modes">The list of Nota's own stretch modes.</param>
    public AraWarpNote(Control modes)
    {
        _modes = modes;
        FontSize = NotaType.Caption;
        Foreground = NotaPalette.TextTertiary;
        TextWrapping = TextWrapping.Wrap;
        IsVisible = false;
    }

    /// <summary>Shows it again only if a plug-in reported something since.</summary>
    public void Follow(int revision, Track track, int clipIndex, bool warped)
    {
        if (revision != _revision) Show(revision, track, clipIndex, warped);
    }

    public void Show(int revision, Track track, int clipIndex, bool warped)
    {
        _revision = revision;
        var info = track.IsAvailable && clipIndex >= 0 ? track.GetAraClipInfo(clipIndex) : default;
        bool plugin = warped && info is { Plays: true, Version: > 0 };
        _modes.IsVisible = !(plugin && info.Stretches);
        IsVisible = plugin;
        if (!plugin) return;
        string name = track.Devices.GetAudioEffectName(track.AraDeviceIndex);
        Text = info.Stretches ? Loc.F("device.ara.stretched_by", name) : Loc.F("device.ara.cant_stretch", name);
    }
}
