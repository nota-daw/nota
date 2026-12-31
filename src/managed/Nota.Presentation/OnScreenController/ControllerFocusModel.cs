// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Controllers;

namespace Nota.Presentation.OnScreenController;

/// <param name="Identity">Stays with the device when its place in the chain changes; 0 when unknown.</param>
public sealed record FocusDevice(DeviceAddress Address, int Pages, ulong Identity = 0);

/// <summary>A track the controller can show, its devices in chain order.</summary>
public sealed record FocusTrack(int Id, IReadOnlyList<FocusDevice> Devices);

/// <summary>What the on-screen controller shows: a track, one of its devices and a page of it
/// (specs/151 R6). It always keeps its own page, since Nota has one only while a hardware
/// controller is connected. With <see cref="Follow"/> on, what Nota selects comes in through
/// <see cref="Take"/> and what is stepped here goes out through <see cref="Stepped"/>.</summary>
public sealed class ControllerFocusModel
{
    private IReadOnlyList<FocusTrack> _tracks = [];
    private (int TrackId, DeviceAddress? Device, int? Page) _nota;

    /// <summary>0 when the project has no tracks.</summary>
    public int TrackId { get; private set; }

    /// <summary>Null when the track has no devices.</summary>
    public DeviceAddress? Device { get; private set; }

    public int Page { get; private set; }
    public bool Follow { get; private set; } = true;

    /// <summary>The track is about to change: end its notes, centre its wheel, lift its pedal.</summary>
    public event Action<int>? Leaving;

    /// <summary>The track, the device or the page changed.</summary>
    public event Action? Changed;

    /// <summary>The user stepped here with Follow on: Nota goes along.</summary>
    public event Action? Stepped;

    public bool CanStepTrack(int by) => Has(_tracks.Count, TrackIndex + by);
    public bool CanStepDevice(int by) => Has(Devices.Count, DeviceIndex + by);
    public bool CanStepPage(int by) => Has(PageCount, Page + by);

    public int DeviceCount => Devices.Count;
    public int DeviceIndex => IndexOf(Devices, Device);
    public int PageCount => DeviceIndex is >= 0 and var i ? Devices[i].Pages : 0;

    public void StepTrack(int by)
    {
        if (CanStepTrack(by)) Step(_tracks[TrackIndex + by].Id, null, 0);
    }

    public void StepDevice(int by)
    {
        if (CanStepDevice(by)) Step(TrackId, Devices[DeviceIndex + by].Address, 0);
    }

    public void StepPage(int by) => SetPage(Page + by);

    public void SetPage(int page)
    {
        if (Has(PageCount, page)) Step(TrackId, Device, page);
    }

    /// <summary>Follow on takes Nota's track, device and page at once; off keeps what is shown.</summary>
    public void SetFollow(bool on)
    {
        Follow = on;
        if (on) Take(_nota.TrackId, _nota.Device, _nota.Page);
    }

    /// <summary>What Nota has selected. <paramref name="page"/> is null without a hardware controller.</summary>
    public void Take(int trackId, DeviceAddress? device, int? page)
    {
        var before = _nota;
        _nota = (trackId, device, page);
        if (!Follow || IndexOf(trackId) < 0) return;
        bool sameTrack = trackId == TrackId;
        // Nota has no selection for the track itself (specs/163). It is left only for a device picked
        // there: not for the one a track has selected from the start, nor when Nota says the same again.
        bool picked = trackId == before.TrackId ? device != before.Device : device is not null && !Opening(trackId, device);
        if (page is null && !picked && (!sameTrack || Device?.Section == FocusSection.Track)) device = null;
        if (device is { Rack: not null }) device = device with { Rack = null };   // shown as its rack, as on the phone
        var target = device ?? (sameTrack ? Device : null);
        bool same = sameTrack && target == Device;
        Show(trackId, target, page ?? (same ? Page : 0));
    }

    /// <summary>The project's tracks and devices as they are now. What was shown and still exists
    /// stays; a track that has gone gives way to its neighbour.</summary>
    public void Update(IReadOnlyList<FocusTrack> tracks)
    {
        int id = TrackId;
        if (!tracks.Any(t => t.Id == id)) id = Neighbour(tracks);
        ulong identity = DeviceIndex is >= 0 and var i ? Devices[i].Identity : 0;
        _tracks = tracks;
        if (id != TrackId) Show(id, null, 0);
        else if (identity == 0) Show(id, Device, Page);
        else Show(id, Devices.FirstOrDefault(d => d.Identity == identity)?.Address, Page);   // it may have moved
    }

    // The nearest of the old list's tracks that is still there, the later one first.
    private int Neighbour(IReadOnlyList<FocusTrack> now)
    {
        int at = TrackIndex;
        if (at < 0) return now.Count > 0 ? now[0].Id : 0;
        var left = now.Select(t => t.Id).ToHashSet();
        for (int d = 1; d < _tracks.Count; d++)
            foreach (int i in new[] { at + d, at - d })
                if (Has(_tracks.Count, i) && left.Contains(_tracks[i].Id)) return _tracks[i].Id;
        return now.Count > 0 ? now[0].Id : 0;   // another project
    }

    private void Step(int trackId, DeviceAddress? device, int page)
    {
        Show(trackId, device, page);
        if (Follow) Stepped?.Invoke();
    }

    private void Show(int trackId, DeviceAddress? device, int page)
    {
        var devices = IndexOf(trackId) is >= 0 and var t ? _tracks[t].Devices : [];
        int i = IndexOf(devices, device);
        if (i < 0)
        {
            // A new track, or a device that has gone: the instrument, else the track itself.
            i = DeviceWalk.Landing([.. devices.Select(d => d.Address)]);
            page = 0;
        }
        DeviceAddress? shown = i < 0 ? null : devices[i].Address;
        page = i < 0 ? 0 : Math.Clamp(page, 0, Math.Max(0, devices[i].Pages - 1));
        if (trackId == TrackId && shown == Device && page == Page) return;
        if (trackId != TrackId && TrackId != 0) Leaving?.Invoke(TrackId);
        (TrackId, Device, Page) = (trackId, shown, page);
        Changed?.Invoke();
    }

    // The device Nota selects by itself on a track without an instrument: the first in the chain.
    private bool Opening(int trackId, DeviceAddress device)
    {
        var devices = _tracks[IndexOf(trackId)].Devices;
        return devices.Count > 1 && devices[0].Address.Section == FocusSection.Track && devices[1].Address == device
            && !devices.Any(d => d.Address.Section == FocusSection.Instrument);
    }

    private IReadOnlyList<FocusDevice> Devices => TrackIndex is >= 0 and var i ? _tracks[i].Devices : [];
    private int TrackIndex => IndexOf(TrackId);

    private int IndexOf(int trackId)
    {
        for (int i = 0; i < _tracks.Count; i++) if (_tracks[i].Id == trackId) return i;
        return -1;
    }

    private static int IndexOf(IReadOnlyList<FocusDevice> devices, DeviceAddress? address)
    {
        for (int i = 0; i < devices.Count; i++) if (devices[i].Address == address) return i;
        return -1;
    }

    private static bool Has(int count, int index) => index >= 0 && index < count;
}
