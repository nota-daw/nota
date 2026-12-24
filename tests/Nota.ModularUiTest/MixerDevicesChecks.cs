// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Mixer Devices section (specs/142, issue #478): rows in signal-flow order, the
// instrument name-only, switches bound to the engine's bypass state, and MixerDeviceList.Follow
// keeping the rows in sync with changes made elsewhere (device chain, undo, removal).

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application;
using Nota.Application.Controllers;
using Nota.Presentation;

internal static class MixerDevicesChecks
{
    // Built-in kinds (see tests/Nota.SmokeTest/DeviceGroupTests): audio Eq8=0, Compressor=1,
    // Reverb=2, Delay=3, AudioRack=5; MIDI Arp=0.
    private const int Eq8 = 0, Compressor = 1, Reverb = 2, Delay = 3, AudioRack = 5, Arp = 0;

    internal static void Run(Action<bool, string> check, Action pump)
    {
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var engine = vm.Engine;
        engine.Audio.Stop();
        var inst = engine.Tracks.AddInstrument();
        inst.Name = "Keys";
        inst.Devices.SetInstrument(6);   // Volt
        inst.Devices.AddMidiEffect(Arp);
        inst.Devices.AddAudioEffectIndex(Eq8);
        inst.Devices.AddAudioEffectIndex(Compressor);
        inst.Devices.SetAudioEffectBypassed(1, true);   // Compressor starts bypassed
        var audio = engine.Tracks.AddAudio();
        audio.Name = "Audio";
        audio.Devices.AddAudioEffectIndex(Delay);
        audio.Devices.AddAudioEffectIndex(Reverb);
        engine.History.Clear();

        var window = new MainWindow { DataContext = vm, Width = 1400, Height = 1400 };
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, flags)!.GetValue(window)!;
        var mixer = Field<MixerView>("_mixer");
        window.Show();
        typeof(MainWindow).GetMethod("ShowMixer", flags)!.Invoke(window, null);
        pump();

        AboveTheFader(check, mixer, "regular");
        audio.SetCue(true);   // brings the Cue strip
        mixer.Refresh();
        pump();
        AboveTheFader(check, mixer, "regular with Cue");
        mixer.Compact = true;
        pump();
        AboveTheFader(check, mixer, "compact with Cue");
        mixer.Compact = false;
        audio.SetCue(false);
        mixer.Refresh();
        pump();
        RegularRows(check, mixer, inst, audio);
        SwitchSync(check, mixer, inst, audio);
        FollowFromElsewhere(check, engine, mixer, inst, audio, pump);
        ScrollAndRemoval(check, mixer, inst, audio, pump);
        HideAndFit(check, mixer, inst, audio, pump);
        Compact(check, engine, mixer, inst, audio, pump);
        DoubleClickOpens(check, mixer, inst, audio, pump);

