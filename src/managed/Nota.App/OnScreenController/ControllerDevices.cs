// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Nota.Application.Controllers;
using Nota.Application.Displays;
using Nota.Engine;
using Nota.Presentation.OnScreenController;

namespace Nota.App.OnScreenController;

/// <summary>The devices the on-screen controller shows (specs/151 R5): their pages, knobs and
/// display picture, all from the code Nota Remote uses.</summary>
internal sealed class ControllerDevices(TrackCollection tracks, Mixer mixer, AutomationController automation, DisplaySession display, Func<IDevicePageSource?> pages)
{
    // A renamed macro or an edited page changes nothing that Shape reads.
    private const long KeepMs = 1000;

    private sealed record Walk(string Shape, long At, IReadOnlyList<WalkedDevice> Devices, IReadOnlyList<(FocusedDevice Device, ulong Swapped)> Resolved)
    {
        // A knob turns the note values once its Sync is on (specs/163 FR-026). Asked after Shape: the devices are there.
        public bool KnobsStand => Resolved.All(r => r.Device.Swapped() == r.Swapped);
    }

    private readonly Dictionary<int, Walk> _walks = [];
    private long _project = mixer.ProjectGeneration;

    /// <summary>Another number for every project that is opened.</summary>
    public long Project => mixer.ProjectGeneration;

    /// <summary>A track for the focus model. Its devices are read only if the model asks for them.</summary>
    public FocusTrack Track(int id) => new(id, new LazyDevices(() => [.. Of(id).Select(d => new FocusDevice(d.Address, d.Pages.Count, Identity(d.Address)))]));

    /// <summary>The track's devices in chain order, with their pages.</summary>
    public IReadOnlyList<WalkedDevice> Of(int trackId)
    {
        if (_project != mixer.ProjectGeneration)
        {
            _project = mixer.ProjectGeneration;
            _walks.Clear();
            display.Clear();
        }
        if (trackId <= 0 || tracks.FindById(trackId) is not { } track) return [];
        string shape = Shape(track);
        long now = Environment.TickCount64;
        if (_walks.TryGetValue(trackId, out var walk) && walk.Shape == shape && now - walk.At < KeepMs && walk.KnobsStand) return walk.Devices;
        var resolved = new List<(FocusedDevice, ulong)>();
        FocusedDevice? Resolve(DeviceAddress a)
        {
            var device = FocusedDevice.Build(tracks, a, pages());
            if (device is not null) resolved.Add((device, device.Swapped()));
            return device;
        }
        walk = new(shape, now, DeviceWalk.For(track, Resolve, new WalkSurface(tracks.ReturnCount, display.Pads)), resolved);
        _walks[trackId] = walk;
        return walk.Devices;
    }

    public WalkedDevice? At(DeviceAddress? address) => address is null ? null : Of(address.TrackId).FirstOrDefault(d => d.Address == address);

    /// <summary>The page's picture as RLE4; the same array until it changes.</summary>
    public byte[]? Picture(WalkedDevice device, int page)
    {
        display.NextTick();
        display.Expire();
        return display.Render(device, page).Bytes;
    }

    public double Read(ControlParam p) => ControlParams.Get(tracks.FindById(p.TrackId), p);
    public string Text(ControlParam p, double norm) => ControlParams.Text(tracks.FindById(p.TrackId), p, norm);

    public double Default(ControlParam p)
    {
        if (tracks.FindById(p.TrackId) is not { Devices: var d } track) return double.NaN;
        return p.Kind switch
        {
            ControlParamKind.DeviceParam => Norm(d.GetAudioEffectParameterDefault(p.DeviceIndex, p.ParamIndex),
                d.GetAudioEffectParameterMin(p.DeviceIndex, p.ParamIndex), d.GetAudioEffectParameterMax(p.DeviceIndex, p.ParamIndex)),
            ControlParamKind.MidiParam => Norm(d.GetMidiEffectParameterDefault(p.DeviceIndex, p.ParamIndex),
                d.GetMidiEffectParameterMin(p.DeviceIndex, p.ParamIndex), d.GetMidiEffectParameterMax(p.DeviceIndex, p.ParamIndex)),
            ControlParamKind.PluginParam => d.GetPluginParameterDefault(p.DeviceIndex, p.ParamIndex),
            ControlParamKind.RackMacro => double.NaN,
            ControlParamKind.PadInstrument => track.Rack.GetChainInstrumentParameterDefault(p.DeviceIndex, p.ParamIndex),
            _ => ControlParams.MixDefault(p.Kind),
        };
        static double Norm(float value, float min, float max) => max > min ? Math.Clamp((value - min) / (max - min), 0, 1) : double.NaN;
    }

    /// <summary>The text of a plug-in's value can only be read while the parameter has it. Sets the
    /// value without undo or automation, for a moment, so a typed value can be looked up.</summary>
    public string Probe(ControlParam p, double norm)
    {
        if (p.Kind == ControlParamKind.PluginParam) tracks.FindById(p.TrackId)?.Devices.SetPluginParameter(p.DeviceIndex, p.ParamIndex, (float)norm);
        return Text(p, norm);
    }

