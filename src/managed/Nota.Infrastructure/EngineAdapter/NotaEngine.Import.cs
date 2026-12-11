// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    public double AutoWarpClipAtBpm(int trackId, int clipIndex, double bpm)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Clips.AutoWarp(clipIndex, bpm) ?? 0;
    }
}
