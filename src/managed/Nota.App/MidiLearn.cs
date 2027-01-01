// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// MIDI Learn — map a hardware controller's CCs/notes, or a gamepad button, stick
// or trigger, onto Nota's on-screen controls. The mapping *target* reuses the engine's automation addressing
// (track + AutomationTarget + device/param index) plus a few globals (master
// volume, transport, per-track mute/solo), so an incoming MIDI message can be
// applied straight through the existing engine setters, whether or not the
// control's card is on screen.
//
// A control opts in by carrying a MidiBinding attached property; that's all a
// build site needs. The learn overlay finds those bindings by walking the visual
// tree while armed, and MidiLearnService owns the mapping table, the learn state
// machine, and the per-tick drain/apply of native MIDI events. Gamepad buttons are
// fed into the same machine by MainWindow.Gamepad, so one table holds both.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App;

/// <summary>What a mapping listens to: a CC (continuous), a MIDI note (a controller
/// pad/button), a gamepad control, or a Nota Remote phone control (a macro knob, an XY axis,
/// a tilt axis — id in <see cref="Nota.Application.Remote.PhoneControls"/>). Gamepad sources ride the same table and the same
/// apply path — a button edge is just a 0/127 momentary source.</summary>
public enum MidiSourceKind { Cc = 0, Note = 1, Gamepad = 2, Phone = 3 }

/// <summary>The gamepad's mappable controls, flattened into one id space so a mapping
/// needs no extra field to say which kind it is. Buttons keep the ids the native queue
/// emits (1..N HID usage, d-pad sentinels at -1000); the six continuous axes sit below
/// them at -2000. A mapping stores the id in <see cref="MidiMapping.Number"/>.</summary>
public static class GamepadControls
{
    private const int AxisBase = -2000;

    public static int AxisId(GamepadAxis axis) => AxisBase - (int)axis;
    public static bool IsAxis(int controlId) => controlId <= AxisBase && controlId > AxisBase - (int)GamepadAxis.Count;
    public static GamepadAxis Axis(int controlId) => (GamepadAxis)(AxisBase - controlId);

    /// <summary>Where an idle control sits, in the 0..127 scale the engine reports:
    /// a spring-centred stick returns to the middle, a trigger falls back to zero.
    /// Used to tell a deliberate move from a control settling back to rest.</summary>
    public static int Rest(int controlId)
        => IsAxis(controlId) && Axis(controlId) is not (GamepadAxis.LeftTrigger or GamepadAxis.RightTrigger) ? 64 : 0;

    public static string Name(int controlId)
    {
        if (IsAxis(controlId))
            return Axis(controlId) switch
            {
                GamepadAxis.LeftX => Loc.T("midi_learn.left_stick"),
                GamepadAxis.LeftY => Loc.T("midi_learn.left_stick_2"),
                GamepadAxis.RightX => Loc.T("midi_learn.right_stick"),
                GamepadAxis.RightY => Loc.T("midi_learn.right_stick_2"),
                GamepadAxis.LeftTrigger => Loc.T("midi_learn.left_trigger"),
                _ => Loc.T("midi_learn.right_trigger"),
            };
        return (GamepadButton)controlId switch
        {
            GamepadButton.DpadUp => "D-pad ↑",
            GamepadButton.DpadDown => "D-pad ↓",
            GamepadButton.DpadLeft => "D-pad ←",
            GamepadButton.DpadRight => "D-pad →",
            _ => Loc.F("midi_learn.button", controlId),
        };
    }
}

