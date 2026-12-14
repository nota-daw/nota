// SPDX-License-Identifier: AGPL-3.0-only
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

/// <summary>The name a track shows everywhere (arrangement header, sidechain and source
/// pickers): the stored name when the user set one, otherwise the derived default — the
/// instrument's name for an instrument track, "Group", "Return N" or "Audio N".</summary>
internal static class TrackNames
{
    public static string Of(TrackCollection tracks, in TrackSnapshot snapshot)
    {
        var track = tracks.FindById(snapshot.Id);
        string stored = track?.Name ?? "";
        if (stored.Length > 0) return stored;
        if (snapshot.Kind == TrackKind.Group) return Loc.T("common.group");
        if (snapshot.Kind == TrackKind.Return) return Loc.F("common.return_n", tracks.GetReturnIndex(snapshot.Id) + 1);
        if (snapshot.Kind == TrackKind.Instrument)
        {
            string? name = track?.Devices.GetAudioEffectName(-1);
            return string.IsNullOrWhiteSpace(name) ? Loc.F("track_names.inst", snapshot.Id) : name;
        }
        return Loc.F("common.audio_n", snapshot.Id);
    }

    public static string Of(TrackCollection tracks, int id)
        => tracks.FindById(id) is { } track && track.TryGetSnapshot(out var snapshot) ? Of(tracks, snapshot) : "—";
}
