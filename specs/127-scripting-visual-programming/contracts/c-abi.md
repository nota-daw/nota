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

## Device patches (steps 4–7)

```c
typedef struct NotaPatchProgram NotaPatchProgram;   /* opaque, owned by the caller until set */

typedef struct NotaPatchError {
    char block[64];  char wire[64];  int32_t line;  int32_t col;  char message[256];
} NotaPatchError;

/* Parse, check and compile a patch document (contracts/patch-format.md). Allocates.
 * Returns NULL and fills up to max_errors errors on failure. */
NOTA_API NotaPatchProgram* nota_engine_patch_compile(NotaEngine* engine, const char* json_utf8,
    NotaPatchError* errors, int32_t max_errors, int32_t* n_errors);
NOTA_API void nota_engine_patch_free(NotaPatchProgram* program);   /* only if never set */

/* Hand a compiled program to a Patch device (device_index -1 = the instrument). The engine
 * takes ownership; the swap happens on the audio thread through the command queue with a
 * 10 ms crossfade (audio) or note-offs (MIDI); the old program is retired off-thread. */
NOTA_API NotaResult nota_engine_patch_set(NotaEngine* engine, int32_t track_id,
    int32_t chain /* 0 audio, 1 MIDI, 2 instrument */, int32_t device_index, NotaPatchProgram* program);

/* The block catalogue for a kind as UTF-8 JSON (ports, params, descriptions), copied into
 * out (NUL-terminated when it fits). Returns the length needed without the NUL; call with
 * out NULL to size the buffer. */
NOTA_API int32_t nota_engine_patch_blocks_json(NotaEngine* engine, int32_t kind, char* out, int32_t capacity);

/* Fault state: 0 running, 1 non-finite, 2 dropout, 3 untrusted (bypassed by the host),
 * 4 missing block. *at_beat: where it happened. Lock-free read. */
NOTA_API int32_t nota_engine_patch_fault(const NotaEngine* engine, int32_t track_id, int32_t chain,
    int32_t device_index, double* at_beat, float* overrun_ms);
NOTA_API void nota_engine_patch_clear_fault(NotaEngine* engine, int32_t track_id, int32_t chain, int32_t device_index);
NOTA_API void nota_engine_patch_set_trusted(NotaEngine* engine, int32_t track_id, int32_t chain,
    int32_t device_index, int32_t trusted);

/* Read the latest frames of a scope or meter tap (an SPSC ring filled by the audio thread).
 * Returns the count copied. Lock-free. */
NOTA_API int32_t nota_engine_patch_tap_read(const NotaEngine* engine, int32_t track_id, int32_t chain,
    int32_t device_index, const char* tap_id, float* out, int32_t max_n);
```

## Device kinds

Three new built-in kinds (ids appended in `DeviceIds.h` and the C# kind enums; the
`nota-instrument` checklist applies): `AudioEffectKind::Patch`, `MidiEffectKind::Patch` and
`InstrumentKind::Patch`. A newly added Patch device holds an empty pass-through program until
the first `patch_set`. `getState()` / `setState()` carry the patch JSON and the parameter
values ([research R13](../research.md#r13)).

Every new function is covered by `tests/Nota.SmokeTest` (constitution quality gates).
