<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
# MiniLab 3 hardware check

1. In Arturia MIDI Control Center select Mackie for transport. Select DAW on the keyboard with Shift + Pad 3 and use channel 1.
2. In Preferences → MIDI → Controllers check MiniLab 3 on the main input and MiniLab 3 (MCU) on the third input. On Windows look for MIDIIN3 (Minilab3). Leave DIN Thru and ALV alone. If using HUI instead, override the third input manually.
3. Focus a device with eight parameters and provide four tracks. Move each knob and fader through pickup. Check parameter order and track volumes. Edit a mapping and check it after reconnecting.
4. Record keys and pads. Press and release Play, Stop and Record once each. Inspect the clip for stray notes and check that each action fires once. Optionally use Session MIDI Learn to assign a pad to a clip.
5. Check track selection, lights and display against the messages the hardware actually sends and accepts. Record results separately on Windows, macOS and Linux.
6. From a nonzero beat while stopped, turn the main wheel one click each way. The playhead should return to its starting beat. Hold Shift and repeat from a middle track to check adjacent track selection in both directions.
7. Use DAW bank A and release Shift. Check that pad 5 is white while stopped. Click Loop in Nota and check for amber on pad 4. Click Play and check that pad 6 goes green and pad 5 dims. Arm an instrument in an empty project and record to check red on pad 7. Stop and turn Loop off. Only pad 5 should be bright among these four.
8. Press a pad and release it. Its transport color should return within about a second. Disable the main controller profile while connected and check for neutral gray on pads 4–7. Re-enable to restore current colors.
9. Select Nota Volt on the first track. Turn knob 1 across the pickup point. Check that Filter 1 Freq shows the current percentage, then move fader 1 to check Volume. Wait 1.5 seconds for the track and device names to return. Change tracks during a gesture and check that the old value clears.
10. Use MIDI Learn to map a knob to Pan on another track. In Volume mode, check the other track’s pan value while turning, then the selected track after 1.5 seconds. Switch tracks in Volume, Pan and Send modes.
11. Relearn the wheel and Shift + wheel in the mapping editor and setup wizard. Save, reload and check one step in each direction.
12. Connect two MiniLabs. Enable the main profile on one and only MCU on the other. Check all four faders on the second keyboard. When the OS gives no shared device ID and multiple pairs are possible, Nota leaves MCU faders enabled. In that case the first keyboard can send both CC and MCU moves.
