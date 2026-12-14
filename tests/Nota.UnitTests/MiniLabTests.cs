// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application.Controllers;
using Nota.Application.Controllers.Mcu;
using Nota.Engine;
using Xunit;

namespace Nota.UnitTests;

public sealed class MiniLabTests
{
    private static readonly ControllerProfile[] Profiles = Directory.GetFiles(
        Path.Combine(AppContext.BaseDirectory, "Profiles"), "*.json").Select(file =>
    {
        var (profile, warnings) = ProfileLoader.Load(File.ReadAllText(file), Path.GetFileName(file), ProfileOrigin.Shipped);
        Assert.Empty(warnings);
        return Assert.IsType<ControllerProfile>(profile);
    }).ToArray();

    [Fact]
    public void PairedMainRequiresOneKeyboardOrTheSameAlsaClient()
    {
        MidiPort a = new("a", "MiniLab3 MIDI 0", 0, "", false);
        MidiPort b = new("b", "MiniLab3 MCU/HUI 2", 2, "", false);
        MidiPort c = new("c", "MiniLab3 MIDI 4", 4, "", false);
        MidiPort d = new("d", "MiniLab3 MCU/HUI 6", 6, "", false);
        Assert.Equal("a", MiniLabPorts.PairedMain(b.Name, [a, b]));
        Assert.Null(MiniLabPorts.PairedMain(d.Name, [a, b, d]));
        Assert.Null(MiniLabPorts.PairedMain(b.Name, [a, b, c, d]));
        Assert.Null(MiniLabPorts.PairedMain(b.Name, [a, b, c]));

        a = a with { Name = "Minilab3:Minilab3 MIDI 1 24:0" };
        b = b with { Name = "Minilab3:Minilab3 MCU/HUI 24:2" };
        c = c with { Name = "Minilab3:Minilab3 MIDI 1 28:0" };
        d = d with { Name = "Minilab3:Minilab3 MCU/HUI 28:2" };
        Assert.Equal("a", MiniLabPorts.PairedMain(b.Name, [a, b, c, d]));
        Assert.Equal("c", MiniLabPorts.PairedMain(d.Name, [a, b, c, d]));
        Assert.Null(MiniLabPorts.PairedMain(d.Name, [a, d]));
    }

    [Theory]
    [InlineData("MiniLab3 MIDI 0", 28)]
    [InlineData("MiniLab 3", 29)]
    [InlineData("Minilab3:Minilab3 MIDI 1 24:0", 28)]
    public void RelearnedWheelKeepsSingleStepsAfterSaving(string port, int number)
    {
        (int, int, int, int)[] turns = [(0xB0, 0, number, 65), (0xB0, 0, number, 62)];
        var wheel = Assert.IsType<ClassifiedControl>(ControlClassifier.Classify(turns, port));
        Assert.False(wheel.Ambiguous);
        Assert.Equal(EncoderMode.RelativeOffsetDirection, wheel.Encoder);
        Assert.NotEqual(wheel.Encoder, ControlClassifier.Classify(turns, "Other")?.Encoder);
        Assert.False(MiniLabPorts.IsWheel(port, 1, number));
        Assert.False(MiniLabPorts.IsWheel(port, 0, 30));
        string json = ProfileWriter.Write(port, null, [new(ControlRoleKind.Jog, 0, wheel)]);
        var (profile, warnings) = ProfileLoader.Load(json, "wheel.json", ProfileOrigin.User);
        Assert.Empty(warnings);
        Assert.NotNull(profile);
        var saved = Assert.Single(profile.Controls);
        var decoder = new ControlDecoder();
        foreach (var (data, step) in new[] { (65, 1), (62, -1) })
        {
            var value = decoder.Decode(saved, 0, 0xB0, 0, number, data);
            Assert.NotNull(value);
            var action = Assert.Single(new RoleRouter().Route(saved, value.Value, new ControllerState(), [1, 2]));
            Assert.Equal(step, action.Index);
        }
    }

