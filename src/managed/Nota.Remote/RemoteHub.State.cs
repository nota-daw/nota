// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What the phones are told, built on the UI tick. A Snapshot computes each piece at most once
// per tick and only when some phone needs it; each phone is sent a piece only when it differs
// from the last one it got. The project (tracks, key, sections) is re-read a few times a second,
// the transport every tick while playing, a screen's live state (mixer meters, XY values, knobs,
// clip states) at 15 Hz to the phones showing that screen.

using System.Globalization;
using System.Text.Json;
using Nota.Application;
using Nota.Application.Controllers;
using Nota.Engine;
using Nota.Application.Samples;

namespace Nota.Remote;

public sealed partial class RemoteHub
{
    private string? _projectJson;            // shared part of the project message, re-read every few ticks
    private List<TrackRow> _tracks = new();
    private Dictionary<int, List<int>> _groupMembers = new();   // group id → its members, with _tracks

    internal sealed record TrackRow(int Id, string Name, string Color, string Kind, string Device, int Group, int Index, bool Mpe = false);

    /// <summary>The rows in the order the phones list them: the non-return tracks in the
    /// arrangement's hierarchical order — each group immediately followed by its children,
    /// children keeping engine order — then the return tracks in engine order. The engine adds a
    /// new track after the return tracks (#932), so the raw engine index would show it after the
    /// returns until the user reordered; the desktop's Mixer and Arrangement walk
    /// <c>ArrangementView.HierarchyOrder</c> and <c>ReturnRows</c> instead (the same rule as
    /// #374/#389).</summary>
    internal static List<TrackRow> DisplayOrder(List<TrackRow> rows)
    {
        var byId = new Dictionary<int, TrackRow>(rows.Count);
        foreach (var r in rows) byId[r.Id] = r;
        var children = new Dictionary<int, List<TrackRow>>();
        var roots = new List<TrackRow>();
        foreach (var r in rows.Where(r => r.Kind != "return"))
        {
            TrackRow? parent = r.Group >= 0 ? byId.GetValueOrDefault(r.Group) : null;   // a group can sit in a group
            if (parent is { Kind: "group" })
            {
                if (!children.TryGetValue(parent.Id, out var kids)) children[parent.Id] = kids = new List<TrackRow>();
                kids.Add(r);
            }
            else roots.Add(r);
        }
        var ordered = new List<TrackRow>(rows.Count);
        // Every row exactly once: any depth of nesting, and a malformed ring of groups (no root
        // leads to it) is still listed and can't hang.
        var seen = new HashSet<int>();
        var next = new Stack<TrackRow>();
        foreach (var start in roots.Concat(rows.Where(r => r.Kind != "return")))
        {
            next.Push(start);
            while (next.TryPop(out var r))
            {
                if (!seen.Add(r.Id)) continue;
                ordered.Add(r);
                if (children.TryGetValue(r.Id, out var kids))
                    for (int i = kids.Count - 1; i >= 0; i--) next.Push(kids[i]);
            }
        }
        ordered.AddRange(rows.Where(r => r.Kind == "return"));   // the returns, in engine order, after the regular tracks
        return ordered;
    }

    private sealed class Snapshot(RemoteHub hub, IRemoteHost host)
    {
        private string? _transport, _mixer, _session, _learn, _focus;
        private readonly Dictionary<int, string> _lit = new();
        private readonly Dictionary<int, MidiNote[]> _clipNotes = new();
        public readonly double Pos = hub._engine.Transport.PositionBeats;
        public readonly bool Playing = hub._engine.Transport.IsPlaying;

        public string Transport => _transport ??= hub.BuildTransport(host);
        public string Mixer => _mixer ??= hub.BuildMixer(host);
        public string Session => _session ??= hub.BuildSession(this, host);
        public RemoteControllerFocus? FocusValue { get; private set; }
        public string Focus => _focus ??= RemoteHub.BuildFocus(FocusValue = host.ControllerFocus);
        public string Learn => _learn ??= Json(w =>
        {
            w.WriteString("t", "learn");
            w.WriteBoolean("on", host.LearnArmed);
            if (host.LearnPendingName is { } p) w.WriteString("pend", p); else w.WriteNull("pend");
        });
        public string Lit(int track) => _lit.TryGetValue(track, out var s) ? s : _lit[track] = hub.BuildLit(this, track);
        public MidiNote[] ClipNotes(Track track, int clip)
        {
            int key = track.Id * 4096 + clip;
            return _clipNotes.TryGetValue(key, out var n) ? n : _clipNotes[key] = track.Clips.GetNotes(clip);
        }
    }

