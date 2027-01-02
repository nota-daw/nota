// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Applying phone commands, on the UI thread. The phone is one more controller: transport goes
// through Nota's transport view-model (so the bar mirrors it), faders and knobs are
// hardware-style gestures (latching automation while recording, an override otherwise), and a
// mapped control goes through MIDI Learn first, exactly like a gamepad stick.

using System.Text.Json;
using Nota.Application;
using Nota.Application.Controllers;
using Nota.Engine;

namespace Nota.Remote;

public sealed partial class RemoteHub
{
    private const float VolumeMax = 1.5f;   // track / master fader travel (VFader.Max)
    private static readonly TimeSpan FaderHold = TimeSpan.FromMilliseconds(700);
    // A pad's knob held still sends nothing, and its release can get lost: the pad is kept this long after a move.
    private const long PadHoldMs = 5000;

    // Faders a phone is moving right now: another phone sees "Anna has it" on that fader.
    private readonly Dictionary<int, (int Conn, string Name, long Until)> _heldFaders = new();

    private static bool NeedsControl(string t) => t is not ("track" or "follow" or "mfollow" or "sub" or "name");

    private void Apply(IRemoteHost host, RemoteClient c, RemoteCommand cmd)
    {
        if (NeedsControl(cmd.T) && Access() != RemoteAccess.Control)
        {
            Toast(c, "Nota lets this phone play notes only. Change it in Settings → Remote.");
            return;
        }

        switch (cmd.T)
        {
            case "art":
                ApplyArticulation(host, c, cmd);
                break;
            case "track":
                if (TrackExists(cmd.Id) && cmd.Id != c.TrackId)
                {
                    c.TrackId = cmd.Id;
                    c.Follow = false;
                    LandOnTrack(c);
                    _devicesDirty = true;
                }
                break;
            case "follow":
                c.Follow = cmd.On;
                if (cmd.On && host.SelectedTrackId > 0 && host.SelectedTrackId != c.TrackId) { c.TrackId = host.SelectedTrackId; LandOnTrack(c); }
                _devicesDirty = true;
                break;
            case "mfollow":
                // Macros follows the hardware controller, or stays where the phone puts it (specs/114).
                c.FollowController = cmd.On;
                if (cmd.On && ShowsDevicePage(c.Screen)) FollowFocus(c, host.ControllerFocus);
                c.SentScreenState = null;
                break;
            case "sub":
            {
                // Opening Macros after the controller moved it (specs/107) keeps that device: the
                // phone's index is its last pick. A sub on the screen already shown is a pick. The
                // index counts only for the track it was picked on (`id`, specs/114): a sub sent as
                // the phone learns of a new track still carries the old track's index.
                bool opening = cmd.S != c.Screen;
                // Macros and Controller show one page: going between them picks nothing (specs/167).
                bool samePage = opening && ShowsDevicePage(cmd.S) && ShowsDevicePage(c.Screen);
                // A phone that was sent no page yet has picked nothing: its track opens where it should.
                // An older client never names the track, and its first entry is a pick too.
                bool sameTrack = cmd.Id == c.TrackId || (cmd.Id <= 0 && (cmd.I > 0 || !c.PagedMacros));
                if (sameTrack && !samePage && !(opening && c.FollowedMacro))
                {
                    if (c.PagedMacros)
                    {
                        if (cmd.I != c.MacroDevice) { c.MacroDevice = Math.Max(0, cmd.I); c.MacroPage = 0; }
                    }
                    else
                    {
                        // An older client picks a page of the flat list (specs/114 keeps it).
                        var flat = FlatMacros(MacroDevicesFor(host, c));
                        if (cmd.I >= 0 && cmd.I < flat.Count) { c.MacroDevice = flat[cmd.I].Device; c.MacroPage = flat[cmd.I].Page; }
                        else LandOnTrack(c);
                    }
                }
                if (ShowsDevicePage(cmd.S)) c.FollowedMacro = false;
                // Another screen: no release of the held knobs comes (specs/163). The wheels are let go as
                // the message arrives, in order with the wheel messages around it.
                if (opening) EndDrag(c);
                c.Screen = cmd.S;
                c.SentScreenState = null;
                // Opening Macros catches up with a controller that went to another track meanwhile (specs/114).
                // Controller doesn't: it is a screen to play on, and opening it keeps the track.
                if (opening && cmd.S == "Macros") FollowFocus(c, host.ControllerFocus, trackOnly: true);
                _devicesDirty = true;
                break;
            }
            case "name":
                if (c.Device is { } d)
                {
                    Pairing.Rename(d.Id, cmd.S);
                    c.Name = RemotePairing.CleanName(cmd.S);
                    _devicesDirty = true;
                }
                break;

            // ---- transport ------------------------------------------------------
            case "play": host.Play(); break;
            case "stop": host.Stop(); break;
            case "rec": host.SetRecord(cmd.On); break;
            case "loop": host.SetLoop(cmd.On); break;
            case "met": host.SetMetronome(cmd.On); break;
            case "bpm": if (cmd.V is >= 20 and <= 300) host.SetBpm(Math.Round(cmd.V, 2)); break;
            case "seek": _engine.Transport.Seek(Math.Max(0, cmd.V)); break;
            case "loopRange":
                if (cmd.V2 > cmd.V)
                {
                    host.SetLoopRange(Math.Max(0, cmd.V), cmd.V2);
                    host.SetLoop(cmd.On);
                }
                break;
            case "undo":
                Toast(c, host.Undo() ? "Undone" : "Nothing to undo");
                break;

            // ---- mixer ----------------------------------------------------------
            case "vol" when FindTrack(cmd.Id) is { } volumeTrack:
                MixTouch(c, MixGestureTarget.Volume(cmd.Id), cmd.Phase, () =>   // opened before the automation write
                {
                    _engine.Automation.BeginWrite(volumeTrack, Nota.Engine.AutomationTarget.Volume, -1, -1, "", latch: true);
                    volumeTrack.SetVolume((float)Math.Clamp(cmd.V, 0, VolumeMax));
                });
                HoldFader(c, cmd.Id, cmd.Phase);
                if (cmd.Phase == 2) host.Refresh();
                break;
            case "pan" when FindTrack(cmd.Id) is { } panTrack:
                MixTouch(c, MixGestureTarget.Pan(cmd.Id), cmd.Phase, () =>
                {
                    _engine.Automation.BeginWrite(panTrack, Nota.Engine.AutomationTarget.Pan, -1, -1, "", latch: true);
                    panTrack.SetPan((float)Math.Clamp(cmd.V, -1, 1));
                });
                if (cmd.Phase == 2) host.Refresh();
                break;
            case "mute" when FindTrack(cmd.Id) is { } track: track.SetMute(cmd.On); host.Refresh(); break;
            case "solo" when FindTrack(cmd.Id) is { } track: track.SetSolo(cmd.On); host.Refresh(); break;
            case "arm" when FindTrack(cmd.Id) is { } track: track.SetArmed(cmd.On); host.Refresh(); break;
            case "mvol":
                MixTouch(c, MixGestureTarget.Master, cmd.Phase, () => host.MasterVolume = Math.Clamp(cmd.V, 0, VolumeMax));
                HoldFader(c, MasterFaderId, cmd.Phase);
                break;

            // ---- XY / tilt --------------------------------------------------------
            case "xy": ApplyXy(host, c, cmd); break;

            // ---- macros -----------------------------------------------------------
            case "mac":
            {
                int knob = cmd.I;
                if (knob is < 0 or > 7) break;
                // A touch is checked once, before anything acts on it (specs/114): a press — or a
                // move from a client whose press never arrived — names the track, device and page
                // it saw; if the controller moved them a moment before, the whole touch drives
                // nothing: no parameter, no MIDI Learn binding, no mapped target. The phone is
                // re-sent the page and its next touch lands right.
                bool held = cmd.Phase != 1 && c.Knobs[knob] is not null;
                // A phone that walks pages always sends its press first; a move or release without one on
                // this connection (it reconnected mid-touch) can't say what it saw, so it drives nothing.
                if (c.PagedMacros && cmd.Phase != 1 && !held) break;
                var touch = held ? c.Knobs[knob]! : c.Knobs[knob] = new KnobTouch();
                if (!held)
                {
                    touch.Stale = (cmd.Id > 0 && cmd.Id != c.TrackId) || (cmd.Di >= 0 && cmd.Di != c.MacroDevice) || (cmd.Pg >= 0 && cmd.Pg != c.MacroPage);
                    if (touch.Stale) c.SentScreenState = null;
                }
                if (touch.Stale)
                {
                    if (cmd.Phase == 2) EndKnob(c, knob);
                    break;
                }
                var r = host.PhoneControl(PhoneControls.Macro1 + knob, c.TrackId, cmd.V);
                if (r == PhoneControlResult.Bound) Learned(host, c, PhoneControls.Macro1 + knob);
                if (r != PhoneControlResult.None) { if (cmd.Phase == 2) EndKnob(c, knob); break; }
                // The touch keeps the parameter it started on: a page or device the controller turns
                // to under a held knob doesn't take the drag — and if that device moved or went
                // (a chain edit mid-drag), the touch ends.
                ControlParam? p = null;
                if (held)
                {
                    p = touch.Param is { } kept && DeviceIdentity(kept) == touch.Device ? kept : null;
                    if (p is null) touch.Param = null;
                }
                else
                {
                    var devs = ShownDevices(host, c);
                    if (c.MacroDevice >= 0 && c.MacroPage < devs[c.MacroDevice].Pages.Count
                        && devs[c.MacroDevice].Pages[c.MacroPage].Knobs is var knobs && knob < knobs.Count)
                    {
                        p = knobs[knob];
                        if (p is not null) _displays.Turned(devs[c.MacroDevice], c.MacroPage, knob);
                    }
                    touch.Param = p;
                    touch.Device = p is null ? "" : DeviceIdentity(p);
                }
                if (p is not null) SetParam(c, p, cmd.V, cmd.Phase, ref touch.Begun);
                if (cmd.Phase == 2) { EndKnob(c, knob); host.Refresh(); }
                break;
            }
            case "nav": Navigate(host, c, cmd.S, cmd.I); break;

            // ---- session ------------------------------------------------------------
            // A group id launches / stops each of its members, as the desktop's group slot does (#662).
            case "launch":
                if (TrackExists(cmd.Id) && cmd.I >= 0 && cmd.I < _engine.Session.SceneCount)
                    foreach (int id in Members(cmd.Id) ?? new List<int> { cmd.Id })
                        if (FindTrack(id) is { } track) _engine.Session.LaunchSlot(track, cmd.I);
                break;
            case "scene": if (cmd.I >= 0 && cmd.I < _engine.Session.SceneCount) _engine.Session.LaunchScene(cmd.I); break;
            case "stopSlot":
                if (TrackExists(cmd.Id))
                    foreach (int id in Members(cmd.Id) ?? new List<int> { cmd.Id })
                        if (FindTrack(id) is { } track) _engine.Session.StopSlot(track);
                break;
            case "stopAll": _engine.Session.StopAll(); break;
            // #480: hold a queued clip / group slot / scene on the phone to withdraw its launch.
            // A group id cancels every track below it in one go — the engine withdraws them together.
            case "cancel":
                if (cmd.I >= 0 && cmd.I < _engine.Session.SceneCount && FindTrack(cmd.Id) is { } cancelTrack)
                    _engine.Session.CancelSlotLaunch(cancelTrack, cmd.I);
                break;
            case "cancelScene": if (cmd.I >= 0 && cmd.I < _engine.Session.SceneCount) _engine.Session.CancelSceneLaunch(cmd.I); break;
        }
    }