    [Fact]
    public void MirroredBendsYieldToMainFadersButStandaloneMcuStillWorks()
    {
        var codec = new McuCodec();
        var mcu = ProfileMatcher.Match(Profiles, "MIDIIN3 (Minilab3) 2", null);
        Assert.NotNull(mcu);
        for (int strip = 0; strip < 4; strip++)
        {
            var bend = Assert.IsType<SurfaceInput>(codec.Decode(0xE0, strip, 0, 38));
            Assert.True(MiniLabPorts.IsMirroredFader(mcu.Id, bend, true));
            Assert.False(MiniLabPorts.IsMirroredFader(mcu.Id, bend, false));
            Assert.False(MiniLabPorts.IsMirroredFader("generic.mackie-control", bend, true));
        }
        foreach (int note in new[] { 93, 94, 95 })
        {
            var press = Assert.IsType<SurfaceInput>(codec.Decode(0x90, 0, note, 127));
            var release = Assert.IsType<SurfaceInput>(codec.Decode(0x90, 0, note, 0));
            Assert.True(press.Pressed);
            Assert.False(release.Pressed);
            Assert.False(MiniLabPorts.IsMirroredFader(mcu.Id, press, true));
        }
    }

    [Fact]
    public void NamedDriverKeepsColorsOnMainAndMackieOnThirdPort()
    {
        MidiPort main = new("in", "Minilab3 MIDI 0", 0, "", false);
        MidiPort mcu = new("control", "Minilab3 MCU/HUI 2", 2, "", false);
        ConnectedDevice[] outputs = [new("alv", "Minilab3 ALV 4"), new("rgb", "Minilab3 MIDI 1"),
            new("din", "Minilab3 DIN THRU 2"), new("surface", "Minilab3 MCU/HUI 3")];
        Assert.Equal("rgb", MiniLabPorts.PairedOutput(main.Name, [main, mcu], outputs));
        Assert.Equal("surface", MiniLabPorts.PairedOutput(mcu.Name, [main, mcu], outputs));
        Assert.Empty(MiniLabPorts.PairedOutput(main.Name, [main, main], outputs));
        Assert.Empty(MiniLabPorts.PairedOutput(main.Name, [main], [.. outputs, outputs[1]]));
        Assert.Empty(MiniLabPorts.PairedOutput(main.Name, [main], [outputs[0], outputs[2], outputs[3]]));
    }

    [Fact]
    public void DisplayConnectsCoalescesMovementAndRestoresFocus()
    {
        var display = new MiniLabDisplay();
        var sent = new List<string>();
        bool Send(byte[] message) { sent.Add(Convert.ToHexString(message)); return true; }
        display.Focus("Nota", "Track 1");
        display.Update(0, Send);
        Assert.Equal("F000206B7F420202406A21F7", Assert.Single(sent));
        display.Update(100, Send);
        Assert.Equal("F000206B7F42040260014E6F74610002547261636B2031F7", sent[1]);
        display.ShowValue("Filter", "", 0.25, 110);
        display.Update(110, Send);
        display.ShowValue("Filter", "", 0.75, 120);
        display.Update(150, Send);
        Assert.Equal("F000206B7F420402600146696C7465720002373525F7", sent[2]);
        display.Update(1619, Send);
        Assert.Equal(3, sent.Count);
        display.Update(1620, Send);
        Assert.Equal(sent[1], sent[3]);
        display.ShowValue("Track 1", "Volume", 0.5, 1700);
        display.Update(1700, Send);
        Assert.EndsWith("02566F6C756D6520353025F7", sent[4]);
        display.Focus("Bass", "Volt");
        display.Update(1750, Send);
        Assert.EndsWith("01426173730002566F6C74F7", sent[5]);
        display.Release(Send);
        Assert.Equal("F000206B7F420202406A20F7", sent[6]);
    }

