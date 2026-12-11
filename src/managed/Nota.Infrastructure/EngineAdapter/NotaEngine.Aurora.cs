// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    public bool AuroraSetTable(int trackId, int osc, AuroraWavetable table, bool undoable = true) =>
        FindAurora(trackId)?.SetTable(osc, table, undoable) ?? false;

    public bool AuroraClearTable(int trackId, int osc) => FindAurora(trackId)?.ClearTable(osc) ?? false;

    public bool AuroraSetSource(int trackId, int osc, bool useCustom, bool undoable = false) =>
        FindAurora(trackId)?.SetSource(osc, useCustom, undoable) ?? false;

    public bool AuroraSetMissing(int trackId, int osc, string name) => FindAurora(trackId)?.SetMissing(osc, name) ?? false;

    public bool TryGetAuroraTableInfo(int trackId, int osc, out AuroraWavetableInfo info)
    {
        if (FindAurora(trackId) is { } aurora)
            return aurora.TryGetTableInfo(osc, out info);
        info = default;
        return false;
    }

    public float[] AuroraTableRead(int trackId, int osc) => FindAurora(trackId)?.ReadTable(osc) ?? [];

    public float[] AuroraTablePreview(int trackId, int osc, int repFrames, int gridFrames, int points) =>
        FindAurora(trackId)?.ReadTablePreview(osc, repFrames, gridFrames, points) ?? [];

    public byte[] AuroraState(int trackId, bool includeTables) => FindAurora(trackId)?.GetState(includeTables) ?? [];

    private TrackAurora? FindAurora(int trackId)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Aurora;
    }
}
