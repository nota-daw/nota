// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

[StructLayout(LayoutKind.Sequential)]
internal struct NativeSamplerInfo
{
    public long SampleId;
    public int RootNote;
    public int Loop;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeMosaicStatus
{
    public int State;
    public int FilesDone;
    public int FilesTotal;
    public int Missing;
    public int Zones;
    public int Serial;
    public long DiskDone;
    public long DiskTotal;
    public long RamBytes;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeTakeInfo
{
    public int Id;
    public int Number;
    public int Group;
    public int Reserved;
    public double OriginBeat;
    public double StartBeat;
    public double LengthBeats;
    public double SourceOffsetFrames;
    public long LengthFrames;
    public long SampleId;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeRetainedAudioTiming
{
    public double OriginalStartBeat;
    public double FlatBpm;
    public double StartSeconds;
    public double EndSeconds;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeClipAdsr
{
    public double AttackBeats;
    public double DecayBeats;
    public double ReleaseBeats;
    public float Sustain;
    public float AttackCurve;
    public float DecayCurve;
    public float ReleaseCurve;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeArticulationEntry
{
    public int Id;
    public int TriggerMode;
    public double OffsetMs;
    public double LeadMs;
    public int ActionStart;
    public int ActionCount;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeArticulationAction
{
    public int Kind;
    public int Channel;
    public int Data1;
    public int Data2;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeExprPoint
{
    public int Dim;
    public float Beat;
    public float Value;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeAudioClipInfo
{
    public double StartBeat;
    public double SourceOffsetFrames;
    public long LengthFrames;
    public float Gain;
    public long SampleId;
    public float PitchSemitones;
    public int WarpEnabled;
    public int WarpMode;
    public double WarpBeats;
    public double WarpPlayStart;
    public double WarpPlayEnd;
    public int Reversed;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeSampleInfo
{
    public int Channels;
    public long Frames;
    public double SampleRate;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeRecordHeldNote
{
    public int Pitch;
    public int Source;
    public double StartBeat;
    public float Velocity;
}