    [Fact]
    public void DisplayRetriesFailuresAndBoundsUserText()
    {
        var display = new MiniLabDisplay();
        display.Focus("a\0\n\u007Fé0123456789abcdef", "b\u00F7");
        var sent = new List<byte[]>();
        bool Send(byte[] message) { sent.Add(message); return true; }
        display.Update(0, _ => false);
        display.Update(999, Send);
        Assert.Empty(sent);
        display.Update(1000, Send);
        display.Update(1100, _ => false);
        display.Update(1150, Send);
        Assert.Equal(2, sent.Count);
        Assert.Equal(16, Array.IndexOf(sent[1], (byte)0, 10) - 10);
        Assert.All(sent[1][10..26], b => Assert.InRange((int)b, 32, 126));
        Assert.EndsWith("0002623FF7", Convert.ToHexString(sent[1]));
    }

    [Fact]
    public void TemporaryPadColorsFollowTransportAndRecoverAfterFailure()
    {
        var lights = new MiniLabLights();
        var sent = new List<string>();
        bool Send(byte[] bytes) { sent.Add(Convert.ToHexString(bytes)); return true; }
        lights.Update(false, false, false, 0, Send);
        Assert.Equal(new[] { "F000206B7F4202021607030303F7", "F000206B7F42020216087F7F7FF7",
            "F000206B7F4202021609030303F7", "F000206B7F420202160A030303F7" }, sent);
        sent.Clear();
        lights.Update(false, false, false, 50, Send);
        Assert.Empty(sent);
        lights.Update(true, true, true, 100, Send);
        Assert.Equal(new[] { "F000206B7F42020216077F3000F7", "F000206B7F4202021608030303F7",
            "F000206B7F4202021609007F00F7", "F000206B7F420202160A7F0000F7" }, sent);
        sent.Clear();
        lights.Update(true, false, true, 200, _ => false);
        lights.Update(true, false, true, 225, Send);
        Assert.Equal("F000206B7F420202160A030303F7", Assert.Single(sent));
        sent.Clear();
        lights.Update(true, false, true, 1000, Send);
        Assert.Equal(4, sent.Count);
        sent.Clear();
        lights.Release(Send);
        Assert.Equal(4, sent.Count);
        Assert.All(sent, msg => Assert.EndsWith("191919F7", msg));
        sent.Clear();
        lights.Update(true, false, true, 1050, Send);
        Assert.Equal(4, sent.Count);
    }

    [Fact]
    public void FeedbackRequiresOneUnambiguousControlPair()
    {
        MidiPort input = new("in", "MIDIIN3 (Minilab3) 2", 2, "", false);
        ConnectedDevice output = new("out", "MIDIOUT3 (Minilab3) 3");
        ConnectedDevice din = new("din", "MIDIOUT2 (Minilab3) 2");
        Assert.True(MiniLabPorts.IsInput(input.Name));
        Assert.Equal("out", MiniLabPorts.PairedOutput(input.Name, [input], [din, output]));
        Assert.Empty(MiniLabPorts.PairedOutput(input.Name, [input], [din]));
        Assert.Empty(MiniLabPorts.PairedOutput(input.Name, [input, input], [output]));
        Assert.Empty(MiniLabPorts.PairedOutput(input.Name, [input], [output, output]));
    }