    private const int MasterFaderId = -1;

    /// <summary>The screens that show a device's page: its display and its eight knobs.</summary>
    private static bool ShowsDevicePage(string screen) => screen is "Macros" or "Controller";

    /// <summary>A finger left its knob. The shown pad is free once the phone holds none (specs/163).</summary>
    private static void EndKnob(RemoteClient c, int knob)
    {
        c.Knobs[knob] = null;
        if (Array.TrueForAll(c.Knobs, k => k is null)) c.Pads?.Release(c);
    }

    private static void EndDrag(RemoteClient c)
    {
        c.Pads?.Release(c);
        Array.Clear(c.Knobs);
        c.XyBegun = false;
    }

    /// <summary>Which device a parameter belongs to — the device itself, not its slot in the chain
    /// (specs/114), so a drag notices a device removed or moved under it.</summary>
    private string DeviceIdentity(ControlParam p)
    {
        if (FindTrack(p.TrackId) is not { } track) return "";
        var devices = track.Devices;
        int d = p.DeviceIndex;
        switch (p.Kind)
        {
            case ControlParamKind.MidiParam:
                return d >= 0 && d < devices.MidiEffectCount ? $"m{devices.GetMidiEffectKind(d)}:{devices.GetMidiEffectName(d)}:{d}" : "";
            case ControlParamKind.TrackVolume or ControlParamKind.TrackPan or ControlParamKind.TrackSend:
                return "t";
            case var _ when ControlParams.OfPad(p):
                return d < track.Rack.ChainCount ? "p" + devices.EffectRackAt(-1).GetChainId(d).ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
            default:
                if (d < 0) return "i" + devices.InstrumentId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return d < devices.AudioEffectCount ? "a" + devices.GetAudioEffectId(d).ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
        }
    }