    public KnobGesture Grab(WalkedDevice device, int page, int knob, ControlParam p) => new(this, device, page, knob, p);

    // What sits at an address, whatever its place in the chain; 0 when nothing does.
    private ulong Identity(DeviceAddress a)
    {
        if (tracks.FindById(a.TrackId)?.Devices is not { } d) return 0;
        if (a.Section == FocusSection.Track) return ulong.MaxValue;   // one to a track, and it never goes
        return a.Section switch
        {
            FocusSection.Instrument => (ulong)d.InstrumentId,
            FocusSection.Audio => a.Index < d.AudioEffectCount ? (ulong)d.GetAudioEffectId(a.Index) : 0,
            _ => a.Index < d.MidiEffectCount ? d.GetMidiEffectIdentity(a.Index) : 0,
        };
    }

    // What the walk reads. A Drum Rack's Pad page has the knobs of the pad that was struck last.
    private string Shape(Track track)
    {
        var d = track.Devices;
        var s = new System.Text.StringBuilder();
        s.Append(tracks.ReturnCount).Append('/');
        if (d.InstrumentKind == DeviceWalk.DrumRackKind)
        {
            int pad = display.Pads.Shown(track);
            s.Append(pad);
            if (pad >= 0) s.Append(',').Append(track.Rack.GetChainInstrumentKind(pad)).Append(',').Append(track.Rack.GetChainInstrumentParameterCount(pad));
            s.Append('/');
        }
        s.Append(d.InstrumentKind).Append(':').Append(d.InstrumentId).Append(':').Append(d.GetPluginParameterCount(-1));
        for (int m = 0, n = d.MidiEffectCount; m < n; m++) s.Append("|m").Append(d.GetMidiEffectIdentity(m)).Append(':').Append(d.GetMidiEffectKind(m));
        for (int a = 0, n = d.AudioEffectCount; a < n; a++) s.Append("|a").Append(d.GetAudioEffectId(a)).Append(':').Append(d.GetPluginParameterCount(a));
        return s.ToString();
    }

    /// <summary>A knob in the hand: one undo step however far it turns (FR-016). It keeps the
    /// parameter it started on, and ends by itself when the device goes or moves.</summary>
    internal sealed class KnobGesture
    {
        private readonly ControllerDevices _owner;
        private readonly WalkedDevice _device;
        private readonly int _page, _knob, _undo;
        private readonly ControlParam _param;
        private readonly ulong _identity;
        private readonly long _project;

        public KnobGesture(ControllerDevices owner, WalkedDevice device, int page, int knob, ControlParam param)
        {
            (_owner, _device, _page, _knob, _param) = (owner, device, page, knob, param);
            _identity = Identity();
            var track = owner.Tracks.FindById(param.TrackId);
            ControlParams.Begin(track, param);
            if (ControlParams.OfPad(param)) owner.Display.Pads.Hold(param.TrackId, this);   // the page keeps this pad
            _project = owner.Mixer.ProjectGeneration;
            _undo = ControlParams.UndoTarget(param) is { } target ? owner.Mixer.BeginMixGesture(target) : 0;
        }

        public ControlParam Param => _param;

        // A pad's knob belongs to the pad: its chain may move or go while the rack stays.
        private ulong Identity() => !ControlParams.OfPad(_param) ? _owner.Identity(_device.Address)
            : _owner.Tracks.FindById(_param.TrackId) is { } track && _param.DeviceIndex < track.Rack.ChainCount
                ? (ulong)track.Devices.EffectRackAt(-1).GetChainId(_param.DeviceIndex) : 0;

        /// <summary>False when the device is no longer there; the gesture is over then.</summary>
        public bool Turn(double norm)
        {
            if (!_owner.Mixer.IsCurrentProject(_project) || _identity != Identity()
                || _owner.Tracks.FindById(_param.TrackId) is not { } track) return false;
            ControlParams.Set(_owner.Automation, track, _param, norm);
            _owner.Display.Turned(_device, _page, _knob);
            return true;
        }

        public void End()
        {
            _owner.Display.Pads.Release(this);
            if (_owner.Mixer.IsCurrentProject(_project)) _owner.Mixer.EndMixGesture(_undo);
        }
    }

    private Mixer Mixer => mixer;
    private TrackCollection Tracks => tracks;
    private AutomationController Automation => automation;
    private DisplaySession Display => display;

    // Reading a plug-in's pages takes a while: not for every track of the project, several times a second.
    private sealed class LazyDevices(Func<IReadOnlyList<FocusDevice>> read) : IReadOnlyList<FocusDevice>
    {
        private readonly Lazy<IReadOnlyList<FocusDevice>> _list = new(read);
        public FocusDevice this[int index] => _list.Value[index];
        public int Count => _list.Value.Count;
        public IEnumerator<FocusDevice> GetEnumerator() => _list.Value.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
