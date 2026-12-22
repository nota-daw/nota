// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Mixer Devices section (specs/142, issue #478): rows in signal-flow order, the
// instrument name-only, switches bound to the engine's bypass state, and FollowDevices
// keeping the rows in sync with changes made elsewhere (device chain, undo, removal).

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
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

        RegularRows(check, mixer, inst, audio);
        SwitchSync(check, mixer, inst, audio);
        FollowFromElsewhere(check, mixer, inst, audio, pump);
        ScrollAndRemoval(check, mixer, inst, audio, pump);
        HideAndFit(check, mixer, inst, audio, pump);
        Compact(check, mixer, inst, audio, pump);
        DoubleClickOpens(check, mixer, inst, audio, pump);

        window.Close();
        pump();
    }

    private static object SectionOf(MixerView mixer, int trackId)
    {
        var sections = (System.Collections.IList)typeof(MixerView)
            .GetField("_deviceSections", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(mixer)!;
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

    private static void FollowFromElsewhere(Action<bool, string> check, MixerView mixer, Nota.Engine.Track inst, Nota.Engine.Track audio, Action pump)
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
            check(scroll.Offset.Y > 0 || scroll.Extent.Height > scroll.Viewport.Height, "the row list scrolls inside the strip");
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
        var visible = type.GetField("_devicesVisible", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var fit = type.GetMethod("FitHeight", BindingFlags.NonPublic | BindingFlags.Instance)!;
        visible.SetValue(mixer, false);
        fit.Invoke(mixer, null);
        pump();
        check(!Body(mixer, inst.Id).IsVisible, "Devices toggle off hides the section on every strip");
        visible.SetValue(mixer, true);
        fit.Invoke(mixer, null);
        pump();
        check(Body(mixer, inst.Id).IsVisible, "Devices toggle on shows the section again");
        var auto = type.GetField("_devicesAuto", BindingFlags.NonPublic | BindingFlags.Instance)!;
        auto.SetValue(mixer, true);
        check((bool)type.GetProperty("DevicesShown", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(mixer)! == false,
            "auto-hidden Devices is not shown");
    }

    private static void Compact(Action<bool, string> check, MixerView mixer, Nota.Engine.Track inst, Nota.Engine.Track audio, Action pump)
    {
        mixer.Compact = true;
        pump();
        check(Math.Abs(Body(mixer, inst.Id).Height - 14) < 0.5, "compact section is a 14 px row");
        check(Rows(mixer, inst.Id).Length == 0, "compact form keeps no row list (one first-audio-effect row only)");
        var first = SectionOf(mixer, inst.Id).GetType().GetField("FirstAudio")!.GetValue(SectionOf(mixer, inst.Id));
        check(first is not null && RowIndex(first) == 0 && RowHasSwitch(first),
            "compact shows the first audio effect (not the MIDI effect or the instrument)");
        if (first is not null) Press(RowSwitch(first)!);
        check(inst.Devices.IsAudioEffectBypassed(0), "flipping the compact row bypasses the first audio effect");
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