    private void Push(IRemoteHost host, Snapshot snap, RemoteClient c)
    {
        // The theme first, so the phone paints its first screen in the right colours.
        string theme = ThemeJson(host);
        if (!ReferenceEquals(theme, c.SentTheme)) { c.Send(theme); c.SentTheme = theme; }

        if (_projectJson is null || _tick % 6 == 0) RefreshProject(host);
        ResolveTrack(host, c);

        string project = _projectJson + $",\"access\":\"{(Access() == RemoteAccess.Control ? "control" : "play")}\",\"you\":{c.TrackId},\"follow\":{(c.Follow ? "true" : "false")}}}";
        if (project != c.SentProject) { c.Send(project); c.SentProject = project; c.SentScreenState = null; }

        string who = BuildWho(c);
        if (who != c.SentWho) { c.Send(who); c.SentWho = who; }

        if (snap.Transport != c.SentTransport) { c.Send(snap.Transport); c.SentTransport = snap.Transport; }
        if (snap.Learn != c.SentLearn) { c.Send(snap.Learn); c.SentLearn = snap.Learn; }
        if (snap.Focus != c.SentFocus)
        {
            c.Send(snap.Focus);
            c.SentFocus = snap.Focus;
            FollowFocus(c, snap.FocusValue);
        }

        string screen = c.Screen;
        if (screen is "Pads" or "Keys" or "Controller" && c.TrackId > 0)
        {
            string lit = snap.Lit(c.TrackId);
            if (lit != c.SentLit) { c.Send(lit); c.SentLit = lit; }
        }

        if (screen != "Scenes") c.SentClips = null;

        // The Macros screen's LED display at the UI clock's rate, only when the frame changed (specs/114).
        PushLed(host, c);

        // A screen's live state at 15 Hz (every other UI tick); a new screen gets it at once.
        if (c.SentScreenState is not null && (_tick & 1) == 1) return;
        string? state = screen switch
        {
            "CC" => BuildArticulations(host, c),
            "Mixer" => snap.Mixer,
            "Scenes" => snap.Session,
            "XY" => BuildXy(host, snap, c),
            "Macros" or "Controller" => BuildMacros(host, c),
            _ => null,
        };
        if (state is not null && state != c.SentScreenState) { c.Send(state); c.SentScreenState = state; }
        else if (state is null) c.SentScreenState = "";
        if (screen == "Scenes") PushPreviews(c);
    }

    // ---- project ------------------------------------------------------------------

    private void RefreshProject(IRemoteHost host)
    {
        var rows = new List<TrackRow>();
        int n = _engine.Tracks.Count;
        for (int i = 0; i < n; i++)
        {
            if (!_engine.Tracks.TryGetSnapshot(i, out var ti) || FindTrack(ti.Id) is not { } track) continue;
            string kind = ti.Kind switch
            {
                TrackKind.Group => "group",
                TrackKind.Return => "return",
                TrackKind.Audio => "audio",
                _ when track.Devices.InstrumentKind is RemoteParams.DrumRackKind or RemoteParams.RhythmKind => "drum",
                _ => "inst",
            };
            string dev = kind switch
            {
                "audio" => "Audio",
                "group" => "Group",
                "return" => "Return",
                _ => ControlParams.InstrumentName(track),
            };
            bool mpe = kind == "inst" && track.Devices.InstrumentSupportsMpe;
            rows.Add(new TrackRow(ti.Id, track.Name, host.TrackColor(ti.Id), kind, dev, ti.GroupId, i, mpe));
        }
        _tracks = DisplayOrder(rows);
        _mapsFresh = false;
        _groupMembers = GroupMembers(rows.Select(r => (r.Id, r.Group, r.Kind == "group", r.Kind == "return")).ToList());

        _projectJson = Json(w =>
        {
            w.WriteString("t", "proj");
            w.WriteString("host", HostName);
            w.WriteBoolean("dark", host.Appearance.Active.Dark);   // for a page from an older Nota
            w.WriteStartArray("tracks");
            foreach (var r in _tracks)   // the Arrangement's order, not the engine's (#932)
            {
                w.WriteStartObject();
                w.WriteNumber("id", r.Id);
                w.WriteString("name", r.Name.Length > 0 ? r.Name : $"Track {r.Index + 1}");
                w.WriteString("color", r.Color);
                w.WriteString("kind", r.Kind);
                w.WriteString("dev", r.Device);
                w.WriteNumber("grp", r.Group);
                if (r.Mpe) w.WriteBoolean("mpe", true);   // takes per-note expression
                if (r.Kind == "drum") WritePads(w, r.Id);
                w.WriteEndObject();
            }
            w.WriteEndArray();

            var key = MusicalKey.FromCode(host.ProjectKeyCode);
            if (key is { Mode: not KeyMode.Note } k)
            {
                w.WriteStartObject("key");
                w.WriteNumber("root", k.Tonic);
                w.WriteBoolean("minor", k.Mode == KeyMode.Minor);
                w.WriteString("name", k.Long);
                w.WriteEndObject();
            }
            else w.WriteNull("key");

            w.WriteNumber("scenes", _engine.Session.SceneCount);
            w.WriteStartArray("sections");
            foreach (var (name, beat) in host.Sections)
            {
                w.WriteStartArray();
                w.WriteStringValue(name);
                w.WriteNumberValue(Math.Round(beat, 3));
                w.WriteEndArray();
            }
            w.WriteEndArray();
        });
        // Left open: Push appends the per-phone fields and the closing brace.
        _projectJson = _projectJson[..^1];
    }