/// <summary>What a mapping drives. The first three mirror <see cref="AutomationTarget"/>;
/// the rest are Nota globals with no automation lane.</summary>
public enum MidiTargetKind
{
    DeviceParam, PluginParam, MidiDeviceParam,
    TrackVolume, TrackPan, TrackMute, TrackSolo,
    MasterVolume, TransportPlay, TransportStop, TransportRecord,
    // Rack controls. DeviceIndex encodes the rack: -1 = the track's Instrument Rack,
    // >= 0 = an Audio Effect Rack device at that index, <= MidiEffectRack.AddressBase (−1000) − mi =
    // the MIDI Effect Rack at MIDI effect index mi. ParamIndex = chain (or unused).
    RackVolume, RackChainGain, RackChainMute, RackChainSolo,
    // Cue (specs/089): a track's Cue toggle and the Cue mix's level. Appended: saved as ints.
    TrackCue, CueVolume,
    // Controller roles (specs/051). Appended: the integer values are persisted in midimap.json.
    TransportLoop, TransportRewind, TransportForward, TrackArm, TrackSelect,
    TrackSend,   // ParamIndex = send bus
    // A device inside a rack (specs/051, research R10): DeviceIndex = the rack as above (−1
    // Instrument Rack, ≥ 0 Audio Effect Rack, ≤ MidiEffectRack.AddressBase − mi MIDI Effect Rack), ParamIndex =
    // the parameter, Sub = the chain (and for a chain device its slot, see MidiTarget.ChainSlot).
    RackChainDeviceParam, RackChainInstrumentParam,
    // Session launch buttons (#601). Appended: saved as ints. A slot is its track (TrackId) and its
    // row (ParamIndex); a scene is its row (ParamIndex) alone. A row is a position in the grid, as
    // on a pad grid: a mapping drives whatever slot or scene sits at that row.
    SessionSlotLaunch, SessionSceneLaunch,
    // These are also persisted as ints. Append future kinds after them.
    NestedRackDeviceParam, RhythmVoiceDeviceParam, NestedRackInstrumentParam,
    // A user tool (specs/127 T039). Appended: saved as an int, with the tool's stable id in
    // midimap.json's Key so a rename keeps the mapping. A note or button runs it with its
    // defaults; a CC sets its first number parameter.
    UserTool,
    // A CV node's field (specs/164). Appended: saved as an int. DeviceIndex = the node's id on its
    // track (its position in midimap.json: ids change on load), ParamIndex = the field.
    ModulatorParam,
}

