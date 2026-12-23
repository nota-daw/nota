<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# Port and control evidence

[Arturia’s MIDI implementation chart and USB port list](https://support.arturia.com/hc/en-us/articles/6189475866396-MiniLab-3-General-Questions) distinguish DAW CCs from the Arturia and User programs. Use only the DAW column to avoid stealing unrelated CCs. Leave the encoder click free for user mapping.

WinMM enumeration on 2026-12-14 returned Minilab3 and MIDIIN2 through MIDIIN4 (Minilab3). The third port corresponds to MCU/HUI in the published order. Enumeration alone cannot verify live messages or display support.

## Windows hardware capture

In DAW mode the main port sent all eight documented knob CCs, channel 1 keys and channel 10 pads. Faders sent CC 14, 15, 30 and 31. The third input mirrored every fader value as pitch bend on channels 1–4 with a zero low byte. The 19, 14, 17 and 18 samples per fader matched in order, including cases where MCU arrived first. Select the main mapping while both profiles are active instead of relying on event order.

Shift with Stop, Play and Record sent CC 106–108 on the main input and notes 93–95 on the third input, each at velocity 127 then zero. Only the MCU notes trigger transport. These observations cover a Windows capture routed through managed code, without a running audio engine.

Replaying the capture through the managed profiles, router, MCU codec and duplicate filter retained all 68 main-port fader actions and suppressed 68 mirrors. Stop, Play and Record each decoded as one press and one release. Windows accepted three Play light on/off pairs on MIDIOUT3. Those MCU messages produced no visible pulses. The RGB test below used a separate protocol.

## Windows application test

The 44.1 kHz native engine opened both MiniLab profiles automatically. The MCU input paired with MIDIOUT3 and ports 2 and 4 stayed plain MIDI. With the first Nota Volt track armed, holding a channel 1 key produced nonzero master output while stopped. Play advanced the playhead and Stop returned it to zero. Fader 1 reached 1.5 and settled near 0.71 while the other three levels stayed at 1.0.

Once Nota Volt had focus, the first knob moved Filter 1 Freq from 55% to 100% and back to approximately 51%. The other seven assignments on the Main page were Filter 1 Reso, Filter 1 Env, Drive, Attack, Decay, Sustain and Release. Only knob 1 was verified against a live instrument parameter.

The hardware Record shortcut started a take at 120 BPM. The resulting 29.04-beat MIDI clip contained 43 notes. Comparing the input log with the clip by pitch and 7-bit velocity gave an exact match including multiplicity. All durations were positive and no transport notes appeared. Playback from beat zero produced master output through the last note. This check did not measure timing accuracy or confirm the physical LEDs.

The large wheel sent CC 28 and Shift with the wheel sent CC 29. Both used 65 and 62 for opposite turns. A temporary profile loaded in the running application moved the stopped playhead. Managed tests verified one jog or track step per message in the corrected build. A later virtual CC 29 test in the running app selected Track 1 and restored the Nota Volt focus. Physical shifted track stepping still needs a separate check.

## RGB confirmation

With Arturia driver 1.7.0.0, the player saw red, green and blue twice on pad 6 with Shift released. This used Minilab3 MIDI, DAW bank A and the temporary addresses in the [community SysEx notes](https://gist.github.com/Janiczek/04a87c2534b9d1435a1d8159c742d260). Standard MCU Play messages produced no visible pulses. Use [Arturia’s pad order](https://www.arturia.com/images/products/minilab-3/cheatsheet-minilab3.pdf). WinMM input and output indices differ even with the named driver.

The Windows app paired Minilab3 MIDI 0 with Minilab3 MIDI 1 and Minilab3 MCU/HUI 2 with Minilab3 MCU/HUI 3. DIN THRU and ALV stayed unassigned. A virtual port alongside the hardware captured the expected amber, green, red and white messages during Loop, Play, Record and Stop. Disabling the virtual profile sent neutral gray on all four pads. The player confirmed all four physical colors on the second run.

## OLED confirmation

The [community display protocol](https://gist.github.com/Janiczek/04a87c2534b9d1435a1d8159c742d260) uses the main MIDI output. The player saw nothing without a DAW handshake. After 02 02 40 6A 21 the player confirmed plain two-line text and changing percentages. The graphical knob format was invisible on this unit. Use plain text for both views and 02 02 40 6A 20 on release.

The player confirmed that changes were clearly visible in the live OLED build. The running app also mirrored its feedback to a virtual MiniLab. The capture showed Filter 1 Freq at 55%, 100% and 55%, matching the final normalized parameter value of 0.55. The fader test showed Audio 2 and changing Volume values, then restored the selected track. Disabling the test profile sent the DAW disconnect command. These tests ran on Windows only.
