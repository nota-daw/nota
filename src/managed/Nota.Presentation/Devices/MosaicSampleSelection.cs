// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Presentation.Devices;

// A zone may share a sample with another zone. A reload can also replace
// the contents of a sample without changing its id.
public sealed class MosaicSampleSelection(Action<long> load)
{
    private (int Zone, long Sample) _current = (-1, 0);

    public void Update(int zone, long sample)
    {
        if (_current == (zone, sample)) return;
        _current = (zone, sample);
        load(sample);
    }

    public void Invalidate() => _current.Sample = -1;
}