    /// <summary>The Macros screen's Track / Device / Page buttons (specs/114, contracts/remote-led.md).
    /// The phone moves at once; a phone that follows Nota also moves Nota's selection, focused
    /// device and the lead controller's page, so the controller follows it.</summary>
    private void Navigate(IRemoteHost host, RemoteClient c, string what, int i)
    {
        var devs = ShownDevices(host, c);
        switch (what)
        {
            case "track":
            {
                if (i == 0) return;
                // Macros Follow decides both ways (specs/114): on, the step moves Nota and the
                // controller; off, only the phone moves — and it stops following Nota's selection,
                // as picking a track on the phone does, so the selection can't pull it back.
                // The step starts from the track the phone shows (not Nota's selection, which may
                // be elsewhere), in the order the phone lists.
                var order = _tracks.Where(r => r.Kind is not "return").Select(r => r.Id).ToList();
                int at = order.IndexOf(c.TrackId), to = at + Math.Sign(i);
                if (at < 0 || to < 0 || to >= order.Count) return;
                c.TrackId = order[to];
                if (c.FollowController) host.SelectTrack(c.TrackId);
                else c.Follow = false;
                // Land on the track's instrument (or the track itself), as the controller's focus rule does.
                LandOnTrack(c);
                ShownDevices(host, c);
                // ...unless the controller's knobs are already on a device of that track (it was
                // Nota's selected track, so its focus didn't move): the phone takes that device and
                // page, so both turn the same knobs.
                if (c.FollowController) FollowFocus(c, host.ControllerFocus, sameTrackOnly: true);
                _devicesDirty = true;
                break;
            }
            case "device":
            case "deviceAt":
            {
                int to = what == "device" ? c.MacroDevice + Math.Sign(i) : i;
                if (to < 0 || to >= devs.Count || to == c.MacroDevice) return;
                c.MacroDevice = to;
                c.MacroPage = 0;
                // The track itself has no card to focus: Nota keeps its device (specs/163).
                if (c.FollowController && devs[to].Address.Section != Nota.Application.Controllers.FocusSection.Track) host.FocusDevice(devs[to].Address);
                break;
            }
            case "page":
            case "pageAt":
            {
                if (c.MacroDevice < 0) return;
                int to = what == "page" ? c.MacroPage + Math.Sign(i) : i;
                if (to < 0 || to >= devs[c.MacroDevice].Pages.Count || to == c.MacroPage) return;
                c.MacroPage = to;
                // A page the controller has too (a Pad page and the track's own are the phone's alone).
                if (c.FollowController && devs[c.MacroDevice] is { Address.Section: not Nota.Application.Controllers.FocusSection.Track } shown && to >= shown.ExtraPages)
                    host.SetDevicePage(to - shown.ExtraPages);
                break;
            }
            default: return;
        }
        c.FollowedMacro = false;
        c.SentScreenState = null;
        c.SentLed = null;
    }

