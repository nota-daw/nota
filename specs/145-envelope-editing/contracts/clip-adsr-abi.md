<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Contract: `NotaClipAdsr`

```c
typedef struct NotaClipAdsr {
    double attack_beats;
    double decay_beats;
    double release_beats;
    float sustain;       /* 0..1 linear gain */
    float attack_curve;  /* -1..1, 0 = straight; takes the place of `reserved` */
    float decay_curve;
    float release_curve;
} NotaClipAdsr;          /* 40 bytes */
```

- `nota_clip_get_adsr` and `nota_clip_set_adsr` keep their signatures. `set` clamps curves to
  −1…1, turns NaN into 0 and stores 0 for a stage of zero length.
- Curve sign and steepness match `NotaAutomationPoint.curve`.
- `NativeClipAdsr` in `Nota.Engine/Interop` mirrors the layout. Engine and app ship together, so
  the longer struct needs no version check.