    // ---- theme ----------------------------------------------------------------------

    private RemoteAppearance? _themeFor;
    private string _themeJson = "";

    // What the phone wears (specs/014 contracts/theme-message.md): the theme Nota wears, the
    // dark-mode and light-mode picks, each theme once with every token and a skin's typeface
    // and radii (specs/090), and the two inks.
    // Rebuilt only when the host hands over a new appearance; the same string otherwise, so
    // Push's reference check tells a phone that already has it.
    private string ThemeJson(IRemoteHost host)
    {
        var a = host.Appearance;
        if (ReferenceEquals(a, _themeFor)) return _themeJson;
        _themeJson = Json(w =>
        {
            w.WriteString("t", "theme");
            w.WriteString("on", a.Active.Id);
            w.WriteString("dark", a.DarkPick.Id);
            w.WriteString("light", a.LightPick.Id);
            w.WriteStartArray("ink");
            w.WriteStringValue(a.InkDark);
            w.WriteStringValue(a.InkLight);
            w.WriteEndArray();
            w.WriteStartObject("th");
            var seen = new HashSet<string>();
            foreach (var t in new[] { a.Active, a.DarkPick, a.LightPick })
            {
                if (!seen.Add(t.Id)) continue;
                w.WriteStartObject(t.Id);
                w.WriteString("name", t.Name);
                w.WriteBoolean("dark", t.Dark);
                w.WriteStartObject("c");
                foreach (var (token, css) in t.Colors) w.WriteString(token, css);
                w.WriteEndObject();
                // A skin's typeface and corners (specs/090 contracts/theme-message.md G1–G2).
                if (!string.IsNullOrWhiteSpace(t.Font)) w.WriteString("font", t.Font);
                if (t.Radii is { Count: > 0 } radii)
                {
                    w.WriteStartObject("r");
                    foreach (var (step, px) in radii) w.WriteNumber(step, px);
                    w.WriteEndObject();
                }
                w.WriteEndObject();
            }
            w.WriteEndObject();
        });
        _themeFor = a;
        return _themeJson;
    }

    // The pads a drum track has: a Drum Rack's chains by trigger note, Nota Rhythm's eight voices.
    private void WritePads(Utf8JsonWriter w, int trackId)
    {
        w.WriteStartArray("pads");
        var track = FindTrack(trackId);
        if (track?.Devices.InstrumentKind == RemoteParams.RhythmKind)
        {
            for (int v = 0; v < RhythmModel.MidiNotes.Length; v++)
            {
                w.WriteStartArray();
                w.WriteNumberValue(RhythmModel.MidiNotes[v]);
                w.WriteStringValue(RhythmModel.VoiceNames[v]);
                w.WriteEndArray();
            }
        }
        else if (track is not null)
        {
            int chains = track.Rack.ChainCount;
            for (int ch = 0; ch < chains; ch++)
            {
                int note = track.Rack.GetChainTriggerNote(ch);
                if (note is < 0 or > 127) continue;
                w.WriteStartArray();
                w.WriteNumberValue(note);
                w.WriteStringValue(track.Rack.GetChainName(ch));
                w.WriteEndArray();
            }
        }
        w.WriteEndArray();
    }

