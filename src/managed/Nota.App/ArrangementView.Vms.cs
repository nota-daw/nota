// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Presentation;
using Nota.Application.Localization;

namespace Nota.App;

using Nota.Engine;

public sealed partial class ArrangementView
{
    // ---- model ------------------------------------------------------------
    internal sealed class TrackVM
    {
        public int Id;
        public bool IsInstrument;
        public bool IsReturn;
        public bool IsGroup;     // a group (submix) track — has children, no clips
        public int GroupId = -1; // parent group track id, or -1 (top-level)
        public bool EditLink;    // a group's Link (specs/076): its tracks arm and edit together
        public int Depth;        // hierarchy indent level (0 = top-level) for the header/lane row
        public int ColorIndex;   // index into the track palette (returns → 8/9)
        public bool Armed;
        public bool Off;         // it, or a group above it, is deactivated (specs/153)
        public bool Frozen;      // M7: playing a captured buffer instead of the live chain
        public string? Player;   // Nota Remote: the phone(s) playing this track
        public int LiveRole;     // live-freeze (v1.1): 0 none, 1 sleeping source, 2 linked frozen
        public string Name = "";
        public List<ClipVM> Clips = new();
        public List<TakeVM> Takes = new();   // loop-recording take lanes (specs/067), audio tracks only
        // Automation (M9-A3): current target + its live-editable envelope.
        public float Volume = 1f;
        public float Pan;
        public AutomationTarget AutoTarget = AutomationTarget.Volume;
        public int AutoDeviceIndex = -1;
        public int AutoParamIndex = -1;
        public string AutoParamId = "";      // PluginParam target (M9-B3)
        // A device grouped into a rack (specs/044): AutoDeviceIndex is the rack's address and
        // these the chain index and slot of the child the lane drives; -1 = track level.
        public int AutoChain = -1, AutoSlot = -1;
        public int AutoLane = -1;   // the nested lane itself: rack edits move its (chain, slot)
        /// <summary>The shown lane's target as one value (specs/138: menus, markers, dimming).</summary>
        public AutomationAddress AutoAddress => new(Id, AutoTarget, AutoDeviceIndex, AutoParamIndex, AutoParamId, AutoChain, AutoSlot);
        public string AutoLabel = Loc.T("arrangement.vol");
        public List<AutoPt> AutoPoints = new();
        /// <summary>A lane of Modular's timeline (specs/164), not a track's row: a track has one
        /// per parameter, each with its own header. Picking a target there asks this.</summary>
        public Action<AutomationAddress>? Picked;
        public bool OwnLane => Picked is not null;
        // Group lane summary (M-groups): descendant clips aggregated for the lane preview —
        // a stacked mini-clip per child sub-lane when collapsed, a thin span strip when
        // expanded. Empty for non-group tracks. Computed in ApplyHierarchy.
        public List<GroupMiniClip> GroupMini = new();
        public int GroupSlotCount;   // number of clip-bearing descendant sub-lanes (stack height)
    }

    /// <summary>One descendant clip projected onto a collapsed group's lane: its beat span,
    /// the child track's colour, and which stacked sub-lane it sits in.</summary>
    internal struct GroupMiniClip
    {
        public double Start;
        public double Length;
        public int TrackId;
        public int ColorIndex;
        public int Slot;
    }

    /// <summary>A mutable automation breakpoint used during editing (struct AutomationPoint
    /// can't be held by reference while dragging). Committed back as AutomationPoint[].</summary>
    internal sealed class AutoPt { public double Beat; public float Value; public float Curve; }

    /// <summary>Everything an unwarped audio clip's peaks depend on except its position (specs/073).
    /// Warped clips have no key: their warp markers shape the peaks too.</summary>
    internal readonly record struct PeakSourceKey(long SampleId, double SourceOffsetFrames, long LengthFrames, float Gain,
        float PitchSemitones, bool WarpEnabled, WarpMode WarpMode, double WarpBeats, double WarpPlayStart, double WarpPlayEnd, bool Reversed)
    {
        public static PeakSourceKey Of(in AudioClipInfo a) => new(a.SampleId, a.SourceOffsetFrames, a.LengthFrames, a.Gain,
            a.PitchSemitones, a.WarpEnabled, a.WarpMode, a.WarpBeats, a.WarpPlayStart, a.WarpPlayEnd, a.Reversed);
    }

