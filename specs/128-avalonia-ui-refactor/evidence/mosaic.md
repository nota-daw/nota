# 030 · Isolate Mosaic waveform refresh by sample and zone

Base b98b22a08, implementation d0439d3b4. Apple M4 Max, macOS 26.6.2 arm64,
.NET 10.0.100, Release, disposable headless fixtures.

## SC-001 and SC-002 · cases and ownership

MosaicInstrumentCard.Build used to keep its own last sample id, zone and
waveform buffers. The new section reads the current program through callbacks
so replacing a program cannot freeze the previous filename or zone.

1. MosaicTests.SampleAndZoneChangesRefreshOnce observed loads 8, 8, 9, 9, 0
   across initial selection, another zone sharing 8, sample replacement,
   explicit invalidation and deselection. Repeated selection did no extra work.
   Handle readouts still update on edits that keep the same sample.
2. RebuildLoadsTheCurrentSampleOnlyIntoTheNewView left the first callback at
   42 and delivered 42 then 43 to the new selection in isolation.
   MosaicWaveChecks in --device-tabs loaded two temporary WAV files into
   one instrument. After DeviceChainView.Refresh the two waveform controls
   were distinct. Switching zones and ticking live refresh changed the
   current readout to second.wav while the old one retained first.wav.
   The --mosaic smoke suite
   retained file, sample, playback and history integration.

UiState retains tab and zone preferences. MosaicViews keeps map drawing,
hit testing, drag state and curves. MosaicCardSoundFont and Sf2PresetPicker
own import feedback and preset selection. SoundFontInsert, SoundFontImport
and SoundFontLoads manage insert and loading. MainWindow.Mosaic and
MosaicCreateWindow still own creation and folder selection. None should hold
a waveform callback. Build FLOW fell from 349 to 315 and SIZE from 1260 to 1196.

A temporary headless DeviceChainView replay compared the base and the five
changes together. Switching to an audio track removed the old live callback,
refreshers and faders. Reopening installed distinct bindings and retained the
full parameter vector. The check covers host registrations, not GC timing.

## Verification

The local macOS arm64 build and full smoke test passed with NOTA_UNIVERSAL_BINARY=OFF. [CI results](https://github.com/nota-daw/nota/actions/runs/50883627611) cover additional platforms.

Local checks passed for 306 unit tests, --device-tabs, --imports,
--localization and the changed-file architecture check (3 keys, 0 above candidate limits).
The combined 028–032 check on b98b22a08 passed 310 unit tests and the
architecture self-test, with 34 measured keys and none over their limits.
Existing smoke and headless registrations remain in place.

The local arm64 base smoke run exceeded two render overload timing limits under concurrent load. No limits changed. The initial Linux job failed I2 shutdown cleanup in --imports. That check passed locally on the base and all five branches. Import code is unchanged.


No user-visible or file-format change. No new dependencies or native edits.
New sources carry the project headers. Spec Kit convergence review for
030-mosaic at d0439d3b4 found no open acceptance gaps.