    /// <summary>Keep the phone on a real track: a new phone starts on Nota's selection (or the
    /// first instrument), a deleted track hands over to its neighbour, Follow tracks Nota.</summary>
    private void ResolveTrack(IRemoteHost host, RemoteClient c)
    {
        if (_tracks.Count == 0) { c.TrackId = 0; return; }
        bool Playable(TrackRow r) => r.Kind is "drum" or "inst" or "audio" or "group";
        if (c.Follow && host.SelectedTrackId > 0 && host.SelectedTrackId != c.TrackId
            && _tracks.FirstOrDefault(r => r.Id == host.SelectedTrackId) is { } sel && Playable(sel))
        {
            c.TrackId = sel.Id;
            LandOnTrack(c);
            _devicesDirty = true;
            return;
        }
        int idx = _tracks.FindIndex(r => r.Id == c.TrackId);
        if (idx >= 0) { c.LastTrackIndex = idx; return; }

        bool wasDeleted = c.TrackId > 0;
        TrackRow? pick = null;
        if (wasDeleted)
            pick = _tracks.Skip(Math.Min(c.LastTrackIndex, _tracks.Count - 1)).FirstOrDefault(Playable)
                ?? _tracks.LastOrDefault(Playable);
        else
            pick = _tracks.FirstOrDefault(r => r.Id == host.SelectedTrackId && r.Kind is "drum" or "inst")
                ?? _tracks.FirstOrDefault(r => r.Kind is "drum" or "inst")
                ?? _tracks.FirstOrDefault(Playable);
        c.TrackId = pick?.Id ?? 0;
        LandOnTrack(c);
        _devicesDirty = true;
        if (wasDeleted && pick is not null) Toast(c, $"That track was deleted in Nota. Now playing {pick.Name}.");
    }

    private string BuildWho(RemoteClient self)
    {
        var groups = _clients.Values.Where(c => c.Authenticated && c != self && c.TrackId > 0)
            .GroupBy(c => c.TrackId).OrderBy(g => g.Key);
        return Json(w =>
        {
            w.WriteString("t", "who");
            w.WriteStartObject("p");
            foreach (var g in groups)
            {
                w.WriteStartArray(g.Key.ToString(CultureInfo.InvariantCulture));
                foreach (var c in g) w.WriteStringValue(ShortName(c.Name));
                w.WriteEndArray();
            }
            w.WriteEndObject();
        });
    }

    // ---- transport -------------------------------------------------------------------

    private string BuildTransport(IRemoteHost host) => Json(w =>
    {
        w.WriteString("t", "tp");
        w.WriteBoolean("play", _engine.Transport.IsPlaying);
        w.WriteBoolean("rec", host.Recording);
        w.WriteBoolean("loop", host.LoopOn);
        w.WriteBoolean("met", host.MetronomeOn);
        w.WriteNumber("pos", Math.Round(_engine.Transport.PositionBeats, 3));
        w.WriteNumber("bpm", Math.Round(_engine.Transport.Bpm, 2));
        w.WriteNumber("ls", Math.Round(_engine.Transport.LoopStart, 3));
        w.WriteNumber("le", Math.Round(_engine.Transport.LoopEnd, 3));
        w.WriteBoolean("can", _engine.History.CanUndo);
    });

    // ---- sounding notes ----------------------------------------------------------------
    // The pads and keys light for what the track is playing: its arrangement MIDI clips and a
    // playing Session slot, plus what other phones hold on it. (Own touches light on the phone.)

