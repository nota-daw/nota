// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Detail;

// A missing target is null. Arrangement indices and Session scenes are different identities.
public abstract record DetailTarget(int TrackId, bool Midi);
public sealed record ArrangementClip(int TrackId, int Index, bool Midi) : DetailTarget(TrackId, Midi);
public sealed record SessionSlot(int TrackId, int Scene, bool Midi) : DetailTarget(TrackId, Midi);

public enum DetailSurface { Closed, Devices, Empty, Clip, Pattern, Floating }

public readonly record struct TrackSelection(int TrackId, DetailSurface Surface,
    bool ProtectSelection = false, bool Session = false, bool OwnsEditor = false,
    bool EditorOnScreen = false, DetailTarget? Selected = null, ArrangementClip? FirstMidi = null);

public readonly record struct SlotSelection(DetailSurface Surface, int TrackId, SessionSlot? Slot, bool TrackSelected);

public readonly record struct ClipSelection(DetailSurface Surface, bool MidiVisible = false,
    bool TrackMode = false, bool MultiEditor = false, bool Multiple = false,
    ArrangementClip? Selected = null, ArrangementClip? SingleMidi = null);