    [Theory]
    [InlineData("Minilab3 MIDI 0", "Minilab3 MCU/HUI 2")]
    [InlineData("Minilab3 0", "MIDIIN3 (Minilab3) 2")]
    [InlineData("Minilab3:Minilab3 MIDI 1 24:0", "Minilab3:Minilab3 MCU/HUI 24:2")]
    [InlineData("Minilab3", "MIDIIN3 (Minilab3)")]
    [InlineData("MiniLab 3 MIDI", "MiniLab 3 MCU/HUI")]
    [InlineData("Minilab3 MIDI", "Minilab3 MCU/HUI")]
    public void SeparatePerformanceAndTransport(string main, string transport)
    {
        var midi = ProfileMatcher.Match(Profiles, main, null);
        var mcu = ProfileMatcher.Match(Profiles, transport, null);
        Assert.NotNull(midi);
        Assert.NotNull(mcu);
        Assert.Equal("arturia.minilab-3", midi.Id);
        Assert.Equal("arturia.minilab-3-mcu", mcu.Id);
        Assert.Equal(ControllerProtocol.Generic, midi.Protocol);
        Assert.Equal(ControllerProtocol.Mcu, mcu.Protocol);
        Assert.True(midi.Pickup && mcu.Pickup);

        int[] numbers = [86, 87, 89, 90, 110, 111, 116, 117, 14, 15, 30, 31];
        Assert.Equal(numbers, midi.Controls.Take(numbers.Length).Select(c => c.Number));
        for (int i = 0; i < numbers.Length; i++)
        {
            var control = midi.Controls[i];
            Assert.Equal(ControlMessage.Cc, control.Message);
            Assert.Equal(0, control.Channel);
            Assert.Equal(i < 8 ? ControlRoleKind.Knob : ControlRoleKind.Fader, control.Role.Kind);
            Assert.Equal(i % 8, control.Role.Index);
        }

        var learned = new HashSet<(bool, int, int)> { (false, 0, 86) };
        var claims = RoleRouter.BuildClaims(midi, 1, learned);
        Assert.Equal(13, claims.Count);
        learned.Add((false, 0, 14));
        var withDisplay = RoleRouter.BuildClaims(midi, 7, learned, retainLearnedCc: true);
        Assert.Equal(14, withDisplay.Count);
        foreach (int cc in new[] { 86, 14 })
            Assert.Single(withDisplay, c => c.Source == 7 && c.Status == 0xB0 && c.Data1 == cc);
        Assert.DoesNotContain(withDisplay, c => c.WholePort || c.Status != 0xB0);
        Assert.All(claims, c => Assert.False(c.WholePort));
        Assert.True(Assert.Single(RoleRouter.BuildClaims(mcu, 3, learned)).WholePort);

        var codec = new McuCodec();
        var play = new[] { codec.Decode(0x90, 0, 94, 127), codec.Decode(0x80, 0, 94, 0) };
        Assert.Single(play, e => e is { Kind: SurfaceInputKind.Play, Pressed: true });
    }

    [Theory]
    [InlineData(28, 65, ControllerActionKind.Jog, 1)]
    [InlineData(28, 62, ControllerActionKind.Jog, -1)]
    [InlineData(29, 65, ControllerActionKind.TrackStep, 1)]
    [InlineData(29, 62, ControllerActionKind.TrackStep, -1)]
    public void OneStepPerWheelMessage(int number, int data, ControllerActionKind kind, int step)
    {
        var profile = ProfileMatcher.Match(Profiles, "Minilab3 0", null);
        Assert.NotNull(profile);
        var control = RoleRouter.Find(profile, 0xB0, 0, number);
        Assert.NotNull(control);
        var value = new ControlDecoder().Decode(control, 0, 0xB0, 0, number, data);
        Assert.NotNull(value);
        var action = Assert.Single(new RoleRouter().Route(control, value.Value, new ControllerState(), [1, 2, 3]));
        Assert.Equal(kind, action.Kind);
        Assert.Equal(step, action.Index);
    }

    [Theory]
    [InlineData("MIDIIN2 (Minilab3)")]
    [InlineData("MIDIIN4 (Minilab3)")]
    [InlineData("MiniLab 3 DIN Thru")]
    [InlineData("MiniLab 3 ALV")]
    [InlineData("MiniLab mkII")]
    [InlineData("MIDIIN3 (Other)")]
    public void LeavesOtherPortsAlone(string name) => Assert.Null(ProfileMatcher.Match(Profiles, name, null));
}