    internal sealed class ClipVM
    {
        public string DisplayName(string trackName) => string.IsNullOrEmpty(Name) ? trackName : Name;
        public int ClipIndex;
        public double StartBeat;
        public double LengthBeats;
        public bool IsMidi;
        public bool SharesSource;
        public AraClipInfo Ara;     // what a plug-in with the track's clips does with this one (specs/155)
        public (double Begin, double End, double Offset)? ArrangementLoop;
        public bool Warped; // peak buckets are uniform in beats, rather than elapsed seconds
        public bool RetainedWarpTiming;
        public bool Active = true;   // false = deactivated (key 0): stays but silent + greyed
        public int TakeId;           // the take this comp section came from (specs/067), 0 = none
        public double SourceOffsetFrames; // where in the take that section starts; the lane highlight uses it
        /// <summary>What the audio clip's peaks were drawn from (everything but where it sits), so a
        /// refresh after a clip only moved can keep them (specs/073). Null for MIDI.</summary>
        public PeakSourceKey? PeakSource;
        public float[]? Peaks;
        public int PeakCount;
        public double? Progress;      // a generation's placeholder: how far it is (specs/152)
        public double PeakSourceSpan; // played window in beats if warped, seconds otherwise
        public (double Offset, double Duration, int Fades)? AudioLoopTiming;
        /// <summary>RMS level per bucket of <see cref="Peaks"/> (null when unknown — an import placeholder).</summary>
        public float[]? Rms;
        /// <summary>Peaks over just the visible slice [DetailF0, DetailF1] of the clip (fractions
        /// of its played length), at one bucket per pixel — fetched when the clip is drawn wider
        /// than <see cref="Peaks"/> has buckets, so a long or zoomed-in clip doesn't draw as
        /// blocks (#299).</summary>
        public float[]? DetailPeaks;
        public float[]? DetailRms;
        public int DetailCount;
        public double DetailF0, DetailF1;
        public bool IsStereo;
        public float[]? PeaksL, PeaksR, RmsL, RmsR;
        public int PeakCountLR;
        public float[]? DetailPeaksL, DetailPeaksR, DetailRmsL, DetailRmsR;
        public int DetailCountLR;
        public double DetailF0LR, DetailF1LR;

        public void CopyPeaksFrom(ClipVM src)
        {
            (Peaks, Rms, PeakCount) = (src.Peaks, src.Rms, src.PeakCount);
            (DetailPeaks, DetailRms, DetailCount, DetailF0, DetailF1)
                = (src.DetailPeaks, src.DetailRms, src.DetailCount, src.DetailF0, src.DetailF1);
            (PeaksL, PeaksR, RmsL, RmsR, PeakCountLR) = (src.PeaksL, src.PeaksR, src.RmsL, src.RmsR, src.PeakCountLR);
            (DetailPeaksL, DetailPeaksR, DetailRmsL, DetailRmsR, DetailCountLR, DetailF0LR, DetailF1LR)
                = (src.DetailPeaksL, src.DetailPeaksR, src.DetailRmsL, src.DetailRmsR, src.DetailCountLR, src.DetailF0LR, src.DetailF1LR);
        }
        /// <summary>Clip gain (linear) — peaks are raw material, the lane scales them by this.</summary>
        public float Gain = 1f;
        /// <summary>Audio clip ADSR amplitude shape (identity = full length, full level).</summary>
        public ClipAdsrSettings Adsr = ClipAdsrSettings.Identity;
        /// <summary>An audio clip's Volume envelope, which shapes its wave too (specs/148).</summary>
        public AutomationPoint[] Volume = [];
        /// <summary>False when it already has this shape.</summary>
        public bool SetShape(AutomationPoint[] volume, ClipAdsrSettings adsr)
        {
            if (Adsr.Equals(adsr) && Volume.AsSpan().SequenceEqual(volume)) return false;
            (Adsr, Volume) = (adsr, volume);
            return true;
        }
        /// <summary>How loud it plays, its ADSR running over <paramref name="beats"/>.</summary>
        public ClipLoudness Loudness(double beats) => new(Adsr.Fit(beats), beats, Volume);
        public MidiNote[]? Notes;
        public string Name = "";
        /// <summary>True when no clip on the same track ends where this one begins — the head
        /// of a run. Only these carry a name on the lane (design 1a), so a repeated pattern
        /// reads as one block. Computed in <c>Refresh</c>.</summary>
        public bool RunStart = true;
        public ClipVM CopyForPreview(bool linked)
        {
            var preview = (ClipVM)MemberwiseClone();
            preview.SharesSource = linked;
            return preview;
        }
    }
}