        if (Environment.GetEnvironmentVariable("NOTA_EDITOR_SHOTS") is not null) Shots(window, engine, mixer, audio, pump);
        window.Close();
        pump();
    }

    // The states of the mockup, in both Studio themes, for a pull request (NOTA_EDITOR_SHOTS=folder).
    private static void Shots(MainWindow window, Nota.Engine.Engine engine, MixerView mixer, Nota.Engine.Track audio, Action pump)
    {
        engine.Tracks.AddAudio().Name = "Empty";
        engine.Tracks.AddReturn()!.Devices.AddAudioEffectIndex(Reverb);
        engine.MasterTrack.Devices.AddAudioEffectIndex(Compressor);
        audio.Devices.SetAudioEffectBypassed(1, true);
        var devices = Section(mixer, "_devices");
        foreach (var (theme, name) in new[] { ("studio-dark", "dark"), ("studio-light", "light") })
        {
            NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
            void Take(string scene, Action set, Action back)
            {
                set();
                mixer.Refresh();
                pump();
                if (scene == "scroll")
                    foreach (var list in Body(mixer, audio.Id).GetVisualDescendants().OfType<ScrollViewer>()) list.Offset = new Point(0, 1000);
                pump();
                EnvelopeEditingChecks.Shot(window, $"mixer-devices-{scene}-{name}.png");
                back();
            }
            Take("regular", () => { }, () => { });
            Take("scroll", () => { }, () => { });
            Take("hidden", () => Set(devices, "On", false), () => Set(devices, "On", true));
            Take("compact", () => mixer.Compact = true, () => mixer.Compact = false);
        }
    }

    // The Mixer's I/O, sends and Devices sections, and its device list.
    private static object Section(MixerView mixer, string field)
        => typeof(MixerView).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(mixer)!;
    private static bool Shown(object section) => (bool)section.GetType().GetProperty("Shown")!.GetValue(section)!;
    private static void Set(object section, string name, bool value) => section.GetType().GetProperty(name)!.SetValue(section, value);

    private static object SectionOf(MixerView mixer, int trackId)
    {
        var list = Section(mixer, "_deviceList");
        var sections = (System.Collections.IList)list.GetType()
            .GetField("_sections", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(list)!;
        foreach (var s in sections)
            if ((int)s.GetType().GetField("TrackId")!.GetValue(s)! == trackId) return s;
        throw new InvalidOperationException($"no device section for track {trackId}");
    }

    private static object[] Rows(MixerView mixer, int trackId)
        => ((System.Collections.IList)SectionOf(mixer, trackId).GetType().GetField("Rows")!.GetValue(SectionOf(mixer, trackId))!).Cast<object>().ToArray();

    private static Control Body(MixerView mixer, int trackId)
        => (Control)SectionOf(mixer, trackId).GetType().GetField("Body")!.GetValue(SectionOf(mixer, trackId))!;

    private static string RowName(object row) => (string)row.GetType().GetField("Name")!.GetValue(row)!;
    private static int RowIndex(object row) => (int)row.GetType().GetField("Index")!.GetValue(row)!;
    private static bool? RowBypassed(object row) => (bool?)row.GetType().GetField("Bypassed")!.GetValue(row)!;
    private static bool RowHasSwitch(object row) => (bool)row.GetType().GetProperty("HasSwitch")!.GetValue(row)!;
    private static Nota.App.ToggleSwitch? RowSwitch(object row) => (Nota.App.ToggleSwitch?)row.GetType().GetField("Switch")!.GetValue(row)!;
    private static TextBlock? RowNameText(object row) => (TextBlock?)row.GetType().GetField("NameText")!.GetValue(row)!;

    private static void Press(Control target, int clickCount = 1)
    {
        var pointer = new Avalonia.Input.Pointer(0, PointerType.Mouse, true);
        target.RaiseEvent(new PointerPressedEventArgs(target, pointer, target, new Point(4, 4), 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
            KeyModifiers.None, clickCount));
    }

    // Every strip, Master and Cue included, keeps the section right above its fader, below Pan.
    private static void AboveTheFader(Action<bool, string> check, MixerView mixer, string form)
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var bodies = ((System.Collections.IEnumerable)Section(mixer, "_devices").GetType().GetProperty("Parts")!.GetValue(Section(mixer, "_devices"))!).Cast<Control>().ToList();
        var faders = ((System.Collections.IEnumerable)typeof(MixerView).GetField("_faderGrids", flags)!.GetValue(mixer)!).Cast<Control>().ToList();
        bool above = bodies.All(b => b.Parent is StackPanel col && col.Children.IndexOf(b) is var i
            && i + 1 < col.Children.Count && faders.Contains(col.Children[i + 1]));
        check(above && bodies.Count == faders.Count, $"{form}: Devices sits between Pan and the fader on every strip ({bodies.Count}/{faders.Count})");
    }

    private static void RegularRows(Action<bool, string> check, MixerView mixer, Nota.Engine.Track inst, Nota.Engine.Track audio)
    {
        var rows = Rows(mixer, inst.Id);
        check(rows.Length == 4, $"instrument strip lists MIDI effect, instrument and 2 audio effects (got {rows.Length})");
        if (rows.Length == 4)
        {
            check(RowIndex(rows[0]) == 0 && RowHasSwitch(rows[0]) && RowName(rows[0]).Length > 0, "first row is the MIDI effect, with a switch");
            check(RowIndex(rows[1]) == -1 && !RowHasSwitch(rows[1]) && RowSwitch(rows[1]) is null,
                "second row is the instrument, name-only without a switch");
            check(RowIndex(rows[2]) == 0 && RowIndex(rows[3]) == 1, "audio effects follow in chain order");
            check(RowBypassed(rows[3]) == true, "the bypassed Compressor row starts bypassed");
            check(RowNameText(rows[3])?.Foreground == Nota.App.NotaPalette.TextDisabled, "a bypassed row's name is dimmed");
        }
        check(Math.Abs(Body(mixer, inst.Id).Height - 84) < 0.5, "regular section body is 84 px (3 rows + slot)");
        var audioRows = Rows(mixer, audio.Id);
        check(audioRows.Length == 2 && RowIndex(audioRows[0]) == 0 && RowIndex(audioRows[1]) == 1,
            "audio track lists its two effects in chain order");
    }

    private static void SwitchSync(Action<bool, string> check, MixerView mixer, Nota.Engine.Track inst, Nota.Engine.Track audio)
    {
        var rows = Rows(mixer, inst.Id);
        if (rows.Length != 4) return;
        var midiSwitch = RowSwitch(rows[0])!;
        Press(midiSwitch);
        check(inst.Devices.IsMidiEffectBypassed(0), "flipping the MIDI switch bypasses the effect in the engine");
        check(RowBypassed(rows[0]) == true, "the row repaints bypassed after its flip");
        Press(midiSwitch);
        check(!inst.Devices.IsMidiEffectBypassed(0), "flipping again un-bypasses");
        var audioSwitch = RowSwitch(Rows(mixer, audio.Id)[0])!;
        Press(audioSwitch);
        check(audio.Devices.IsAudioEffectBypassed(0), "flipping an audio-effect switch bypasses it in the engine");
        check(RowSwitch(Rows(mixer, audio.Id)[0])!.IsOn == false, "the flipped switch paints off");
    }

    private static void FollowFromElsewhere(Action<bool, string> check, Nota.Engine.Engine engine, MixerView mixer, Nota.Engine.Track inst, Nota.Engine.Track audio, Action pump)
    {
        var rows = Rows(mixer, inst.Id);
        if (rows.Length != 4) return;
        audio.Devices.SetAudioEffectBypassed(1, true);   // the device-chain / MCP path
        mixer.UpdateMeters();
        pump();
        var audioRows = Rows(mixer, audio.Id);
        check(RowBypassed(audioRows[1]) == true, "a bypass set through the engine reaches the Mixer row on the next tick");
        audio.Devices.SetAudioEffectBypassed(1, false);
        mixer.UpdateMeters();
        check(RowBypassed(audioRows[1]) == false, "un-bypassing through the engine clears the row");
        audio.Devices.MoveAudioEffect(0, 1);
        mixer.UpdateMeters();
        check(RowName(Rows(mixer, audio.Id)[1]) == RowName(audioRows[0]), "reordering the chain reorders the rows on the next tick");
        audio.Devices.MoveAudioEffect(1, 0);
        mixer.UpdateMeters();
        audio.Devices.AddAudioEffectIndex(AudioRack);
        mixer.UpdateMeters();
        check(Rows(mixer, audio.Id).Length == 3, "a rack is a single row");
        audio.Devices.RemoveAudioEffect(2);
        mixer.UpdateMeters();
        int gone = Rows(mixer, audio.Id).Length;
        engine.History.Undo();
        mixer.UpdateMeters();
        int undone = Rows(mixer, audio.Id).Length;
        engine.History.Redo();
        mixer.UpdateMeters();
        check(gone == 2 && undone == 3 && Rows(mixer, audio.Id).Length == 2, $"undo and redo of a removed device bring its row back and take it away ({gone}/{undone})");
        inst.Devices.SetAudioEffectBypassed(0, true);
        mixer.UpdateMeters();
        check(RowBypassed(rows[2]) == true, "the instrument track's audio row follows an engine-side bypass too");
        inst.Devices.SetAudioEffectBypassed(0, false);
        mixer.UpdateMeters();
    }

    private static void ScrollAndRemoval(Action<bool, string> check, MixerView mixer, Nota.Engine.Track inst, Nota.Engine.Track audio, Action pump)
    {
        audio.Devices.AddAudioEffectIndex(Eq8);
        audio.Devices.AddAudioEffectIndex(Compressor);
        audio.Devices.AddAudioEffectIndex(Reverb);
        mixer.Refresh();
        pump();
        var rows = Rows(mixer, audio.Id);
        check(rows.Length == 5, $"five effects produce five rows (got {rows.Length})");
        check(Math.Abs(Body(mixer, audio.Id).Height - 84) < 0.5, "the section stays 84 px with five rows (it scrolls inside)");
        var body = Body(mixer, audio.Id);
        if (body is Border bb && bb.Child is DockPanel dock && dock.Children[0] is ScrollViewer scroll)
        {
            scroll.Offset = new Avalonia.Point(0, 1000);
            pump();
            check(scroll.Extent.Height > scroll.Viewport.Height, "the row list is scrollable inside the strip");
            check(Math.Abs(scroll.Offset.Y - (scroll.Extent.Height - scroll.Viewport.Height)) < 1, "the last row can be scrolled to");
            check(dock.Children[1] is Border slot && slot.IsVisible, "the Add device slot stays pinned while scrolling");
        }
        else check(false, "the section has a ScrollViewer above the slot");
        audio.Devices.RemoveAudioEffect(0);
        mixer.UpdateMeters();
        pump();
        check(Rows(mixer, audio.Id).Length == 4, "removing a device drops its row on the next tick");
    }

    private static void HideAndFit(Action<bool, string> check, MixerView mixer, Nota.Engine.Track inst, Nota.Engine.Track audio, Action pump)
    {
        // The footer toggle hides every section; FitHeight hides Devices first when short.
        // Exercised through the private state the toggle drives (the chip itself is a
        // private control; see MixerView.Footer).
        var type = typeof(MixerView);
        object devices = Section(mixer, "_devices"), io = Section(mixer, "_io"), sends = Section(mixer, "_sends");
        var fit = type.GetMethod("FitHeight", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Set(devices, "On", false);
        fit.Invoke(mixer, null);
        pump();
        check(!Body(mixer, inst.Id).IsVisible, "Devices toggle off hides the section on every strip");
        Set(devices, "On", true);
        fit.Invoke(mixer, null);
        pump();
        check(Body(mixer, inst.Id).IsVisible, "Devices toggle on shows the section again");
        // Give the real layout less and less height: Devices goes first, then I/O, then sends,
        // and the fader keeps its comfort height until all three are gone.
        double Read(string name) => (double)type.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(mixer)!;
        double natural = mixer.NaturalContentHeight;
        string order = "";
        bool comfortable = true, d0 = true, i0 = true, s0 = true;
        for (double h = natural + 20; h > natural - 320; h -= 4)
        {
            mixer.Height = h;
            pump();
            if (d0 && !Shown(devices)) { d0 = false; order += "D"; }
            if (i0 && !Shown(io)) { i0 = false; order += "I"; }
            if (s0 && !Shown(sends)) { s0 = false; order += "S"; }
            if (s0 && Read("_faderH") < 120) comfortable = false;
        }
        check(order == "DIS", $"a shorter Mixer hides Devices, then I/O, then sends (got {order})");
        check(comfortable, "the fader keeps its comfort height while a section can still give way");
        Set(devices, "Pinned", true);
        fit.Invoke(mixer, null);
        check(Body(mixer, inst.Id).IsVisible, "a pinned Devices section shows in a Mixer too short for it");
        Set(devices, "Pinned", false);
        mixer.Height = double.NaN;
        pump();
        check(Body(mixer, inst.Id).IsVisible, "Devices comes back with the height");
    }

    private static void Compact(Action<bool, string> check, Nota.Engine.Engine engine, MixerView mixer, Nota.Engine.Track inst, Nota.Engine.Track audio, Action pump)
    {
        mixer.Compact = true;
        pump();
        check(Math.Abs(Body(mixer, inst.Id).Height - 14) < 0.5, "compact section is a 14 px row");
        AboveTheFader(check, mixer, "compact");
        check(Rows(mixer, inst.Id).Length == 0, "compact form keeps no row list (one first-audio-effect row only)");
        var first = SectionOf(mixer, inst.Id).GetType().GetField("FirstAudio")!.GetValue(SectionOf(mixer, inst.Id));
        check(first is not null && RowIndex(first) == 0 && RowHasSwitch(first),
            "compact shows the first audio effect (not the MIDI effect or the instrument)");
        check(Body(mixer, inst.Id) is Border { Child: Border { Background: not null } }, "the blank edge of a compact row takes the pointer");
        if (first is not null) Press(RowSwitch(first)!);
        check(inst.Devices.IsAudioEffectBypassed(0), "flipping the compact row bypasses the first audio effect");
        inst.Devices.SetAudioEffectBypassed(0, false);
        var empty = engine.Tracks.AddAudio();
        mixer.Refresh();
        pump();
        var slot = Body(mixer, empty.Id).GetVisualDescendants().OfType<Border>().FirstOrDefault(b => ToolTip.GetTip(b) is not null)
            ?? Body(mixer, empty.Id) as Border;
        var picked = new List<DeviceAddress>();
        mixer.DevicePicked += picked.Add;
        if (slot is not null) Press(slot);
        mixer.DevicePicked -= picked.Add;
        check(picked.Count == 1 && picked[0].Index == -2 && picked[0].TrackId == empty.Id, $"the compact Add device slot is clickable on an empty strip ({picked.Count})");
        engine.Tracks.Remove(empty);
        mixer.Refresh();
        mixer.Compact = false;
        pump();
    }

    private static void DoubleClickOpens(Action<bool, string> check, MixerView mixer, Nota.Engine.Track inst, Nota.Engine.Track audio, Action pump)
    {
        var rows = Rows(mixer, audio.Id);
        if (rows.Length == 0) return;
        var body = Body(mixer, audio.Id);
        if (body is not Border bb || bb.Child is not DockPanel dock || dock.Children[0] is not ScrollViewer scroll || scroll.Content is not StackPanel panel || panel.Children.Count == 0)
        {
            check(false, "could not find the first device row control");
            return;
        }
        var rowControl = panel.Children[0] as Control;
        var picked = new List<DeviceAddress>();
        mixer.DevicePicked += picked.Add;
        Press(rowControl!, clickCount: 1);
        check(picked.Count == 0, "a single press on a device row does not open anything");
        Press(rowControl!, clickCount: 2);
        check(picked.Count == 1 && picked[0].TrackId == audio.Id && picked[0].Section == FocusSection.Audio && picked[0].Index == RowIndex(rows[0]),
            "a double-click on a row raises DevicePicked with its address");
        // Without a background only the text and the switch would take the pointer.
        check(rowControl is Border { Background: not null }, "the blank edge of a row takes the pointer");
        // A click on a row that is out of date, before the next tick, goes by the device and not by its old place.
        picked.Clear();
        int last = audio.Devices.AudioEffectCount - 1;
        bool[] States() => Enumerable.Range(0, audio.Devices.AudioEffectCount).Select(audio.Devices.IsAudioEffectBypassed).ToArray();
        bool was = audio.Devices.IsAudioEffectBypassed(0);
        audio.Devices.MoveAudioEffect(0, last);
        Press(RowSwitch(rows[0])!);
        Press(rowControl!, clickCount: 2);
        check(audio.Devices.IsAudioEffectBypassed(last) != was && picked.Count == 1 && picked[0].Index == last,
            "a row of a moved device switches and opens that device");
        audio.Devices.RemoveAudioEffect(last);
        var before = States();
        Press(RowSwitch(rows[0])!);
        Press(rowControl!, clickCount: 2);
        check(States().SequenceEqual(before) && picked.Count == 1, "a row of a removed device does nothing");
        mixer.UpdateMeters();
        pump();
        mixer.DevicePicked -= picked.Add;
        // The slot opens the panel (Index -2 sentinel) on a single click.
        if (dock.Children[1] is Border slot)
        {
            picked.Clear();
            mixer.DevicePicked += picked.Add;
            Press(slot);
            check(picked.Count == 1 && picked[0].Index == -2 && picked[0].TrackId == audio.Id,
                "clicking the Add device slot raises the add sentinel");
            mixer.DevicePicked -= picked.Add;
        }
    }
}