    private string BuildLit(Snapshot snap, int trackId)
    {
        var set = new SortedSet<int>();
        if (snap.Playing && FindTrack(trackId) is { } track && track.TryGetSnapshot(out var ti) && ti.Kind == TrackKind.Instrument)
        {
            if (_engine.Session.IsArrangementActive)
                for (int ci = 0; ci < ti.ClipCount; ci++)
                {
                    if (!track.Clips.TryGetSnapshot(ci, out var info) || info.Kind != ClipKind.Midi || !info.IsActive) continue;
                    double local = snap.Pos - info.StartBeat;
                    if (local < 0 || local >= info.LengthBeats) continue;
                    foreach (var n in snap.ClipNotes(track, ci))
                        if (local >= n.StartBeat && local < n.StartBeat + n.LengthBeats) set.Add(n.Pitch);
                }
            int scenes = _engine.Session.SceneCount;
            for (int s = 0; s < scenes; s++)
            {
                if (_engine.Session.GetSlotState(track, s) != SlotState.Playing) continue;
                double len = _engine.Session.GetSlotLength(track, s);
                if (len <= 0) continue;
                double local = _engine.Session.GetSlotPosition(track);   // the slot's own loop clock
                foreach (var n in _engine.Session.GetNotes(track, s))
                    if (local >= n.StartBeat && local < n.StartBeat + n.LengthBeats) set.Add(n.Pitch);
            }
        }
        foreach (var c in _clients.Values)
            if (c.Authenticated && c.TrackId == trackId)
                foreach (int p in c.HeldPitches()) set.Add(p);
        return Json(w =>
        {
            w.WriteString("t", "lit");
            w.WriteNumber("id", trackId);
            w.WriteStartArray("n");
            foreach (int p in set) w.WriteNumberValue(p);
            w.WriteEndArray();
        });
    }

    // ---- mixer ---------------------------------------------------------------------------

    private string BuildMixer(IRemoteHost host) => Json(w =>
    {
        w.WriteString("t", "mix");
        w.WriteStartArray("ch");
        int n = _engine.Tracks.Count;
        for (int i = 0; i < n; i++)
        {
            if (!_engine.Tracks.TryGetSnapshot(i, out var ti)) continue;
            _engine.Mixer.TryReadTrackMeter(ti.Id, out var m);
            w.WriteStartArray();
            w.WriteNumberValue(ti.Id);
            w.WriteNumberValue(Math.Round(ti.Volume, 4));
            w.WriteNumberValue(Math.Round(ti.Pan, 3));
            w.WriteNumberValue(ti.IsMuted ? 1 : 0);
            w.WriteNumberValue(ti.IsSoloed ? 1 : 0);
            w.WriteNumberValue(ti.IsArmed ? 1 : 0);
            w.WriteNumberValue(MeterPos(m.PeakLeft));
            w.WriteNumberValue(MeterPos(m.PeakRight));
            w.WriteStringValue(_heldFaders.TryGetValue(ti.Id, out var h) ? h.Name : "");
            w.WriteNumberValue(h.Conn);
            w.WriteEndArray();
        }
        w.WriteEndArray();
        var mm = _engine.Mixer.ReadMasterMeter();
        w.WriteStartArray("m");
        w.WriteNumberValue(Math.Round(host.MasterVolume, 4));
        w.WriteNumberValue(MeterPos(mm.PeakLeft));
        w.WriteNumberValue(MeterPos(mm.PeakRight));
        w.WriteStringValue(_heldFaders.TryGetValue(MasterFaderId, out var mh) ? mh.Name : "");
        w.WriteNumberValue(mh.Conn);
        w.WriteEndArray();
    });

    // A meter's height: −60..+6 dBFS onto 0..1.
    private static double MeterPos(float peak)
        => peak <= 1e-6f ? 0 : Math.Round(Math.Clamp((20 * Math.Log10(peak) + 60) / 66, 0, 1), 3);

    // ---- XY -------------------------------------------------------------------------------

    private string BuildXy(IRemoteHost host, Snapshot snap, RemoteClient c)
    {
        var def = FindTrack(c.TrackId) is { } track ? RemoteParams.DefaultXy(track) : null;
        return Json(w =>
        {
            w.WriteString("t", "xy");
            w.WriteNumber("id", c.TrackId);
            w.WriteBoolean("ok", def is not null);
            w.WriteBoolean("auto", host.Recording && snap.Playing);
            void Axis(string name, ControlParam? p, int ctl, int tiltCtl)
            {
                w.WriteStartObject(name);
                if (p is not null)
                {
                    var target = FindTrack(p.TrackId);
                    double v = ControlParams.Get(target, p);
                    w.WriteString("n", p.Name);
                    w.WriteString("d", p.Device);
                    w.WriteNumber("v", Math.Round(v, 4));
                    w.WriteString("txt", ControlParams.Text(target, p, v));
                }
                WriteMap(w, "map", host.PhoneMappingName(ctl, c.TrackId));
                WriteMap(w, "tilt", host.PhoneMappingName(tiltCtl, c.TrackId));
                w.WriteEndObject();
            }
            Axis("x", def?.X, PhoneControls.XyX, PhoneControls.TiltX);
            Axis("y", def?.Y, PhoneControls.XyY, PhoneControls.TiltY);
        });
    }