    private void HoldFader(RemoteClient c, int faderId, int phase)
    {
        if (phase == 2) { _heldFaders.Remove(faderId); return; }
        _heldFaders[faderId] = (c.ConnectionId, ShortName(c.Name), DateTime.UtcNow.Add(FaderHold).Ticks);
    }

    // Undo (specs/009, specs/016): one step per touch on a volume / pan / master fader, a
    // macro knob or the XY pad — opened by the
    // touch's first command, closed by its phase-2 command, by the phone going away, or after
    // FaderHold without a command (a lost finger-up never leaves a gesture open).
    private readonly Dictionary<(int Conn, MixGestureTarget Target), (int Handle, long Until)> _mixUndo = new();

    private void MixTouch(RemoteClient c, MixGestureTarget target, int phase, Action set)
    {
        var key = (c.ConnectionId, target);
        int handle = _mixUndo.TryGetValue(key, out var open) ? open.Handle : _engine.Mixer.BeginMixGesture(target);
        try { set(); }
        catch
        {
            _engine.Mixer.EndMixGesture(handle);
            _mixUndo.Remove(key);
            throw;
        }
        if (phase == 2) { _engine.Mixer.EndMixGesture(handle); _mixUndo.Remove(key); }
        else _mixUndo[key] = (handle, DateTime.UtcNow.Add(FaderHold).Ticks);
    }

