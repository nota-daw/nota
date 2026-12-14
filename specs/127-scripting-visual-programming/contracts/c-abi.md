# Contract: new C ABI functions

Added to `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` (AR-7). Every
function is message-thread only unless it says otherwise, and none blocks the audio thread.

## Undo (step 1, step 2)

```c
/* Close the innermost open undo group and roll back everything since the OUTERMOST open
 * begin: structure from the snapshot taken then, values from the gesture records. Leaves no
 * undo or redo entry. No-op without an open group. (research R4) */
NOTA_API void nota_engine_undo_group_cancel(NotaEngine* engine);

/* While suspended, edits push no undo step: structural edits move the undo baseline instead,
 * value gestures record nothing. Nests; pair every suspend with a resume. (research R5) */
NOTA_API void nota_engine_history_suspend(NotaEngine* engine);
NOTA_API void nota_engine_history_resume(NotaEngine* engine);
```

## Custom devices (steps 4–7)

```c
typedef struct NotaCustomProgram NotaCustomProgram;   /* opaque, owned by the caller until set */

typedef struct NotaCustomError {
    int32_t code;  int32_t code_offset;  char message[256];
} NotaCustomError;

/* The intrinsic catalogue for a kind (0 audio, 1 MIDI, 2 instrument) as UTF-8 JSON: name,
 * inputs, outputs, state size, rate, description. Copied into out (NUL-terminated when it
 * fits); returns the length needed without the NUL; out NULL sizes the buffer. */
NOTA_API int32_t nota_engine_custom_intrinsics_json(NotaEngine* engine, int32_t kind,
    char* out, int32_t capacity);

/* Verify a device program (contracts/device-program.md) and allocate one instance's memory
 * for the current sample rate. Allocates; message thread. NULL + error on refusal. */
NOTA_API NotaCustomProgram* nota_engine_custom_program_load(NotaEngine* engine,
    const uint8_t* bytes, int32_t length, NotaCustomError* error);
NOTA_API void nota_engine_custom_program_free(NotaCustomProgram* program);  /* only if never set */

/* Hand a program to a Custom device (device_index -1 = the instrument). The engine takes
 * ownership in every case. The audio thread swaps it in at its next block with a 10 ms
 * cross-fade (audio, instrument) or note-offs (MIDI); the old program is retired
 * off-thread. Parameter values carry over by parameter id. checkpoint 1 makes it one undo
 * step ("Edit custom device"). (As built in step 4: a mailbox in the device host, not the
 * engine command queue — the swap is still lock-free and allocation-free on the audio side.) */
NOTA_API NotaResult nota_engine_custom_set(NotaEngine* engine, int32_t track_id,
    int32_t chain /* 0 audio (device -1: the instrument), 1 MIDI, 2+ rack chains */, int32_t device_index,
    NotaCustomProgram* program, int32_t checkpoint);

/* Load audio into one of a Custom instrument's sample slots (0–7; instrument: chain 0,
 * device_index -1). Copies off the audio thread; the audio thread takes it at its next
 * block through a mailbox per slot (as built in step 6). frames 0 empties the slot.
 * fingerprint32 (may be NULL) names the audio in the instrument's saved state, as a
 * program's fingerprint names its program. Not an undo step. */
NOTA_API NotaResult nota_engine_custom_buffer_set(NotaEngine* engine, int32_t track_id,
    int32_t chain, int32_t device_index, int32_t buffer_id, const float* interleaved,
    int32_t frames, int32_t channels, double sample_rate, const uint8_t* fingerprint32);

/* A sample slot's fingerprint: which 0 the audio the state names (after undo or a project
 * opening too), 1 the audio loaded now. When they differ, the app loads the one named by 0
 * again (as for programs). 1, or 0 when the device is not a Custom instrument. */
NOTA_API int32_t nota_engine_custom_buffer_fingerprint(const NotaEngine* engine,
    int32_t track_id, int32_t chain, int32_t device_index, int32_t buffer_id, int32_t which,
    uint8_t* out32);

/* A new instrument track holding a Custom instrument, silent until a program is set. */
NOTA_API int32_t nota_engine_add_custom_instrument_track(NotaEngine* engine);

/* Fault state: 0 running, 1 non-finite, 2 dropout, 3 untrusted (bypassed by the host),
 * 4 no program (missing or not compiling source), 5 over-run (FR-038). *at_beat: where it
 * happened; *overrun_ms for 2; *code_offset for 5 (mapped to a line by the LINE section).
 * Lock-free read. */
NOTA_API int32_t nota_engine_custom_fault(const NotaEngine* engine, int32_t track_id, int32_t chain,
    int32_t device_index, double* at_beat, float* overrun_ms, int32_t* code_offset);
NOTA_API void nota_engine_custom_clear_fault(NotaEngine* engine, int32_t track_id, int32_t chain, int32_t device_index);
NOTA_API void nota_engine_custom_set_trusted(NotaEngine* engine, int32_t track_id, int32_t chain,
    int32_t device_index, int32_t trusted);

/* Read the latest frames of a scope or meter tap (an SPSC ring filled by the audio thread).
 * Returns the count copied. Lock-free. */
NOTA_API int32_t nota_engine_custom_tap_read(const NotaEngine* engine, int32_t track_id, int32_t chain,
    int32_t device_index, int32_t tap_id, float* out, int32_t max_n);

/* The share of a block's duration the program takes, smoothed over the last live blocks
 * (real time only; 0 when it does not run; above 1 the audio drops out). -1 when the device
 * is not a Custom device. Lock-free. The editor's CPU chip reads it (T100). */
NOTA_API float nota_engine_custom_load(const NotaEngine* engine, int32_t track_id, int32_t chain,
    int32_t device_index);

/* A program's SHA-256 into out32. which 0: the program the device should run (the last one
 * set, or the one restored state names after undo or a project opening); which 1: the one
 * it runs now. When they differ the app sets the program named by 0 again. 1, or 0. */
NOTA_API int32_t nota_engine_custom_fingerprint(const NotaEngine* engine, int32_t track_id,
    int32_t chain, int32_t device_index, int32_t which, uint8_t* out32);

/* A parameter slot's value in its display unit (Hz, dB, ms…). 1, or 0. */
NOTA_API int32_t nota_engine_custom_param_display(const NotaEngine* engine, int32_t track_id,
    int32_t chain, int32_t device_index, int32_t slot, double* value);

/* The module's self-tests: the failure count, one line per check in out. */
NOTA_API int32_t nota_engine_custom_self_test(char* out, int32_t capacity);
```

`nota_engine_custom_buffer_set` and `nota_engine_custom_buffer_fingerprint` landed with the
instrument kind (step 6). As built, chain 2 is not the instrument: the instrument is chain 0
with device_index -1 (chain 2 and up are rack chains, step 4).

## Device kinds

Three new built-in kinds (ids appended in `DeviceIds.h` and the C# kind enums; the
`nota-instrument` checklist applies): `AudioEffectKind::Custom` (step 4),
`MidiEffectKind::Custom` (step 5) and `InstrumentKind::Custom` (step 6). A newly added
Custom device holds a pass-through (or silent) program until the first `custom_set`.
`getState()` / `setState()` carry the source id, the parameter values and the program
fingerprint; the source lives in the bundle ([research R13](../research.md#r13)).

Every new function is covered by `tests/Nota.SmokeTest` (constitution quality gates).