    private static void WriteMap(Utf8JsonWriter w, string name, string? value)
    {
        if (value is null) w.WriteNull(name); else w.WriteString(name, value);
    }

    // ---- macros -----------------------------------------------------------------------------

    // The track's devices with their pages (specs/114), built at most once per tick per track.
    private readonly Dictionary<int, List<WalkedDevice>> _macroCache = new();
    private int _macroCacheTick = -1;

    private List<WalkedDevice> MacroDevicesFor(IRemoteHost host, RemoteClient c)
        => FindTrack(c.TrackId) is { } track ? DeviceWalk.For(PadsOf(c), track, MacroDevicesFor(host, c.TrackId, PadsOf(c))) : [];

    private PadFocus PadsOf(RemoteClient c) => c.Pads ??= _displays.NewPads();

    private List<WalkedDevice> MacroDevicesFor(IRemoteHost host, int trackId, PadFocus pads)
    {
        if (_macroCacheTick != _tick) { _macroCache.Clear(); _macroCacheTick = _tick; }
        if (_macroCache.TryGetValue(trackId, out var cached)) return cached;
        var row = _tracks.FirstOrDefault(r => r.Id == trackId);
        var list = row is not null && FindTrack(trackId) is { } track
            ? DeviceWalk.For(track, address => Nota.Application.Controllers.FocusedDevice.Build(_engine.Tracks, address, host.DevicePages),
                new WalkSurface(_engine.Tracks.ReturnCount, pads))
            : [];
        _macroCache[trackId] = list;
        return list;
    }

    // The phone's track changed: open it on its instrument, or on the track itself (specs/163).
    private static void LandOnTrack(RemoteClient c) { c.MacroDevice = -1; c.MacroPage = 0; }

    /// <summary>The devices of the phone's track, with its device and page put on real ones: a new
    /// track, or a device that went, opens on <see cref="DeviceWalk.Landing"/> (−1 only when there are none).</summary>
    private List<WalkedDevice> ShownDevices(IRemoteHost host, RemoteClient c)
    {
        var devs = MacroDevicesFor(host, c);
        bool there = c.MacroDevice >= 0 && c.MacroDevice < devs.Count;
        // An older client's list has no entry for the track itself: it never stands on it.
        if (!c.PagedMacros && (!there || OfTrack(devs[c.MacroDevice])))
        {
            c.MacroDevice = devs.FindIndex(d => d.Address.Section == FocusSection.Instrument);
            if (c.MacroDevice < 0) c.MacroDevice = devs.FindIndex(d => !OfTrack(d));
            c.MacroPage = 0;
        }
        else if (!there)
        {
            c.MacroDevice = DeviceWalk.Landing(devs.ConvertAll(d => d.Address));
            c.MacroPage = 0;
        }
        else if (c.MacroPage < 0 || c.MacroPage >= devs[c.MacroDevice].Pages.Count) c.MacroPage = 0;
        return devs;
    }

    private static bool OfTrack(WalkedDevice d) => d.Address.Section == FocusSection.Track;

    // The device index as the older `md` field numbers it: −1 the instrument, ≥ 0 an audio effect.
    private static int? LegacyIndex(DeviceAddress a) => a.Section switch
    {
        FocusSection.Instrument => -1,
        FocusSection.Audio => a.Index,
        _ => null,
    };

    /// <summary>Every page of every device as one list, as phones before specs/114 pick them. They
    /// open the first entry, so the track itself is not among them (specs/163).</summary>
    internal static List<(string Name, int Device, int Page)> FlatMacros(IReadOnlyList<WalkedDevice> devs)
    {
        var list = new List<(string, int, int)>();
        for (int d = 0; d < devs.Count; d++)
        {
            if (OfTrack(devs[d])) continue;
            int n = devs[d].Pages.Count;
            for (int p = 0; p < n; p++) list.Add((n > 1 ? $"{devs[d].Name} · {p + 1}/{n}" : devs[d].Name, d, p));
        }
        return list;
    }