/// <summary>Stable identity of a mappable control. TrackId is a runtime engine id;
/// persistence translates it to/from a track position (see the project DTOs).</summary>
public readonly record struct MidiTarget(MidiTargetKind Kind, int TrackId, int DeviceIndex, int ParamIndex, int Sub = -1, string? Key = null)
{
    /// <summary>A user tool, by its stable id (specs/127 T039).</summary>
    public static MidiTarget UserTool(Guid id) => new(MidiTargetKind.UserTool, -1, -1, -1, -1, id.ToString("N"));

    /// <summary>A rack chain device's parameter: chain and slot packed in <see cref="Sub"/>.</summary>
    public static MidiTarget RackChainDeviceParam(int track, int rack, int chain, int slot, int p)
        => new(MidiTargetKind.RackChainDeviceParam, track, rack, p, chain * 1024 + slot);
    /// <summary>A rack chain instrument's parameter (normalized 0..1).</summary>
    public static MidiTarget RackChainInstrumentParam(int track, int rack, int chain, int p)
        => new(MidiTargetKind.RackChainInstrumentParam, track, rack, p, chain);
    /// <summary>The chain and slot of a <see cref="MidiTargetKind.RackChainDeviceParam"/>.</summary>
    public (int Chain, int Slot) ChainSlot => (Sub / 1024, Sub % 1024);

    /// <summary>An effect on a pad of a Drum Rack nested in an Instrument Rack chain.</summary>
    public static MidiTarget NestedRackDeviceParam(int track, int parentChain, int pad, int slot, int parameter)
        => new(MidiTargetKind.NestedRackDeviceParam, track, parentChain, parameter, pad * 1024 + slot);

    public static MidiTarget NestedRackInstrumentParam(int track, int parentChain, int pad, int parameter)
        => new(MidiTargetKind.NestedRackInstrumentParam, track, parentChain, parameter, pad);

    /// <summary>An effect on a Nota Rhythm voice.</summary>
    public static MidiTarget RhythmVoiceDeviceParam(int track, int voice, int slot, int parameter)
        => new(MidiTargetKind.RhythmVoiceDeviceParam, track, voice, parameter, slot);

    public static MidiTarget DeviceParam(int track, int dev, int p) => new(MidiTargetKind.DeviceParam, track, dev, p);
    public static MidiTarget PluginParam(int track, int dev, int p) => new(MidiTargetKind.PluginParam, track, dev, p);
    public static MidiTarget MidiDeviceParam(int track, int dev, int p) => new(MidiTargetKind.MidiDeviceParam, track, dev, p);
    public static MidiTarget ModulatorParam(int track, int modulator, int field) => new(MidiTargetKind.ModulatorParam, track, modulator, field);
    public static MidiTarget TrackVolume(int track) => new(MidiTargetKind.TrackVolume, track, -1, -1);
    public static MidiTarget TrackPan(int track) => new(MidiTargetKind.TrackPan, track, -1, -1);
    public static MidiTarget TrackMute(int track) => new(MidiTargetKind.TrackMute, track, -1, -1);
    public static MidiTarget TrackSolo(int track) => new(MidiTargetKind.TrackSolo, track, -1, -1);
    public static MidiTarget TrackCue(int track) => new(MidiTargetKind.TrackCue, track, -1, -1);
    public static readonly MidiTarget CueVolume = new(MidiTargetKind.CueVolume, -1, -1, -1);
    public static readonly MidiTarget MasterVolume = new(MidiTargetKind.MasterVolume, -1, -1, -1);
    public static readonly MidiTarget TransportPlay = new(MidiTargetKind.TransportPlay, -1, -1, -1);
    public static readonly MidiTarget TransportStop = new(MidiTargetKind.TransportStop, -1, -1, -1);
    public static readonly MidiTarget TransportRecord = new(MidiTargetKind.TransportRecord, -1, -1, -1);
    // Rack controls (di = -1 Instrument Rack / >= 0 Audio Effect Rack device index /
    // MidiEffectRack.AddressBase − mi MIDI Effect Rack).
    public static MidiTarget RackVolume(int track, int di) => new(MidiTargetKind.RackVolume, track, di, -1);
    public static MidiTarget RackChainGain(int track, int di, int chain) => new(MidiTargetKind.RackChainGain, track, di, chain);
    public static MidiTarget RackChainMute(int track, int di, int chain) => new(MidiTargetKind.RackChainMute, track, di, chain);
    public static MidiTarget RackChainSolo(int track, int di, int chain) => new(MidiTargetKind.RackChainSolo, track, di, chain);
    public static readonly MidiTarget TransportLoop = new(MidiTargetKind.TransportLoop, -1, -1, -1);
    public static readonly MidiTarget TransportRewind = new(MidiTargetKind.TransportRewind, -1, -1, -1);
    public static readonly MidiTarget TransportForward = new(MidiTargetKind.TransportForward, -1, -1, -1);
    public static MidiTarget TrackArm(int track) => new(MidiTargetKind.TrackArm, track, -1, -1);
    public static MidiTarget TrackSelect(int track) => new(MidiTargetKind.TrackSelect, track, -1, -1);
    public static MidiTarget TrackSend(int track, int bus) => new(MidiTargetKind.TrackSend, track, -1, bus);
    public static MidiTarget SessionSlotLaunch(int track, int scene) => new(MidiTargetKind.SessionSlotLaunch, track, -1, scene);
    /// <summary>The same slot after the Session's rows moved; row −1 when its row was deleted.</summary>
    public MidiTarget AfterRowsMoved(Func<int, int> map) => Kind == MidiTargetKind.SessionSlotLaunch ? this with { ParamIndex = map(ParamIndex) } : this;
    public static MidiTarget SessionSceneLaunch(int scene) => new(MidiTargetKind.SessionSceneLaunch, -1, -1, scene);

    /// <summary>True for on/off targets (buttons) — applied as a trigger, not a value.</summary>
    public bool IsButton => Kind is MidiTargetKind.TrackMute or MidiTargetKind.TrackSolo or MidiTargetKind.TrackCue
        or MidiTargetKind.TransportPlay or MidiTargetKind.TransportStop or MidiTargetKind.TransportRecord
        or MidiTargetKind.RackChainMute or MidiTargetKind.RackChainSolo
        or MidiTargetKind.TransportLoop or MidiTargetKind.TransportRewind or MidiTargetKind.TransportForward
        or MidiTargetKind.TrackArm or MidiTargetKind.TrackSelect
        or MidiTargetKind.SessionSlotLaunch or MidiTargetKind.SessionSceneLaunch;
}