    // A device parameter moved from the phone: one undo step per touch, as a fader (specs/016).
    private void SetParam(RemoteClient c, ControlParam p, double norm, int phase, ref bool begun)
    {
        if (FindTrack(p.TrackId) is not { } track) return;
        if (phase == 1 || !begun) { ControlParams.Begin(track, p); begun = true; }
        if (ControlParams.OfPad(p)) PadsOf(c).Hold(p.TrackId, c, PadHoldMs);   // the page keeps this pad (specs/163)
        if (ControlParams.UndoTarget(p) is { } target)
            MixTouch(c, target, phase, () => ControlParams.Set(_engine.Automation, track, p, norm));
        else ControlParams.Set(_engine.Automation, track, p, norm);
    }

    private void ExpireMixUndo()
    {
        if (_mixUndo.Count == 0) return;
        long now = DateTime.UtcNow.Ticks;
        foreach (var kv in _mixUndo.Where(kv => kv.Value.Until < now || !_clients.ContainsKey(kv.Key.Conn)).ToList())
        {
            _engine.Mixer.EndMixGesture(kv.Value.Handle);
            _mixUndo.Remove(kv.Key);
        }
    }

    private void ExpireHeldFaders()
    {
        ExpireMixUndo();
        if (_heldFaders.Count == 0) return;
        long now = DateTime.UtcNow.Ticks;
        foreach (var k in _heldFaders.Where(kv => kv.Value.Until < now || !_clients.ContainsKey(kv.Value.Conn)).Select(kv => kv.Key).ToList())
            _heldFaders.Remove(k);
    }

