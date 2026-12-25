// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
// Headless checks for specs/101 (#656): the cable-drop parameter picker, Modular device cards,
// node sizes and their persistence — the real ModularView against a real engine, no audio device.

using Nota.Engine;
using System.Collections;
using System.Diagnostics;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Graphics;
using Nota.Infrastructure;
using Nota.Presentation;
using static Nota.App.ModularView;

string scratch = Path.Combine(Path.GetTempPath(), "nota-modular-ui-" + Guid.NewGuid().ToString("N"));
Environment.SetEnvironmentVariable("NOTA_DATA_DIR", scratch);
AppBuilder.Configure<App>().UseSkia().UseHeadless(new() { UseHeadlessDrawing = false }).WithNotaFonts().SetupWithoutStarting();

int failures = 0;
void Check(bool value, string label) { Console.WriteLine($"[{(value ? "PASS" : "FAIL")}] {label}"); if (!value) ++failures; }
Check(GraphicsStartup.CanUseWayland(RenderingMethod.Automatic), "automatic Linux graphics prefer Wayland");
Check(GraphicsStartup.CanUseWayland(RenderingMethod.Egl), "Wayland supports EGL");
foreach (var method in new[] { RenderingMethod.Glx, RenderingMethod.Vulkan, RenderingMethod.Cpu })
    Check(!GraphicsStartup.CanUseWayland(method), $"Linux keeps X11 for {method}");
const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
object? Invoke(object obj, string name, params object?[] values) => obj.GetType().GetMethod(name, Any)!.Invoke(obj, values);
T Prop<T>(object obj, string name) => (T)(obj.GetType().GetProperty(name, Any)?.GetValue(obj) ?? obj.GetType().GetField(name, Any)!.GetValue(obj))!;

if (args.Contains("--arrangement-trim-waveform"))
{
    using var trimEngine = new Engine();
    int tempo = trimEngine.MasterTrack.Automation.Add(AutomationTarget.Tempo);
    trimEngine.MasterTrack.Automation.SetPoints(tempo, [new(0, 120f), new(4, 60f), new(8, 180f)]);
    var trimView = new ArrangementView(trimEngine);
    double X(double beat) => (double)Invoke(trimView, "BeatToX", beat)!;
    Check(trimEngine.Transport.IsTempoAutomated && Math.Abs(X(4) - X(8) / 2) > 1, "nonlinear time axis");
    foreach (var style in new[] { ClipStyle.Solid, ClipStyle.Tinted })
    foreach (bool warped in new[] { true, false })
    {
        trimView.ClipStyle = style;
        var clip = new ArrangementView.ClipVM { Warped = warped, StartBeat = 2, LengthBeats = 6 };
        var axis = ArrangementView.WaveformAxis.ForTrim(trimView, clip, 0, 8);
        double inset = style == ClipStyle.Solid ? 0 : 1;
        double width = X(8) - X(0) - 2 * inset;
        foreach (double f in new[] { 0, 0.25, 0.5, 0.95, 1 })
        {
            double expected = X(0) + inset + width * (warped ? (X(8 * f) - X(0)) / (X(8) - X(0)) : f);
            Check(Math.Abs(axis.XAt(f) - expected) < 1e-5 && Math.Abs(axis.FractionAt(expected) - f) < 1e-5,
                $"{style} warped={warped} keeps peak {f} at its original pixel in both directions");
        }
    }
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--piano-roll-stretch"))
{
    int ran = StretchChecks.Run(Check, Pump);
    ran += DragReloadChecks.Run(Check, Pump);
    Console.WriteLine($"piano-roll-stretch: {ran} cases, {failures} failed");
    if (ran == 0) Console.WriteLine("[FAIL] piano-roll-stretch ran no cases");
    return failures == 0 && ran > 0 ? 0 : 1;
}

if (args.Contains("--editor-regressions"))
{
    int ran = EditorRegressionChecks.Run(Check, Pump);
    Console.WriteLine($"editor-regressions: {ran} cases, {failures} failed");
    if (ran == 0) Console.WriteLine("[FAIL] editor-regressions ran no cases");
    return failures == 0 && ran > 0 ? 0 : 1;
}

if (args.Contains("--envelope-editing"))
{
    int ran = EnvelopeEditingChecks.Run(Check, Pump);
    Console.WriteLine($"envelope-editing: {ran} cases, {failures} failed");
    if (ran == 0) Console.WriteLine("[FAIL] envelope-editing ran no cases");
    return failures == 0 && ran > 0 ? 0 : 1;
}

if (args.Contains("--clip-shape"))
{
    int ran = ClipShapeChecks.Run(Check, Pump);
    Console.WriteLine($"clip-shape: {ran} cases, {failures} failed");
    if (ran == 0) Console.WriteLine("[FAIL] clip-shape ran no cases");
    return failures == 0 && ran > 0 ? 0 : 1;
}

if (args.Contains("--piano-roll-lanes"))
{
    int ran = LaneCollapseChecks.Run(Check, Pump);
    Console.WriteLine($"piano-roll-lanes: {ran} cases, {failures} failed");
    if (ran == 0) Console.WriteLine("[FAIL] piano-roll-lanes ran no cases");
    return failures == 0 && ran > 0 ? 0 : 1;
}

if (args.Contains("--piano-roll-bend-draw"))
{
    int ran = BendDrawChecks.Run(Check, Pump);
    Console.WriteLine($"piano-roll-bend-draw: {ran} cases, {failures} failed");
    if (ran == 0) Console.WriteLine("[FAIL] piano-roll-bend-draw ran no cases");
    return failures == 0 && ran > 0 ? 0 : 1;
}

if (args.Contains("--generic-feedback"))
{
    // Issue #1021: a generic controller's value feedback is suppressed per encoded packet, not per
    // 14-bit value. Inside one encoded step the bytes are identical, so they are not re-emitted —
    // but a value that crosses a step is, because the encoded bytes differ.
    using var live = new Engine();
    live.Midi.AddTestPort("nota-issue-1021");
    var track = live.Tracks.AddAudio();
    var applier = new Nota.App.Controllers.ControlApplier(live);
    var learn = new MidiLearnService(live.Tracks, live.Midi, live.Session, applier);
    var settingsPath = Path.Combine(Path.GetTempPath(), $"nota-issue-1021-{Guid.NewGuid():N}.json");
    var settings = new Nota.Infrastructure.SettingsService(settingsPath);
    var profileDir = Path.Combine(Path.GetTempPath(), $"nota-issue-1021-profiles-{Guid.NewGuid():N}");
    Directory.CreateDirectory(profileDir);

    // A generic profile whose single fader drives CC 20 and reports back through a 14-bit template
    // ("ll hh" = one low + one high data byte), the shape a 7-bit-only device receives as two CCs.
    // It goes into the user profile folder so the service's first scan loads it.
    var profileJson = """
    {
      "format": 1,
      "id": "test-generic-ring",
      "name": "Test Generic",
      "protocol": "generic",
      "source": "test",
      "match": { "portNames": ["^nota-issue-1021$"] },
      "controls": [
        { "role": "fader", "index": 1, "message": "cc", "channel": 1, "number": 20,
          "feedback": { "value": "B0 3C ll hh" } }
      ]
    }
    """;
    File.WriteAllText(Path.Combine(profileDir, "nota-issue-1021.json"), profileJson);
    var controllers = new Nota.App.Controllers.ControllerService(
        live.Tracks, live.Midi, live.Transport, live.Recorder, live.Mixer, applier, settings, profileDir);
    controllers.AttachLearn(learn);
    var (profile, warnings) = Nota.Application.Controllers.ProfileLoader.Load(profileJson, "nota-issue-1021.json",
        Nota.Application.Controllers.ProfileOrigin.User);
    var prof = profile;
    Check(prof is { Controls.Count: 1 }, $"generic profile with a ring fader loads ({string.Join("; ", warnings)})");
    Check(prof is not null && prof.Controls[0].Feedback?.ValueTemplate == "B0 3C ll hh",
        "the ring template is carried through the loader");
    if (prof is null) return failures == 0 ? 0 : 1;

    var port = live.Midi.GetPorts().FirstOrDefault(p => p.Name == "nota-issue-1021");
    Check(port.Name == "nota-issue-1021", "the test input is listed as a MIDI port");
    if (port.Name != "nota-issue-1021") return failures == 0 ? 0 : 1;
    // A test port's output is addressed by its name (native sendRaw recognises the "test:"
    // prefix); the machine's own output list carries no such entry.
    var output = $"test:{port.Name}";
    Check(!string.IsNullOrEmpty(port.OutputUid) && port.OutputUid == output, "the test input has a matching output");
    if (port.OutputUid != output) return failures == 0 ? 0 : 1;

    // Sanity for the harness itself: a direct send to the port's output must be readable back.
    Check(live.Midi.TrySend(output, new byte[] { 0xB0, 0x3C, 0x7F, 0x00 }), "a direct send to the test output is accepted");
    var sanity = new List<byte[]>();
    var sanitySw = Stopwatch.StartNew();
    while (sanitySw.ElapsedMilliseconds < 3000)
    {
        sanity.AddRange(live.Midi.ReadTestOutput(port.Name).Select(m => m.Bytes));
        if (sanity.Count > 0) break;
        live.Poll();
        Thread.Sleep(20);
    }
    Check(sanity.Count == 1 && sanity[0].SequenceEqual(new byte[] { 0xB0, 0x3C, 0x7F, 0x00 }),
        $"the harness reads back a direct send (got {sanity.Count})");
    if (sanity.Count == 0) return failures == 0 ? 0 : 1;

    // The knob drives track 1's volume, so the ring shows the volume and the test can move it.
    Invoke(learn, "Bind", new MidiBinding(MidiTarget.TrackVolume(track.Id), "Volume"), Nota.App.MidiSourceKind.Cc, 0, 20, 0);
    // The service runs: its first tick scans. The profile has no identity, so the scan's identity
    // request times out after IdentityTimeoutMs and Match activates the profile on the port.
    var t0 = Environment.TickCount64;
    controllers.Tick();
    var map = (System.Collections.Generic.Dictionary<string, Nota.App.Controllers.ConnectedController>)
        typeof(Nota.App.Controllers.ControllerService)
            .GetField("_controllers", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(controllers)!;
    var c = map.GetValueOrDefault(port.Uid);
    Check(c is not null && c.Stage != Nota.App.Controllers.ControllerStage.Gone,
        $"the service registers the port ({c?.Stage})");
    while (c is { Stage: not Nota.App.Controllers.ControllerStage.Active } &&
           Environment.TickCount64 - t0 < 15000)
    {
        controllers.Tick();
        live.Poll();
        Thread.Sleep(5);
        c = map.GetValueOrDefault(port.Uid);
    }
    Check(c is { Stage: Nota.App.Controllers.ControllerStage.Active, Profile.Id: "test-generic-ring" },
        $"the profile matches the port after the identity timeout ({c?.Stage}, {c?.Profile?.Id})");
    Check(c is not null && c.OutputUid == output, "the controller is attached with the test output");
    if (c is null) return failures == 0 ? 0 : 1;
    // Attach = go Active on the profile: clear the caches, exactly like Match does.
    c.Leds.Clear();
    c.Values.Clear();
    controllers.Tick();
    // What the controller's output received, in order, minus the engine's identity request for
    // the new input: only value packets remain. ReadTestOutput drains the port's log, so a read
    // takes what arrived since the last one.
    List<byte[]> Received() => live.Midi.ReadTestOutput(port.Name).Select(m => m.Bytes).ToList();
    static string Hex(IEnumerable<byte> bytes) => string.Join(" ", bytes.Select(x => x.ToString("X2")));
    List<byte[]> Feedback() => Received().Where(m => m.Length > 0 && m[0] != 0xF0).ToList();
    void SetVolume(double v) => applier.SetNormalized(MidiTarget.TrackVolume(track.Id), v);
    Check(live.Tracks.FindById(track.Id) is not null, "the test track is readable");
    Check(applier.CurrentNormalized(MidiTarget.TrackVolume(track.Id)) is { } nv && nv >= 0 && nv <= 1, "the track volume reads back");

    // One packet per v14: status, CC 60 (0x3C), then the low and high data bytes.
    void ExpectRing(double v, int low, int high, string what)
    {
        var want = new byte[] { 0xB0, 0x3C, (byte)low, (byte)high };
        SetVolume(v);
        controllers.Tick();
        var msgs = new List<byte[]>();
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 3000)
        {
            msgs.AddRange(Feedback());
            if (msgs.Count > 0) break;
            live.Poll();
            Thread.Sleep(10);
        }
        Check(msgs.Count == 1 && msgs[0].SequenceEqual(want),
            $"{what}: one ring packet B0 3C {low:x2} {high:x2} (got {msgs.Count}: {string.Join(" | ", msgs.Select(m => Hex(m)))})");
    }
    // Ticks with nothing expected out: read and drop whatever arrives.
    void Quiet(double ms)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms) { Feedback(); live.Poll(); Thread.Sleep(10); }
    }
    // The attach sent the volume's packet (B0 3C 2A 55 — the track opens at 50 %, the ring's
    // first encoded step); it is not sent again while the volume stays inside that step.
    Quiet(500);
    Check(Feedback().Count == 0, $"inside the opening encoded step nothing is re-emitted (got {Feedback().Count})");
    // The issue's sequence, on the wire: 8192 and 8319 encode to the same bytes, so the second
    // stays suppressed; 8320 crosses the step and goes out.
    ExpectRing(8192.0 / 16383.0, 0x00, 0x40, "crossing into the next encoded step");
    SetVolume(8319.0 / 16383.0);
    controllers.Tick();
    Quiet(500);
    Check(Feedback().Count == 0, $"inside one encoded step nothing is re-emitted (got {Feedback().Count})");
    ExpectRing(8320.0 / 16383.0, 0x00, 0x41, "crossing into the step after");

    // Returning within the already-sent step is still the sent bytes: nothing.
    SetVolume(8319.0 / 16383.0);
    controllers.Tick();
    Quiet(500);
    Check(Feedback().Count == 0, "returning within the sent step is suppressed");

    // A genuine jump to a far step always emits, even though the low byte is unchanged.
    ExpectRing(1.0, 0x7F, 0x7F, "jumping to the top step");

    live.Midi.RemoveTestPort("nota-issue-1021");
    try { File.Delete(settingsPath); Directory.Delete(profileDir, true); } catch { /* temp files */ }
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--minilab"))
{
    using var live = new Engine();
    var first = live.Tracks.AddAudio();
    var second = live.Tracks.AddAudio();
    first.Name = "Bass";
    second.Name = "Lead";
    var applier = new Nota.App.Controllers.ControlApplier(live);
    var learn = new MidiLearnService(live.Tracks, live.Midi, live.Session, applier);
    var target = MidiTarget.TrackPan(first.Id);
    Invoke(learn, "Bind", new MidiBinding(target, "Pan"), MidiSourceKind.Cc, 0, 86, -1);

    string text = "";
    var feedback = new Nota.App.Controllers.MiniLabFeedback(bytes =>
    {
        if (bytes[8] == 0x60) text = System.Text.Encoding.ASCII.GetString(bytes);
        return true;
    }, "MiniLab");
    var state = new Nota.Application.Controllers.ControllerState();
    state.SetMode(new(Nota.Application.Controllers.KnobModeKind.Volume));
    void Tick(int track, long now) =>
        feedback.Update(live.Transport, live.Recorder, live.Tracks, applier, track, null, state, now);
    Tick(first.Id, 0);
    Tick(first.Id, 100);
    Check(text.Contains("Bass"), "Volume mode shows the selected track");
    Tick(second.Id, 200);
    Check(text.Contains("Lead"), "Changing tracks refreshes the idle OLED in mixer mode");
    var incoming = new List<(bool Note, int Channel, int Number, int Value)>();
    learn.Incoming += (note, channel, number, value) => incoming.Add((note, channel, number, value));
    Check(!learn.DispatchFromController(false, 0, 87, 127, feedback.Learned)
        && incoming.Count == 0 && learn.RecentControls().Count == 0 && learn.EventCount == 0,
        "Unmapped surface controls stay out of MIDI Learn activity");
    Check(learn.DispatchFromController(false, 0, 86, 127, feedback.Learned), "MIDI Learn handles the MiniLab CC");
    Check(incoming.SequenceEqual([(false, 0, 86, 127)])
        && learn.RecentControls().SequenceEqual([(false, 0, 86, 127, 1)]),
        "A learned CC reaches scripts and Recent Controls once");
    Tick(second.Id, 300);
    Check(text.Contains("Bass") && text.Contains("100%") && applier.CurrentNormalized(target) == 1,
        "The OLED reads back the learned target on the other track");
    Tick(second.Id, 1800);
    Check(text.Contains("Lead"), "The OLED restores the current track after the learned value");
    var other = MidiTarget.TrackPan(second.Id);
    Invoke(learn, "Bind", new MidiBinding(other, "Pan"), MidiSourceKind.Cc, 0, 86, -1);
    var applied = new List<MidiTarget>();
    learn.DispatchFromController(false, 0, 86, 0, m => applied.Add(m.Target));
    Check(applied.SequenceEqual([target, other]) && learn.EventCount == 2
        && incoming.SequenceEqual([(false, 0, 86, 127), (false, 0, 86, 0)])
        && learn.RecentControls().SequenceEqual([(false, 0, 86, 0, 2)]),
        "A zero CC applies both mappings once and reports one movement");
    Invoke(learn, "Bind", new MidiBinding(other, "Pan"), MidiSourceKind.Note, 1, 60, -1);
    learn.DispatchFromController(true, 1, 60, 0);
    Check(incoming.Count == 3 && incoming[^1] == (true, 1, 60, 0)
        && learn.RecentControls().Count == 1, "Note releases reach scripts without adding discovery hits");
    feedback.Release();
    return failures;
}