/// <summary>Attached to a control so the learn overlay can find it and label it, and
/// so an applied value can move the control's visuals live. Only <see cref="Target"/>
/// is required — apply-to-engine works from the target alone.</summary>
public sealed class MidiBinding
{
    public MidiTarget Target { get; }
    public string Name { get; }
    /// <summary>Optional: push a normalized 0..1 value to the control's visuals.</summary>
    public Action<double>? SetNormalized { get; }

    public MidiBinding(MidiTarget target, string name, Action<double>? setNormalized = null)
    { Target = target; Name = name ?? ""; SetNormalized = setNormalized; }
}

/// <summary>Implemented by a single custom-drawn control that packs several mappable
/// params (e.g. an ADSR editor or an XY filter pad) with no separate knobs. While armed,
/// the overlay highlights + hit-tests each returned region instead of the whole control,
/// so every param inside gets its own learn target. Rects are in the control's own
/// coordinate space.</summary>
public interface IMidiLearnRegions
{
    System.Collections.Generic.IReadOnlyList<(Rect rect, MidiTarget target, string name)> GetMidiLearnRegions();
}

/// <summary>Host for the <c>MidiLearn.Binding</c> attached property.</summary>
public static class MidiLearn
{
    public static readonly AttachedProperty<MidiBinding?> BindingProperty =
        AvaloniaProperty.RegisterAttached<Control, MidiBinding?>("Binding", typeof(MidiLearn));

    // Every bound control gets an automation marker (specs/138), from its first binding on.
    static MidiLearn() => BindingProperty.Changed.AddClassHandler<Control>((c, e) =>
    {
        if (e.OldValue is null && e.NewValue is not null) AutomationMarkers.Register(c);
    });

    public static MidiBinding? GetBinding(Control c) => c.GetValue(BindingProperty);
    public static void SetBinding(Control c, MidiBinding? v) => c.SetValue(BindingProperty, v);

    /// <summary>Convenience: tag <paramref name="c"/> as mappable to <paramref name="target"/>.</summary>
    public static void Bind(Control c, MidiTarget target, string name, Action<double>? setNormalized = null)
        => SetBinding(c, new MidiBinding(target, name, setNormalized));
}

/// <summary>One learned control → MIDI source mapping.</summary>
public sealed class MidiMapping
{
    public MidiTarget Target { get; init; }
    public string DisplayName { get; set; } = "";
    public MidiSourceKind SourceKind { get; init; }
    public int Channel { get; init; }         // 0..15 (unused, and always 0, for Gamepad)
    public int Number { get; init; }          // CC number, note pitch, or GamepadControls id
    /// <summary>Phone XY / tilt: the track whose phone drives it (0 = any track — the macros,
    /// and XY mappings learned before they were per track).</summary>
    public int ScopeTrackId { get; init; }
    public double RangeMin { get; set; }       // normalized output floor
    public double RangeMax { get; set; } = 1;  // normalized output ceiling
    public bool Invert { get; set; }

    /// <summary>The control's name, alone and in full.</summary>
    public MidiSourceLabel SourceLabel => SourceKind switch
    {
        MidiSourceKind.Cc => new(Loc.F("midi_map.cc", Number), $"CC {Number} · ch{Channel + 1}"),
        MidiSourceKind.Gamepad when GamepadControls.Name(Number) is var name => new(name, Loc.F("midi_learn.pad", name)),
        MidiSourceKind.Phone when Nota.Application.Remote.PhoneControls.Name(Number) is var name => new(name, Loc.F("midi_learn.phone", name)),
        _ => new(Loc.F("midi_map.note", Number), Loc.F("midi_learn.note_ch", Number, Channel + 1)),
    };
}

/// <summary>What a mapping's source is called: <paramref name="Name"/> where its type and channel
/// are shown apart (the MIDI Map tab), <paramref name="Full"/> where the text stands alone.</summary>
public readonly record struct MidiSourceLabel(string Name, string Full);
