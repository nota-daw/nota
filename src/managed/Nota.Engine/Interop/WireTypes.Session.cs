// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

[StructLayout(LayoutKind.Sequential)]
internal struct NativeSessionAudioSlot
{
    public long SampleId;
    public double LengthBeats;
    public double SourceOffsetFrames;
    public long LengthFrames;
    public float Gain;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeSessionClipProps
{
    public int Color;
    public int LaunchMode;
    public double QuantBeats;
    public int Legato;
    public int Loop;
    public float VelocityAmount;
    public int FollowA;
    public int FollowB;
    public int ChanceA;
    public int ChanceB;
    public double FollowBeats;
    public int JumpScene;
    public int FollowBypass;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeSlotTakeLength
{
    public int Mode;
    public int Bars;
    public int Beats;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeSlotLandingRule
{
    public int Action;
    public int Scene;
    public double QuantBeats;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeSceneProps
{
    public int Color;
    public double Tempo;
    public int SigNum;
    public int SigDen;
    public int Follow;
    public double FollowBeats;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativePassSpan
{
    public int TrackId;
    public int Slot;
    public double StartBeat;
    public double EndBeat;
    public double SlotPos;
    public int Open;
    public int Warped;
}
