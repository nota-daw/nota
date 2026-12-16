// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The SoundFont instrument's LED picture (specs/134): its Main page draws the envelope the card
// sets (Attack / Decay / Release on the 0–3 s log scale, Sustain as a level) with a playhead;
// the readout is the release time.

namespace Nota.Application.Displays;

public static partial class DeviceDisplays
{
    private static void AddSoundFont(Dictionary<string, PageDisplay[]> d)
    {
        static double Seconds(DisplayContext c, string name) => SoundFontModel.TimeSeconds((float)c.P.N(name, 0.5));
        d["builtin:inst:soundfont"] = new[]
        {
            Page("Main", (c, f) => Widgets.Adsr(f, Seconds(c, "Attack"), Seconds(c, "Decay"), c.P.N("Sustain", 1), Seconds(c, "Release"),
                    Widgets.Hot, Widgets.Fill, c.Playing ? c.Time : -1),
                c => SoundFontModel.FormatTime((float)c.P.N("Release", 0.5))),
        };
    }
}