    /// <summary>The XY pad or the tilt moved. A mapped axis drives its mapping; an unmapped one
    /// drives the pad's default pair. Tilt that isn't mapped of its own moves the pad's axes.
    /// <c>I</c>: 0 both axes, 1 X only, 2 Y only (in learn mode the phone sends the axis the
    /// finger actually moved, so one gesture binds one axis).</summary>
    private void ApplyXy(IRemoteHost host, RemoteClient c, RemoteCommand cmd)
    {
        bool tilt = cmd.S == "tilt";
        bool doX = cmd.I != 2, doY = cmd.I != 1;
        (ControlParam X, ControlParam Y)? def = null;
        bool defResolved = false;

        void Axis(bool isX, double v)
        {
            int ctl = tilt ? (isX ? PhoneControls.TiltX : PhoneControls.TiltY) : (isX ? PhoneControls.XyX : PhoneControls.XyY);
            var r = host.PhoneControl(ctl, c.TrackId, v);
            if (r == PhoneControlResult.Bound) { Learned(host, c, ctl); return; }
            if (r == PhoneControlResult.Mapped) return;
            if (tilt)
            {
                // Unmapped tilt stands in for the finger on the pad.
                int xy = isX ? PhoneControls.XyX : PhoneControls.XyY;
                var r2 = host.PhoneControl(xy, c.TrackId, v);
                if (r2 == PhoneControlResult.Bound) { Learned(host, c, xy); return; }
                if (r2 == PhoneControlResult.Mapped) return;
            }
            if (!defResolved)
            {
                def = FindTrack(c.TrackId) is { } track ? RemoteParams.DefaultXy(track) : null;
                defResolved = true;
            }
            if (def is { } d) SetParam(c, isX ? d.X : d.Y, v, cmd.Phase, ref c.XyBegun);
        }

        if (doX) Axis(true, Math.Clamp(cmd.V, 0, 1));
        if (doY) Axis(false, Math.Clamp(cmd.V2, 0, 1));
        if (cmd.Phase == 2) host.Refresh();
    }

    private void Learned(IRemoteHost host, RemoteClient c, int controlId)
    {
        string target = host.PhoneMappingName(controlId, c.TrackId) ?? "";
        c.Send(Json(w =>
        {
            w.WriteString("t", "learned");
            w.WriteString("src", PhoneControls.Name(controlId));
            w.WriteString("dst", target);
        }));
        c.SentScreenState = null;
    }

    internal static void Toast(RemoteClient c, string msg)
        => c.Send(Json(w => { w.WriteString("t", "toast"); w.WriteString("msg", msg); }));

    /// <summary>A group's members — every track below it that holds clips (not a group, not a
    /// return), nested groups included, in project order, as the desktop's Session grid counts
    /// them; null when <paramref name="trackId"/> is not a group. Read fresh from the engine:
    /// a command must act on the project as it is now.</summary>
    private List<int>? Members(int trackId)
    {
        var rows = new List<(int Id, int Group, bool IsGroup, bool IsReturn)>();
        int n = _engine.Tracks.Count;
        for (int i = 0; i < n; i++)
            if (_engine.Tracks.TryGetSnapshot(i, out var ti)) rows.Add((ti.Id, ti.GroupId, ti.Kind == Nota.Engine.TrackKind.Group, ti.Kind == Nota.Engine.TrackKind.Return));
        return GroupMembers(rows).TryGetValue(trackId, out var m) ? m : null;
    }

    /// <summary>Every group's members (see <see cref="Members"/>) in one pass over the track list.</summary>
    internal static Dictionary<int, List<int>> GroupMembers(IReadOnlyList<(int Id, int Group, bool IsGroup, bool IsReturn)> rows)
    {
        var parent = new Dictionary<int, int>(rows.Count);
        var result = new Dictionary<int, List<int>>();
        foreach (var r in rows)
        {
            parent[r.Id] = r.Group;
            if (r.IsGroup) result[r.Id] = new List<int>();
        }
        foreach (var r in rows)
        {
            if (r.IsGroup || r.IsReturn) continue;
            int g = r.Group, guard = 0;
            while (g > 0 && guard++ < 32)
            {
                if (result.TryGetValue(g, out var list)) list.Add(r.Id);
                g = parent.TryGetValue(g, out int p) ? p : -1;
            }
        }
        return result;
    }

    private Nota.Engine.Track? FindTrack(int trackId) => trackId > 0 ? _engine.Tracks.FindById(trackId) : null;

    private bool TrackExists(int trackId) => FindTrack(trackId) is not null;
}
