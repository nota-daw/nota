// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The devices that wait to be allowed, for the project's trust bar (IDeviceTrust).

namespace Nota.Scripting.Devices;

public sealed partial class CustomDeviceService : IDeviceTrust
{
    IReadOnlyList<WaitingDevice> IDeviceTrust.Waiting() => Devices().Where(x => NeedsTrust(x.Track, x.Device, x.Chain))
        .Select(x => new WaitingDevice(x.Track, x.Device, x.Chain, _custom.GetDeviceDisplayName(x.Track, x.Device, x.Chain))).ToList();

    void IDeviceTrust.Allow(WaitingDevice device) => Allow(device.Track, device.Device, device.Chain);
}