    private string BuildMacros(IRemoteHost host, RemoteClient c)
    {
        var devs = ShownDevices(host, c);
        var dev = c.MacroDevice >= 0 ? devs[c.MacroDevice] : null;
        return Json(w =>
        {
            w.WriteString("t", "mac");
            w.WriteNumber("id", c.TrackId);
            if (c.Screen == "Controller")
            {
                float mod = _engine.Midi.GetDeliveredController(c.TrackId, RemoteWheels.Modulation);
                w.WriteNumber("mod", float.IsNaN(mod) ? 0 : Math.Round(mod, 3));
            }
            if (c.PagedMacros)
            {
                w.WriteNumber("di", Math.Max(0, c.MacroDevice));
                w.WriteStartArray("devs");
                foreach (var d in devs) w.WriteStringValue(d.Name);
                w.WriteEndArray();
                w.WriteNumber("pg", c.MacroPage);
                w.WriteStartArray("pgs");
                if (dev is not null) foreach (var p in dev.Pages) w.WriteStringValue(p.Name);
                w.WriteEndArray();
            }
            else
            {
                // An older client: one entry per page, "Device · 2/3", picked with sub (as before specs/114).
                var flat = FlatMacros(devs);
                w.WriteNumber("di", Math.Max(0, flat.FindIndex(e => e.Device == c.MacroDevice && e.Page == c.MacroPage)));
                w.WriteStartArray("devs");
                foreach (var e in flat) w.WriteStringValue(e.Name);
                w.WriteEndArray();
            }
            w.WriteStartArray("k");
            if (dev is not null)
            {
                var ps = dev.Pages[c.MacroPage].Knobs;
                for (int i = 0; i < 8; i++)
                {
                    w.WriteStartObject();
                    if (i < ps.Count && ps[i] is { } p)
                    {
                        var target = FindTrack(p.TrackId);
                        double v = ControlParams.Get(target, p);
                        w.WriteString("n", p.Name);
                        w.WriteNumber("v", Math.Round(v, 4));
                        w.WriteString("txt", ControlParams.Text(target, p, v));
                        w.WriteBoolean("a", ControlParams.Automated(target, p));
                    }
                    WriteMap(w, "map", host.PhoneMappingName(PhoneControls.Macro1 + i, c.TrackId));
                    w.WriteEndObject();
                }
            }
            w.WriteEndArray();
        });
    }

    // ---- controller focus (specs/107, contracts/remote-focus.md) ------------------------------------

    private static string BuildFocus(RemoteControllerFocus? f) => Json(w =>
    {
        w.WriteString("t", "foc");
        w.WriteBoolean("on", f is not null);
        if (f is null) return;
        w.WriteString("ctl", f.Controller);
        w.WriteString("mode", f.Mode);
        if (f.Mode == "send") w.WriteNumber("send", f.Send);
        w.WriteNumber("id", f.TrackId);
        w.WriteString("tn", f.TrackName);
        if (f.Device is { } d) w.WriteString("dev", d); else w.WriteNull("dev");
        if (f.MacroIndex is { } md) w.WriteNumber("md", md); else w.WriteNull("md");
        if (f.Address is { Rack: null } fa)
        {
            // specs/114: the focused device's section and index, so a MIDI-effect focus reaches the phone.
            w.WriteString("ms", fa.Section switch { Nota.Application.Controllers.FocusSection.Midi => "midi", Nota.Application.Controllers.FocusSection.Instrument => "inst", _ => "audio" });
            w.WriteNumber("mi", fa.Index);
        }
        w.WriteNumber("pg", f.Page);
        w.WriteNumber("pn", f.PageCount);
        w.WriteString("pgn", f.PageName);
        w.WriteStartArray("bank");
        w.WriteNumberValue(f.BankFirst);
        w.WriteNumberValue(f.BankLast);
        w.WriteEndArray();
    });

