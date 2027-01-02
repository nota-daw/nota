# Long WAV exports

[Issue #1571](https://github.com/nota-daw/nota/issues/1571) · Managed app · 2027-01-01

## User scenarios and testing

### US1. Deliver a long recording (P1)

A live engineer exports a 95-minute stereo set at 96 kHz in 32-bit float.
An RF64 reader must see all 547,200,000 frames, including the last one.
The same applies to each stem and to a normalized master.

### US2. Keep short exports compatible (P1)

A musician sends a short WAV to a sampler that expects the existing 44-byte header.
All three bit depths must keep the same layout, sample order and gain. A normalized
file must still start at the first audio frame, even when its temporary file exceeds 4 GiB.

## Requirements

- FR1. Choose RF64 if the complete RIFF size cannot fit in 32 bits. Include the
  header in the decision. Store the actual byte sizes and frame count on close.
- FR2. Keep the existing WAV layout below the boundary. Never wrap an unexpected
  overrun into a short length.
- FR3. Stream in bounded blocks. Preserve the existing conversion, gain and dither.
- FR4. Apply the same rule to masters, stems and the temporary normalization pass.
  Leave native encoders, playback and project data unchanged.

## Success criteria

- The long example has 4,377,600,000 audio bytes and reads as 5,700 seconds.
- A boundary test covers the last fitting frame and first overflowing frame at each
  depth without writing gigabytes in CI. A partial write reports only completed frames.
- Small deterministic exports match the original bytes. A shorter last block has no
  stale samples. Measure the writer separately from instrument and effect rendering.

## Assumptions

The existing export range determines the frame count. No new controls or file
extension are needed. Reading RF64 in third-party software requires reader support.
