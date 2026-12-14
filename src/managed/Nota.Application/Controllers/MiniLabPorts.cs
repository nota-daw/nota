// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Text.RegularExpressions;
using Nota.Application.Controllers.Mcu;
using Nota.Engine;

namespace Nota.Application.Controllers;

// WinMM labels the two halves differently. RtMidi appends independent input and output
// indices, so matching those indices could send feedback to a different keyboard.
public static class MiniLabPorts
{
    public const string MainProfile = "arturia.minilab-3";

    // The same slider sends both a CC and an MCU bend, in either order. Prefer the
    // editable main-port mapping, including when that control is bound by MIDI Learn.
    public static bool IsMirroredFader(string? profileId, SurfaceInput input, bool mainActive)
        => mainActive && profileId == "arturia.minilab-3-mcu"
           && input is { Kind: SurfaceInputKind.Fader, Strip: >= 0 and < 4 };

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex Main = new(@"^MiniLab ?3( MIDI)?( [0-9]+)?$", Options);
    private static readonly Regex Input = new(@"^(MIDIIN3 \(MiniLab ?3\)|MiniLab ?3 MCU/HUI)( [0-9]+)?$", Options);
    private static readonly Regex Output = new(@"^(MIDIOUT3 \(MiniLab ?3\)|MiniLab ?3 MCU/HUI)( [0-9]+)?$", Options);

    public static bool IsInput(string name) => Main.IsMatch(name) || Input.IsMatch(name);

    public static string PairedOutput(string name, IEnumerable<MidiPort> inputs, IEnumerable<ConnectedDevice> outputs)
    {
        var input = Main.IsMatch(name) ? Main : Input;
        var output = input == Main ? Main : Output;
        if (!input.IsMatch(name) || inputs.Count(p => input.IsMatch(p.Name)) != 1) return "";
        var candidates = outputs.Where(p => output.IsMatch(p.Name)).Take(2).ToArray();
        return candidates.Length == 1 ? candidates[0].Uid : "";
    }
}