    // A phone whose Macros follows the controller (specs/114, on by default) turns its Macros screen
    // to the track, device and page the controller went to — only when the focus changes, so a pick
    // on the phone stays until the next move. Another track is taken only while Macros or Controller shows (the
    // track the phone plays on Pads or Keys stays the user's); opening Macros catches up
    // (trackOnly: just a move to another track, a pick on this one stays).
    private void FollowFocus(RemoteClient c, RemoteControllerFocus? f, bool trackOnly = false, bool sameTrackOnly = false)
    {
        if (!c.FollowController || f is null || f.Mode != "device" || f.TrackId <= 0 || Host is not { } host) return;
        // sameTrackOnly: after a phone step, a focus still on another track is stale, not a move.
        if (sameTrackOnly && f.TrackId != c.TrackId) return;
        if (f.TrackId != c.TrackId)
        {
            if (!ShowsDevicePage(c.Screen) || !TrackExists(f.TrackId)) return;
            c.TrackId = f.TrackId;
            c.MacroDevice = -1;   // so the device below always lands
            _devicesDirty = true;
        }
        else if (trackOnly) return;
        var devs = MacroDevicesFor(host, c);
        int at = f.Address is { Rack: null } fa ? DeviceWalk.IndexOf(devs, fa)
               : f.MacroIndex is { } md ? devs.FindIndex(d => LegacyIndex(d.Address) == md)
               : -1;
        if (at < 0) return;
        int page = Math.Clamp(f.Page + devs[at].ExtraPages, 0, Math.Max(0, devs[at].Pages.Count - 1));
        if (at == c.MacroDevice && page == c.MacroPage) return;
        c.MacroDevice = at;
        c.MacroPage = page;
        if (ShowsDevicePage(c.Screen)) c.SentScreenState = null;   // the new device's knobs at once (the phone takes `di`)
        else c.FollowedMacro = true;                          // kept when the phone opens Macros
    }

    // ---- session --------------------------------------------------------------------------------

    private string BuildSession(Snapshot snap, IRemoteHost host)
    {
        int scenes = _engine.Session.SceneCount;
        var sel = host.SessionSelection;
        return Json(w =>
        {
            w.WriteString("t", "ses");
            w.WriteNumber("n", scenes);
            // specs/108: the desktop's grid orientation — present only for Scenes across.
            if (host.SessionAcross) w.WriteString("ax", "across");
            // specs/107: Nota's Session selection (moved by the mouse or a controller), outlined on the grid.
            if (sel.Slot && _tracks.Any(r => r.Id == sel.TrackId && r.Kind != "return"))
            {
                w.WriteStartObject("sel");
                w.WriteNumber("id", sel.TrackId);
                w.WriteNumber("i", sel.Scene);
                w.WriteEndObject();
            }
            else if (sel.Row && sel.Scene >= 0 && sel.Scene < scenes)
            {
                w.WriteStartObject("sel");
                w.WriteNumber("row", sel.Scene);
                w.WriteEndObject();
            }
            else w.WriteNull("sel");
            // #480: rows with a launch waiting (a row that queued only stops, or restarts of playing
            // slots, shows no slot in state 2) — the phone's hold-to-cancel asks this, not the slots.
            w.WriteStartArray("q");
            for (int s = 0; s < scenes; s++)
                if (_engine.Session.IsSceneQueued(s)) w.WriteNumberValue(s);
            w.WriteEndArray();
            w.WriteStartArray("tr");
            foreach (var r in _tracks)
            {
                if (r.Kind == "return" || FindTrack(r.Id) is not { } track) continue;
                w.WriteStartObject();
                w.WriteNumber("id", r.Id);
                if (r.Kind == "group")
                {
                    // A group has no clips of its own: its members' ids, the phone draws the
                    // summary slot from their rows (#662; specs/102 contracts/session-message.md).
                    w.WriteStartArray("k");
                    foreach (int id in _groupMembers.GetValueOrDefault(r.Id) ?? new List<int>()) w.WriteNumberValue(id);
                    w.WriteEndArray();
                    w.WriteStartArray("c");
                    w.WriteEndArray();
                    w.WriteEndObject();
                    continue;
                }
                // #480: the slot whose launch waits, also a restart of the slot already playing.
                for (int s = 0; s < scenes; s++)
                    if (_engine.Session.IsSlotLaunchQueued(track, s)) { w.WriteNumber("w", s); break; }
                w.WriteStartArray("c");
                for (int s = 0; s < scenes; s++)
                {
                    var st = _engine.Session.GetSlotState(track, s);
                    double len = st == SlotState.Empty ? 0 : _engine.Session.GetSlotLength(track, s);
                    // Progress runs on the slot's own loop clock (the engine's), not the song position.
                    double prog = st == SlotState.Playing && len > 0 ? Math.Clamp(_engine.Session.GetSlotPosition(track) / len, 0, 1) : 0;
                    w.WriteStartArray();
                    w.WriteNumberValue((int)st);
                    w.WriteNumberValue(Math.Round(len, 2));
                    w.WriteNumberValue(Math.Round(prog, 3));
                    w.WriteEndArray();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();
        });
    }
}
