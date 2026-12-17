# Contract: the device program

What `Nota.Scripting/Dsp` emits and `modules/customdevice` verifies and runs
([research R13](../research.md#r13), [R22](../research.md#r22)). Little-endian, no
pointers, position-independent. The managed emitter and the native verifier are tested
against the same golden files in `tests/Nota.SmokeTest/Fixtures/custom/`.

## Layout

```text
Header      magic "NCDP", formatVersion u16 (1), kind u8 (0 audio, 1 midi, 2 instrument),
            flags u8, voices u8, latency u32, section count u16
Sections    each: tag u32, length u32, payload
  PARM      parameter slots: id, slot, min, max, default, curve, smoothing
  CNST      f64 constants pool
  STAT      device state size (f64 slots), voice state size, initial values
  BUFF      buffers and tables: id, seconds or length, channels, init entry (tables)
            (as built in step 6: an instrument's sample slots are not BUFF entries — they
            are the device's, 0–7, read by the voice intrinsics `samplePlay`, `samplePlay2`,
            `sampleRead`, `sampleLength`, `sampleRate` with the slot as first argument)
  INTR      intrinsic call sites: intrinsic id (from the catalogue), state offset, state size
  ENTR      entry points: role (init, block, process, onNote, onNoteOff, onCC, onTick,
            voiceOn, voiceOff, voiceProcess), code offset, register count, static cost
  CODE      instructions (below)
  LINE      code offset → source line, column (scripts) or block id (patches)
  META      source fingerprint (SHA-256), compiler version
```

## Instructions

Fixed 8-byte instructions: `op u8, a u8, b u8, c u8, imm u32`. Registers hold `f64`
(booleans as 0/1). Families:

- move and load: `mov`, `ldc` (constant), `ldp` (parameter), `ldps` (smoothed parameter),
  `lds`/`sts` (device state), `ldv`/`stv` (voice state), `ldin` (input channel),
  `stout` (output channel), `ldev`/`stev` (event-record field)
- arithmetic and compare: `add sub mul div mod neg abs min max`, `fma`, `lt le eq ne`,
  `sel` (compare-select), `and or not`
- math: `sin cos tan tanh exp log pow sqrt floor ceil round`, `clamp wrap fold`
- control: `jmpf` (forward jump), `jz` (forward jump if zero), `loop n, body` (bounded,
  n ≤ 256 at verify time), `ret`
- calls: `call site` (an INTR entry: reads its arguments from consecutive registers, writes
  its outputs to consecutive registers, keeps state at its offset)
- buffers: `bread` (interpolated), `bwrite`, `tat`, `tset`
- events: `send` (an event record from registers, at a sample position)

## Verifier (engine, before any allocation is shared)

Refuses the program with a `NotaCustomError` when: the magic or version is unknown; a
section is missing or overruns; an opcode is unknown; a register, constant, state, buffer,
parameter or event-field index is out of range; a jump goes backward or out of the entry;
a `loop` count is over 256 or nests beyond 4; an intrinsic id is not in the registry or its
arity or state size differs; an entry point does not fit the kind; the static cost of an
entry is over 4,096 (per sample: `process`, `voiceProcess`) or 65,536 (per event or block);
total state and buffers exceed 1 MiB per instance.