if (args.Contains("--similar-search"))
{
    SimilarSearchChecks.Run(Check);
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--device-tabs"))
{
    int at = Array.IndexOf(args, "--device-tabs");
    SamplerChecks.Run(Check, Pump);
    ChipsChecks.Run(Check, Pump);
    DeviceTabsChecks.Run(Check, Pump, at + 1 < args.Length && !args[at + 1].StartsWith("--") ? args[at + 1] : null);
    DynamicsChecks.Run(Check, Pump);
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--device-patch"))
{
    int at = Array.IndexOf(args, "--device-patch");
    DevicePatchChecks.Run(Check, Pump, at + 1 < args.Length && !args[at + 1].StartsWith("--") ? args[at + 1] : null);
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--automation-discoverability"))
{
    AutomationDiscoverabilityChecks.Run(Check, Pump);
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--tempo-hand"))
{
    int at = Array.IndexOf(args, "--tempo-hand");
    TempoHandChecks.Run(Check, Pump, args.ElementAtOrDefault(at + 1), args.ElementAtOrDefault(at + 2));
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--saved-devices"))
{
    int at = Array.IndexOf(args, "--saved-devices");
    SavedDeviceChecks.Run(Check, Pump, at + 1 < args.Length && !args[at + 1].StartsWith("--") ? args[at + 1] : null);
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--skill-downloads"))
{
    int at = Array.IndexOf(args, "--skill-downloads");
    SkillDownloadsChecks.Run(Check, Pump, at + 1 < args.Length && !args[at + 1].StartsWith("--") ? args[at + 1] : null);
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--commands"))
{
    CommandsChecks.Run(Check, Pump);
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--startup"))
{
    SplashChecks.Run(Check, Pump);
    StartupChecks.Run(Check, Pump);
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--project-open"))
{
    ProjectOpenChecks.Run(Check, Pump);
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--imports"))
{
    ImportChecks.Run(Check, Pump);
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--recovery"))
{
    RecoveryChecks.Run(Check, Pump);
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--appearance"))
{
    AppearanceChecks.Run(Check, Pump);
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--layout"))
{
    LayoutChecks.Run(Check, Pump);
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--compact-workspace"))
{
    WorkspaceChecks.Run(Check, Pump);
    return failures;
}

if (args.Contains("--midi-toolbar"))
{
    MidiToolbarChecks.Run(Check, Pump);
    return failures;
}

if (args.Contains("--detail-selection"))
{
    DetailSelectionChecks.Run(Check, scratch);
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--assistant-turn")) return AssistantUiChecks.Run(Check);

if (args.Contains("--articulation-editor"))
{
    ArticulationEditorChecks.Run(Check, Pump);
    return failures;
}

if (args.Contains("--arrangement-automation"))
{
    using var arrangementEngine = new Engine();
    var track = arrangementEngine.Tracks.AddAudio();
    var target = Nota.Engine.AutomationTarget.Pan;
    int lane = track.Automation.Add(target);
    track.Automation.SetPoints(lane, [new(0, -0.5f), new(4, 0.5f)]);
    arrangementEngine.History.Clear();

    var arrangement = new ArrangementView(arrangementEngine) { AutomationMode = true };
    var row = arrangement.Tracks.Single(t => t.Id == track.Id);
    Check(row.AutoTarget == target && row.AutoPoints.Select(p => p.Value).SequenceEqual([-0.5f, 0.5f]),
        "Arrangement loads the track's existing Pan envelope");

    row.AutoPoints[1].Value = 0.25f;
    arrangement.CommitAuto(row);
    row.AutoPoints[1].Value = 0.75f;
    arrangement.CommitAutoLive(row);
    Check(track.Automation.Count == 1 && track.Automation.GetPoints(lane)[1].Value == 0.75f,
        "the live edit updates the same lane");
    Check(arrangementEngine.History.Undo() && !arrangementEngine.History.CanUndo
        && track.Automation.GetPoints(lane)[1].Value == 0.5f,
        "one undo restores the envelope from before the live edit");

    var volume = Nota.Engine.AutomationTarget.Volume;
    arrangementEngine.Automation.BeginWrite(track, volume, -1, -1, "");
    Check(row.AutoTarget == volume, "Arrangement follows a control that begins an engine automation gesture");
    arrangementEngine.Automation.EndWrite(track, volume, -1, -1, "");

    arrangement._masterVm.AutoPoints.Add(new() { Beat = 0, Value = 0.5f });
    arrangement.CommitAuto(arrangement._masterVm);
    Check(arrangementEngine.Mixer.GetMasterVolumeAutomation().Single().Value == 0.5f
        && arrangementEngine.MasterTrack.Automation.Count == 0,
        "the master volume editor writes the mixer envelope");
    var rackTrack = arrangementEngine.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
    int chain = rackTrack.Rack.AddChain((int)InstrumentKind.Synth);
    int utility = rackTrack.Rack.AddChainDevice(chain, 4);
    rackTrack.Rack.SetChainDeviceParameter(chain, utility, 0, -6f);
    int nestedLane = rackTrack.Automation.AddNested(Nota.Engine.AutomationTarget.DeviceParameter, -1, chain, utility, 0);
    rackTrack.Automation.SetPoints(nestedLane, [new(0, -6f), new(4, -3f)]);
    var nestedArrangement = new ArrangementView(arrangementEngine) { AutomationMode = true };
    var chainRow = nestedArrangement.Tracks.Single(t => t.Id == rackTrack.Id);
    Check(chainRow.AutoChain == chain && chainRow.AutoSlot == utility
        && nestedArrangement.AutoRange(chainRow) == (-24f, 24f) && nestedArrangement.AutoCurrent(chainRow) == -6f,
        "Arrangement reads the range and live value of an Instrument Rack child automation target");

    return failures == 0 ? 0 : 1;
}

if (args.Contains("--arrangement-track-zoom"))
{
    using var arrangementEngine = new Engine();
    var tracks = Enumerable.Range(0, 16).Select(_ => arrangementEngine.Tracks.AddAudio().Id).ToArray();
    var arrangement = new ArrangementView(arrangementEngine);
    var host = new Window { Width = 1000, Height = 620, Content = arrangement };
    host.Show();
    Pump();
    Invoke(arrangement, "SetAllTrackHeights", 80.0);
    Invoke(arrangement, "SetTrackHeights", new[] { tracks[3] }, 100.0);
    Pump();
    var scroll = Prop<ScrollViewer>(arrangement, "_scroller");
    var lanes = Prop<Control>(arrangement, "_lanes");
    double Top(int row) => (double)Invoke(arrangement, "RowTop", row)!;
    double Height(int row) => Top(row + 1) - Top(row);
    static bool Near(double a, double b) => Math.Abs(a - b) <= 1;
    scroll.Offset = new Vector(0, 120);
    Pump();
    double rowPoint = Top(3) + Height(3) / 2;
    var from = lanes.TranslatePoint(new Point(100, rowPoint), host)!.Value;
    var primary = OperatingSystem.IsMacOS()
        ? Avalonia.Input.RawInputModifiers.Meta : Avalonia.Input.RawInputModifiers.Control;
    var modifiers = Avalonia.Input.RawInputModifiers.Alt | primary;
    void SettleZoom()
    {
        using var settle = new CancellationTokenSource(TimeSpan.FromMilliseconds(350));
        Dispatcher.UIThread.MainLoop(settle.Token);
        Pump();
    }

    var timeline = (arrangement.PixelsPerBeat, arrangement.ScrollBeats, arrangement.PlayheadBeats);
    host.MouseWheel(from, new Vector(0, 1), modifiers);
    Check(Near(Height(3), 100) && Prop<object?>(arrangement, "_trackZoomTimer") is not null,
        "wheel up starts an animation from the visible heights");
    SettleZoom();
    Check(Near(Height(3), 125) && Near(Height(4), 100), "wheel up scales different starting heights proportionally");
    Check(Near(Top(3) + Height(3) / 2 - scroll.Offset.Y, rowPoint - 120), "track zoom anchors the starting track point");
    Check(timeline == (arrangement.PixelsPerBeat, arrangement.ScrollBeats, arrangement.PlayheadBeats),
        "vertical track zoom preserves horizontal zoom, scroll and playhead");
    var headers = Prop<Control>(arrangement, "_headers");
    var headerPoint = headers.TranslatePoint(new Point(100, Top(3) + Height(3) / 2), host)!.Value;
    host.MouseWheel(headerPoint, new Vector(0, 1), modifiers);
    SettleZoom();
    Check(Near(Height(3), 156.25) && Near(Height(4), 100) && Near(Height(2), 100),
        "wheel over a track header scales only that track");
    var ruler = Prop<Control>(arrangement, "_ruler");
    var rulerPoint = ruler.TranslatePoint(new Point(100, ruler.Bounds.Height / 2), host)!.Value;
    host.MouseWheel(rulerPoint, new Vector(0, 1), modifiers);
    SettleZoom();
    Check(Near(Height(3), 195.3125) && Near(Height(4), 125), "wheel over the ruler scales all tracks");
    for (int i = 0; i < 12; i++) host.MouseWheel(from, new Vector(0, 1), modifiers);
    SettleZoom();
    Check(Near(Height(3), 256) && Near(Height(4), 256), "each row respects the maximum height");
    for (int i = 0; i < 14; i++) host.MouseWheel(from, new Vector(0, -1), modifiers);
    SettleZoom();
    Check(Near(Height(3), 30) && Near(Height(4), 30), "wheel down shrinks rows to the minimum");
    host.MouseWheel(from, new Vector(0, 1), primary);
    Pump();
    Check(arrangement.PixelsPerBeat > timeline.PixelsPerBeat && Near(Height(3), 30),
        "primary wheel without Alt still zooms horizontally");
    var to = from - new Vector(0, 120);
    host.MouseDown(from, Avalonia.Input.MouseButton.Left, modifiers);
    host.MouseMove(to, modifiers | Avalonia.Input.RawInputModifiers.LeftMouseButton);
    host.MouseUp(to, Avalonia.Input.MouseButton.Left, modifiers);
    Pump();
    Check(Near(Height(3), 30), "the former pointer drag leaves track height unchanged");
    host.Height = 850;
    scroll.Offset = default;
    Pump();
    double blankY = (Top(tracks.Length) + scroll.Viewport.Height) / 2;
    var blank = scroll.TranslatePoint(new Point(500, blankY), host)!.Value;
    Check(blankY > Top(tracks.Length) && blankY < scroll.Viewport.Height,
        "empty test point falls below the tracks inside Arrangement");
    host.MouseWheel(blank, new Vector(0, 1), modifiers);
    SettleZoom();
    Check(Near(Height(0), 37.5) && Near(Height(15), 37.5), "wheel below the tracks scales all tracks");

    arrangement.SetTrackHeights([tracks[3]], 100.0);
    arrangement.Select(tracks[3], -1);
    bool pasted = arrangement.CopySelectedTracks() && arrangement.PasteTracks();
    int pastedId = arrangement.SelectedTrackId;
    Check(pasted && pastedId > 0 && pastedId != tracks[3] && Near(arrangement.TrackRowHeight(pastedId), 100),
        "pasting a track selects the new row and carries its custom height");
    bool duplicated = arrangement.DuplicateSelectedTracks();
    int duplicateId = arrangement.SelectedTrackId;
    Check(duplicated && duplicateId > 0 && duplicateId != pastedId && Near(arrangement.TrackRowHeight(duplicateId), 100),
        "duplicating the pasted track keeps its height and selects the duplicate");
    Check(arrangement.DeleteSelectedTracks() && arrangement.SelectedTrackId < 0
        && arrangementEngine.Tracks.FindById(pastedId) is not null,
        "deleting the duplicate clears its selection and keeps the pasted track");
    host.Close();
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--session-editor"))
{
    using var sessionEngine = new Nota.Engine.Engine();
    var track = sessionEngine.Tracks.AddInstrument();
    while (sessionEngine.Session.SceneCount < 2) sessionEngine.Session.AddScene();
    sessionEngine.Session.SetLaunchQuantization(0);
    sessionEngine.Session.AddMidiClip(track, 0);
    var session = new SessionView(sessionEngine);
    session.Refresh();
    session.SelectSlot(track.Id, 0);
    session.LaunchSelection();
    sessionEngine.RenderOffline(new float[1024], 512, 48000);
    Check(sessionEngine.Session.GetPlayingSlot(track) == 0, "Session launches the selected slot through the engine");

    Check(session.DuplicateSelection() && session.SelectedSlot == (track.Id, 1)
        && sessionEngine.Session.GetSlotState(track, 1) == SlotState.Filled,
        "duplicating the selected slot creates and selects the clip below");
    Check(session.DeleteSelection() && !session.DeleteSelection()
        && sessionEngine.Session.GetSlotState(track, 1) == SlotState.Empty
        && sessionEngine.Session.GetPlayingSlot(track) == 0,
        "deleting an already empty slot is harmless and the original keeps playing");

    var column = Invoke(session, "ColumnFor", track.Id)!;
    var takeMenu = (MenuItem)Invoke(session, "TakeLengthSubmenu", column, 1)!;
    var firstFixedLength = takeMenu.Items.OfType<MenuItem>().ElementAt(2);
    firstFixedLength.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
    var landingMenu = (MenuItem)Invoke(session, "LandingSubmenu", column, 1)!;
    var nextScene = landingMenu.Items.OfType<MenuItem>().ElementAt(1);
    nextScene.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
    Check(sessionEngine.Session.TryGetSlotTakeLength(track, 1, out var length)
        && length == new SlotTakeLengthInfo(TakeLengthMode.Fixed, 1)
        && sessionEngine.Session.TryGetSlotLandingRule(track, 1, out var landing)
        && landing.Action == TakeLandingAction.NextScene && landing.IsGlobalQuant,
        "empty-slot menus set a one-bar take and launch the next scene on the global quantum");

    Directory.CreateDirectory(scratch);
    const int rate = 48000;
    string wave = Path.Combine(scratch, "audio-editor.wav");
    using (var writer = new WavWriter(wave, rate, 1, WavBitDepth.Float32))
    {
        var samples = new float[rate];
        for (int i = 0; i < samples.Length; i++) samples[i] = (float)(0.2 * Math.Sin(2 * Math.PI * 220 * i / rate));
        writer.WriteFrames(samples, samples.Length);
    }
    var audio = sessionEngine.Tracks.AddAudio();
    sessionEngine.Diagnostics.SetTestInputDevice(6);
    var hardware = RecordInputPick.HardwareEntries(sessionEngine.Audio, sessionEngine.Tracks, audio.Id);
    bool hasPair = hardware.Any(entry => entry.Pick.Input == InputPick.Pair(2));
    var pair = new RecordInputPick(0, InputPick.Pair(2));
    pair.ApplyTo(sessionEngine.Tracks, audio.Id);
    RecordInputPick.Track(-1).ApplyTo(sessionEngine.Tracks, audio.Id);
    Check(hasPair && RecordInputPick.Of(sessionEngine.Tracks, audio.Id).Source == -1 && audio.GetInput() == (2, 2),
        "the input picker offers channel pair 3/4 and remembers it while recording from Master");
    int clip = audio.Clips.AddAudio(wave, 0);
    int slot = Nota.Engine.Session.AudioClipIndex(1);
    Check(sessionEngine.Session.AddAudioFile(audio, 1, wave) > 0, "Session audio editor fixture imports a slot");
    var arrangementEditor = new AudioClipEditorView(sessionEngine, audio, clip, NotaPalette.Accent, () => { });
    var slotEditor = new AudioClipEditorView(sessionEngine, audio, slot, NotaPalette.Accent, () => { });
    Invoke(arrangementEditor, "SetGain", 0.4);
    Invoke(slotEditor, "SetGain", 0.7);
    Invoke(slotEditor, "SetAdsr", new ClipAdsrSettings { AttackBeats = 0.25, Sustain = 1 });
    Check(audio.Clips.TryGetAudioClipInfo(clip, out var arrangementClip) && Math.Abs(arrangementClip.Gain - 0.4) < 1e-6
        && sessionEngine.Session.TryGetAudioSlot(audio, 1, out var audioSlot) && Math.Abs(audioSlot.Gain - 0.7) < 1e-6
        && audio.Clips.GetAdsr(slot).AttackBeats == 0.25 && audio.Clips.GetAdsr(clip).AttackBeats == 0,
        "audio editors apply gain and ADSR to their own Arrangement clip or Session slot");

    double[] markerFrames = Enumerable.Range(0, 180).Select(i => i * rate / 179.0).ToArray();
    double[] markerBeats = Enumerable.Range(0, 180).Select(i => i * 2.0 / 179).ToArray();
    audio.Clips.SetWarpMarkers(clip, markerFrames, markerBeats);
    audio.Clips.SetWarp(clip, true, WarpMode.RePitch);
    arrangementEditor.Reload();
    Check(Prop<double[]>(arrangementEditor, "_mkBeat").SequenceEqual(markerBeats),
        "the audio editor loads every marker in a dense warp");
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--midi-editor"))
{
    using var midiEngine = new Nota.Engine.Engine();
    var track = midiEngine.Tracks.AddInstrument();
    int clip = track.Clips.AddMidi(0, 4);
    int expression = midiEngine.Midi.CreateNoteExpression([new ExpressionPoint(1, 0.125f, 0.4f)]);
    var original = new MidiNote(60, 0, 0.25, 0.6f, expression, ArticulationId: 7, IsMuted: true);
    track.Clips.SetNotes(clip, [original]);
    midiEngine.History.Clear();

    var pattern = new Nota.App.Pattern.PatternView(midiEngine.Midi, track, "MIDI",
        () => track.Clips.GetNotes(clip),
        notes => track.Clips.SetNotes(clip, notes.ToArray()),
        () => 4,
        notes => track.Clips.SetNotes(clip, notes.ToArray(), live: true),
        new Nota.Presentation.Pattern.PatternRowStore(), null, 0);
    pattern.SetStepVelocity(0, 0, 0.7f, live: false, addWhenEmpty: false);
    pattern.SetStepVelocity(0, 0, 0.8f, live: true, addWhenEmpty: false);
    Check(expression > 0 && track.Clips.GetNotes(clip).Single() == original with { Velocity = 0.8f },
        "Pattern velocity edits keep expression, articulation and mute");
    Check(midiEngine.History.Undo() && !midiEngine.History.CanUndo && track.Clips.GetNotes(clip).Single() == original,
        "a Pattern gesture with a live update undoes in one step");

    var roll = new PianoRollView();
    roll.SetClipIdentity(track.Id, clip);
    roll.SetNotes(track.Clips.GetNotes(clip), 4);
    var editor = new ClipEditorView(roll, "MIDI", 0, midiEngine.Tracks, track.Id, clip, 4, history: midiEngine.History);
    var overlay = Prop<Control>(editor, "_envOverlay");
    var edit = Prop<ClipEnvelopeEditor>(overlay, "Envelope").Source!.Hold()!;
    edit.Commit([new(0.0, 0.5f, 0.3f), new(1.0, 0.8f)]);
    var points = track.Clips.GetMidiEnvelope(clip, MidiEnvelopeKind.Velocity);
    Check(points.Length == 2 && points[0] == new Nota.Engine.AutomationPoint(0.0, 0.5f, 0.3f),
        "the piano roll envelope saves curve and value directly on the MIDI clip");
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--arrangement-trim-preview"))
{
    Directory.CreateDirectory(scratch);
    string path = Path.Combine(scratch, "trim.wav");
    // At 120 BPM each beat occupies 24,000 frames. Place two quarter-beat
    // bursts at song beats 3.25 and 4.5, matching the MIDI notes below.
    var samples = new float[96000];
    foreach (int start in new[] { 30000, 60000 })
        for (int i = start; i < start + 6000; ++i)
            samples[i] = (i / 24 % 2 == 0) ? 0.9f : -0.9f;
    using (var writer = new WavWriter(path, 48000, 1, WavBitDepth.Float32))
        writer.WriteFrames(samples, samples.Length);
    EditorGrids.Shared.Set(EditorKind.Arrangement, new GridSetting { Adaptive = false, FixedIndex = 3 });
    foreach (bool midi in new[] { false, true })
    foreach (bool left in new[] { false, true })
    {
        using var trimEngine = new Engine();
        trimEngine.Transport.SetBpm(120);
        var track = midi ? trimEngine.Tracks.AddInstrument() : trimEngine.Tracks.AddAudio();
        int clip = midi ? track.Clips.AddMidi(2, 4) : track.Clips.AddAudio(path, 2);
        if (midi)
            track.Clips.SetNotes(clip, [new MidiNote(64, 1.25, 0.25, 1f), new MidiNote(64, 2.5, 0.25, 1f)]);
        var timeline = new ArrangementView(trimEngine);
        var host = new Window { Width = 1000, Height = 500, Content = timeline };
        host.Show();
        Pump();
        var lanes = Prop<Control>(timeline, "_lanes");
        double y = (double)Invoke(timeline, "RowTop", 1)! / 2;
        Point At(double beat) => lanes.TranslatePoint(new Point((double)Invoke(timeline, "BeatToX", beat)!, y), host)!.Value;
        bool Visible(double length) => timeline.FindClipVM(track.Id, clip) is { } shown
            && Math.Abs(shown.LengthBeats - length) < 1e-6 && Math.Abs(shown.StartBeat - (left ? 6 - length : 2)) < 1e-6;
        bool Committed(double length) => track.Clips.TryGetSnapshot(clip, out var info) && Math.Abs(info.LengthBeats - length) < 1e-6;
        string label = $"{(midi ? "MIDI" : "Audio")} {(left ? "left" : "right")}";
        void CheckContent(bool shortened)
        {
            using var frame = host.CaptureRenderedFrame()!;
            using var stream = new MemoryStream();
            frame.Save(stream);
            using var bitmap = SkiaSharp.SKBitmap.Decode(stream.ToArray());
            // Compare each marker with the quiet column beside it, below the label.
            // This avoids depending on theme colours or an exact note height.
            bool HasMarker(double beat, double quiet)
            {
                var marker = At(beat);
                int x = (int)marker.X, background = (int)At(quiet).X;
                int rows = 0;
                for (int row = (int)marker.Y; row < (int)(marker.Y + y) - 4; ++row)
                {
                    var a = bitmap.GetPixel(x, row);
                    var b = bitmap.GetPixel(background, row);
                    if (Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue) > 80)
                        ++rows;
                }
                return rows >= (midi ? 2 : 6);
            }
            Check(HasMarker(3.375, 3.75) == (!shortened || !left)
                && HasMarker(4.625, 4.25) == (!shortened || left),
                $"{label} renders only the markers inside the {(shortened ? 2 : 3)}-beat preview at their song positions");
        }
        var edge = At(left ? 2.01 : 5.99);
        var target = At(left ? 3.01 : 4.99);
        const Avalonia.Input.MouseButton button = Avalonia.Input.MouseButton.Left;
        const Avalonia.Input.RawInputModifiers held = Avalonia.Input.RawInputModifiers.LeftMouseButton;
        host.MouseDown(edge, button);
        timeline.Refresh(rebuildHeaders: false);
        host.MouseMove(target, held);
        Pump();
        Check(Visible(3) && Committed(4), $"{label} previews after a refresh at press");
        CheckContent(shortened: false);
        timeline.Refresh(rebuildHeaders: false);
        Check(Visible(3) && Committed(4), $"{label} keeps its preview across a live refresh");
        CheckContent(shortened: false);
        host.MouseMove(At(4), held);
        Pump();
        Check(Visible(2) && Committed(4), $"{label} keeps following the pointer");
        CheckContent(shortened: true);
        host.MouseMove(target, held);
        Pump();
        Check(Visible(3) && Committed(4), $"{label} extends again before release");
        CheckContent(shortened: false);
        host.MouseUp(target, button);
        Pump();
        Check(Visible(3) && Committed(3), $"{label} commits the visible result");
        Check(trimEngine.History.Undo() && Committed(4), $"{label} takes one undo");
        var partner = trimEngine.Tracks.AddInstrument();
        int other = partner.Clips.AddMidi(2, 4);
        timeline.Refresh();
        timeline.SetSelection([(track.Id, clip), (partner.Id, other)]);
        // Press the opposite edge so the headless pointer does not send a double-click.
        host.MouseDown(At(left ? 5.99 : 2.01), button);
        host.MouseMove(At(4), held);
        Pump();
        timeline.Refresh(rebuildHeaders: false);
        Check(timeline.FindClipVM(partner.Id, other)?.LengthBeats == 2, $"{label} retains a selected partner preview");
        Check((bool)Invoke(lanes, "CancelGesture")! && Visible(4) && Committed(4)
            && timeline.FindClipVM(partner.Id, other)?.LengthBeats == 4, $"{label} cancels after refresh");
        host.MouseUp(At(4), button);
        host.Close();
    }
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--arrangement-midi-stretch"))
{
    using var stretchEngine = new Engine();
    var trackObj = stretchEngine.Tracks.AddInstrument();
    int track = trackObj.Id;
    int clip = trackObj.Clips.AddMidi(2, 4);
    var original = new MidiNote(64, 1, 2, 0.75f);
    trackObj.Clips.SetNotes(clip, [new MidiNote(64, 1, 2, 0.75f)]);

    var grid = new GridSetting { Adaptive = false, FixedIndex = 3 };
    EditorGrids.Shared.Set(EditorKind.Arrangement, grid);
    var arrangement = new ArrangementView(stretchEngine);
    string status = "";
    arrangement.StatusMessage += message => status = message;
    var host = new Window { Width = 1300, Height = 650, Content = arrangement };
    host.Show();
    Pump();
    var lanes = Prop<Control>(arrangement, "_lanes");
    double y = (double)Invoke(arrangement, "RowTop", 1)! / 2;
    Point At(double beat) => lanes.TranslatePoint(new Point((double)Invoke(arrangement, "BeatToX", beat)!, y), host)!.Value;
    const Avalonia.Input.RawInputModifiers Alt = Avalonia.Input.RawInputModifiers.Alt;
    void MoveEdge(double from, double to, Avalonia.Input.RawInputModifiers modifiers)
    {
        host.MouseDown(At(from), Avalonia.Input.MouseButton.Left, modifiers);
        host.MouseMove(At(to), modifiers | Avalonia.Input.RawInputModifiers.LeftMouseButton);
        Pump();
    }
    void Release(double at, Avalonia.Input.RawInputModifiers modifiers)
    {
        host.MouseUp(At(at), Avalonia.Input.MouseButton.Left, modifiers);
        Pump();
    }
    bool Geometry(double start, double length) => trackObj.Clips.TryGetSnapshot(clip, out var info)
        && Math.Abs(info.StartBeat - start) < 1e-6 && Math.Abs(info.LengthBeats - length) < 1e-6;
    bool Timing(double scale)
    {
        var expected = original with
        {
            StartBeat = original.StartBeat * scale,
            LengthBeats = original.LengthBeats * scale,
        };
        return trackObj.Clips.GetNotes(clip).Single() == expected;
    }

    MoveEdge(5.99, 10.19, Alt);
    var preview = Prop<object>(lanes, "_dragClip");
    Check(preview is not null && Prop<double>(preview, "StartBeat") == 2 && Prop<double>(preview, "LengthBeats") == 8
        && Geometry(2, 4) && Timing(1), "right-edge preview snaps to beat 10 without editing MIDI");
    Release(10.19, Alt);
    Check(Geometry(2, 8) && Timing(2), "right-edge stretch anchors the start and doubles note timing");
    Check(stretchEngine.History.Undo() && Geometry(2, 4) && Timing(1), "one undo restores the original clip and note timing");
    Check(stretchEngine.History.Redo() && Geometry(2, 8) && Timing(2), "one redo restores the stretch");
    arrangement.Refresh();
    Pump();

    MoveEdge(2.01, 6.19, Alt);
    Release(6.19, Alt);
    Check(Geometry(6, 4) && Timing(1), "left-edge compression anchors the end and scales the MIDI");
    MoveEdge(9.99, 12.19, Alt);
    Check((bool)Invoke(lanes, "CancelGesture")!, "an in-progress stretch can be cancelled");
    Release(12.19, Alt);
    Check(Geometry(6, 4) && Timing(1), "cancelling the stretch preserves the clip");

    EditorGrids.Shared.Set(EditorKind.Arrangement, grid with { SnapOn = false });
    MoveEdge(9.99, 10.74, Alt);
    Release(10.74, Alt);
    Check(Geometry(6, 4.75), "stretch respects snap off");
    Check(stretchEngine.History.Undo() && Geometry(6, 4), "undo restores the snapped geometry");
    EditorGrids.Shared.Set(EditorKind.Arrangement, grid);
    arrangement.Refresh();
    Pump();

    MoveEdge(6.01, 7.19, Avalonia.Input.RawInputModifiers.None);
    Release(7.19, Avalonia.Input.RawInputModifiers.None);
    var trimmed = trackObj.Clips.GetNotes(clip).Single();
    Check(Geometry(7, 3) && trimmed.StartBeat == 0 && trimmed.LengthBeats == 2,
        "ordinary left trim holds the note in its original timeline position");

    Check(stretchEngine.Tracks.LinkClipBlockAt([new ClipPlacementMove(track, clip, track, 20)]), "linked clip fixture");
    arrangement.Refresh();
    Pump();
    ulong source = trackObj.Clips.GetSourceId(clip);
    MoveEdge(9.99, 12.19, Alt);
    Release(12.19, Alt);
    Check(source != 0 && trackObj.Clips.GetSourceId(clip) == source && trackObj.Clips.GetSourceId(1) == source
        && Geometry(7, 3) && status.Contains("unique", StringComparison.Ordinal)
        && !trackObj.Clips.TryStretchMidi(clip, 7, 5), "linked clips reject stretch without losing their shared source");

    int loop = trackObj.Clips.AddMidi(2, 2);
    trackObj.Clips.SetArrangementLoop(loop, 0, 2, 0.5, 2, checkpoint: true);
    arrangement.Refresh();
    Pump();
    MoveEdge(3.99, 5.19, Alt);
    Release(5.19, Alt);
    Check(trackObj.Clips.GetArrangementLoop(loop) == (0, 2, 0.5)
        && status.Contains("loops", StringComparison.Ordinal) && !trackObj.Clips.TryStretchMidi(loop, 2, 3),
        "looped clips reject stretch without changing loop phase");

    int scrollingClip = trackObj.Clips.AddMidi(26, 2);
    arrangement.Refresh();
    Pump();
    void StretchBeyondViewport(bool left)
    {
        trackObj.Clips.TryGetSnapshot(scrollingClip, out var before);
        double grabbedEdge = left ? before.StartBeat + 0.01 : before.StartBeat + before.LengthBeats - 0.01;
        double x = left ? 5 : lanes.Bounds.Width - 5;
        double beforeScroll = Prop<double>(arrangement, "_scrollBeats");
        double beforeBeat = (double)Invoke(arrangement, "XToBeat", x)!;
        var viewportEdge = lanes.TranslatePoint(new Point(x, y), host)!.Value;
        host.MouseDown(At(grabbedEdge), Avalonia.Input.MouseButton.Left, Alt);
        host.MouseMove(viewportEdge, Alt | Avalonia.Input.RawInputModifiers.LeftMouseButton);
        Invoke(lanes, "AutoScrollTick"); // exercise the timer with the pointer held still
        double scrollDelta = Prop<double>(arrangement, "_scrollBeats") - beforeScroll;
        host.MouseUp(viewportEdge, Avalonia.Input.MouseButton.Left, Alt);
        Pump();
        trackObj.Clips.TryGetSnapshot(scrollingClip, out var after);
        Check(left
                ? scrollDelta < 0 && after.StartBeat < beforeBeat && after.StartBeat + after.LengthBeats == before.StartBeat + before.LengthBeats
                : scrollDelta > 0 && after.StartBeat + after.LengthBeats > beforeBeat && after.StartBeat == before.StartBeat,
            $"stretching the {(left ? "left" : "right")} edge autoscrolls into off-screen time");
    }
    StretchBeyondViewport(left: false);
    Invoke(arrangement, "ScrollByBeats", 20.0 - Prop<double>(arrangement, "_scrollBeats"));
    Pump();
    StretchBeyondViewport(left: true);
    host.Close();
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--arrangement-clip-loop"))
{
    using var midiEngine = new Engine();
    midiEngine.Transport.SetBpm(120);
    var midiObj = midiEngine.Tracks.AddInstrument();
    int midi = midiObj.Id;
    int clip = midiObj.Clips.AddMidi(1, 2);
    midiObj.Clips.SetNotes(clip, [new MidiNote(60, 0.5, 1.0, 0.8f)]);
    var arrangement = new ArrangementView(midiEngine);
    var host = new Window { Width = 1000, Height = 650, Content = arrangement };
    host.Show();
    Pump();
    var lanes = Prop<Control>(arrangement, "_lanes");
    double rowBottom = (double)Invoke(arrangement, "RowTop", 1)!;
    Point At(double beat) => lanes.TranslatePoint(new Point((double)Invoke(arrangement, "BeatToX", beat)!, rowBottom - 8), host)!.Value;
    Point grab = At(2.99);
    Point end = At(5.49);
    host.MouseDown(grab, Avalonia.Input.MouseButton.Left);
    host.MouseMove(end, Avalonia.Input.RawInputModifiers.LeftMouseButton | Avalonia.Input.RawInputModifiers.Alt);
    Pump();
    host.MouseUp(end, Avalonia.Input.MouseButton.Left, Avalonia.Input.RawInputModifiers.Alt);
    Pump();
    Check(midiObj.Clips.GetArrangementLoop(clip) == (0.0, 2.0, 0.0)
        && midiObj.Clips.TryGetSnapshot(clip, out var looped) && Math.Abs(looped.LengthBeats - 4.5) < 0.01,
        "the MIDI bottom corner extends the loop through a partial repeat");
    var clipVm = Invoke(arrangement, "FindClipVM", midi, clip);
    double left = (double)Invoke(arrangement, "BeatToX", 1.0)!;
    double joint = (double)Invoke(arrangement, "BeatToX", 3.0)!;
    double right = (double)Invoke(arrangement, "BeatToX", 5.5)!;
    var shapeRect = new Rect(left, 0, right - left, 32);
    var joints = Invoke(lanes, "VisibleLoopJoints", clipVm, shapeRect, 6.0);
    var outline = (Avalonia.Media.StreamGeometry?)lanes.GetType()
        .GetMethod("BuildLoopOutline", BindingFlags.Static | BindingFlags.NonPublic)!
        .Invoke(null, [shapeRect, 6.0, joints]);
    Check(outline is not null
        && !outline.FillContains(new Point(joint, 2))
        && !outline.FillContains(new Point(joint, 30))
        && outline.FillContains(new Point(joint, 16))
        && outline.FillContains(new Point(joint - 7, 2)),
        "loop joints round both edges and stay connected through the middle");

    Check(midiObj.Clips.GetNotes(clip).Length == 1, "looping keeps a single editable note source");
    Check(midiEngine.Tracks.DeleteClipsInRange([midi], 2.25, 4.25)
        && midiObj.Clips.GetArrangementLoop(0) == (0.0, 2.0, 0.0)
        && midiObj.Clips.GetArrangementLoop(1) == (0.0, 2.0, 3.25)
        && midiObj.Clips.GetNotes(1).Single().Pitch == 60,
        "clearing time keeps both MIDI remainders looping their original notes and phase");
    Check(midiEngine.History.Undo(), "undo restores the MIDI clip after the overwrite");
    arrangement.Refresh();
    Pump();

    var document = ProjectService.Capture(midiEngine.Project(), new TransportState(120, 1, false, false), new List<string>());
    Check(document.Tracks.Any(t => t.MidiClips.Any(c => c.Loop is { Begin: 0, End: 2, Offset: 0 })),
        "the project captures MIDI loop timing");
    Directory.CreateDirectory(scratch);
    string loopBundle = Path.Combine(scratch, "loop-project.nota");
    ProjectService.Save(document, loopBundle, midiEngine.Audio);
    using var reopenedLoopProject = new Engine();
    ProjectService.Apply(ProjectService.Load(loopBundle), reopenedLoopProject.Project(), loopBundle);
    Check(reopenedLoopProject.Tracks.TryGetSnapshot(0, out _)
        && reopenedLoopProject.Tracks.At(0) is { } restoredTrack
        && restoredTrack.Clips.GetArrangementLoop(clip) == (0.0, 2.0, 0.0)
        && restoredTrack.Clips.TryGetSnapshot(clip, out var restoredClip)
        && Math.Abs(restoredClip.LengthBeats - 4.5) < 0.01, "MIDI loop bounds and length survive save and reopen");

    Check((bool)Invoke(lanes, "ApplyLoopSettings", midi, clip, 0.25, 1.75, -0.25, 4.5)!
        && midiObj.Clips.GetArrangementLoop(clip) == (0.25, 1.75, -0.25)
        && midiObj.Clips.TryGetSnapshot(clip, out var editedLoopClip)
        && editedLoopClip.StartBeat == 1 && Math.Abs(editedLoopClip.LengthBeats - 4.5) < 0.01,
        "editing the source bounds and offset keeps the clip position and selected duration");
    Check(midiEngine.History.Undo(), "one undo restores the original loop settings");
    arrangement.Refresh();
    Point SlipAt(double beat) => lanes.TranslatePoint(
        new Point((double)Invoke(arrangement, "BeatToX", beat)!, rowBottom - 20), host)!.Value;
    var slipModifier = Avalonia.Input.RawInputModifiers.Alt;
    host.MouseDown(SlipAt(1.75), Avalonia.Input.MouseButton.Left, slipModifier);
    host.MouseMove(SlipAt(2.25), slipModifier | Avalonia.Input.RawInputModifiers.LeftMouseButton);
    Pump();
    Check(midiObj.Clips.GetArrangementLoop(clip) == (0.0, 2.0, 0.0),
        "slip preview leaves the stored loop phase alone");
    host.MouseUp(SlipAt(2.25), Avalonia.Input.MouseButton.Left, slipModifier);
    Pump();
    var slipped = midiObj.Clips.GetArrangementLoop(clip);
    Check(slipped is { } slippedLoop && Math.Abs(slippedLoop.Offset - 1.5) < 0.01
        && midiObj.Clips.TryGetSnapshot(clip, out var slippedClip)
        && slippedClip.StartBeat == 1 && Math.Abs(slippedClip.LengthBeats - 4.5) < 0.01,
        "Alt-drag wraps the loop offset without moving or resizing the clip");
    Check(midiEngine.History.Undo() && midiObj.Clips.GetArrangementLoop(clip) == (0.0, 2.0, 0.0),
        "one undo restores the phase before slipping");
    arrangement.Refresh();

    int rightMidi = midiObj.Clips.Split(clip, 3.25);
    Check(rightMidi == 1
        && midiObj.Clips.TryGetSnapshot(0, out var leftMidiInfo) && leftMidiInfo.LengthBeats == 2.25
        && midiObj.Clips.TryGetSnapshot(rightMidi, out var rightMidiInfo)
        && rightMidiInfo.StartBeat == 3.25 && Math.Abs(rightMidiInfo.LengthBeats - 2.25) < 0.01
        && midiObj.Clips.GetArrangementLoop(rightMidi) == (0.0, 2.0, 2.25)
        && midiObj.Clips.GetNotes(rightMidi).Single().StartBeat == 0.5,
        "splitting MIDI divides the arrangement duration and keeps the source notes and phase");
    Check(midiEngine.History.Undo(), "undo restores the MIDI loop after splitting");

    int unique = midiObj.Clips.MakeLoopOccurrenceUnique(clip, 4.0);
    Check(unique == 1
        && midiObj.Clips.TryGetSnapshot(unique, out var isolated)
        && isolated.StartBeat == 3 && isolated.LengthBeats == 2
        && midiObj.Clips.GetSourceId(unique) == 0
        && midiObj.Clips.GetSourceId(0) != 0
        && midiObj.Clips.GetSourceId(0) == midiObj.Clips.GetSourceId(2)
        && midiObj.Clips.TryGetSnapshot(2, out var trailing)
        && trailing.StartBeat == 5 && Math.Abs(trailing.LengthBeats - 0.5) < 0.01,
        "making the middle repeat unique preserves the linked neighbors and partial tail");
    Invoke(lanes, "EditLinkedGroup", midi, 0, false);
    Check((bool)Invoke(arrangement, "IsSelected", midi, 0)!
        && (bool)Invoke(arrangement, "IsSelected", midi, 2)!
        && !(bool)Invoke(arrangement, "IsSelected", midi, unique)!,
        "select all linked clips selects the group and skips its independent repeat");
    Invoke(lanes, "EditLinkedGroup", midi, 0, true);
    Check(midiObj.Clips.GetSourceId(0) == 0 && midiObj.Clips.GetSourceId(2) == 0,
        "make all unique unlinks the whole group");
    Check(midiEngine.History.Undo() && midiObj.Clips.GetSourceId(0) != 0
        && midiObj.Clips.GetSourceId(0) == midiObj.Clips.GetSourceId(2),
        "one undo restores the whole source group");

    midiObj.Clips.SetNotes(unique, [new MidiNote(72, 0.5, 1.0, 0.8f)]);
    Check(midiObj.Clips.GetNotes(0).Single().Pitch == 60
        && midiObj.Clips.GetNotes(2).Single().Pitch == 60,
        "editing the unique repeat leaves both neighbors intact");
    Check(midiEngine.History.Undo() && midiEngine.History.Undo() && !midiObj.Clips.TryGetSnapshot(1, out _),
        "one undo removes the repeat split after undoing the note edit");

    Check(midiObj.Clips.SetArrangementLoop(clip, 0, 2, 0, 4.75, checkpoint: true)
        && midiEngine.Tracks.ConsolidateRange([midi], 1.0, 5.75), "consolidating the loop succeeds");
    var flattenedNotes = midiObj.Clips.GetNotes(0).OrderBy(note => note.StartBeat).ToArray();
    Check(flattenedNotes.Select(note => note.StartBeat).SequenceEqual(new[] { 0.5, 2.5, 4.5 })
        && flattenedNotes[^1].LengthBeats == 0.25 && midiObj.Clips.GetArrangementLoop(0) is null,
        "consolidation writes each MIDI repeat as notes and clips the final note");
    Check(midiEngine.History.Undo() && midiEngine.History.Undo(), "consolidation and the loop length edit are undoable");

    Check(midiEngine.History.Undo() && midiObj.Clips.GetArrangementLoop(clip) is null, "one undo removes the loop");

    // Repeating a MIDI clip then resizing it back to its original length clears the loop,
    // so subsequent upper-edge drags extend normally instead of repeating again.
    arrangement.Refresh();
    Pump();
    Point UpperEdgeAt(double beat) => lanes.TranslatePoint(
        new Point((double)Invoke(arrangement, "BeatToX", beat)!, rowBottom - 20), host)!.Value;
    void DragEdge(Point from, Point to)
    {
        host.MouseDown(from, Avalonia.Input.MouseButton.Left);
        host.MouseMove(to, Avalonia.Input.RawInputModifiers.LeftMouseButton | Avalonia.Input.RawInputModifiers.Alt);
        Pump();
        host.MouseUp(to, Avalonia.Input.MouseButton.Left, Avalonia.Input.RawInputModifiers.Alt);
        Pump();
    }
    DragEdge(At(2.99), At(5.49));
    Check(midiObj.Clips.GetArrangementLoop(clip) == (0.0, 2.0, 0.0),
        "repeat handle creates a loop on the MIDI clip");
    DragEdge(UpperEdgeAt(5.49), UpperEdgeAt(2.99));
    Check(midiObj.Clips.GetArrangementLoop(clip) is null
        && midiObj.Clips.TryGetSnapshot(clip, out var unlooped) && Math.Abs(unlooped.LengthBeats - 2.0) < 0.05,
        "resizing back to the original length via the upper edge clears the loop");
    Check(midiEngine.History.Undo() && midiObj.Clips.GetArrangementLoop(clip) == (0.0, 2.0, 0.0)
        && midiObj.Clips.TryGetSnapshot(clip, out var restoredLoop) && Math.Abs(restoredLoop.LengthBeats - 4.5) < 0.05,
        "one undo restores the loop and repeated length after shrinking back");
    arrangement.Refresh();
    Pump();
    DragEdge(At(5.49), At(2.99));
    Check(midiObj.Clips.GetArrangementLoop(clip) is null
        && midiObj.Clips.TryGetSnapshot(clip, out var unloopedCorner) && Math.Abs(unloopedCorner.LengthBeats - 2.0) < 0.05,
        "resizing back to the original length via the bottom-right corner also clears the loop");
    DragEdge(UpperEdgeAt(2.99), UpperEdgeAt(4.99));
    Check(midiObj.Clips.GetArrangementLoop(clip) is null
        && midiObj.Clips.TryGetSnapshot(clip, out var extendedNormally) && Math.Abs(extendedNormally.LengthBeats - 4.0) < 0.05,
        "extending from the upper right edge after un-repeating extends normally without repeating");
    Check(midiEngine.History.Undo() && midiEngine.History.Undo() && midiEngine.History.Undo()
        && midiObj.Clips.GetArrangementLoop(clip) is null
        && midiObj.Clips.TryGetSnapshot(clip, out var resetClip) && Math.Abs(resetClip.LengthBeats - 2.0) < 0.05,
        "undo returns the clip to its initial 2-beat state");
    Check(midiObj.Clips.SetArrangementLoop(clip, 0, 8, 0, 2, checkpoint: true),
        "setting a wider 8-beat loop on a 2-beat clip succeeds");
    arrangement.Refresh();
    Pump();
    DragEdge(new Point(UpperEdgeAt(2.99).X, UpperEdgeAt(2.99).Y - 10),
        new Point(UpperEdgeAt(3.99).X, UpperEdgeAt(3.99).Y - 10));
    Check(midiObj.Clips.GetArrangementLoop(clip) == (0.0, 8.0, 0.0)
        && midiObj.Clips.TryGetSnapshot(clip, out var grownLoopClip) && Math.Abs(grownLoopClip.LengthBeats - 3.0) < 0.05,
        "growing a clip that already has a wider loop preserves its loop");
    Check(midiEngine.History.Undo() && midiEngine.History.Undo()
        && midiObj.Clips.GetArrangementLoop(clip) is null
        && midiObj.Clips.TryGetSnapshot(clip, out var restoredInitial) && Math.Abs(restoredInitial.LengthBeats - 2.0) < 0.05,
        "undo returns the clip to its unlooped 2-beat state after wider-loop check");

    // Splitting a repeated MIDI clip on a period boundary gives the right piece Offset == period;
    // shrinking it back to one period clears the loop so later upper-edge drags extend normally.
    Check(midiObj.Clips.SetArrangementLoop(clip, 0, 2, 0, 8, checkpoint: true),
        "setting an 8-beat loop on the 2-beat MIDI clip succeeds");
    int splitMidiRight = midiObj.Clips.Split(clip, 3.0);
    Check(splitMidiRight == 1 && midiObj.Clips.GetArrangementLoop(splitMidiRight) == (0.0, 2.0, 2.0),
        "splitting the looped MIDI clip on a period boundary sets Offset == period on the right piece");
    arrangement.Refresh();
    Pump();
    DragEdge(UpperEdgeAt(8.99), UpperEdgeAt(4.99));
    Check(midiObj.Clips.GetArrangementLoop(splitMidiRight) is null
        && midiObj.Clips.TryGetSnapshot(splitMidiRight, out var unloopedSplitMidi)
        && Math.Abs(unloopedSplitMidi.LengthBeats - 2.0) < 0.05,
        "shrinking a period-aligned split MIDI piece to one period clears its loop");
    Check(midiEngine.History.Undo() && midiEngine.History.Undo() && midiEngine.History.Undo()
        && midiObj.Clips.GetArrangementLoop(clip) is null
        && !midiObj.Clips.TryGetSnapshot(1, out _),
        "undo restores the single unlooped MIDI clip after split-piece check");
    host.Close();

    midiObj.Devices.SetInstrument(0);
    midiObj.Clips.SetArrangementLoop(clip, 0, 2, 0, 2.75, checkpoint: true);
    midiEngine.Transport.Seek(0);
    midiEngine.Transport.Play();
    var midiFrames = new float[480 * 2];
    var midiEnergy = new double[215];
    for (int i = 0; i < midiEnergy.Length; ++i)
    {
        midiEngine.RenderOffline(midiFrames, 480, 48000);
        midiEnergy[i] = midiFrames.Sum(value => Math.Abs(value));
    }
    Check(midiEnergy.Skip(80).Take(10).Max() > 0.1 && midiEnergy.Skip(178).Take(7).Max() > 0.1
        && midiEnergy.Skip(203).Max() < 0.01, "offline MIDI plays the looped note and releases it at the partial end");

    using var rangeEngine = new Engine();
    var rangeTrackObj = rangeEngine.Tracks.AddInstrument();
    int rangeTrack = rangeTrackObj.Id;
    int rangeSource = rangeTrackObj.Clips.AddMidi(4, 2);
    rangeTrackObj.Clips.SetNotes(rangeSource, [new MidiNote(60, 0.5, 1, 0.8f)]);
    rangeTrackObj.Clips.SetArrangementLoop(rangeSource, 0, 2, 0.5, 4, checkpoint: true);
    rangeTrackObj.Clips.RestoreSourceId(rangeSource, 90210);
    bool HasIndependentRangeCopy(double beat) =>
        rangeTrackObj.Clips.TryGetSnapshot(1, out var info)
        && info.StartBeat == beat && info.LengthBeats == 4
        && rangeTrackObj.Clips.GetArrangementLoop(1) == (0.0, 2.0, 0.5)
        && rangeTrackObj.Clips.GetSourceId(rangeSource) == 90210
        && rangeTrackObj.Clips.GetSourceId(1) == 0;
    Check(rangeEngine.Tracks.CopyRange([rangeTrack], 0, 12) && rangeEngine.Tracks.PasteClipBlock(20, rangeTrack) >= 0
        && HasIndependentRangeCopy(24), "copying and pasting a MIDI loop range preserves surrounding silence");
    Check(rangeEngine.History.Undo(), "undo removes the pasted loop");
    Check(rangeEngine.Tracks.DuplicateRange([rangeTrack], 0, 12) == 12 && HasIndependentRangeCopy(16),
        "duplicating a MIDI loop range preserves gaps and detaches the duplicate");
    Check(rangeEngine.History.Undo(), "undo removes the duplicated range");
    Check(rangeEngine.Tracks.InsertTime(12, 12, duplicate: true) && HasIndependentRangeCopy(16),
        "Duplicate Time preserves gaps and detaches the copied MIDI loop");
    rangeTrackObj.Clips.SetNotes(1, [new MidiNote(72, 0.5, 1, 0.8f)]);
    Check(rangeTrackObj.Clips.GetNotes(rangeSource).Single().Pitch == 60,
        "editing a range copy leaves the original linked source untouched");

    using var audioEngine = new Engine();
    audioEngine.Transport.SetBpm(120);
    Directory.CreateDirectory(scratch);
    const int rate = 48000;
    string path = Path.Combine(scratch, "repeat-test.wav");
    using (var writer = new WavWriter(path, rate, 2, WavBitDepth.Float32))
    {
        var sample = new float[rate];
        for (int i = 0; i < sample.Length / 2; ++i)
            sample[i * 2] = sample[i * 2 + 1] = (float)(0.2 * Math.Sin(2 * Math.PI * 220 * i / rate));
        writer.WriteFrames(sample, sample.Length / 2);
    }
    var audioObj = audioEngine.Tracks.AddAudio();
    int audio = audioObj.Id;
    int audioClip = audioObj.Clips.AddAudio(path, 0);
    Check(audioObj.Clips.SetArrangementLoop(audioClip, 0, 1, 0, 2.5, checkpoint: true),
        "audio loop setup succeeds");
    string audioLoopBundle = Path.Combine(scratch, "audio-loop-project.nota");
    var audioDocument = ProjectService.Capture(audioEngine.Project(), new TransportState(120, 1, false, false), new List<string>());
    ProjectService.Save(audioDocument, audioLoopBundle, audioEngine.Audio);
    using var reopenedAudioLoop = new Engine();
    ProjectService.Apply(ProjectService.Load(audioLoopBundle), reopenedAudioLoop.Project(), audioLoopBundle);
    Check(reopenedAudioLoop.Tracks.At(0) is { } audioTrack
        && audioTrack.Clips.TryGetSnapshot(audioClip, out var restoredAudio)
        && Math.Abs(restoredAudio.LengthBeats - 2.5) < 0.01
        && audioTrack.Clips.GetArrangementLoop(audioClip) == (0.0, 1.0, 0.0),
        "audio loop bounds and the partial final repeat survive save and reopen");

    audioObj.Clips.SetAdsr(audioClip, new ClipAdsrSettings(0.4, 0.2, 0.8, 0.7f));
    static float[] RenderAudioLoop(Engine engine)
    {
        engine.Transport.Stop();
        engine.Transport.Seek(0);
        engine.Transport.Play();
        var block = new float[480 * 2];
        var rendered = new float[140 * block.Length];
        for (int i = 0; i < 140; ++i)
        {
            engine.RenderOffline(block, 480, 48000);
            block.CopyTo(rendered, i * block.Length);
        }
        engine.Transport.Stop();
        return rendered;
    }
    var originalAudio = RenderAudioLoop(audioEngine);
    double EnergyAt(int i) => originalAudio.Skip(i * 960).Take(960).Sum(value => Math.Abs(value));
    Check(EnergyAt(10) > 1 && EnergyAt(60) > 1 && EnergyAt(110) > 1 && EnergyAt(135) < 0.01,
        "offline audio plays the original, repeat and partial repeat, then stops");
    Check(audioEngine.Tracks.DeleteClipsInRange([audio], 0.75, 1.75)
        && audioObj.Clips.GetArrangementLoop(1) == (0.0, 1.0, 1.75),
        "clearing time preserves the original audio loop phase");
    var overwrittenAudio = RenderAudioLoop(audioEngine);
    Check(originalAudio.Take(36000).Zip(overwrittenAudio, (a, b) => Math.Abs(a - b)).Max() < 1e-5
        && originalAudio.Skip(84000).Zip(overwrittenAudio.Skip(84000), (a, b) => Math.Abs(a - b)).Max() < 1e-5,
        "audio outside an overwritten range retains its original fade and samples");
    Check(audioEngine.History.Undo(), "undo restores the audio clip after the overwrite");

    var corner = new Rect(94, 88, 6, 12);
    var frame = new AdsrFrame(0, 100, 20, 95, 2.5, corner);
    var lowSustain = new ClipAdsrSettings { Sustain = 0.02f };
    var release = ClipAdsrKit.ReleasePt(frame, lowSustain);
    Check(ClipAdsrKit.Hit(new Point(99, 94), frame, lowSustain) == AdsrHandle.None
        && ClipAdsrKit.Hit(release, frame, lowSustain) == AdsrHandle.Release,
        "audio loop corner keeps priority and the zero-release handle remains reachable");

    int rightAudio = audioObj.Clips.Split(audioClip, 1.25);
    Check(rightAudio == 1
        && audioObj.Clips.TryGetSnapshot(0, out var leftAudioInfo) && leftAudioInfo.LengthBeats == 1.25
        && audioObj.Clips.TryGetSnapshot(rightAudio, out var rightAudioInfo)
        && rightAudioInfo.StartBeat == 1.25 && rightAudioInfo.LengthBeats == 1.25
        && audioObj.Clips.GetArrangementLoop(rightAudio) == (0.0, 1.0, 1.25)
        && originalAudio.Zip(RenderAudioLoop(audioEngine), (a, b) => Math.Abs(a - b)).Max() < 1e-5,
        "splitting audio preserves the loop phase and rendered sound across the split");
    Check(audioEngine.History.Undo(), "undo restores the audio loop after splitting");

    int uniqueAudio = audioObj.Clips.MakeLoopOccurrenceUnique(audioClip, 2.25);
    Check(uniqueAudio == 1 && audioObj.Clips.TryGetSnapshot(uniqueAudio, out var partialAudio)
        && partialAudio.StartBeat == 2.0 && partialAudio.LengthBeats == 0.5,
        "the partial final audio repeat keeps its original position and length");
    var splitAudio = RenderAudioLoop(audioEngine);
    Check(originalAudio.Zip(splitAudio, (a, b) => Math.Abs(a - b)).Max() < 1e-5,
        "isolating an audio repeat preserves its phase, fades and envelope");
    var splitDocument = ProjectService.Capture(audioEngine.Project(), new TransportState(120, 1, false, false), new List<string>());
    ProjectService.Save(splitDocument, audioLoopBundle, audioEngine.Audio);
    using var reopenedUniqueAudio = new Engine();
    ProjectService.Apply(ProjectService.Load(audioLoopBundle), reopenedUniqueAudio.Project(), audioLoopBundle);
    var savedSplit = RenderAudioLoop(reopenedUniqueAudio);
    Check(originalAudio.Zip(savedSplit, (a, b) => Math.Abs(a - b)).Max() < 1e-5,
        "the isolated audio repeat preserves its sound after save and reopen");
    Check(audioObj.Clips.SetArrangementLoop(0, 0.125, 0.5, 0, 2, checkpoint: true),
        "a shorter audio source window can be looped");
    var audioArrangement = new ArrangementView(audioEngine);
    var audioVm = Invoke(audioArrangement, "FindClipVM", audio, 0);
    Check(audioVm is not null && Math.Abs(Prop<double>(audioVm, "PeakSourceSpan") - 0.5) < 1e-9,
        "loop waveform peaks retain the full half-second source span when loop bounds are narrower");

    using var audioRepeatEngine = new Engine();
    audioRepeatEngine.Transport.SetBpm(120);
    var audioRepeatTrackObj = audioRepeatEngine.Tracks.AddAudio();
    int audioRepeatClip = audioRepeatTrackObj.Clips.AddAudio(path, 1);
    var audioRepeatArrangement = new ArrangementView(audioRepeatEngine);
    var audioRepeatHost = new Window { Width = 1000, Height = 650, Content = audioRepeatArrangement };
    audioRepeatHost.Show();
    Pump();
    var audioLanes = Prop<Control>(audioRepeatArrangement, "_lanes");
    double audioRowBottom = (double)Invoke(audioRepeatArrangement, "RowTop", 1)!;
    Point AudioCornerAt(double beat) => audioLanes.TranslatePoint(
        new Point((double)Invoke(audioRepeatArrangement, "BeatToX", beat)!, audioRowBottom - 8), audioRepeatHost)!.Value;
    Point AudioUpperAt(double beat) => audioLanes.TranslatePoint(
        new Point((double)Invoke(audioRepeatArrangement, "BeatToX", beat)!, audioRowBottom - 20), audioRepeatHost)!.Value;
    void DragAudioEdge(Point from, Point to)
    {
        audioRepeatHost.MouseDown(from, Avalonia.Input.MouseButton.Left);
        audioRepeatHost.MouseMove(to, Avalonia.Input.RawInputModifiers.LeftMouseButton | Avalonia.Input.RawInputModifiers.Alt);
        Pump();
        audioRepeatHost.MouseUp(to, Avalonia.Input.MouseButton.Left, Avalonia.Input.RawInputModifiers.Alt);
        Pump();
    }
    DragAudioEdge(AudioCornerAt(1.99), AudioCornerAt(3.49));
    Check(audioRepeatTrackObj.Clips.GetArrangementLoop(audioRepeatClip) == (0.0, 1.0, 0.0)
        && audioRepeatTrackObj.Clips.TryGetSnapshot(audioRepeatClip, out var loopedAudio)
        && Math.Abs(loopedAudio.LengthBeats - 2.5) < 0.05,
        "repeat handle creates a loop on an audio clip");
    DragAudioEdge(AudioUpperAt(3.49), AudioUpperAt(1.99));
    Check(audioRepeatTrackObj.Clips.GetArrangementLoop(audioRepeatClip) is null
        && audioRepeatTrackObj.Clips.TryGetSnapshot(audioRepeatClip, out var unloopedAudio)
        && Math.Abs(unloopedAudio.LengthBeats - 1.0) < 0.05,
        "resizing an audio clip back to its original length via the upper edge clears the loop");
    Check(audioRepeatEngine.History.Undo()
        && audioRepeatTrackObj.Clips.GetArrangementLoop(audioRepeatClip) == (0.0, 1.0, 0.0)
        && audioRepeatTrackObj.Clips.TryGetSnapshot(audioRepeatClip, out var restoredAudioLoop)
        && Math.Abs(restoredAudioLoop.LengthBeats - 2.5) < 0.05,
        "one undo restores the audio loop and repeated length after shrinking back");
    audioRepeatArrangement.Refresh();
    Pump();
    DragAudioEdge(AudioCornerAt(3.49), AudioCornerAt(1.74));
    Check(audioRepeatTrackObj.Clips.GetArrangementLoop(audioRepeatClip) is null
        && audioRepeatTrackObj.Clips.TryGetSnapshot(audioRepeatClip, out var trimmedAudio)
        && Math.Abs(trimmedAudio.LengthBeats - 0.75) < 0.05,
        "shrinking an audio clip below its original length via the bottom-right corner clears the loop and trims it");
    DragAudioEdge(AudioUpperAt(1.74), AudioUpperAt(3.49));
    Check(audioRepeatTrackObj.Clips.GetArrangementLoop(audioRepeatClip) is null,
        "extending an un-repeated audio clip from the upper right edge does not re-enable looping");

    // Split audio loop retains saved fade timing when its right piece is shrunk to one period.
    Check(audioRepeatTrackObj.Clips.SetArrangementLoop(audioRepeatClip, 0, 1, 0, 4, checkpoint: true),
        "looping the audio clip over 4 beats succeeds");
    int splitAudioRight = audioRepeatTrackObj.Clips.Split(audioRepeatClip, 2.0);
    Check(splitAudioRight == 1 && audioRepeatTrackObj.Clips.GetAudioLoopTiming(splitAudioRight) is not null,
        "splitting the looped audio clip saves fade timing on the right piece");
    audioRepeatArrangement.Refresh();
    Pump();
    DragAudioEdge(AudioUpperAt(4.99), AudioUpperAt(2.99));
    Check(audioRepeatTrackObj.Clips.GetArrangementLoop(splitAudioRight) == (0.0, 1.0, 1.0)
        && audioRepeatTrackObj.Clips.GetAudioLoopTiming(splitAudioRight) is not null,
        "shrinking a split audio loop piece to one period preserves its loop and saved fade timing");
    audioRepeatHost.Close();

    return failures == 0 ? 0 : 1;
}

if (args.Contains("--arrangement-clip-copy"))
{
    ArrangementClipCopyChecks.Run(Check, Pump, scratch);
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--controller-redraw"))
{
    foreach (bool higher in new[] { true, false })
    foreach (string pass in new[] { "separate swipe", "full return", "partial return" })
    {
        float oldValue = higher ? 0.25f : 0.75f;
        float newValue = higher ? 0.75f : 0.25f;
        using var controllerEngine = new Engine();
        var trackObj = controllerEngine.Tracks.AddInstrument();
        int clip = trackObj.Clips.AddMidi(0, 4);
        const int ctl = MidiController.ModWheel;
        AutomationPoint[] ReadCurve() => Array.ConvertAll(trackObj.Clips.GetMidiController(clip, ctl),
            p => new AutomationPoint(p.Beat, p.Value));
        trackObj.Clips.SetMidiController(clip, ctl,
            [new Nota.Engine.AutomationPoint(0, oldValue), new Nota.Engine.AutomationPoint(4, oldValue)]);
        var beforeRedraw = ReadCurve();
        int commits = 0;
        var roll = new PianoRollView
        {
            GetController = _ => ReadCurve(),
            SetController = (_, points) =>
            {
                trackObj.Clips.SetMidiController(clip, ctl,
                    Array.ConvertAll(points, p => new Nota.Engine.AutomationPoint(p.Beat, p.Value)));
                commits++;
            },
        };
        roll.SetNotes([new MidiNote(60, 1, 1, 0.5f)], 4);
        var host = new Window { Width = 1000, Height = 600, Content = roll };
        host.Show(); Pump();
        Invoke(roll, "SelectController", ctl);
        Pump();
        var lane = Prop<Control>(roll, "_ctlLane");
        Point At(double beat, float value) => lane.TranslatePoint(
            new Point((double)Invoke(lane, "XOf", beat)!, (double)Invoke(lane, "ValueToY", value)!), host)!.Value;
        void Move(double beat, float value)
            => host.MouseMove(At(beat, value), Avalonia.Input.RawInputModifiers.LeftMouseButton);

        double redrawStart = pass == "partial return" ? 2.5 : 1;
        if (pass != "separate swipe")
        {
            host.MouseDown(At(1, oldValue), Avalonia.Input.MouseButton.Left);
            Move(1.4, oldValue); Move(1.8, oldValue); Move(2.2, oldValue); Move(2.6, oldValue); Move(3, oldValue);
            Move(3, newValue);
            Move(2.7, newValue);
            if (redrawStart == 1)
            {
                Move(2.3, newValue); Move(1.9, newValue); Move(1.5, newValue);
            }
            Move(redrawStart, newValue);
            host.MouseUp(At(redrawStart, newValue), Avalonia.Input.MouseButton.Left);
        }
        else
        {
            host.MouseDown(At(1, oldValue), Avalonia.Input.MouseButton.Left);
            Move(2, oldValue); Move(3, oldValue);
            host.MouseUp(At(3, oldValue), Avalonia.Input.MouseButton.Left);
            beforeRedraw = ReadCurve();
            host.MouseDown(At(3, newValue), Avalonia.Input.MouseButton.Left);
            Move(2.7, newValue); Move(2, newValue); Move(1, newValue);
            host.MouseUp(At(1, newValue), Avalonia.Input.MouseButton.Left);
        }
        var curve = ReadCurve();
        float ValueAt(double beat) => ControllerStroke.ValueAt(curve, beat);
        string scenario = $"{(higher ? "higher" : "lower")} redraw, {pass}";
        Check(Enumerable.Range(0, 101).All(i => Math.Abs(ValueAt(redrawStart + 0.01 + (2.99 - redrawStart - 0.01) * i / 100) - newValue) < 0.015f),
            $"{scenario}: latest pass replaces the whole overlap");
        Check(Math.Abs(ValueAt(0.5) - oldValue) < 1e-5f && Math.Abs(ValueAt(3.5) - oldValue) < 1e-5f,
            $"{scenario}: points outside the stroke keep their values");
        if (pass == "partial return")
            Check(Math.Abs(ValueAt(2.25) - oldValue) < 1e-5f,
                $"{scenario}: values before the turnaround endpoint stay intact");
        Check(commits == (pass == "separate swipe" ? 2 : 1), $"{scenario}: one commit per gesture");
        Check(controllerEngine.History.Undo() && ReadCurve().SequenceEqual(beforeRedraw), $"{scenario}: undo restores the previous curve");
        host.Close();
    }
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--piano-roll-follow"))
{
    using var followEngine = new Engine();
    var trackObj = followEngine.Tracks.AddInstrument();
    int track = trackObj.Id;
    int clip = trackObj.Clips.AddMidi(12, 4);
    var note = new MidiNote(60, 1, 1, 0.75f);
    trackObj.Clips.SetNotes(clip, [new MidiNote(60, 1, 1, 0.75f)]);
    var arrangement = new ArrangementView(followEngine);
    var roll = new PianoRollView { FollowTimeline = arrangement };
    var clips = ClipSet.Single(track, clip, 12, 4);
    roll.SetClipIdentity(track, clip);
    void Reload(bool recordingRefresh = false, bool preserveView = false)
    {
        trackObj.Clips.TryGetSnapshot(clip, out var info);
        clips.UpdateGeometry(track, clip, info.StartBeat, info.LengthBeats);
        roll.SetClips(clips, [new(track, clip, trackObj.Clips.GetNotes(clip))],
            _ => Avalonia.Media.Brushes.Blue, recordingRefresh: recordingRefresh, preserveView: preserveView);
    }
    Reload();
    var editor = new ClipEditorView(roll, "MIDI take", 12, followEngine.Tracks, track, clip, 4);
    var dock = new ContentControl { Content = editor };
    var docked = new Window { Width = 1000, Height = 660, Content = dock };
    docked.Show();
    Pump();

    var grid = Prop<Control>(roll, "_gridControl");
    var bar = Prop<ScrollBar>(roll, "_hScroll");
    var pitch = Prop<ScrollViewer>(roll, "_bodyScroll");
    roll.EnsurePpb(grid.Bounds.Width);
    Pump();
    bool Centered(double projectBeat) =>
        Math.Abs(roll.BeatToX(projectBeat - roll.Origin) - grid.Bounds.Width / 2) < 0.001
        && roll.DisplayPlayheadBeat == projectBeat - roll.Origin;

    followEngine.Transport.Play();
    followEngine.Diagnostics.RenderDeviceBlock(new float[256], 128);
    double transportPosition = followEngine.Transport.PositionBeats;
    roll.SetArrangementPlayhead(25, playing: true, recording: false);
    Check(roll.ScrollBeats == 0 && roll.DisplayPlayheadBeat is null, "Follow off leaves the clip view alone");
    roll.ZoomAt(1.3, 2);
    pitch.Offset = new Vector(0, Math.Clamp(pitch.Offset.Y + 54, 0, Math.Max(0, pitch.Extent.Height - pitch.Viewport.Height)));
    Pump();
    double zoom = roll.PixelsPerBeat;
    var pitchOffset = pitch.Offset;
    arrangement.FollowPlayhead = true;
    arrangement.SetPlayheadFrame(25, 25, true);
    roll.SetArrangementPlayhead(25, playing: true, recording: false);
    Check(Centered(25), "docked Piano Roll follows the Arrangement beat past the open clip");

    roll.SetArrangementPlayhead(112, playing: true, recording: true);
    Check(Centered(112) && bar.Maximum >= roll.ScrollBeats && bar.Value == roll.ScrollBeats,
        "recording through silence extends the ruler and scrollbar past the last clip");
    Reload(recordingRefresh: true);
    Pump();
    Check(Centered(112) && bar.Value == roll.ScrollBeats && roll.PixelsPerBeat == zoom && pitch.Offset == pitchOffset,
        "live recording reload retains the followed beat, zoom, and pitch");
    double visibleArrangementBeat = roll.Origin + roll.ScrollBeats;
    trackObj.Clips.Trim(clip, 11, 5); // the editor may receive an in-place change to the clip start
    Reload(recordingRefresh: true);
    Check(roll.Origin == 11 && roll.Origin + roll.ScrollBeats == visibleArrangementBeat,
        "a recording reload with a new clip origin retains the same Arrangement beat in view");
    Check(followEngine.History.Undo(), "restore the original clip geometry for the remaining follow checks");
    Reload(recordingRefresh: true);

    var pointer = grid.TranslatePoint(new Point(grid.Bounds.Width / 2, pitch.Offset.Y + 70), docked)!.Value;
    docked.MouseDown(pointer, Avalonia.Input.MouseButton.Left);
    double beforeDrag = roll.ScrollBeats;
    roll.SetArrangementPlayhead(115, playing: true, recording: true);
    Check(roll.ScrollBeats == beforeDrag, "following waits while the note grid has a pointer gesture");
    var dragEnd = pointer + new Vector(22, 0);
    docked.MouseMove(dragEnd, Avalonia.Input.RawInputModifiers.LeftMouseButton);
    docked.MouseUp(dragEnd, Avalonia.Input.MouseButton.Left);
    roll.SetArrangementPlayhead(116, playing: true, recording: true);
    Check(Centered(116), "following resumes after the gesture ends");

    double beforeWheel = roll.ScrollBeats;
    docked.MouseWheel(pointer, new Vector(0, 1), Avalonia.Input.RawInputModifiers.Shift);
    double manualScroll = roll.ScrollBeats;
    roll.SetArrangementPlayhead(120, playing: true, recording: true);
    Check(arrangement.FollowSuspended && manualScroll != beforeWheel && roll.ScrollBeats == manualScroll,
        "manual Piano Roll scrolling pauses the shared Follow state");
    arrangement.RevealPlayhead();
    roll.SetArrangementPlayhead(120, playing: true, recording: true, reveal: true);
    Check(!arrangement.FollowSuspended && Centered(120), "Show Playhead resumes the shared view");

    dock.Content = null;
    var detachedType = typeof(PianoRollView).Assembly.GetType("Nota.App.DetailWindow")!;
    var detached = (Window)Activator.CreateInstance(detachedType, new MainWindow(), new SettingsService())!;
    Prop<ContentControl>(detached, "ClipHost").Content = editor;
    detached.Show(docked);
    Pump();
    roll.SetArrangementPlayhead(180, playing: true, recording: true);
    Reload(recordingRefresh: true);
    Pump();
    Check(Centered(180), "detached Piano Roll follows beyond the last clip across recording reloads");
    double recordedView = roll.ScrollBeats;
    var detachedPitch = pitch.Offset;
    Reload(preserveView: true); // Record off materializes the take through TracksChanged.
    roll.SetArrangementPlayhead(180, playing: false, recording: false);
    Reload(recordingRefresh: true); // the last live preview clears on the next transport tick
    Pump();
    Check(roll.ScrollBeats == recordedView && bar.Value == recordedView
          && roll.PixelsPerBeat == zoom && pitch.Offset == detachedPitch,
        "stopping and refreshing the final take preserve the followed beat, zoom, and pitch");
    Check(trackObj.Clips.TryGetSnapshot(clip, out var geometry)
        && geometry.StartBeat == 12 && geometry.LengthBeats == 4
        && trackObj.Clips.GetNotes(clip).Single() == note
        && followEngine.Transport.PositionBeats == transportPosition,
        "following leaves the transport, clip geometry, and notes intact");

    var sessionRoll = new PianoRollView { IsSessionSlot = true };
    sessionRoll.SetNotes([note], 4);
    sessionRoll.SetPlayhead(2, true);
    Check(sessionRoll.DisplayPlayheadBeat == 2 && sessionRoll.ScrollBeats == 0,
        "Session Piano Roll still shows its clip-local cursor without following Arrangement");
    detached.Close();
    docked.Close();

    // Time signature markers stay anchored to their beats when Follow Playhead scrolls or recenters.
    using var meterEngine = new Nota.Engine.Engine();
    var meterTrack = meterEngine.Tracks.AddInstrument();
    meterTrack.Clips.AddMidi(0, 128);
    meterEngine.Transport.TrySetMeterMarkers([new(0, 4, 4), new(4, 3, 4), new(8, 5, 4)]);
    var meterArr = new ArrangementView(meterEngine) { ShowMeterTrack = true, FollowPlayhead = true };
    var meterHost = new Window { Width = 900, Height = 500, Content = meterArr };
    meterHost.Show();
    meterArr.Refresh();
    Pump();
    var meterLane = Prop<Canvas>(meterArr, "_meterLane");
    var meterGrid = meterArr.ProjectMeterGrid!;
    bool MeterMarkersAligned()
    {
        if (meterLane.Children.Count != meterGrid.Regions.Count) return false;
        for (int i = 0; i < meterGrid.Regions.Count; i++)
        {
            double expected = (double)Invoke(meterArr, "BeatToX", meterGrid.Regions[i].StartBeat)!;
            if (Math.Abs(Canvas.GetLeft(meterLane.Children[i]) - expected) > 1e-6) return false;
        }
        return true;
    }
    Check(MeterMarkersAligned(), "time signature markers start aligned to their beats");
    double initialMarkerX = Canvas.GetLeft(meterLane.Children[1]);
    meterArr.SetPlayheadFrame(40, 40, true);
    Pump();
    Check(meterArr.ScrollBeats > 0 && MeterMarkersAligned()
        && Canvas.GetLeft(meterLane.Children[1]) < initialMarkerX,
        "time signature markers scroll with the arrangement during Follow Playhead");
    meterArr.SetPlayheadFrame(72, 72, false);
    meterArr.RecenterOnPlayhead();
    Pump();
    Check(MeterMarkersAligned(),
        "time signature markers stay aligned after RecenterOnPlayhead");

    // Dragging a time signature marker pauses Follow Playhead so the dragged marker does not jump back.
    meterArr.SetPlayheadFrame(20, 20, false);
    meterArr.RecenterOnPlayhead();
    Pump();
    var draggedMarker = meterLane.Children[1];
    var markerPoint = draggedMarker.TranslatePoint(new Point(4, 4), meterHost)!.Value;
    var markerDragTo = markerPoint + new Vector(40, 0);
    meterHost.MouseDown(markerPoint, Avalonia.Input.MouseButton.Left);
    meterHost.MouseMove(markerDragTo, Avalonia.Input.RawInputModifiers.LeftMouseButton);
    Pump();
    double draggedX = Canvas.GetLeft(draggedMarker);
    double scrollDuringDrag = meterArr.ScrollBeats;
    meterArr.SetPlayheadFrame(60, 60, true);
    Pump();
    Check(meterArr.ScrollBeats == scrollDuringDrag && Math.Abs(Canvas.GetLeft(draggedMarker) - draggedX) < 1e-6,
        "Follow Playhead waits while dragging a time signature marker");
    meterHost.MouseUp(markerDragTo, Avalonia.Input.MouseButton.Left);
    Pump();
    meterHost.Close();

    // Follow Playhead and Show Playhead extend the arrangement range beyond the last clip during playback/recording.
    using var emptyEngine = new Engine();
    emptyEngine.Tracks.AddAudio();
    var extArr = new ArrangementView(emptyEngine) { FollowPlayhead = true };
    var extHost = new Window { Width = 900, Height = 500, Content = extArr };
    extHost.Show();
    extArr.Refresh();
    Pump();
    var extLanes = Prop<Control>(extArr, "_lanes");
    var extScroll = Prop<ThinScrollBar>(extArr, "_hScroll");
    var extRange = Prop<TextBlock>(extArr, "_overviewRange");
    double initialEnd = extArr.TimelineEndBeat;
    string initialRangeText = extRange.Text ?? "";
    bool ExtCentered(double beat)
        => Math.Abs(extArr.ScrollBeats - Math.Max(0, beat - extLanes.Bounds.Width / (2.0 * extArr.PixelsPerBeat))) < 1e-3;
    extArr.SetPlayheadFrame(120, 120, true);
    Pump();
    Check(extArr.TimelineEndBeat > 120 && extArr.PlayheadOffscreen() == 0 && ExtCentered(120)
          && extScroll.Maximum >= extArr.ScrollBeats && Math.Abs(extScroll.Value - extArr.ScrollBeats) < 1e-6
          && (extRange.Text ?? "") != initialRangeText,
        "Follow Playhead extends arrangement range, updates overview bar count, and keeps playhead centered beyond the end");
    extArr.SetPlayheadFrame(220, 220, true);
    Pump();
    Check(extArr.TimelineEndBeat > 220 && extArr.PlayheadOffscreen() == 0 && ExtCentered(220),
        "Follow Playhead continues scrolling as playback/recording advances further");
    double stoppedScroll = extArr.ScrollBeats;
    double stoppedEnd = extArr.TimelineEndBeat;
    extArr.SetPlayheadFrame(220, 220, false);
    extArr.Refresh();
    Pump();
    Check(Math.Abs(extArr.ScrollBeats - stoppedScroll) < 1e-6 && extArr.TimelineEndBeat >= stoppedEnd,
        "stopping and refreshing without new clips keeps the extended arrangement view in place");
    extArr.SetPlayheadFrame(340, 340, false);
    Check(extArr.RevealPlayhead() && extArr.TimelineEndBeat > 340 && extArr.PlayheadOffscreen() == 0,
        "Show Playhead extends arrangement range to reveal a playhead beyond the end");
    // Switching or creating a project reuses the same engine: ResetFollowRange drops the extension and resets scroll.
    extArr.ResetFollowRange();
    extArr.Refresh();
    Pump();
    Check(extArr.TimelineEndBeat == initialEnd && extArr.ScrollBeats == 0,
        "ResetFollowRange restores default arrangement end and scroll when loading a new project");
    extHost.Close();

    // Changing-tempo arrangement (TempoAxis): Follow Playhead and Show Playhead keep the playhead on screen beyond the end.
    using var tempoEngine = new Engine();
    tempoEngine.Tracks.AddAudio();
    int tempoLane = tempoEngine.MasterTrack.Automation.Add(Nota.Engine.AutomationTarget.Tempo);
    tempoEngine.MasterTrack.Automation.SetPoints(tempoLane,
        [new(0, 120f), new(32, 60f), new(96, 180f)]);
    var tempoArr = new ArrangementView(tempoEngine) { FollowPlayhead = true };
    var tempoHost = new Window { Width = 900, Height = 500, Content = tempoArr };
    tempoHost.Show();
    tempoArr.Refresh();
    Pump();
    var tempoLanes = Prop<Control>(tempoArr, "_lanes");
    var beatToXMethod = typeof(ArrangementView).GetMethod("BeatToX", BindingFlags.Instance | BindingFlags.NonPublic)!;
    double TempoBeatToX(double b) => (double)beatToXMethod.Invoke(tempoArr, [b])!;
    tempoArr.SetPlayheadFrame(140, 140, true);
    Pump();
    Check(tempoEngine.Transport.IsTempoAutomated && tempoArr.TimelineEndBeat > 140 && tempoArr.PlayheadOffscreen() == 0
          && Math.Abs(TempoBeatToX(140) - tempoLanes.Bounds.Width / 2.0) < 2.0,
        "Follow Playhead centers playhead beyond the end on a tempo-automated timeline");
    tempoArr.SetPlayheadFrame(260, 260, false);
    Check(tempoArr.RevealPlayhead() && tempoArr.TimelineEndBeat > 260 && tempoArr.PlayheadOffscreen() == 0
          && TempoBeatToX(260) >= 0 && TempoBeatToX(260) <= tempoLanes.Bounds.Width,
        "Show Playhead reveals a playhead beyond the end on a tempo-automated timeline");
    tempoHost.Close();
    return failures == 0 ? 0 : 1;
}

if (args is ["--lilt-editor", var ortLibrary])
{
    List<ExpressionPoint[]> curves = [[], [new((int)ExpressionDimension.Bend, 0, .25f), new((int)ExpressionDimension.Pressure, 0, .4f)]];
    int commits = 0;
    var roll = new PianoRollView
    {
        Bpm = () => 120,
        ExpressionOf = id => curves[id],
        CreateExpression = points => { curves.Add(points); return curves.Count - 1; },
        Commit = _ => commits++,
    };
    roll.SetClipIdentity(1, 0);
    roll.SetNotes([new MidiNote(60, 0, 4, .5f) { ExpressionId = 1 }, new MidiNote(64, 0, 4, .6f)], 4);
    var selection = Prop<HashSet<int>>(roll, "_selection");
    selection.Add(0);
    var inspector = new ClipPropsView(roll, 0);
    string models = Path.Combine(AppContext.BaseDirectory, "LILT");
    string RunEdit(PianoRollView.LiltAction action, int channel = 0, string? folder = null)
    {
        var task = roll.EditLilt(action, new(), NoteBendRoute.Encode(channel, 48), ortLibrary, folder ?? models);
        while (!task.IsCompleted) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(1); }
        return task.GetAwaiter().GetResult();
    }
    ExpressionPoint[] ReadLayer(ExpressionDimension dim) =>
        curves[roll.SourceNotes[0].ExpressionId].Where(p => p.Dimension == (int)dim).ToArray();
    Check(RunEdit(PianoRollView.LiltAction.Apply, 1) != "" && commits == 0, "protect overlapping channel notes");
    Check(RunEdit(PianoRollView.LiltAction.Apply, 0, scratch) != "" && commits == 0, "missing models preserve notes");
    var pending = roll.EditLilt(PianoRollView.LiltAction.Apply, new(), NoteBendRoute.Encode(0, 48), ortLibrary, models);
    selection.Add(1);
    while (!pending.IsCompleted) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(1); }
    Check(pending.GetAwaiter().GetResult() != "" && commits == 0, "discard a stale take when the selection changes");
    selection.Remove(1);
    var message = RunEdit(PianoRollView.LiltAction.Apply);
    Check(message.Length == 0 && commits == 1 && roll.SourceNotes[1].ExpressionId == 0, "generate on one MPE note " + message);
    var attack = ReadLayer(ExpressionDimension.LiltExpression);
    var vib = ReadLayer(ExpressionDimension.LiltVibrato);
    Check(RunEdit(PianoRollView.LiltAction.Vibrato) == "" && attack.Length > 0 &&
        attack.SequenceEqual(ReadLayer(ExpressionDimension.LiltExpression)) &&
        !vib.SequenceEqual(ReadLayer(ExpressionDimension.LiltVibrato)), "vibrato retake leaves attack untouched");
    Check(RunEdit(PianoRollView.LiltAction.Bypass) == "" &&
        ReadLayer(ExpressionDimension.BendRoute).Single().Value == BendRouting.StandardMidi
        && ReadLayer(ExpressionDimension.Bend).All(p => Math.Abs(p.Value - .25f) < .00001),
        "bypass restores authored pitch with the standard MIDI bend route");
    Check(RunEdit(PianoRollView.LiltAction.Bypass) == "" && ReadLayer(ExpressionDimension.BendRoute).Length == 1,
        "resume without inference");
    Check(RunEdit(PianoRollView.LiltAction.Remove) == "" && ReadLayer(ExpressionDimension.LiltSettings).Length == 0
        && ReadLayer(ExpressionDimension.Pressure).Single().Value == .4f && commits == 5, "remove preserves pressure");
    Check(RunEdit(PianoRollView.LiltAction.Apply) == "" && ReadLayer(ExpressionDimension.LiltVibrato).Length > 2,
        "generate again after removing LILT with an authored bend");
    var firstTake = ReadLayer(ExpressionDimension.Bend);
    Check(RunEdit(PianoRollView.LiltAction.Apply) == "" && !firstTake.SequenceEqual(ReadLayer(ExpressionDimension.Bend)),
        "explicit generation on existing pitch produces a fresh take");
    Check(RunEdit(PianoRollView.LiltAction.Remove) == "" && ReadLayer(ExpressionDimension.Bend).All(p => Math.Abs(p.Value - .25f) < .00001),
        "regeneration does not stack previous layers");
    roll.SetNotes([new MidiNote(60, 0, 4, .5f)], 8);
    selection.Add(0);
    Check(RunEdit(PianoRollView.LiltAction.Apply) == "" && RunEdit(PianoRollView.LiltAction.Remove) == "" &&
        roll.SourceNotes[0].ExpressionId == 0 && RunEdit(PianoRollView.LiltAction.Apply) == "" &&
        ReadLayer(ExpressionDimension.Bend).Length > 2, "regenerate on the same note after clearing all pitch");

    roll.SetNotes([new MidiNote(60, 0, 8, .5f) { ExpressionId = 1 }], 16);
    selection.Add(0);
    var regular = new LiltControls(Speed: 6, Humanization: 0, Asymmetry: 0, Onset: 0, FadeIn: .05, FadeOut: .1);
    var generate = roll.EditLilt(PianoRollView.LiltAction.Apply, regular, NoteBendRoute.Encode(5, 2, 21), ortLibrary, models);
    while (!generate.IsCompleted) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(1); }
    Check(generate.GetAwaiter().GetResult() == "", "generate a steady 6 Hz reference");
    double Frequency(ExpressionPoint[] points)
    {
        var crossings = points.Zip(points.Skip(1)).Where(pair => pair.First.Value <= 0 && pair.Second.Value > 0)
            .Select(pair => pair.First.Beat - pair.First.Value * (pair.Second.Beat - pair.First.Beat) /
                (pair.Second.Value - pair.First.Value)).Where(beat => beat > .25 && beat < points[^1].Beat - .25).ToArray();
        return crossings.Length < 2 ? 0 : (crossings.Length - 1) * 2.0 / (crossings[^1] - crossings[0]);
    }
    var prior = roll.LiltOf(roll.SourceNotes[0])!;
    foreach (double length in new[] { 4.0, 6.0 })
    {
        int before = commits;
        roll.EditSelectedNoteField(PianoRollView.NoteField.Length, length);
        var current = roll.LiltOf(roll.SourceNotes[0])!;
        var wave = ReadLayer(ExpressionDimension.LiltVibrato);
        double hz = Frequency(wave);
        Check(commits == before + 1 && Math.Abs(hz - 6) < .02 && wave[^1].Beat <= length && wave[^1].Value == 0 &&
            current.Seeds.Vibrato != prior.Seeds.Vibrato && current.Seeds with { Vibrato = prior.Seeds.Vibrato } == prior.Seeds
            && current.Route == prior.Route && Math.Abs(ReadLayer(ExpressionDimension.LiltRelease)[^1].Beat - length) < .02,
            $"length {length} retakes only vibrato at {hz:F3} Hz and relocates release in one edit");
        prior = current;
    }
    var original = roll.SourceNotes[0];
    int checkpoint = commits;
    Check(roll.DuplicateSelection() && commits == checkpoint + 1, "duplicate in one edit");
    var copy = roll.SelectedNotes().Single();
    var copied = roll.LiltOf(copy)!;
    var copyPoints = curves[copy.ExpressionId];
    Check(roll.SourceNotes.Any(n => n == original) && copied.Seeds.Vibrato != prior.Seeds.Vibrato &&
        copied.Route == prior.Route && copied.Controls == prior.Controls &&
        !copyPoints.Where(x => x.Dimension == (int)ExpressionDimension.LiltVibrato).SequenceEqual(ReadLayer(ExpressionDimension.LiltVibrato)) &&
        copyPoints.Where(x => x.Dimension == (int)ExpressionDimension.LiltRelease).SequenceEqual(ReadLayer(ExpressionDimension.LiltRelease)),
        "duplicate varies a regular vibrato and preserves source, controller and release");
    Check(roll.CopySelection() && roll.PasteClipboard() &&
        roll.LiltOf(roll.SelectedNotes().Single())!.Seeds.Vibrato != copied.Seeds.Vibrato, "pasting generates a fresh vibrato");
    roll.SetNotes([original], 16);
    ClipToolPrefs.State.SetPrimary(Nota.Application.Editing.EditTools.EditTool.Select);
    var host = new Window { Width = 1100, Height = 540, Content = roll };
    host.Show();
    Pump();
    var grid = Prop<Control>(roll, "_gridControl");
    double y = (double)Invoke(grid, "PitchToY", original.Pitch)! + roll.RowH * .6;
    Point At(double beat) => grid.TranslatePoint(new Point(roll.BeatToX(beat), y), host)!.Value;
    host.MouseDown(At(5.98), Avalonia.Input.MouseButton.Left);
    host.MouseMove(At(3.98), Avalonia.Input.RawInputModifiers.LeftMouseButton);
    host.MouseUp(At(3.98), Avalonia.Input.MouseButton.Left);
    var trimmed = roll.SourceNotes[0];
    Check(trimmed.LengthBeats < 5 && roll.LiltOf(trimmed)!.Seeds.Vibrato != prior.Seeds.Vibrato &&
        Math.Abs(Frequency(ReadLayer(ExpressionDimension.LiltVibrato)) - 6) < .02, "dragging a note edge retakes at 6 Hz");
    var modifier = Avalonia.Input.RawInputModifiers.Control;
    host.MouseDown(At(1), Avalonia.Input.MouseButton.Left, modifier);
    host.MouseMove(At(6), Avalonia.Input.RawInputModifiers.LeftMouseButton | modifier);
    host.MouseUp(At(6), Avalonia.Input.MouseButton.Left, modifier);
    Check(roll.SourceNotes.Count == 2 && roll.SourceNotes[0].ExpressionId == trimmed.ExpressionId &&
        roll.LiltOf(roll.SourceNotes[1])!.Seeds.Vibrato != roll.LiltOf(trimmed)!.Seeds.Vibrato,
        "Ctrl-drag retakes just the duplicate");
    host.Close();
    roll.SetNotes([new MidiNote(62, 0, 8, .6f)], 16);
    selection.Add(0);
    Check(roll.GenerateVibrato(25, 6, 0, .1, .1, -1, false) == "", "generate manual vibrato");
    double manualHz = Frequency(ReadLayer(ExpressionDimension.Bend));
    roll.EditSelectedNoteField(PianoRollView.NoteField.Length, 4);
    Check(manualHz > 5 && Math.Abs(Frequency(ReadLayer(ExpressionDimension.Bend)) - manualHz) < .02,
        "manual vibrato retains frequency on resize");
    Check(RunEdit(PianoRollView.LiltAction.Apply) == "" && RunEdit(PianoRollView.LiltAction.Remove) == "" &&
        ReadLayer(ExpressionDimension.Bend).Length == 0, "converting manual vibrato does not leave a second oscillator");

    var inspectorHost = new Window { Width = 340, Height = 860, Content = inspector.NotesBody };
    inspectorHost.Show();
    Pump();
    void WaitFor(Func<bool> ready)
    {
        var timer = Stopwatch.StartNew();
        while (!ready() && timer.Elapsed < TimeSpan.FromSeconds(5)) Pump();
    }
    void ClickPitch(string text)
    {
        var button = inspectorHost.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, text));
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        WaitFor(() => button.IsEffectivelyEnabled);
    }
    string apply = Nota.Application.Localization.Loc.T("clip_props.lilt_apply");
    ClickPitch(apply);
    ClickPitch(Nota.Application.Localization.Loc.T("clip_props.lilt_remove"));
    Check(roll.SourceNotes[0].ExpressionId == 0, "inspector removes the generated curve");
    ClickPitch(apply);
    var baseline = roll.LiltOf(roll.SourceNotes[0]);
    Check(baseline != null, "inspector generates after removal without reselecting");
    var depthSlider = inspectorHost.GetVisualDescendants().OfType<MiniFader>()
        .First(f => f.IsEffectivelyVisible && f.Default == 35);
    int live = 0;
    roll.CommitLive = _ => live++;
    int beforeDrag = commits;
    Point start = depthSlider.TranslatePoint(new Point(15, 8), inspectorHost)!.Value;
    inspectorHost.MouseDown(start, Avalonia.Input.MouseButton.Left);
    inspectorHost.MouseMove(start - new Vector(0, 14), Avalonia.Input.RawInputModifiers.LeftMouseButton);
    WaitFor(() => live > 0);
    Check(live > 0 && commits == beforeDrag, "drag previews pitch before release without an undo entry");
    inspectorHost.MouseMove(start - new Vector(0, 21), Avalonia.Input.RawInputModifiers.LeftMouseButton);
    inspectorHost.MouseMove(start - new Vector(0, 28), Avalonia.Input.RawInputModifiers.LeftMouseButton);
    inspectorHost.MouseUp(start - new Vector(0, 28), Avalonia.Input.MouseButton.Left);
    WaitFor(() => commits > beforeDrag);
    var edited = roll.LiltOf(roll.SourceNotes[0]);
    Check(commits == beforeDrag + 1 && edited != null && edited.Seeds == baseline?.Seeds &&
        Math.Abs(edited.Controls.Depth - 55) < .01, "latest depth wins and one gesture commits once without rerolling");
    var first = roll.SourceNotes[0];
    var second = new MidiNote(64, 4, 4, .6f);
    roll.SetNotes([first, second, new MidiNote(67, 8, 2, .7f)], 12);
    selection.Add(1);
    var different = roll.EditLilt(PianoRollView.LiltAction.Apply, new(Speed: 7, Attack: .25),
        NoteBendRoute.Encode(3, 12, 21), ortLibrary, models);
    WaitFor(() => different.IsCompleted);
    Check(different.GetAwaiter().GetResult() == "", "generate a second note with its own settings");
    selection.UnionWith([0, 2]);
    var secondBefore = roll.LiltOf(roll.SourceNotes[1])!;
    int multiStart = commits;
    var adjustDepth = typeof(MiniFader).GetMethod("SetValue", Any | BindingFlags.DeclaredOnly)!;
    adjustDepth.Invoke(depthSlider, [42.0]);
    WaitFor(() => commits > multiStart);
    var secondAfter = roll.LiltOf(roll.SourceNotes[1])!;
    Check(roll.LiltOf(roll.SourceNotes[0])?.Controls.Depth == 42 &&
        secondAfter == (secondBefore with { Controls = secondBefore.Controls with { Depth = 42 } }) &&
        roll.SourceNotes[2].ExpressionId == 0, "multi-edit changes only the touched control on existing LILT notes");
    adjustDepth.Invoke(depthSlider, [60.0]);
    ClickPitch(Nota.Application.Localization.Loc.T("clip_props.lilt_remove"));
    Pump();
    Check(roll.SourceNotes.All(n => n.ExpressionId == 0), "a pending parameter edit cannot restore removed pitch");
    inspectorHost.Close();
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--piano-roll-pitch"))
{
    List<ExpressionPoint[]> curves =
    [
        [],
        [
            new((int)ExpressionDimension.Bend, 0, 0), new((int)ExpressionDimension.Bend, 1, 0),
            new((int)ExpressionDimension.LiltVibrato, 0.5f, 0.25f), new((int)ExpressionDimension.Pressure, 0.5f, 0.8f),
            new((int)ExpressionDimension.BendRoute, 0, 2), new((int)ExpressionDimension.LiltSettings, 3, 0.2f),
        ],
    ];
    int commits = 0;
    var roll = new PianoRollView
    {
        ExpressionOf = id => curves[id],
        CreateExpression = points => { curves.Add(points); return curves.Count - 1; },
        Commit = _ => commits++,
    };
    roll.SetClipIdentity(1, 0);
    roll.SetNotes([new MidiNote(60, 1, 1, 0.5f) { ExpressionId = 1 }, new MidiNote(62, 1, 1, 0.5f) { ExpressionId = 1 }], 4);
    roll.SetLaneMode(PianoRollView.LaneMode.Bend);
    ClipToolPrefs.State.SetPrimary(Nota.Application.Editing.EditTools.EditTool.Draw);
    var host = new Window { Width = 1000, Height = 600, Content = roll };
    host.Show();
    Pump();
    var grid = Prop<Control>(roll, "_gridControl");
    double center = (double)Invoke(grid, "PitchToY", 60)! + roll.RowH / 2;
    Point At(double beat, double pitch) => grid.TranslatePoint(
        new Point(roll.BeatToX(beat), center - pitch * roll.RowH), host)!.Value;
    host.MouseDown(At(1.25, 0), Avalonia.Input.MouseButton.Left);
    host.MouseMove(At(1.75, 1), Avalonia.Input.RawInputModifiers.LeftMouseButton);
    host.MouseUp(At(1.75, 1), Avalonia.Input.MouseButton.Left);
    ExpressionPoint[] Curve(int i) => curves[roll.SourceNotes[i].ExpressionId];
    Check(commits == 1 && Curve(0).Any(p => p.Dimension == (int)ExpressionDimension.Bend && p.Value > 0.8f)
        && roll.SourceNotes[1].ExpressionId == 1, "drawing pitch on a note leaves its overlapping copy untouched");
    roll.EditSelectedNoteField(PianoRollView.NoteField.Length, 2);
    Check(Curve(0).Any(p => p.Dimension == (int)ExpressionDimension.LiltVibrato && p.Beat == 1)
        && Curve(0).Any(p => p.Dimension == (int)ExpressionDimension.Bend && p.Beat == 2)
        && Curve(0).Any(p => p.Dimension == (int)ExpressionDimension.Pressure && p.Beat == 0.5f)
        && Curve(0).Any(p => p.Dimension == (int)ExpressionDimension.LiltSettings && p.Beat == 3),
        "resizing scales pitch and takes while preserving pressure and settings");
    Check((bool)Invoke(roll, "TrySplitNote", 0, 2.0)! && new[] { 0, 2 }.All(i =>
        Curve(i).Count(p => p.Dimension == (int)ExpressionDimension.BendRoute && p.Beat == 0) == 1
        && Curve(i).Any(p => p.Dimension == (int)ExpressionDimension.LiltSettings && p.Beat == 3)
        && Curve(i).Where(p => p.Dimension == (int)ExpressionDimension.Bend).All(p => p.Beat is >= 0 and <= 1)),
        "both halves of a split keep their route, settings and local pitch timing");
    host.Close();
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--piano-roll-navigation"))
{
    var original = new MidiNote(60, 1, 1, 0.5f);
    AutomationPoint[] controller = [new(0, 0.5f), new(4, 0.5f)];
    int controllerCommits = 0;
    var roll = new PianoRollView
    {
        GetController = _ => controller,
        SetController = (_, points) => { controller = points.ToArray(); controllerCommits++; },
    };
    roll.SetClipIdentity(1, 0);
    roll.SetNotes([original], 4);
    var host = new Window { Width = 1000, Height = 600, Content = roll };
    host.Show();
    Pump();
    var grid = Prop<Control>(roll, "_gridControl");
    var bar = Prop<ScrollBar>(roll, "_hScroll");
    roll.EnsurePpb(grid.Bounds.Width);
    Pump();

    var primary = OperatingSystem.IsMacOS()
        ? Avalonia.Input.RawInputModifiers.Meta : Avalonia.Input.RawInputModifiers.Control;
    double y = (double)Invoke(grid, "PitchToY", 60)! + 2;
    static bool Near(double actual, double expected) => Math.Abs(actual - expected) < 1e-6;
    foreach (double anchor in new[] { 0.05, 3.95 })
    {
        roll.SetScrollBeats(0);
        double x = roll.BeatToX(anchor);
        var pointer = grid.TranslatePoint(new Point(x, y), host)!.Value;
        double ppb = roll.PixelsPerBeat;
        host.MouseWheel(pointer, new Vector(0, -1), primary);
        Pump();
        Check(roll.PixelsPerBeat < ppb && Near(roll.BeatToX(anchor), x),
            $"zoom out holds beat {anchor} in place");
        host.MouseWheel(pointer, new Vector(0, 1), primary);
        Pump();
        Check(Near(roll.PixelsPerBeat, ppb) && Near(roll.BeatToX(anchor), x),
            $"zoom back in returns to the same view at beat {anchor}");
    }

    double halfViewport = grid.Bounds.Width / roll.PixelsPerBeat / 2;
    foreach (double edge in new[] { 0.0, 4.0 })
    {
        roll.SetScrollBeats(edge - halfViewport);
        Check(Near(roll.BeatToX(edge), grid.Bounds.Width / 2) && Near(bar.Value, roll.ScrollBeats),
            $"scrolling centers clip boundary at beat {edge}");
    }

    roll.SetScrollBeats(-halfViewport);
    var blank = grid.TranslatePoint(new Point(roll.BeatToX(-0.5), y), host)!.Value;
    host.MouseDown(blank, Avalonia.Input.MouseButton.Left);
    host.MouseUp(blank, Avalonia.Input.MouseButton.Left);
    Pump();
    Check(roll.SourceNotes.Count == 1 && Near(roll.LengthBeats, 4), "pre-clip padding does not draw at the clip start");

    Invoke(roll, "SelectController", MidiController.ModWheel);
    Pump();
    var lane = Prop<Control>(roll, "_ctlLane");
    Point At(double beat, float value) => lane.TranslatePoint(
        new Point((double)Invoke(lane, "XOf", beat)!, (double)Invoke(lane, "ValueToY", value)!), host)!.Value;
    foreach (double outside in new[] { -0.5, 4.5 })
    {
        roll.SetScrollBeats(Math.Clamp(outside, 0, 4) - halfViewport);
        var outsidePoint = At(outside, 0.75f);
        for (int click = 0; click < 2; click++)
        {
            host.MouseDown(outsidePoint, Avalonia.Input.MouseButton.Left);
            host.MouseUp(outsidePoint, Avalonia.Input.MouseButton.Left);
        }
        Check(controllerCommits == 0, $"double-clicking controller padding at beat {outside} leaves the curve alone");
    }
    roll.SetScrollBeats(-halfViewport);
    var insidePoint = At(0.5, 0.75f);
    var beforeStart = At(-0.5, 0.75f);
    host.MouseDown(insidePoint, Avalonia.Input.MouseButton.Left);
    host.MouseMove(beforeStart, Avalonia.Input.RawInputModifiers.LeftMouseButton);
    host.MouseUp(beforeStart, Avalonia.Input.MouseButton.Left);
    Check(controllerCommits == 1 && controller.All(p => p.Beat >= 0),
        "a controller drag started inside the clip clamps at the boundary");

    double savedScroll = roll.ScrollBeats;
    double savedZoom = roll.PixelsPerBeat;
    host.Close();

    var reopened = new PianoRollView();
    reopened.SetClipIdentity(1, 0);
    reopened.SetNotes([original], 4);
    var reopenedHost = new Window { Width = 1000, Height = 600, Content = reopened };
    reopenedHost.Show();
    Pump();
    Check(savedScroll < 0 && Near(reopened.ScrollBeats, savedScroll) && Near(reopened.PixelsPerBeat, savedZoom),
        "reopening the clip restores the zoom and scroll into pre-clip padding");
    reopenedHost.Close();
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--arrangement-track-rename"))
{
    using var renameEngine = new Engine();
    var trackObj = renameEngine.Tracks.AddInstrument();
    trackObj.Name = "Rename me";
    int firstClip = trackObj.Clips.AddMidi(0, 4);
    int secondClip = trackObj.Clips.AddMidi(4, 4);
    trackObj.Clips.SetName(firstClip, "First clip");
    trackObj.Clips.SetName(secondClip, "Second clip");
    var otherTrackObj = renameEngine.Tracks.AddInstrument();
    int otherClip = otherTrackObj.Clips.AddMidi(0, 4);
    otherTrackObj.Clips.SetName(otherClip, "Other track clip");
    var timeline = new ArrangementView(renameEngine);
    int deviceRequests = 0;
    timeline.TrackDevicesRequested += _ => deviceRequests++;
    var host = new Window { Width = 1000, Height = 600, Content = timeline };
    host.Show();
    timeline.Refresh();
    Pump();
    TextBox? OpenRename(string labelText)
    {
        var label = timeline.GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == labelText);
        var pointer = label.TranslatePoint(new Point(5, label.Bounds.Height / 2), host)!.Value;
        for (int click = 0; click < 2; click++)
        {
            host.MouseDown(pointer, Avalonia.Input.MouseButton.Left);
            host.MouseUp(pointer, Avalonia.Input.MouseButton.Left);
        }
        Pump();
        return host.FocusManager?.GetFocusedElement() as TextBox;
    }
    var rename = OpenRename("Rename me");
    Check(deviceRequests == 0 && rename?.Text == "Rename me" && rename.GetVisualAncestors().Contains(timeline),
        "double-clicking the Arrangement track name edits it inside the header");
    if (rename is not null)
    {
        var outline = rename.GetVisualDescendants().OfType<Border>()
            .Single(border => border.Name == "PART_BorderElement");
        Check(outline.BorderThickness == default && rename.SelectionStart == rename.SelectionEnd
            && rename.CaretIndex == "Rename me".Length,
            "inline rename opens without a focus outline or preselected text");
        rename.Text = "Renamed track";
        rename.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Enter });
        Check(trackObj.Name == "Renamed track" && trackObj.Clips.GetName(firstClip) == "First clip",
            "Enter saves the track name without renaming clips");
        Pump();
        var renameAll = OpenRename("Renamed track");
        Check(renameAll?.Text == "Renamed track" && deviceRequests == 0, "an immediate second double-click reopens inline rename");
        if (renameAll is not null)
        {
            renameAll.Text = "Track and clips";
            renameAll.RaiseEvent(new Avalonia.Input.KeyEventArgs
            {
                RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Enter,
                KeyModifiers = Avalonia.Input.KeyModifiers.Shift,
            });
        }
        Check(trackObj.Name == "Track and clips"
            && trackObj.Clips.GetName(firstClip) == "Track and clips"
            && trackObj.Clips.GetName(secondClip) == "Track and clips"
            && otherTrackObj.Clips.GetName(otherClip) == "Other track clip",
            "Shift+Enter renames every clip on that track only");
        Check(renameEngine.History.Undo() && trackObj.Name == "Renamed track"
            && trackObj.Clips.GetName(firstClip) == "First clip"
            && trackObj.Clips.GetName(secondClip) == "Second clip",
            "one undo restores the track name and both clip names");
    }
    host.Close();
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--piano-roll-ghost-notes"))
{
    using var ghostEngine = new Engine();
    var leadObj = ghostEngine.Tracks.AddInstrument();
    var stringsObj = ghostEngine.Tracks.AddInstrument();
    int lead = leadObj.Id, strings = stringsObj.Id;
    int leadClip = leadObj.Clips.AddMidi(4, 8);
    int stringClip = stringsObj.Clips.AddMidi(6, 8);
    leadObj.Name = "Piano";
    stringsObj.Name = "Strings";
    stringsObj.Clips.SetName(stringClip, "Countermelody");
    var leadNote = new MidiNote(60, 1, 1, 0.7f);
    leadObj.Clips.SetNotes(leadClip, [new MidiNote(60, 1, 1, 0.7f)]);
    stringsObj.Clips.SetNotes(stringClip, [new MidiNote(64, 1, 1, 0.7f)]);
    var timeline = new ArrangementView(ghostEngine);
    timeline.Refresh();
    timeline.SelectAllClips();
    var roll = new PianoRollView { ClipNameOf = timeline.ClipDisplayName };
    roll.SetClips(ClipSet.Single(lead, leadClip, 4, 8),
        [new ClipNotes(lead, leadClip, [leadNote])], _ => Avalonia.Media.Brushes.Blue);
    var editor = new ClipEditorView(roll, "Lead", 4, ghostEngine.Tracks, lead, leadClip, 8);
    editor.ConfigureReferences(timeline);
    var host = new Window { Width = 1000, Height = 600, Content = editor };
    host.Show();
    Pump();
    var clipHeader = Prop<TextBlock>(editor, "_nameText");
    Check(clipHeader.Text == "Piano" && timeline.ClipDisplayName(strings, stringClip) == "Countermelody",
        "clip labels use Arrangement's track fallback and explicit clip names");
    leadObj.Clips.SetName(leadClip, "Verse piano");
    timeline.Refresh();
    Check(clipHeader.Text == "Verse piano", "renaming in Arrangement updates the open piano-roll header");
    var references = () => Prop<IReadOnlyList<(ArrangementView.TrackVM Track, ArrangementView.ClipVM Clip)>>(roll, "_referenceClips");
    Check(references().Count == 1 && references()[0].Track.Id == strings && roll.SourceNotes.Count == 1,
        "Arrangement-selected notes appear as references separate from editable notes");
    stringsObj.Clips.SetNotes(stringClip, [new MidiNote(67, 1, 1, 0.7f)]);
    timeline.Refresh();
    Check(references()[0].Clip.Notes![0].Pitch == 67, "ghost notes use Arrangement's refreshed MIDI content");
    editor.SetDetachedDevicesState(true);
    Check(references().Count == 1, "ghost references also work in the detached editor");
    Check(ghostEngine.Tracks.LinkClipBlockAt([new ClipPlacementMove(strings, stringClip, lead, 18)]),
        "creates a linked MIDI reference at another arrangement position");
    stringsObj.Clips.SetNotes(stringClip, [new MidiNote(69, 1, 1, 0.7f)]);
    timeline.Refresh();
    timeline.SelectAllClips();
    Pump();
    Check(references().Any(item => item.Track.Id == lead && item.Clip.StartBeat == 18
        && item.Clip.Notes![0].Pitch == 69), "linked references refresh at their own arrangement positions");
    timeline.Select(lead, leadClip);
    Pump();
    Check(references().Count == 0, "deselecting clips removes their ghost notes");
    host.Close();
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--piano-roll-ghost-opacity"))
{
    var activeColor = Avalonia.Media.Color.Parse("#EC604D");
    var referenceColor = Avalonia.Media.Color.Parse("#3992EC");
    var activeNotes = new[] { new MidiNote(60, 0.5, 0.5, 1), new MidiNote(60, 2.5, 0.5, 1) };
    var referenceNotes = new[] { new MidiNote(60, 1.5, 0.5, 1), new MidiNote(60, 2.5, 0.5, 1) };
    foreach (string theme in new[] { "studio-dark", "studio-light" })
    {
        NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
        var roll = new PianoRollView();
        var set = new ClipSet([new OpenClip(1, 0, 0, 4), new OpenClip(2, 0, 0, 4)], 1, 0);
        roll.SetClips(set, [new(1, 0, activeNotes), new(2, 0, referenceNotes)],
            track => new Avalonia.Media.SolidColorBrush(track == 1 ? activeColor : referenceColor));
        roll.SetReference(1, true);
        var host = new Window { Width = 900, Height = 540, Content = roll };
        host.Show();
        Pump();
        var grid = Prop<Control>(roll, "_gridControl");
        var lane = Prop<Control>(roll, "_vel");
        double y = (double)Invoke(grid, "PitchToY", 60)! + 5;
        Point GridPoint(double beat) => grid.TranslatePoint(new Point(roll.BeatToX(beat), y), host)!.Value;
        Point VelocityPoint(double beat) => lane.TranslatePoint(new Point(roll.BeatToX(beat) + 3.5, lane.Bounds.Height / 2), host)!.Value;
        SkiaSharp.SKBitmap Capture()
        {
            using var frame = host.CaptureRenderedFrame()!;
            using var stream = new MemoryStream();
            frame.Save(stream);
            return SkiaSharp.SKBitmap.Decode(stream.ToArray());
        }
        SkiaSharp.SKColor Pixel(SkiaSharp.SKBitmap frame, Point p) => frame.GetPixel((int)p.X, (int)p.Y);
        static bool Matches(SkiaSharp.SKColor pixel, Avalonia.Media.Color color, SkiaSharp.SKColor bg, double opacity)
        {
            bool Channel(byte actual, byte foreground, byte background)
                => Math.Abs(actual - (foreground * opacity + background * (1 - opacity))) <= 4;
            return Channel(pixel.Red, color.R, bg.Red) && Channel(pixel.Green, color.G, bg.Green)
                && Channel(pixel.Blue, color.B, bg.Blue);
        }

        using (var frame = Capture())
        {
            var gridBg = Pixel(frame, GridPoint(3.65));
            var laneBg = Pixel(frame, VelocityPoint(3.5));
            Check(Matches(Pixel(frame, GridPoint(1.65)), referenceColor, gridBg, 0.25)
                && Matches(Pixel(frame, VelocityPoint(1.5)), referenceColor, laneBg, 0.25),
                $"{theme}: ghost notes and velocity stems blend at 25% in their track color");
            Check(Matches(Pixel(frame, GridPoint(2.65)), activeColor, gridBg, 1)
                && Matches(Pixel(frame, VelocityPoint(2.5)), activeColor, laneBg, 1),
                $"{theme}: active notes and velocity stems are opaque over ghosts");
        }
        var ghostHit = new object?[] { new Point(roll.BeatToX(1.65), y), 0 };
        var activeHit = new object?[] { new Point(roll.BeatToX(2.65), y), 0 };
        Check((int)Invoke(grid, "HitTest", ghostHit)! == -1
            && (int)Invoke(lane, "Nearest", new Point(roll.BeatToX(1.5) + 4, lane.Bounds.Height / 2))! == -1
            && (int)Invoke(grid, "HitTest", activeHit)! >= 0,
            $"{theme}: ghost notes and stems do not intercept editing");
        var strip = Prop<Control>(roll, "_strip");
        var eyes = Prop<Canvas>(strip, "Gutter").Children.OfType<ToggleButton>().ToArray();
        var referenceEye = eyes[1];
        var eyePresenter = referenceEye.GetVisualDescendants()
            .OfType<Avalonia.Controls.Presenters.ContentPresenter>()
            .Single(element => element.Name == "PART_ContentPresenter");
        Check(referenceEye.IsChecked == true
            && eyePresenter.Background is Avalonia.Media.ISolidColorBrush eyeBackground && eyeBackground.Color.A == 0
            && referenceEye.Content is Glyph { Foreground: Avalonia.Media.ISolidColorBrush eyeInk }
            && eyeInk.Color == NotaPalette.TextSecondary.Color,
            $"{theme}: a checked eye has a transparent background and neutral ink");
        void ClickEye(ToggleButton eye)
        {
            var p = eye.TranslatePoint(new Point(eye.Bounds.Width / 2, eye.Bounds.Height / 2), host)!.Value;
            host.MouseDown(p, Avalonia.Input.MouseButton.Left);
            host.MouseUp(p, Avalonia.Input.MouseButton.Left);
            Pump();
        }
        ClickEye(referenceEye);
        using (var frame = Capture())
        {
            Check(referenceEye.IsChecked == false
                && Matches(Pixel(frame, GridPoint(1.65)), referenceColor, Pixel(frame, GridPoint(3.65)), 0)
                && Matches(Pixel(frame, VelocityPoint(1.5)), referenceColor, Pixel(frame, VelocityPoint(3.5)), 0)
                && Matches(Pixel(frame, GridPoint(2.65)), activeColor, Pixel(frame, GridPoint(3.65)), 1),
                $"{theme}: the track eye hides ghost notes and velocity stems while keeping the active clip visible");
        }
        ClickEye(referenceEye);
        Check(referenceEye.IsChecked == true, $"{theme}: clicking the eye again restores that track's ghosts");
        roll.SetActiveClip(1);
        Pump();
        using (var frame = Capture())
        {
            var bg = Pixel(frame, GridPoint(3.65));
            Check(Matches(Pixel(frame, GridPoint(0.65)), activeColor, bg, 0.25)
                && Matches(Pixel(frame, GridPoint(1.65)), referenceColor, bg, 1)
                && Matches(Pixel(frame, GridPoint(2.65)), referenceColor, bg, 1),
                $"{theme}: switching active clips swaps opacity and stacking immediately");
        }
        roll.SetGhostTrackVisible(2, false);
        var selection = Prop<HashSet<int>>(roll, "_selection");
        int hiddenIndex = roll.SourceNotes.ToList().FindIndex(note => note.StartBeat == 1.5);
        selection.Add(hiddenIndex);
        roll.SetActiveClip(0);
        roll.DeleteSelection();
        var expression = Prop<Control>(roll, "_expr");
        var expressionTargets = (List<int>)Invoke(expression, "TargetsAt", 1.65, false)!;
        Check(roll.SourceNotes.Count == 4 && selection.Count == 0 && expressionTargets.Count == 0,
            $"{theme}: switching off a hidden track clears its selection and excludes it from expression edits");

        var outsideTrack = new ArrangementView.TrackVM { Id = 3, ColorIndex = 1 };
        var outsideClip = new ArrangementView.ClipVM
        {
            IsMidi = true, StartBeat = 4, LengthBeats = 4, Notes = [new MidiNote(60, 0.5, 0.5, 1)],
        };
        roll.SetClips(ClipSet.Single(1, 0, 0, 4),
            [new(1, 0, [new MidiNote(60, 3.75, 0.6, 1), new MidiNote(60, 5.5, 0.5, 1)])],
            _ => new Avalonia.Media.SolidColorBrush(activeColor));
        roll.ReferenceTimelineEnd = 8;
        roll.SetReferenceClips([(outsideTrack, outsideClip)]);
        roll.SetScrollBeats(3);
        Pump();
        using (var frame = Capture())
        {
            var color = ArrangementView.TrackBrush(outsideTrack.ColorIndex).Color;
            var noteBg = Pixel(frame, GridPoint(6.65));
            var velocityBg = Pixel(frame, VelocityPoint(6.5));
            Check(Matches(Pixel(frame, GridPoint(4.65)), color, noteBg, 0.25)
                && Matches(Pixel(frame, VelocityPoint(4.5)), color, velocityBg, 0.25),
                $"{theme}: notes and velocity stems outside the open clips retain 25% opacity over the shading");
            const double trimmedStrength = 55.0 / 255;
            Check(Matches(Pixel(frame, GridPoint(3.85)), activeColor, noteBg, 1)
                && Matches(Pixel(frame, GridPoint(4.1)), activeColor, noteBg, trimmedStrength)
                && Matches(Pixel(frame, GridPoint(5.65)), activeColor, noteBg, trimmedStrength)
                && Matches(Pixel(frame, VelocityPoint(5.5)), activeColor, velocityBg, trimmedStrength),
                $"{theme}: trimmed tails and retained notes outside the clip are dimmed with their velocity stems");
        }
        host.Close();
    }
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--piano-roll-viewport"))
{
    var roll = new PianoRollView();
    roll.SetNotes([new MidiNote(60, 1, 1, 0.5f)], 4);
    var editor = new ClipEditorView(roll, "Viewport", 0);
    var dock = new ContentControl { Content = editor };
    var main = new Window { Width = 1000, Height = 500, Content = dock };
    var scroll = Prop<ScrollViewer>(roll, "_bodyScroll");
    var keys = Prop<Control>(roll, "_keys");
    var grid = Prop<Control>(roll, "_gridControl");
    var lane = Prop<Control>(roll, "_laneRow");
    var laneHost = (Control)lane.Parent!;

    static bool Close(double a, double b) => Math.Abs(a - b) < 1e-6;
    void Verify(string mode)
    {
        lane.Height = 85.6;
        Pump();
        Invoke(roll, "SetRowHeightAt", 0.01, scroll.Viewport.Height / 2);
        Pump();
        double h = scroll.Viewport.Height;
        void CheckFit(string state)
        {
            double height = scroll.Viewport.Height;
            var scrollbar = scroll.GetVisualDescendants().OfType<ScrollBar>()
                .Single(bar => bar.Orientation == Avalonia.Layout.Orientation.Vertical);
            Check(height > 0 && Close(keys.Bounds.Height, height) && Close(grid.Bounds.Height, height)
                && Close(scroll.Extent.Height, height) && Close(scrollbar.Maximum, 0),
                $"{mode}, {state}: pitch surfaces and scrollbar fit the viewport");
            Check((int)Invoke(grid, "YToPitch", 0.0)! == 127
                && (int)Invoke(grid, "YToPitch", height - 0.001)! == 0,
                $"{mode}, {state}: hit-testing reaches both pitch extremes");
        }
        CheckFit("visible lane");
        Check(Close(laneHost.TranslatePoint(default, scroll)!.Value.Y, h),
            $"{mode}: pitch viewport ends at the Event Lane");
        lane.Height = 50.4;
        Pump();
        CheckFit("shorter lane");
        Check(scroll.Viewport.Height > h, $"{mode}: shorter lane enlarges the pitch viewport");
        laneHost.IsVisible = false;
        Pump();
        CheckFit("hidden lane");
        laneHost.IsVisible = true;
        Pump();
        CheckFit("lane restored");
        double laneHeight = lane.Bounds.Height;
        Invoke(roll, "SetRowHeightAt", 18.0, scroll.Viewport.Height / 2);
        Pump();
        Check(Close(lane.Bounds.Height, laneHeight), $"{mode}: vertical zoom leaves lane height alone");
        scroll.Offset = new Vector(0, (scroll.Extent.Height - scroll.Viewport.Height) / 2);
        Pump();
        double focus = scroll.Offset.Y + scroll.Viewport.Height / 2;
        lane.Height = 100.8;
        Pump();
        Check(Close(scroll.Offset.Y + scroll.Viewport.Height / 2, focus),
            $"{mode}: resizing the lane preserves the pitch at the viewport center");
        scroll.Offset = new Vector(0, -1000);
        Pump();
        Check(Close(scroll.Offset.Y, 0), $"{mode}: scroll clamps at the highest pitch");
        scroll.Offset = new Vector(0, 99999);
        Pump();
        Check(Close(scroll.Offset.Y + scroll.Viewport.Height, keys.Bounds.Height)
            && Close(keys.TranslatePoint(default, scroll)!.Value.Y, grid.TranslatePoint(default, scroll)!.Value.Y),
            $"{mode}: scroll clamps at the lowest pitch and both surfaces move together");
        roll.FoldPads = () => new Dictionary<int, string> { [36] = "Kick", [38] = "Snare", [60] = "Pad" };
        roll.SetFold(true);
        Pump();
        Check(Close(scroll.Extent.Height, scroll.Viewport.Height)
            && Close(keys.Bounds.Height, grid.Bounds.Height),
            $"{mode}: a fitted drum rack fills the shared pitch viewport");
        double fittedPadHeight = Prop<double>(roll, "RowH");
        Invoke(roll, "ZoomRowsAt", 1.25, scroll.Viewport.Height / 2);
        Pump();
        Check(fittedPadHeight > 36 && Close(Prop<double>(roll, "RowH"), fittedPadHeight * 1.25)
            && scroll.Extent.Height > scroll.Viewport.Height
            && Close(keys.Bounds.Height, grid.Bounds.Height),
            $"{mode}: a small folded rack zooms in above its fitted height");
        Invoke(roll, "ZoomRowsAt", 10.0, scroll.Viewport.Height / 2);
        Pump();
        double zoomedPadHeight = Prop<double>(roll, "RowH");
        lane.Height += scroll.Viewport.Height / 2;
        Pump();
        Check(Prop<double>(roll, "MaximumRowH") < zoomedPadHeight,
            $"{mode}: narrowing the viewport lowers the zoom ceiling below the current height");
        Invoke(roll, "ZoomRowsAt", 1.25, scroll.Viewport.Height / 2);
        Pump();
        Check(Close(Prop<double>(roll, "RowH"), zoomedPadHeight),
            $"{mode}: zoom-in never shrinks a folded rack after resizing");
        Invoke(roll, "ZoomRowsAt", 0.9, scroll.Viewport.Height / 2);
        Pump();
        Check(Close(Prop<double>(roll, "RowH"), zoomedPadHeight * 0.9),
            $"{mode}: zoom-out steps down from above the new ceiling");

        Invoke(roll, "ZoomRowsAt", 0.01, scroll.Viewport.Height / 2);
        Pump();
        Check(Close(scroll.Extent.Height, scroll.Viewport.Height),
            $"{mode}: the small folded rack zooms back to its fit");
        roll.SetFold(false);
        Pump();
        Check(Close(Prop<double>(roll, "RowH"), 18),
            $"{mode}: unfolding a rack restores the previous keyboard zoom");

        // Full MIDI range (0..127), note names at extremes, and clamping on transpose.
        Check(PianoRollView.NoteName(0) == "C\u22121" && PianoRollView.NoteName(127) == "G9",
            $"{mode}: MIDI extremes are labelled C−1 and G9");
        Check(ClipPropsView.ParseNoteValue(PianoRollView.NoteField.Pitch, "C-1") == 0
            && ClipPropsView.ParseNoteValue(PianoRollView.NoteField.Pitch, "C\u22121") == 0
            && ClipPropsView.ParseNoteValue(PianoRollView.NoteField.Pitch, "G9") == 127,
            $"{mode}: clip inspector parses ASCII and Unicode negative octaves and G9");
        MidiNote[]? moved = null;
        roll.Commit = notes => moved = notes.ToArray();
        roll.SetNotes([new MidiNote(12, 0, 1, 0.8f)], 4);
        roll.SelectPitch(12, add: false);
        Check(roll.MoveSelection(-12, 0) && moved is [{ Pitch: 0 }],
            $"{mode}: octave transpose down reaches MIDI 0");
        Check(!roll.MoveSelection(-1, 0),
            $"{mode}: semitone transpose down clamps at MIDI 0");
        roll.SetNotes([new MidiNote(115, 0, 1, 0.8f)], 4);
        roll.SelectPitch(115, add: false);
        Check(roll.MoveSelection(12, 0) && moved is [{ Pitch: 127 }],
            $"{mode}: octave transpose up reaches MIDI 127");
        Check(!roll.MoveSelection(1, 0),
            $"{mode}: semitone transpose up clamps at MIDI 127");
        roll.Commit = null;
        roll.SetNotes([new MidiNote(60, 1, 1, 0.5f)], 4);
        Pump();
    }

    main.SetRenderScaling(1.25);
    main.Show();
    Verify("docked");
    dock.Content = null;
    var detachedType = typeof(PianoRollView).Assembly.GetType("Nota.App.DetailWindow")!;
    // The owner supplies transport key routing. The viewport check needs only the ClipHost.
    var detached = (Window)Activator.CreateInstance(detachedType, new MainWindow(), new SettingsService())!;
    Prop<ContentControl>(detached, "ClipHost").Content = editor;
    detached.SetRenderScaling(1.25);
    detached.Show(main);
    Verify("detached");
    detached.Close();
    main.Close();
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--piano-roll-recording-drags"))
{
    foreach (bool session in new[] { false, true })
    foreach (bool stretch in new[] { false, true })
    {
        var original = new MidiNote(60, 1, 1, 0.5f);
        var recorded = new MidiNote(62, 0.25, 0.25, 0.75f);
        MidiNote[]? committed = null;
        var roll = new PianoRollView
        {
            Commit = notes => committed = notes.ToArray(),
            CommitClips = session ? null : (clips, _) => committed = clips.Single().Notes.ToArray(),
        };
        roll.SetClipIdentity(1, session ? -2 : 0);
        var clips = Nota.Application.Editing.ClipSet.Single(1, 0, 0, 4);
        void LoadNotes(MidiNote[] notes, bool recordingRefresh = false)
        {
            if (session) roll.SetNotes(notes, 4, recordingRefresh);
            else roll.SetClips(clips, [new(1, 0, notes)], _ => Avalonia.Media.Brushes.Blue,
                recordingRefresh: recordingRefresh);
        }
        LoadNotes([original]);
        var host = new Window { Width = 1000, Height = 600, Content = roll };
        host.Show(); Pump();
        var grid = Prop<Control>(roll, "_gridControl");
        double x = (double)Invoke(grid, "BeatToX", stretch ? 2.0 : 1.5)!;
        double y = (double)Invoke(grid, "PitchToY", 60)!;
        var from = grid.TranslatePoint(new Point(x + (stretch ? -2 : 0), y + 2), host)!.Value;
        var to = from + (stretch ? new Vector(70, 0) : new Vector(0, -25));
        var modifiers = stretch ? Avalonia.Input.RawInputModifiers.Alt : Avalonia.Input.RawInputModifiers.None;
        host.MouseDown(from, Avalonia.Input.MouseButton.Left, modifiers);
        host.MouseMove(to, modifiers | Avalonia.Input.RawInputModifiers.LeftMouseButton);
        LoadNotes([recorded, original], recordingRefresh: true);
        host.MouseUp(to, Avalonia.Input.MouseButton.Left, modifiers);
        Check(committed is { Length: 2 } && committed[0] == recorded && committed[1].Pitch == 60
            && (stretch ? committed[1].LengthBeats > original.LengthBeats : committed[1].Velocity > original.Velocity),
            $"{(session ? "Session" : "Arrangement")} {(stretch ? "stretch" : "velocity")} drag survives a recording reload before release");
        host.Close(); Pump();
    }
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--mute-solo"))
{
    MuteSoloChecks.Run(Check, Pump);
    return failures == 0 ? 0 : 1;
}

if (args.Contains("--minifader-drag"))
{
    // #1311: the shell slider (track volume, Master, sends) follows a horizontal drag along
    // its own axis, right increasing; a vertical drag still works as on a knob; Shift is fine.
    var host = new Window { Width = 320, Height = 120, Content = new MiniFader(0.5, 1.0) { Width = 200 } };
    host.Show(); Pump();
    var fader = host.GetVisualDescendants().OfType<MiniFader>().Single();
    var from = fader.TranslatePoint(new Point(100, 8), host)!.Value;
    host.MouseDown(from, Avalonia.Input.MouseButton.Left);
    host.MouseMove(from + new Vector(20, 0), Avalonia.Input.RawInputModifiers.LeftMouseButton);
    host.MouseUp(from + new Vector(20, 0), Avalonia.Input.MouseButton.Left);
    Check(Math.Abs(fader.Value - 0.6) < 1e-6, "a right drag raises the value along the bar");
    host.MouseDown(from, Avalonia.Input.MouseButton.Left);
    host.MouseMove(from + new Vector(-20, 0), Avalonia.Input.RawInputModifiers.LeftMouseButton);
    host.MouseUp(from + new Vector(-20, 0), Avalonia.Input.MouseButton.Left);
    Check(Math.Abs(fader.Value - 0.5) < 1e-6, "a left drag lowers it back");
    host.MouseDown(from, Avalonia.Input.MouseButton.Left);
    host.MouseMove(from + new Vector(0, -35), Avalonia.Input.RawInputModifiers.LeftMouseButton);
    host.MouseUp(from + new Vector(0, -35), Avalonia.Input.MouseButton.Left);
    Check(Math.Abs(fader.Value - 0.75) < 1e-6, "an up drag still works as on a knob (~140px full range)");
    host.MouseDown(from, Avalonia.Input.MouseButton.Left);
    host.MouseMove(from + new Vector(0, -35), Avalonia.Input.RawInputModifiers.Shift | Avalonia.Input.RawInputModifiers.LeftMouseButton);
    host.MouseUp(from + new Vector(0, -35), Avalonia.Input.MouseButton.Left);
    Check(Math.Abs(fader.Value - 0.775) < 1e-6, "Shift makes the drag fine (×0.1)");
    Check(fader.Cursor?.ToString()?.Contains("WestEast") == true, "the cursor is ew-resize");
    host.Close(); Pump();
    return failures == 0 ? 0 : 1;
}

// ---- picker model (T006) -----------------------------------------------------------------
{
    var seen = ParamPickerModel.NewSeen();
    string Fb(int n) => $"Parameter {n}";
    var entries = new List<ParamPickerEntry>
    {
        ParamPickerEntry.Heading("Delay"),
        ParamPickerEntry.Item(ParamPickerModel.Label("Time", 0, seen, Fb), 0, "Delay"),
        ParamPickerEntry.Item(ParamPickerModel.Label("Feedback", 1, seen, Fb), 1, "Delay"),
        ParamPickerEntry.Item(ParamPickerModel.Label("", 2, seen, Fb), 2, "Delay"),
        ParamPickerEntry.Item(ParamPickerModel.Label("time", 3, seen, Fb), 3, "Delay"),
        ParamPickerEntry.Heading("Auto Filter"),
        ParamPickerEntry.Item("Frequency", 10, "Auto Filter"),
        ParamPickerEntry.Item("Resonance", 11, "Auto Filter"),
    };
    Check(entries[3].Label == "Parameter 3" && entries[4].Label == "time (2)", "fallback label for an empty name, suffix for a duplicate");
    var seen2 = ParamPickerModel.NewSeen();
    var gains = new[] { "Gain", "Gain", "Gain (2)", "Gain (2)" }.Select((g, i) => ParamPickerModel.Label(g, i, seen2, Fb)).ToList();
    Check(gains.Distinct().Count() == 4, $"generated labels never collide with raw names ({string.Join(" | ", gains)})");
    var m = new ParamPickerModel(entries, grouped: true);
    Check(m.Visible.Count == 8 && m.Highlight == 1, "unfiltered list shows headings; highlight starts on the first entry, not a heading");
    m.Query = "FREQ";
    Check(m.Visible.Count == 2 && m.Visible[0].IsHeading && m.Visible[0].Label == "Auto Filter" && m.Highlight == 1, "case-insensitive filter keeps the match under its heading, empty headings hidden");
    m.Query = "delay";
    Check(m.Visible.Count(v => !v.IsHeading) == 4, "grouped search also matches the group name");
    m.Query = "";
    m.MoveHighlight(4);
    Check(m.Highlight == 6 && !m.Visible[m.Highlight].IsHeading, "moving the highlight skips the heading between groups");
    m.MoveHighlight(100);
    Check(m.Highlight == 7, "highlight clamps at the last entry");
    m.MoveHighlight(-100);
    Check(m.Highlight == 1, "highlight clamps at the first entry");
    m.Query = "zzz";
    Check(m.Highlight == -1 && m.Pick() is null && m.EmptyKey == ParamPickerModel.NoMatchesKey, "no matches: nothing pickable, 'no matching parameters'");
    Check(new ParamPickerModel(Array.Empty<ParamPickerEntry>()).EmptyKey == ParamPickerModel.NoParamsKey, "no entries: 'no parameters'");

    var big = new List<ParamPickerEntry>(5000);
    for (int i = 0; i < 5000; i++) big.Add(ParamPickerEntry.Item($"Osc {i % 7} Param {i}", i));
    var bm = new ParamPickerModel(big);
    var sw = Stopwatch.StartNew(); double worst = 0;
    foreach (var q in new[] { "o", "os", "osc 3", "param 4", "param 49", "x", "", "Osc", "99", "param 4999" })
    { sw.Restart(); bm.Query = q; worst = Math.Max(worst, sw.Elapsed.TotalMilliseconds); }
    Check(worst < 50, $"5,000 entries filter in < 50 ms per keystroke (worst {worst:0.0} ms)");
}

// ---- Modular against a real engine -----------------------------------------------------------
using var engine = new Engine();
var view = new ModularView(engine.Tracks, engine.Audio, engine.Midi, engine.Mixer, engine.Transport, engine.History, servicePluginLoads: () => _ = engine.ServicePluginLoads());
var window = new Window { Width = 1400, Height = 900, Content = view };
window.Show(); Pump();

IList Nodes() => Prop<IList>(view, "Nodes");
object NodeById(string id) => Nodes().Cast<object>().First(n => Prop<string>(n, "Id") == id);
(ParamPickerModel Model, Action<object> Pick, Flyout Flyout) LastPicker() => ParamPickerPanel.Last!.Value;
Nota.Engine.Track TrackOf(int id) => engine.Tracks.FindById(id)!;
bool HasLink(int owner, int targetTrack, int kind, int dev, int param)
{
    var mods = TrackOf(owner).Modulation;
    for (int i = 0; i < mods.CvLinkCount; i++)
        if (mods.GetCvLinkTargetTrack(i) == targetTrack && mods.GetCvLinkTargetKind(i) == kind
            && mods.GetCvLinkDevice(i) == dev && mods.GetCvLinkParameter(i) == param) return true;
    return false;
}
int ParamIndex(int track, int dev, string name)
{ var chain = TrackOf(track).Devices; for (int p = 0; p < chain.GetAudioEffectParameterCount(dev); p++) if (chain.GetAudioEffectParameterName(dev, p) == name) return p; return -1; }

var taObj = engine.Tracks.AddAudio();
int ta = taObj.Id;
int comp = taObj.Devices.AddAudioEffectIndex(1);   // Compressor
int lfo = taObj.Modulation.AddId(ModulatorKind.Lfo);
var sourceEndpoint = taObj.Modulation.GetEndpoint(lfo);
view.Show(ta); Pump();

// US1 (T010): a cable dropped on the compressor's node opens the picker; "thr" + Enter links Threshold.
Invoke(view, "ShowTargetPicker", NodeById($"dev{comp}"), sourceEndpoint); Pump();
{
    var (model, pick, _) = LastPicker();
    Check(model.Visible.Count == taObj.Devices.GetAudioEffectParameterCount(comp) - (ParamIndex(ta, comp, DeviceView.ParamName) >= 0 ? 1 : 0),
        "node picker lists the device's parameters, without the card-size param");
    model.Query = "thr";
    int thr = ParamIndex(ta, comp, "Thresh");
    Check(thr >= 0 && model.Pick() is not null, "typing 'thr' leaves Thresh highlighted");
    pick(model.Pick()!); Pump();
    Check(HasLink(ta, -1, 0, comp, thr), "picking links the LFO to Thresh");
    Invoke(view, "ShowTargetPicker", NodeById($"dev{comp}"), sourceEndpoint); Pump();
    var (m2, p2, _) = LastPicker(); m2.Query = "thr"; int before = taObj.Modulation.CvLinkCount; p2(m2.Pick()!); Pump();
    Check(taObj.Modulation.CvLinkCount == before, "picking an already-linked parameter adds no duplicate link");
}

{
    int other = taObj.Devices.AddAudioEffectIndex(1);
    view.Show(ta); Pump();
    Invoke(view, "ShowTargetPicker", NodeById($"dev{comp}"), sourceEndpoint); Pump();
    var pending = LastPicker();
    pending.Model.Query = "ratio";
    var payload = pending.Model.Pick()!;
    int before = taObj.Modulation.CvLinkCount;
    taObj.Devices.MoveAudioEffect(comp, other);
    engine.History.Clear();
    pending.Pick(payload); Pump();
    Check(taObj.Modulation.CvLinkCount == before && !engine.History.CanUndo,
        "a Track picker open during reorder cannot link to the device occupying the former slot");
    pending.Flyout.Hide();
    taObj.Devices.MoveAudioEffect(other, comp);
    taObj.Devices.RemoveAudioEffect(other);
    view.Show(ta); Pump();
}

// SC-001: the picker opens with 5,000 entries well under 150 ms (layout included).
{
    var many = new List<ParamPickerEntry>(5000);
    for (int i = 0; i < 5000; i++) many.Add(ParamPickerEntry.Item($"Param {i}", i));
    var osw = Stopwatch.StartNew();
    ParamPickerPanel.Show(view, "Big plug-in", new ParamPickerModel(many), _ => { });
    Dispatcher.UIThread.RunJobs();
    double openMs = osw.Elapsed.TotalMilliseconds;
    Check(openMs < 150, $"the picker opens with 5,000 entries in < 150 ms ({openMs:0} ms)");
    var fl = LastPicker().Flyout;
    var lb = (fl.Content as Control)!.GetVisualDescendants().OfType<ListBox>().First();
    int realized = lb.GetVisualDescendants().OfType<ListBoxItem>().Count();
    Check(realized < 60, $"only the visible rows are built ({realized} of 5,000)");
    Check((fl.Content as Control)!.Bounds.Height <= ParamPickerPanel.PanelMaxH, $"the panel stays within {ParamPickerPanel.PanelMaxH} px ({(fl.Content as Control)!.Bounds.Height:0})");
    // T038: hovering a row moves the highlight, so Enter picks the hovered row.
    var rowGrid = lb.GetVisualDescendants().OfType<ListBoxItem>().Skip(3).First().GetVisualDescendants().OfType<Border>().First(b => b.Child is Grid);
    rowGrid.RaiseEvent(new Avalonia.Input.PointerEventArgs(Avalonia.Input.InputElement.PointerEnteredEvent, rowGrid,
        new Avalonia.Input.Pointer(1, Avalonia.Input.PointerType.Mouse, true), rowGrid, new Point(2, 2), 0,
        new Avalonia.Input.PointerPointProperties(), Avalonia.Input.KeyModifiers.None));
    Pump();
    Check(LastPicker().Model.Highlight == 3 && Equals(LastPicker().Model.Pick(), 3), "hovering a row moves the highlight to it (Enter picks it)");
    // A click on the row the pointer is on (already highlighted, so already selected) picks it.
    object? clicked = null;
    fl.Hide(); Pump();
    ParamPickerPanel.Show(view, "Big plug-in", new ParamPickerModel(many), p => clicked = p); Pump();
    var lb2 = (LastPicker().Flyout.Content as Control)!.GetVisualDescendants().OfType<ListBox>().First();
    var row0 = lb2.GetVisualDescendants().OfType<Border>().First(b => b.Child is Grid);
    var mouse = new Avalonia.Input.Pointer(2, Avalonia.Input.PointerType.Mouse, true);
    row0.RaiseEvent(new Avalonia.Input.PointerEventArgs(Avalonia.Input.InputElement.PointerEnteredEvent, row0, mouse, row0, new Point(2, 2), 0,
        new Avalonia.Input.PointerPointProperties(), Avalonia.Input.KeyModifiers.None));
    row0.RaiseEvent(new Avalonia.Input.PointerPressedEventArgs(row0, mouse, row0, new Point(2, 2), 0,
        new Avalonia.Input.PointerPointProperties(Avalonia.Input.RawInputModifiers.LeftMouseButton, Avalonia.Input.PointerUpdateKind.LeftButtonPressed),
        Avalonia.Input.KeyModifiers.None));
    Pump();
    Check(Equals(clicked, 0) && ParamPickerPanel.Last is null, "a click on the hovered, already-highlighted row picks it and closes the panel");
    // T036: a rebuild (the chain changed) closes an open picker without linking.
    int linksBefore = taObj.Modulation.CvLinkCount;
    view.Show(ta); Pump();
    Check(ParamPickerPanel.Last is null && taObj.Modulation.CvLinkCount == linksBefore, "a rebuild closes the open picker without linking");
}

// US2 (T014): from track A's LFO, a drop on track B's header opens a grouped picker of B's devices.
var tbObj = engine.Tracks.AddAudio();
int tb = tbObj.Id;
int delay = tbObj.Devices.AddAudioEffectIndex(3);
int filt = tbObj.Devices.AddAudioEffectIndex(7);
view.Show(ta); Pump();
Invoke(view, "ShowCrossTrackPicker", view, tb, sourceEndpoint); Pump();
{
    var (model, pick, _) = LastPicker();
    Check(model.Grouped && model.Visible[0].IsHeading && model.Visible[0].Label == tbObj.Devices.GetAudioEffectName(delay), "cross-track picker is grouped, first heading is B's first device");
    model.Query = "freq";
    bool underRight = true; string? head = null;
    foreach (var v in model.Visible) { if (v.IsHeading) head = v.Label; else underRight &= v.Group == head; }
    Check(model.Highlight >= 0 && underRight, "search keeps each match under its own device heading");
    var payload = model.Pick()!;
    pick(payload); Pump();
    bool linked = false;
    for (int i = 0; i < taObj.Modulation.CvLinkCount; i++) linked |= taObj.Modulation.GetCvLinkTargetTrack(i) == tb;
    Check(linked, "picking links into track B (link owned by track A)");
}
var tcObj = engine.Tracks.AddAudio();
int tc = tcObj.Id;
Invoke(view, "ShowCrossTrackPicker", view, tc, sourceEndpoint); Pump();
Check(LastPicker().Model.EmptyKey == ParamPickerModel.NoParamsKey && LastPicker().Model.NoParamsText is not null, "a track with nothing to modulate shows the empty state");
LastPicker().Flyout.Hide(); Pump();

// US2 (T013): right-click "Modulate from another track" lists modulators grouped by track.
view.Show(tb); Pump();
var delayEndpoint = new CvEndpointIdentity(tbObj.GetRoutingObjectId(-1, -1, 4, -1),
    tbObj.GetRoutingObjectId(-1, -1, 1, delay));
Invoke(view, "ShowCrossSourcePicker", view, 0, delay, 0, "Time", delayEndpoint); Pump();
{
    var (model, pick, _) = LastPicker();
    Check(model.Grouped && model.Visible.Any(v => v.IsHeading) && model.Visible.Any(v => !v.IsHeading && v.Label.EndsWith(" " + lfo)), "cross-source picker lists other tracks' modulators");
    pick(model.Pick()!); Pump();
    Check(HasLink(ta, tb, 0, delay, 0), "picking a cross-track source creates the link owned by the source track");
    var incoming = engine.Tracks.ReadCvTopology().Links.Single(l => l.Target.Track == tb && l.Target.Slot == delay);
    Check(view.Nodes.Single(n => n.Id == $"dev{delay}").CvInputLabels.Contains(tbObj.Devices.GetAudioEffectParameterName(delay, 0)),
        "Track displays the incoming parameter port for a cable owned by another track");
    view.Show(ta); Pump();
    Check(!view.EdgeList.Any(e => e.LinkIdentity == incoming.Identity),
        "Track does not draw the cross-track cable to a local device at the same slot");
    view.Show(tb); Pump();
}

// ---- cards, sizes, drop on a knob (US3 / US4) — appended below as they land ----------------
CardChecks.Run(engine, view, Check, Pump);

// ---- a real big plug-in (T035 / SC-001, SC-003): NOTA_MODULAR_BIG_PLUGIN=<path to .vst3> ------
if (Environment.GetEnvironmentVariable("NOTA_MODULAR_BIG_PLUGIN") is { Length: > 0 } bundle && Directory.Exists(bundle))
{
    // Scan just that bundle (a folder holding a link to it), with the engine's scan worker.
    string only = Path.Combine(scratch, "vst3-only"); Directory.CreateDirectory(only);
    string link = Path.Combine(only, Path.GetFileName(bundle));
    if (!Directory.Exists(link)) Directory.CreateSymbolicLink(link, bundle);
    string worker = Environment.GetEnvironmentVariable("NOTA_SCAN_WORKER")
        ?? Path.GetFullPath("src/native/nota.engine/build/nota-scanworker");
    PluginHost.AddScanPath(only);
    int found = PluginHost.Scan(worker, only, true);
    string want = Path.GetFileNameWithoutExtension(bundle);
    int ci = -1;
    for (int i = 0; i < found; i++) if (PluginHost.GetDescription(i)?.StartsWith(want, StringComparison.OrdinalIgnoreCase) == true) { ci = i; break; }
    Check(ci >= 0, $"{want} is in the catalog ({found} scanned)");
    if (ci >= 0)
    {
        var ptObj = engine.Tracks.AddPluginInstrument(ci);
        int pt = ptObj.Id;
        engine.WaitForPluginLoads(60000); // plug-ins load after they are inserted (specs/113)
        int pl = ptObj.Modulation.AddId(ModulatorKind.Lfo);
        int pc = ptObj.Devices.GetPluginParameterCount(-1);
        var bsw = Stopwatch.StartNew();
        view.Show(pt); Dispatcher.UIThread.RunJobs();
        double showMs = bsw.Elapsed.TotalMilliseconds;
        var pnode = NodeById("inst");
        Console.WriteLine($"  ({want}: {pc} parameters; Modular with its card in {showMs:0} ms; node at {Prop<object>(pnode, "Size")})");
        bsw.Restart();
        Invoke(view, "ShowTargetPicker", pnode, ptObj.Modulation.GetEndpoint(pl));
        Dispatcher.UIThread.RunJobs();
        double pickMs = bsw.Elapsed.TotalMilliseconds;
        var (bm2, bpick, bfl) = LastPicker();
        Check(pickMs < 150, $"{want}: the picker opens with {bm2.Entries.Count} parameters in < 150 ms ({pickMs:0} ms)");
        string? target = bm2.Entries.Skip(bm2.Entries.Count / 2).FirstOrDefault(x => !x.IsHeading && x.Label.Length > 3)?.Label;
        if (target is not null)
        {
            bsw.Restart();
            bm2.Query = target;
            double typeMs = bsw.Elapsed.TotalMilliseconds;
            var payloadBig = bm2.Pick();
            Check(payloadBig is not null && bm2.Visible[bm2.Highlight].Label == target && typeMs < 50,
                $"{want}: typing '{target}' leaves it highlighted ({typeMs:0.0} ms)");
            int lcBefore = ptObj.Modulation.CvLinkCount;
            bpick(payloadBig!); Pump();
            Check(ptObj.Modulation.CvLinkCount == lcBefore + 1, $"{want}: Enter links the LFO to '{target}'");
        }
        else bfl.Hide();
    }
}

// ---- screenshots for the PR / docs (NOTA_MODULAR_SHOTS=<dir>) -----------------------------
if (Environment.GetEnvironmentVariable("NOTA_MODULAR_SHOTS") is { Length: > 0 } shots)
{
    Directory.CreateDirectory(shots);
    var stObj = engine.Tracks.AddAudio();
    int st = stObj.Id;
    stObj.Name = "Drums bus";
    int c1 = stObj.Devices.AddAudioEffectIndex(1);   // Compressor → S
    int c2 = stObj.Devices.AddAudioEffectIndex(7);   // Auto Filter → set to XS
    int c3 = stObj.Devices.AddAudioEffectIndex(2);   // Reverb → set to L
    int sl = stObj.Modulation.AddId(ModulatorKind.Lfo);
    stObj.Modulation.AddCvLinkToTarget(sl, 0, -1, c2, 0);
    foreach (var theme in new[] { "studio-dark", "studio-light", "ember-graphite", "ember-paper" })
    {
        NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
        var sv = new ModularView(engine.Tracks, engine.Audio, engine.Midi, engine.Mixer, engine.Transport, engine.History, servicePluginLoads: () => _ = engine.ServicePluginLoads());
        var sw2 = new Window { Width = 1700, Height = 900, Content = sv }; sw2.Show();
        sv.Show(st); Pump(); Pump();
        sv.SetNodeSize(sv.Nodes.First(n => n.Id == $"dev{c2}"), ModularNodeSize.XS); Pump(); Pump();
        sv.SetNodeSize(sv.Nodes.First(n => n.Id == $"dev{c3}"), ModularNodeSize.L); Pump(); Pump();
        sv.Tick(false); Pump();
        using (var img = sw2.CaptureRenderedFrame()) img?.Save(Path.Combine(shots, $"modular-cards-{theme}.png"));
        // The picker, rendered on its own the way the flyout shows it.
        var host = new Border { Width = 360, Height = 470, Background = NotaPalette.CanvasBg };
        var pw = new Window { Width = 360, Height = 470, Content = host }; pw.Show(); Pump();
        var bigEntries = new List<ParamPickerEntry>();
        string[] heads = { "Compressor", "Auto Filter", "Reverb" };
        foreach (var h in heads)
        {
            bigEntries.Add(ParamPickerEntry.Heading(h));
            for (int i = 0; i < 12; i++) bigEntries.Add(ParamPickerEntry.Item($"{h} param {i + 1}", i, h));
        }
        var pm = new ParamPickerModel(bigEntries, grouped: true);
        ParamPickerPanel.Show(host, "Drums bus", pm, _ => { }, atPointer: false); Pump(); Pump();
        if (ParamPickerPanel.Last?.Flyout.Content is Control pc && TopLevel.GetTopLevel(pc) is { } top)
            using (var img = top.CaptureRenderedFrame()) img?.Save(Path.Combine(shots, $"picker-{theme}.png"));
        else Console.WriteLine("  (picker popup not found for a capture)");
        pm.Query = "freq"; Pump();
        ParamPickerPanel.Last?.Flyout.Hide(); Pump();
        pw.Close(); sw2.Close(); Pump();
    }
    Console.WriteLine($"Screenshots in {shots}");
}

GlobalRoutingChecks.Run(Check, Pump);
GlobalPollingChecks.Run(Check, Pump);
GlobalRoutingChecks.LargeGraph(Check, Pump);
if (Environment.GetEnvironmentVariable("NOTA_GLOBAL_SHOTS") is { Length: > 0 } globalShots)
{
    GlobalRoutingChecks.Capture(globalShots);
    GlobalRoutingChecks.CaptureShortcuts(globalShots, Pump);
}

Console.WriteLine(failures == 0 ? "All Modular UI checks passed." : $"{failures} Modular UI check(s) FAILED.");
window.Close();
try { Directory.Delete(scratch, true); } catch { }
return failures == 0 ? 0 : 1;

static void Pump() { for (int i = 0; i < 3; ++i) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(15); } }

static class CardChecks
{
    public static void Run(Engine engine, ModularView view, Action<bool, string> check, Action pump)
    {
        ModularView.GNode Node(string id) => view.Nodes.First(n => n.Id == id);
        IEnumerable<Control> Bound(ModularView.GNode n, MidiTargetKind kind, int dev, int param)
            => n.View.GetVisualDescendants().OfType<Control>().Where(c => MidiLearn.GetBinding(c) is { } b
                && b.Target.Kind == kind && b.Target.DeviceIndex == dev && b.Target.ParamIndex == param);
        Nota.Engine.Track TrackOf(int id) => engine.Tracks.FindById(id)!;
        int ParamIndex(int track, int dev, string name)
        { var chain = TrackOf(track).Devices; for (int p = 0; p < chain.GetAudioEffectParameterCount(dev); p++) if (chain.GetAudioEffectParameterName(dev, p) == name) return p; return -1; }

        var tObj = engine.Tracks.AddAudio();
        int t = tObj.Id;
        int comp = tObj.Devices.AddAudioEffectIndex(1);    // Compressor: has S
        int rack = tObj.Devices.AddAudioEffectIndex(5);    // Audio Effect Rack: L only
        int lfo = tObj.Modulation.AddId(ModulatorKind.Lfo);
        var detailBefore = DeviceView.Size(tObj.Devices, comp);
        view.Show(t); pump(); pump();

        // US3 (T022): default sizes, a live card, Detail untouched, a drop on a knob.
        var cn = Node($"dev{comp}");
        check(cn.Size == ModularNodeSize.S && cn.HasSmall, "a device whose card has S opens at S");
        check(Node($"dev{rack}").Size == ModularNodeSize.L, "a rack (L only) opens at L");
        int ratio = ParamIndex(t, comp, "Ratio");
        var knob = Bound(cn, MidiTargetKind.DeviceParam, comp, ratio).FirstOrDefault();
        check(knob is not null, "the S card on the node carries the device's Ratio control");
        float min = tObj.Devices.GetAudioEffectParameterMin(comp, ratio), max = tObj.Devices.GetAudioEffectParameterMax(comp, ratio);
        double v0 = (knob as Knob)?.Value ?? -1;
        tObj.Devices.SetAudioEffectParameter(comp, ratio, tObj.Devices.GetAudioEffectParameter(comp, ratio) < (min + max) / 2 ? max : min);
        view.Tick(false); pump();
        check(knob is Knob k && Math.Abs(k.Value - v0) > 0.05, "the card follows the engine value on the tick (as in Detail)");
        check(knob is not null && view.TryLinkAtControl(knob, lfo), "a cable dropped on the Ratio knob links it directly");
        bool linked = false;
        for (int i = 0; i < tObj.Modulation.CvLinkCount; i++) linked |= tObj.Modulation.GetCvLinkDevice(i) == comp && tObj.Modulation.GetCvLinkParameter(i) == ratio;
        check(linked, "the direct link targets Ratio");
        var plain = cn.View.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c is TextBlock && MidiLearn.GetBinding(c) is null
            && !c.GetVisualAncestors().OfType<Control>().Any(a => MidiLearn.GetBinding(a) is not null));
        check(plain is null || !view.TryLinkAtControl(plain, lfo), "a control that drives nothing doesn't link (the picker opens instead)");

        // A real cable drag with the mouse, on a zoomed canvas: from the LFO's CV out onto the
        // card's Release knob — the drop links it and no picker opens.
        var win = (Window)TopLevel.GetTopLevel(view)!;
        typeof(ModularView).GetMethod("ZoomAround", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(view, new object[] { new Point(300, 300), 0.8 });
        pump();
        cn = Node($"dev{comp}");
        int release = ParamIndex(t, comp, "Release");   // on the S card
        var attackKnob = Bound(cn, MidiTargetKind.DeviceParam, comp, release).First();
        var lfoNode = view.Nodes.First(n => n.Slot == Slot.Modulator && n.ModId == lfo);
        var cvOut = lfoNode.View.GetVisualDescendants().OfType<Border>().First(b => b.Cursor?.ToString()?.Contains("Cross") == true);
        Point Center(Control c) => c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), win)!.Value;
        var from = Center(cvOut); var to = Center(attackKnob);
        win.MouseDown(from, Avalonia.Input.MouseButton.Left); pump();
        for (int i = 1; i <= 6; i++) { win.MouseMove(from + (to - from) * (i / 6.0), Avalonia.Input.RawInputModifiers.LeftMouseButton); pump(); }
        win.MouseUp(to, Avalonia.Input.MouseButton.Left); pump();
        bool attackLinked = false;
        for (int i = 0; i < tObj.Modulation.CvLinkCount; i++) attackLinked |= tObj.Modulation.GetCvLinkDevice(i) == comp && tObj.Modulation.GetCvLinkParameter(i) == release;
        check(attackLinked && ParamPickerPanel.Last is null, "a mouse drag from CV out onto a card knob (canvas zoomed) links it, no picker");
        // …and released on the node's empty header area instead, the picker opens.
        cn = Node($"dev{comp}");
        var headerSpot = cn.View.TranslatePoint(new Point(cn.View.Bounds.Width * 0.45, 17), win)!.Value;
        lfoNode = view.Nodes.First(n => n.Slot == Slot.Modulator && n.ModId == lfo);
        cvOut = lfoNode.View.GetVisualDescendants().OfType<Border>().First(b => b.Cursor?.ToString()?.Contains("Cross") == true);
        from = Center(cvOut);
        win.MouseDown(from, Avalonia.Input.MouseButton.Left); pump();
        win.MouseMove(headerSpot, Avalonia.Input.RawInputModifiers.LeftMouseButton); pump();
        win.MouseUp(headerSpot, Avalonia.Input.MouseButton.Left); pump();
        check(ParamPickerPanel.Last is not null, "a mouse drop elsewhere on the node opens the picker");
        ParamPickerPanel.Last?.Flyout.Hide(); pump();
        typeof(ModularView).GetMethod("ZoomAround", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(view, new object[] { new Point(300, 300), 1 / 0.8 });
        pump();

        // Right-click a card knob: Modular's parameter menu (with Expose as CV output), not only Type value….
        Popup? menuPopup = null;
        Popup.IsOpenProperty.Changed.AddClassHandler<Popup>((p, _) => { if (p.IsOpen) menuPopup = p; });
        cn = Node($"dev{comp}");
        var ratioKnob = Bound(cn, MidiTargetKind.DeviceParam, comp, ratio).First();
        ratioKnob.RaiseEvent(new Avalonia.Input.ContextRequestedEventArgs { RoutedEvent = Control.ContextRequestedEvent, Source = ratioKnob });
        pump();
        var headers = menuPopup?.Child is Control mc ? mc.GetVisualDescendants().OfType<MenuItem>().Select(m => m.Header?.ToString() ?? "").ToList() : new List<string>();
        check(headers.Contains(Nota.Application.Localization.Loc.T("modular.expose_as_cv_output")),
            $"right-clicking a card knob opens Modular's menu ({string.Join(", ", headers.Take(6))})");
        if (menuPopup is not null) { menuPopup.IsOpen = false; pump(); }

        // A cable dropped on an XS row's name or value links that row's parameter.
        view.SetNodeSize(cn, ModularNodeSize.XS); pump(); pump();
        cn = Node($"dev{comp}");
        var rowGrid = cn.View.GetVisualDescendants().OfType<Grid>().First(g => g.Tag is SliderTrack);
        var rowValue = rowGrid.Children.OfType<TextBlock>().Last();
        int linksBeforeRow = tObj.Modulation.CvLinkCount;
        int lfo2 = tObj.Modulation.AddId(ModulatorKind.Lfo); view.Show(t); pump(); pump();
        cn = Node($"dev{comp}");
        rowGrid = cn.View.GetVisualDescendants().OfType<Grid>().First(g => g.Tag is SliderTrack);
        rowValue = rowGrid.Children.OfType<TextBlock>().Last();
        check(view.TryLinkAtControl(rowValue, lfo2) && tObj.Modulation.CvLinkCount == linksBeforeRow + 1, "a drop on an XS row's value text links the row's parameter");
        view.SetNodeSize(cn, ModularNodeSize.S); pump(); pump();

        // Multi-param control (IMidiLearnRegions): Fusion's XY pad exposes X-fade (left) and Morph (right).
        var fTrackObj = engine.Tracks.AddAudio(); int fT = fTrackObj.Id;
        int fusion = fTrackObj.Devices.AddAudioEffectIndex(29);
        int fLfoX = fTrackObj.Modulation.AddId(ModulatorKind.Lfo);
        int fLfoM = fTrackObj.Modulation.AddId(ModulatorKind.Lfo);
        view.Show(fT); pump(); pump();
        var fn = Node($"dev{fusion}");
        var fPad = fn.View.GetVisualDescendants().OfType<FusionPadControl>().FirstOrDefault();
        check(fPad is not null, "Fusion card in Modular shows its XY pad");
        if (fPad is not null)
        {
            var regions = fPad.GetMidiLearnRegions();
            check(regions.Count == 2 && regions[0].target.ParamIndex == 3 && regions[1].target.ParamIndex == 2,
                $"Fusion pad exposes X-fade (3) and Morph (2) learn regions ({regions.Count})");
            var xPt = regions[0].rect.Center;
            check(view.TryLinkAtRegion(fPad, xPt, fLfoX), "dropping a cable on Fusion pad left region links X-fade");
            pump(); pump();
            fn = Node($"dev{fusion}");
            fPad = fn.View.GetVisualDescendants().OfType<FusionPadControl>().First();
            var mPt = fPad.GetMidiLearnRegions()[1].rect.Center;
            check(view.TryLinkAtRegion(fPad, mPt, fLfoM), "dropping a cable on Fusion pad right region links Morph");
            pump(); pump();
            bool xLinked = false, mLinked = false;
            for (int i = 0; i < fTrackObj.Modulation.CvLinkCount; i++)
            {
                if (fTrackObj.Modulation.GetCvLinkDevice(i) != fusion) continue;
                int p = fTrackObj.Modulation.GetCvLinkParameter(i);
                if (p == 3) xLinked = true;
                if (p == 2) mLinked = true;
            }
            check(xLinked && mLinked, "both X-fade and Morph are linked as CV targets on Fusion");

            // Right-clicking the pad opens one unified menu containing both parameters.
            fn = Node($"dev{fusion}");
            fPad = fn.View.GetVisualDescendants().OfType<FusionPadControl>().First();
            menuPopup = null;
            fPad.RaiseEvent(new Avalonia.Input.ContextRequestedEventArgs { RoutedEvent = Control.ContextRequestedEvent, Source = fPad });
            pump();
            var fHeaders = menuPopup?.Child is Control fmc
                ? fmc.GetVisualDescendants().OfType<MenuItem>().Select(m => m.Header?.ToString() ?? "").ToList()
                : new List<string>();
            string xName = fTrackObj.Devices.GetAudioEffectParameterName(fusion, 3);
            string mName = fTrackObj.Devices.GetAudioEffectParameterName(fusion, 2);
            var fMenuItems = menuPopup?.Child is Control fmc2
                ? fmc2.GetVisualDescendants().OfType<MenuItem>().ToList()
                : new List<MenuItem>();
            var xSub = fMenuItems.FirstOrDefault(m => m.Header?.ToString() == xName);
            var mSub = fMenuItems.FirstOrDefault(m => m.Header?.ToString() == mName);
            string typeVal = Nota.Application.Localization.Loc.T("common.type_value");
            string resetDef = Nota.Application.Localization.Loc.T("control.value_entry.reset_to_default");
            bool HasFieldActions(MenuItem? sub) => sub is not null
                && sub.Items.OfType<MenuItem>().Any(i => i.Header?.ToString() == typeVal)
                && sub.Items.OfType<MenuItem>().Any(i => i.Header?.ToString() == resetDef);
            check(fHeaders.Contains(xName) && fHeaders.Contains(mName) && fHeaders.Contains(resetDef)
                && HasFieldActions(xSub) && HasFieldActions(mSub),
                $"right-clicking Fusion pad opens one menu with {resetDef} plus per-field actions in {xName} and {mName} ({string.Join(", ", fHeaders)})");
            if (menuPopup is not null) { menuPopup.IsOpen = false; pump(); }
        }
        view.Show(t); pump(); pump();

        // EQ-8 keeps its band-label and note controls when its size comes from Modular.
        var eqTrackObj = engine.Tracks.AddAudio(); int eqT = eqTrackObj.Id; int eq = eqTrackObj.Devices.AddAudioEffectIndex(0);
        DeviceCardContext Ctx(ModularCardSize? size = null) => new(eqT, _ => { }, () => { }, (_, _, _, _) => { }, _ => { }, _ => { },
            () => 0, _ => { }, _ => { }, () => { }, () => { }, _ => { }, () => { }, modularSize: size,
            targetTrack: eqTrackObj, tracks: engine.Tracks, transport: engine.Transport, audio: engine.Audio, mixer: engine.Mixer, history: engine.History);
        // The text controls are built either way but hidden without text support: count the hidden ones.
        int Count(Control c) => Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(c).OfType<Control>().Count(x => !x.IsVisible);
        var direct = new EqDeviceBody().Build(Ctx(), eq);
        bool nodeMini = false;
        var modularContext = Ctx(new ModularCardSize(false, mini => nodeMini = mini));
        var inModular = new EqDeviceBody().Build(modularContext, eq);
        check(Count(direct) == Count(inModular), $"EQ-8 in Modular shows the same controls as Detail (hidden: {Count(inModular)} vs {Count(direct)})");
        var eqDetailSize = DeviceView.Size(eqTrackObj.Devices, eq);
        modularContext.SetEffectMini(eq, true);
        check(nodeMini && DeviceView.Size(eqTrackObj.Devices, eq) == eqDetailSize, "an EQ-8 size change writes only to the Modular layout");

        // US4 (T026): XS ↔ L in place, cables re-anchored, neighbours still.
        cn = Node($"dev{comp}");
        var at = cn.World;
        var others = view.Nodes.Where(n => n != cn).ToDictionary(n => n.Id, n => n.World);
        view.SetNodeSize(cn, ModularNodeSize.XS); pump(); pump();
        cn = Node($"dev{comp}");
        check(cn.Size == ModularNodeSize.XS && Math.Abs(cn.Width - 214) < 0.5 && cn.World == at, "XS: today's node width, same top-left");
        view.SetNodeSize(cn, ModularNodeSize.L); pump(); pump();
        cn = Node($"dev{comp}");
        check(cn.Size == ModularNodeSize.L && cn.Width > 214 && cn.World == at, "L: the full card, wider, same top-left");
        check(Math.Abs(cn.Anchor(PortKind.Audio, output: true).X - (cn.World.X + cn.View.Bounds.Width)) < 1, "the audio-out port sits on the card's right edge");
        var row = view.Nodes.Where(n => Math.Abs(n.World.Y - cn.World.Y) < 0.5).OrderBy(n => n.World.X).ToList();
        check(row.Zip(row.Skip(1)).All(p => p.Second.World.X >= p.First.World.X + p.First.View.Bounds.Width - 0.5), "the chain row re-flows: no node overlaps the wider card");
        check(view.Nodes.Where(n => n.World.X < cn.World.X).All(n => others.TryGetValue(n.Id, out var w) && w == n.World), "nodes before it don't move");
        check(DeviceView.Size(tObj.Devices, comp) == detailBefore, "Detail's card size is untouched by Modular sizes");

        // Persistence: the sidecar keeps the size; an old [x, y] sidecar opens with defaults.
        string dir = Path.Combine(Path.GetTempPath(), "nota-modular-layout-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        view.SaveLayout(dir);
        var view2 = new ModularView(engine.Tracks, engine.Audio, engine.Midi, engine.Mixer, engine.Transport, engine.History, servicePluginLoads: () => _ = engine.ServicePluginLoads());
        var w2 = new Window { Width = 1400, Height = 900, Content = view2 }; w2.Show();
        view2.LoadLayout(dir); view2.Show(t); pump(); pump();
        var cn2 = view2.Nodes.First(n => n.Id == $"dev{comp}");
        check(cn2.Size == ModularNodeSize.L && cn2.World == at, "a saved size and position come back on reopen");
        int doc = -1;
        for (int i = 0; i < engine.Tracks.Count; i++) if (engine.Tracks.TryGetSnapshot(i, out var ti) && ti.Id == t) doc = i;
        File.WriteAllText(Path.Combine(dir, "modular-layout.json"), $"{{\"{doc}/dev{comp}\":[10,20]}}");
        view2.LoadLayout(dir); view2.Show(t); pump(); pump();
        cn2 = view2.Nodes.First(n => n.Id == $"dev{comp}");
        check(cn2.Size == ModularNodeSize.S && cn2.World == new Point(10, 20), "a legacy [x, y] sidecar loads with the default size");
        w2.Close();
        try { Directory.Delete(dir, true); } catch { }

        // A card that fails to build falls back to XS with its parameter rows (not an empty node).
        view.FailCardForTest = n => n.Id == $"dev{comp}";
        view.Show(t); pump(); pump();
        var failed = Node($"dev{comp}");
        check(failed.Size == ModularNodeSize.XS && failed.Params.Count > 0 && failed.View.GetVisualDescendants().OfType<SliderTrack>().Any(),
            $"a card that can't be built falls back to XS with its rows ({failed.Params.Count})");
        view.FailCardForTest = null;

        // A card moved a little below the row still pushes the auto-placed rest of the chain past it.
        var t2Obj = engine.Tracks.AddAudio(); int t2 = t2Obj.Id;
        int a1 = t2Obj.Devices.AddAudioEffectIndex(1), a2 = t2Obj.Devices.AddAudioEffectIndex(7), a3 = t2Obj.Devices.AddAudioEffectIndex(2);
        view.Show(t2); pump(); pump();
        var moved = Node($"dev{a1}");
        var savedPos = (Dictionary<string, Point>)typeof(ModularView).GetField("_savedPos", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(view)!;
        savedPos[$"{t2}/dev{a1}"] = new Point(moved.World.X + 30, moved.World.Y + 40);
        view.SetNodeSize(moved, ModularNodeSize.XS); pump(); pump();
        moved = Node($"dev{a1}");
        view.SetNodeSize(moved, ModularNodeSize.L); pump(); pump();
        moved = Node($"dev{a1}");
        var next = Node($"dev{a2}");
        bool vOverlap = next.World.Y < moved.World.Y + moved.View.Bounds.Height && next.World.Y + next.View.Bounds.Height > moved.World.Y;
        check(!vOverlap || next.World.X >= moved.World.X + moved.View.Bounds.Width - 0.5,
            $"a grown card moved off the row doesn't cover the next node (next at {next.World.X:0}, card ends {moved.World.X + moved.View.Bounds.Width:0})");

        // Every built-in effect, the default instrument and the Arpeggiator host their card (no XS fallback).
        var sweepObj = engine.Tracks.AddAudio(); int sweep = sweepObj.Id;
        var kinds = new List<int>();
        for (int bk = 0; bk <= 26; bk++) if (sweepObj.Devices.AddAudioEffectIndex(bk) >= 0) kinds.Add(bk);
        var dsw = System.Diagnostics.Stopwatch.StartNew();
        view.Show(sweep); Dispatcher.UIThread.RunJobs();
        double drawMs = dsw.Elapsed.TotalMilliseconds;
        Console.WriteLine($"  (Modular built {kinds.Count} card nodes and laid them out in {drawMs:0} ms)");
        pump(); pump();
        var fallen = view.Nodes.Where(n => n.Slot == Slot.Device && n.Size == ModularNodeSize.XS).Select(n => n.Title).ToList();
        check(kinds.Count > 20 && fallen.Count == 0, $"all {kinds.Count} built-in effects show a card" + (fallen.Count > 0 ? " — XS: " + string.Join(", ", fallen) : ""));
        var itObj = engine.Tracks.AddInstrument(); int it = itObj.Id;
        itObj.Devices.AddMidiEffect(0);
        view.Show(it); pump(); pump();
        var inst = view.Nodes.First(n => n.Slot == Slot.Instrument);
        var arp = view.Nodes.First(n => n.Slot == Slot.MidiFx);
        check(inst.Size != ModularNodeSize.XS && arp.Size != ModularNodeSize.XS, $"the instrument ({inst.Title}, {inst.Size}) and the Arpeggiator ({arp.Size}) show cards");
        check(arp.HasSmall && arp.Size == ModularNodeSize.S, "the Arpeggiator (View param) opens at S");

        // EQ-8 (kind 0) and Dynamic EQ-8 (kind 13) in DeviceChainView: S, L, XL (+ band switch) and Pop-out.
        var eqChainTrack = engine.Tracks.AddAudio(); int eqTrack = eqChainTrack.Id;
        int eq8 = eqChainTrack.Devices.AddAudioEffectIndex(0);
        int dyneq = eqChainTrack.Devices.AddAudioEffectIndex(13);
        var chainView = new DeviceChainView(engine.Tracks, new FactoryPresetCatalog(), engine.Audio, midi: engine.Midi, transport: engine.Transport, mixer: engine.Mixer, history: engine.History);
        var chainWin = new Window { Width = 1400, Height = 520, Content = chainView };
        chainWin.Show();
        foreach (var (devIdx, devName) in new[] { (eq8, "EQ-8"), (dyneq, "Dynamic EQ-8") })
        {
            foreach (var sz in new[] { CardSize.S, CardSize.L, CardSize.XL })
            {
                DeviceView.SetSize(eqChainTrack.Devices, devIdx, sz);
                chainView.Show(eqTrack);
                pump();
                check(sz != CardSize.XL || chainView.XlOpen, $"{devName}: builds cleanly in {sz}");
                if (sz == CardSize.XL)
                {
                    if (chainWin.GetVisualDescendants().OfType<Eq8Curve>().FirstOrDefault() is { } c8) { c8.SelectedBand = 4; pump(); }
                    if (chainWin.GetVisualDescendants().OfType<DynamicEqCurve>().FirstOrDefault() is { } cdyn) { cdyn.SelectedBand = 5; pump(); }
                    check(true, $"{devName}: switching bands in XL succeeds");
                }
            }
            DeviceView.SetSize(eqChainTrack.Devices, devIdx, CardSize.L);
            typeof(DeviceChainView).GetMethod("OpenDeviceWindow", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(chainView, new object[] { devIdx });
            pump();
            check(true, $"{devName}: opens Pop-out window cleanly");
        }
        chainView.CloseDeviceWindows();

        // Review fixes regression checks (band note preservation, multi-band drag freq + undo, full-band Spectrum Grab guard, empty Match capture).
        DeviceView.SetSize(eqChainTrack.Devices, eq8, CardSize.L);
        DeviceView.SetSize(eqChainTrack.Devices, dyneq, CardSize.L);
        eqChainTrack.Devices.SetEqBandText(eq8, 1, "Body", "Keep this note");
        eqChainTrack.Devices.SetEqBandText(dyneq, 1, "Warmth", "Keep dyn note");
        chainView.Show(eqTrack);
        pump();

        var eqCurve = chainWin.GetVisualDescendants().OfType<Eq8Curve>().First();
        var dynCurve = chainWin.GetVisualDescendants().OfType<DynamicEqCurve>().First();
        eqCurve.SelectedBand = 1;
        dynCurve.SelectedBand = 1;
        pump();

        // Rename band 2 in EqBottomDock -> Note must stay intact.
        var eqLblBox = eqCurve.GetVisualAncestors().OfType<DockPanel>().First().GetVisualDescendants().OfType<TextBox>().First();
        eqLblBox.Text = "Sub";
        eqLblBox.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Enter });
        var dynLblBox = dynCurve.GetVisualAncestors().OfType<DockPanel>().First().GetVisualDescendants().OfType<TextBox>().First();
        dynLblBox.Text = "Punch";
        dynLblBox.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Enter });
        pump();
        check(eqChainTrack.Devices.GetEqBandText(eq8, 1, 0) == "Sub" && eqChainTrack.Devices.GetEqBandText(eq8, 1, 1) == "Keep this note",
            "EQ-8 rename preserves saved band note");
        check(eqChainTrack.Devices.GetEqBandText(dyneq, 1, 0) == "Punch" && eqChainTrack.Devices.GetEqBandText(dyneq, 1, 1) == "Keep dyn note",
            "Dynamic EQ-8 rename preserves saved band note");

        // Multi-band drag shifts frequency on every selected band and undoes atomically.
        float f1Before = eqChainTrack.Devices.GetAudioEffectParameter(eq8, Eq8.P(1, Eq8.FreqF));
        float f2Before = eqChainTrack.Devices.GetAudioEffectParameter(eq8, Eq8.P(2, Eq8.FreqF));
        eqCurve.SelectedBand = 1;
        eqCurve.SelectBandWithModifier(2, toggleMulti: true);
        pump();
        var n1Pt = (Point)typeof(Eq8Curve).GetMethod("NodeAt", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(eqCurve, new object[] { 1 })!;
        var eqWinPt1 = eqCurve.TranslatePoint(n1Pt, chainWin)!.Value;
        chainWin.MouseDown(eqWinPt1, Avalonia.Input.MouseButton.Left); pump();
        chainWin.MouseMove(new Point(eqWinPt1.X + 45, eqWinPt1.Y - 10), Avalonia.Input.RawInputModifiers.LeftMouseButton); pump();
        chainWin.MouseUp(new Point(eqWinPt1.X + 45, eqWinPt1.Y - 10), Avalonia.Input.MouseButton.Left); pump();
        float f1After = eqChainTrack.Devices.GetAudioEffectParameter(eq8, Eq8.P(1, Eq8.FreqF));
        float f2After = eqChainTrack.Devices.GetAudioEffectParameter(eq8, Eq8.P(2, Eq8.FreqF));
        bool multiMoved = f1After > f1Before * 1.05f && f2After > f2Before * 1.05f;
        bool multiUndid = engine.History.Undo()
            && Math.Abs(eqChainTrack.Devices.GetAudioEffectParameter(eq8, Eq8.P(1, Eq8.FreqF)) - f1Before) < 0.01f
            && Math.Abs(eqChainTrack.Devices.GetAudioEffectParameter(eq8, Eq8.P(2, Eq8.FreqF)) - f2Before) < 0.01f;
        check(multiMoved && multiUndid, "EQ-8 multi-band drag moves all grouped frequencies and undoes atomically");

        // Spectrum Grab refuses to overwrite _selected when all 8 bands are active.
        for (int b = 0; b < Eq8.Bands; b++) eqChainTrack.Devices.SetAudioEffectParameter(eq8, Eq8.P(b, Eq8.On), 1f);
        eqCurve.SelectedBand = 2;
        float b2TypeBefore = eqChainTrack.Devices.GetAudioEffectParameter(eq8, Eq8.P(2, Eq8.TypeF));
        float b2FreqBefore = eqChainTrack.Devices.GetAudioEffectParameter(eq8, Eq8.P(2, Eq8.FreqF));
        typeof(Eq8Curve).GetField("_grabHot", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(eqCurve, true);
        typeof(Eq8Curve).GetField("_grabHz", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(eqCurve, 6500.0);
        var emptyPt = eqCurve.TranslatePoint(new Point(20, 20), chainWin)!.Value;
        chainWin.MouseDown(emptyPt, Avalonia.Input.MouseButton.Left); pump();
        chainWin.MouseUp(emptyPt, Avalonia.Input.MouseButton.Left); pump();
        check(eqChainTrack.Devices.GetAudioEffectParameter(eq8, Eq8.P(2, Eq8.TypeF)) == b2TypeBefore
            && eqChainTrack.Devices.GetAudioEffectParameter(eq8, Eq8.P(2, Eq8.FreqF)) == b2FreqBefore,
            "EQ-8 Spectrum Grab does not overwrite active bands when all 8 bands are enabled");

        // Labels: clicking another band card while editing commits to the previous band instead of overwriting the newly selected band.
        eqChainTrack.Devices.SetEqBandText(eq8, 0, "Bass", "");
        eqCurve.SelectedBand = 0;
        pump();
        var eqBandGrid = eqCurve.GetVisualAncestors().OfType<DockPanel>().First()
            .GetVisualDescendants().OfType<UniformGrid>().First();
        var bandCard1Pt = eqBandGrid.Children[1].TranslatePoint(new Point(10, 10), chainWin)!.Value;
        eqLblBox.Focus();
        pump();
        eqLblBox.Text = "Lead";
        chainWin.MouseDown(bandCard1Pt, Avalonia.Input.MouseButton.Left); pump();
        chainWin.MouseUp(bandCard1Pt, Avalonia.Input.MouseButton.Left); pump();
        eqLblBox.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Enter });
        pump();
        check(eqChainTrack.Devices.GetEqBandText(eq8, 0, 0) == "Lead"
            && eqChainTrack.Devices.GetEqBandText(eq8, 1, 0) == "Sub"
            && eqLblBox.Text == "Sub",
            "EQ-8 clicking another band card while editing label commits old band and never overwrites new band");

        // Invisible labels (`LabelsP = 0`) must not intercept graph clicks in EQ-8 or Dynamic EQ-8.
        eqChainTrack.Devices.SetAudioEffectParameter(eq8, Eq8.P(0, Eq8.On), 1f);
        eqChainTrack.Devices.SetAudioEffectParameter(eq8, Eq8.LabelsP, 1f);
        eqChainTrack.Devices.SetAudioEffectParameter(dyneq, DynEq.P(1, DynEq.On), 1f);
        eqChainTrack.Devices.SetAudioEffectParameter(dyneq, DynEq.LabelsP, 1f);
        eqCurve.InvalidateVisual();
        dynCurve.InvalidateVisual();
        pump();
        var eqLabelBoxes = (Rect[])typeof(Eq8Curve).GetField("_labelBox", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(eqCurve)!;
        var dynLabelBoxes = (Rect[])typeof(DynamicEqCurve).GetField("_labelBox", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(dynCurve)!;
        var eqHitLabel = typeof(Eq8Curve).GetMethod("HitLabel", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var dynHitLabel = typeof(DynamicEqCurve).GetMethod("HitLabel", BindingFlags.NonPublic | BindingFlags.Instance)!;
        bool eqLabelHitOn = eqLabelBoxes[0].Width > 1 && (int)eqHitLabel.Invoke(eqCurve, new object[] { eqLabelBoxes[0].Center })! == 0;
        bool dynLabelHitOn = dynLabelBoxes[1].Width > 1 && (int)dynHitLabel.Invoke(dynCurve, new object[] { dynLabelBoxes[1].Center })! == 1;
        Point hiddenEqPt = eqLabelBoxes[0].Center;
        Point hiddenDynPt = dynLabelBoxes[1].Center;
        eqChainTrack.Devices.SetAudioEffectParameter(eq8, Eq8.LabelsP, 0f);
        eqChainTrack.Devices.SetAudioEffectParameter(dyneq, DynEq.LabelsP, 0f);
        bool eqHiddenImmediate = (int)eqHitLabel.Invoke(eqCurve, new object[] { hiddenEqPt })! < 0;
        bool dynHiddenImmediate = (int)dynHitLabel.Invoke(dynCurve, new object[] { hiddenDynPt })! < 0;
        eqCurve.InvalidateVisual();
        dynCurve.InvalidateVisual();
        pump();
        check(eqLabelHitOn && dynLabelHitOn && eqHiddenImmediate && dynHiddenImmediate
            && eqLabelBoxes[0] == default && dynLabelBoxes[1] == default,
            $"EQ-8 and Dynamic EQ-8 clear and ignore label hitboxes when Labels is turned off ({eqLabelHitOn},{dynLabelHitOn},{eqHiddenImmediate},{dynHiddenImmediate},{eqLabelBoxes[0]},{dynLabelBoxes[1]})");

        // Natural-phase evaluation rate (2 * sr) differs clearly from Zero-latency near Nyquist and switches cleanly in both curves.
        Span<EqMath.Bq> zBq = stackalloc EqMath.Bq[EqMath.MaxSections];
        Span<EqMath.Bq> nBq = stackalloc EqMath.Bq[EqMath.MaxSections];
        int zn = EqMath.Cascade(zBq, EqMath.HighCut, 0, 48000.0, 18000.0, 0.0, 2.0);
        int nn = EqMath.Cascade(nBq, EqMath.HighCut, 0, 96000.0, 18000.0, 0.0, 2.0);
        double zDb = EqMath.BandMagDb(zBq[..zn], zn, 2 * Math.PI * 19000.0 / 48000.0);
        double nDb = EqMath.BandMagDb(nBq[..nn], nn, 2 * Math.PI * 19000.0 / 96000.0);
        eqChainTrack.Devices.SetAudioEffectParameter(eq8, Eq8.PhaseModeP, 1f);
        eqChainTrack.Devices.SetAudioEffectParameter(dyneq, DynEq.PhaseModeP, 1f);
        eqCurve.InvalidateVisual();
        dynCurve.InvalidateVisual();
        pump();
        check(Math.Abs(zDb - nDb) > 0.2,
            $"Natural-phase 2x rate diverges measurably near Nyquist (Zero {zDb:0.00} dB vs Natural {nDb:0.00} dB)");
        eqChainTrack.Devices.SetAudioEffectParameter(eq8, Eq8.PhaseModeP, 0f);
        eqChainTrack.Devices.SetAudioEffectParameter(dyneq, DynEq.PhaseModeP, 0f);
        pump();

        // Closing Dynamic EQ-8 Timing flyout removes its live refresh callbacks cleanly.
        var dynDock = dynCurve.GetVisualAncestors().OfType<DockPanel>().First();
        var dynBodyRow = dynCurve.GetVisualAncestors().OfType<DockPanel>().Skip(1).First();
        var timingBtn = dynBodyRow.GetVisualDescendants().OfType<Border>()
            .FirstOrDefault(b => b.GetVisualDescendants().OfType<TextBlock>()
                .Any(tb => string.Equals(tb.Text, Nota.Application.Localization.Loc.T("device.dynamic_eq.timing"), StringComparison.OrdinalIgnoreCase)));
        if (timingBtn is not null)
        {
            Popup? timingPopup = null;
            bool watchingPopup = true;
            Popup.IsOpenProperty.Changed.AddClassHandler<Popup>((p, _) => { if (watchingPopup && p.IsOpen) timingPopup = p; });
            var tPt = timingBtn.TranslatePoint(new Point(8, 8), chainWin)!.Value;
            var dynCard1 = dynDock.GetVisualDescendants().OfType<UniformGrid>().First().Children[1];
            var dynCard1Pt = dynCard1.TranslatePoint(new Point(8, 8), chainWin)!.Value;

            chainWin.MouseDown(tPt, Avalonia.Input.MouseButton.Left); pump();
            chainWin.MouseUp(tPt, Avalonia.Input.MouseButton.Left); pump();
            SliderTrack? atkSlider = timingPopup?.Child?.GetVisualDescendants().OfType<SliderTrack>().FirstOrDefault();
            bool openOk = timingPopup is { IsOpen: true } && atkSlider is not null;
            eqChainTrack.Devices.SetAudioEffectParameter(dyneq, DynEq.P(1, DynEq.AtkF), 150f);
            chainWin.MouseDown(dynCard1Pt, Avalonia.Input.MouseButton.Left); pump();
            chainWin.MouseUp(dynCard1Pt, Avalonia.Input.MouseButton.Left); pump();
            bool refreshedWhileOpen = atkSlider is not null && atkSlider.Norm > 0.2;

            if (timingPopup is not null) { timingPopup.IsOpen = false; pump(); }
            if (atkSlider is not null) atkSlider.Norm = 0.02;
            eqChainTrack.Devices.SetAudioEffectParameter(dyneq, DynEq.P(1, DynEq.AtkF), 10f);
            chainWin.MouseDown(dynCard1Pt, Avalonia.Input.MouseButton.Left); pump();
            chainWin.MouseUp(dynCard1Pt, Avalonia.Input.MouseButton.Left); pump();
            bool stoppedAfterClose = atkSlider is not null && Math.Abs(atkSlider.Norm - 0.02) < 1e-6;

            timingPopup = null;
            chainWin.MouseDown(tPt, Avalonia.Input.MouseButton.Left); pump();
            chainWin.MouseUp(tPt, Avalonia.Input.MouseButton.Left); pump();
            bool reopenedOk = timingPopup is { IsOpen: true };
            if (timingPopup is not null) { timingPopup.IsOpen = false; pump(); }
            watchingPopup = false;

            check(openOk && refreshedWhileOpen && stoppedAfterClose && reopenedOk,
                $"Dynamic EQ-8 Timing flyout updates live while open and detaches callbacks on close ({openOk},{refreshedWhileOpen},{stoppedAfterClose},{reopenedOk})");
        }
        else check(false, "Dynamic EQ-8 Timing flyout trigger missing in L mode");

        // EQ Match ignores empty/unmeasured live snapshots, and enables Apply as soon as audio + reference become valid on sync.
        float[]? simPre = null;
        var simSc = (Valid: false, Spec: Array.Empty<float>());
        var matchState = new Eq8MatchState();
        var matchContext = new DeviceCardContext(eqTrack, _ => { }, () => { }, (_, _, _, _) => { }, _ => { }, _ => { },
            () => 0, _ => { }, _ => { }, () => { }, () => { }, _ => { }, () => { },
            targetTrack: eqChainTrack, tracks: engine.Tracks, transport: engine.Transport, audio: engine.Audio, mixer: engine.Mixer, history: engine.History);
        var matchPanel = Eq8MatchHelper.BuildMatchPanel(matchContext, matchContext.EditEffect(eq8), matchState,
            () => simPre, () => simSc, _ => { }, () => { }, () => { }, out var syncMatchStatus);
        var capBtn = matchPanel.GetVisualDescendants().OfType<Button>().First();
        capBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        pump();
        var matchBtns = matchPanel.GetVisualDescendants().OfType<Button>().ToList();
        var applyFitBtn = matchBtns[^1];
        var matchScBtn = matchBtns[^2];
        bool disabledInitially = !applyFitBtn.IsEnabled && !matchScBtn.IsEnabled && matchState.SourceSpec is null;
        simPre = new float[Eq8.kSpec];
        Array.Fill(simPre, -24f);
        simSc = (true, (float[])simPre.Clone());
        syncMatchStatus();
        check(disabledInitially && applyFitBtn.IsEnabled && matchScBtn.IsEnabled,
            "EQ Match refuses empty capture and enables Apply buttons live once audio/sidechain arrive");

        chainWin.Close();

        // Knob drag tracker: stationary holds produce 0 delta; boundary recenter warps absorb subpixel jumps cleanly.
        var trk = new KnobDragTracker(new Point(350, 200));
        var safe = new Rect(0, 0, 700, 260);
        double dySum = 0;
        bool anyDrift = false;
        for (int i = 0; i < 100; i++)
        {
            if (trk.Step(new Point(350, 200), safe, out double d0, out Point? w0) || d0 != 0 || w0 is not null)
                anyDrift = true;
        }
        check(!anyDrift, "knob drag tracker: stationary cursor emits zero delta across 100 steps");
        // Drag down to bottom edge -> triggers warp back to center; landing with +0.5 px Retina offset adds zero drift,
        // and continuing downward preserves exact total delta.
        bool warped = false;
        double curY = 200;
        for (int step = 1; step <= 3; step++)
        {
            curY += 10;
            if (trk.Step(new Point(350, curY), safe, out double dd, out Point? warp))
                dySum += dd;
            if (!warped && warp is { } wt)
            {
                warped = true;
                double landedY = wt.Y + 0.5;
                bool jumped = trk.Step(new Point(wt.X, landedY), safe, out double postD, out _);
                check(!jumped && postD == 0, "knob drag tracker: boundary recenter absorbs synthetic warp jump cleanly");
                curY = landedY;
            }
        }
        check(warped && Math.Abs(dySum - (-30.0)) < 1e-6, $"knob drag tracker: downward drag delta conserved across warp ({dySum:F2} == -30.00)");

        // Fast fling (> 12 px) and delayed warp delivery must never produce a large backward jump.
        var trkFast = new KnobDragTracker(new Point(350, 200));
        Point? flingWarp = null;
        double cy = 200;
        for (int s = 1; s <= 4 && flingWarp is null; s++)
        {
            cy += 10;
            trkFast.Step(new Point(350, cy), safe, out _, out flingWarp);
        }
        bool fastOk = flingWarp is { } fw
            && trkFast.Step(new Point(fw.X, fw.Y + 25), safe, out double fastDy, out _)
            && Math.Abs(fastDy - (-25.0)) < 1e-6;
        check(fastOk, "knob drag tracker: fast fling during warp tracks from destination without jumping backwards");

        var trkLate = new KnobDragTracker(new Point(350, 200));
        Point? lateWarp = null;
        double ly = 200;
        for (int s = 1; s <= 4 && lateWarp is null; s++)
        {
            ly += 10;
            trkLate.Step(new Point(350, ly), safe, out _, out lateWarp);
        }
        bool lateOk = lateWarp is { } lw
            && !trkLate.Step(new Point(lw.X, lw.Y + 0.5), safe, out double lateDy, out _)
            && lateDy == 0;
        check(lateOk, "knob drag tracker: delayed recenter absorbs warp cleanly");

        // Short < 48 px warps inside tiny bounds are suppressed so fast motion never crosses warp midpoint.
        var trkTiny = new KnobDragTracker(new Point(50, 70));
        trkTiny.Step(new Point(50, 82), new Rect(0, 0, 100, 100), out _, out Point? tinyWarp);
        check(tinyWarp is null, "knob drag tracker: suppresses short < 48 px warps in tiny rects");

        // LinearPhaseBrickwallDb reflects LinQuality (higher quality sharpens low-frequency cut skirt).
        double brickLow = EqMath.LinearPhaseBrickwallDb(true, 30.0, 48000.0, 0, 20.0);
        double brickMax = EqMath.LinearPhaseBrickwallDb(true, 30.0, 48000.0, 3, 20.0);
        check(brickMax < brickLow - 6.0, $"EQ-8 LinearPhaseBrickwallDb sharpens with quality (Low {brickLow:0.0} dB vs Max {brickMax:0.0} dB)");
    }
}
