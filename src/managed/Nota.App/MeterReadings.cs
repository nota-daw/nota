// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.App;

/// <summary>Gives the library's meters a reading of the engine.</summary>
internal static class MeterReadings
{
    public static void Push(this MeterBar meter, Nota.Engine.StereoMeter reading) => meter.Push(reading.PeakLeft, reading.PeakRight);

    public static void Push(this MeterFader meter, Nota.Engine.StereoMeter reading) => meter.Push(reading.PeakLeft, reading.PeakRight);
}
