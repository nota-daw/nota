// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class Transport
{
    public void SetTimeSignature(int numerator, int denominator) => EngineException.Check(
        NativeMethods.SetTimeSignature(_engine.Handle, numerator, denominator), nameof(SetTimeSignature));

    /// <summary>Set signature markers in increasing bar order, starting at bar zero.</summary>
    public bool TrySetMeterMarkers(ReadOnlySpan<MeterMarker> markers)
    {
        Span<NativeMeterMarker> native = markers.Length <= 64
            ? stackalloc NativeMeterMarker[markers.Length] : new NativeMeterMarker[markers.Length];
        for (int i = 0; i < markers.Length; i++)
        {
            MeterMarker marker = markers[i];
            native[i] = new NativeMeterMarker(marker.Bar, marker.Numerator, marker.Denominator,
                marker.ClickCount, marker.ClickAccents, marker.GridCount, marker.GridAccents);
        }
        return TrySetNativeMeterMarkers(native);
    }

    public MeterMarker[] GetMeterMarkers()
    {
        EngineHandle handle = _engine.Handle;
        var markers = new MeterMarker[NativeMethods.MeterMarkerCount(handle)];
        for (int i = 0; i < markers.Length; i++)
        {
            EngineException.Check(NativeMethods.GetMeterMarker(handle, i, out var value), nameof(GetMeterMarkers));
            markers[i] = new MeterMarker(value.Bar, value.Numerator, value.Denominator,
                value.ClickCount, value.ClickAccents, value.GridCount, value.GridAccents);
        }
        return markers;
    }

    internal unsafe bool TrySetNativeMeterMarkers(ReadOnlySpan<NativeMeterMarker> markers)
    {
        fixed (NativeMeterMarker* pointer = markers)
        {
            var result = NativeMethods.SetMeterMarkers(_engine.Handle, pointer, markers.Length);
            if (result == EngineResult.InvalidArg) return false;
            EngineException.Check(result, nameof(TrySetMeterMarkers));
            return true;
        }
    }
}

/// <summary>Time signature and optional metronome and rhythmic-grid accents from a zero-based bar.</summary>
public readonly record struct MeterMarker(int Bar, int Numerator, int Denominator, int ClickCount = 0,
    ulong ClickAccents = 0, int GridCount = 0, uint GridAccents = 0);
