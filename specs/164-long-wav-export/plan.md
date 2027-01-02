# Implementation plan

[Spec](spec.md) · [Research](research.md) · [Checks](quickstart.md)

## Scope and design

1. Pass the known frame count from AudioExporter to the WAV sink and to its
   intermediate float file. Compare frames to the largest legal RIFF payload
   divided by block alignment. Avoid multiplying untrusted lengths.
2. WavWriter reserves the larger header only for oversized output. Patch sizes
   from completed writes at close. Refuse an unplanned RIFF overrun before
   writing the block. Stream unity-gain float blocks directly on little-endian hosts.
3. Give Transcode the temporary writer's header length. Derive the frame count
   from its payload. Keep only the three history samples needed by the peak
   scanner so its warm-up count cannot wrap on very long recordings.
4. Exercise both layouts in Nota.SmokeTest. Verify exported files independently.

## Constitution check

The change is confined to offline managed I/O. It adds no audio-thread work,
native entry point, dependency, user setting, or project format. Issue #1571
covers the export range. Windows verification uses scripts/build-win.ps1.
