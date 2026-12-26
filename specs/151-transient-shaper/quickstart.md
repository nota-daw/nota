# Quickstart: checking Nota Transient

How to prove the feature works end to end. Commands from the repo root (Windows: the
`build-win.ps1` sibling).

## 1. Build and the gates

```sh
scripts/build.sh                                   # native + managed + smoke test
dotnet run --project tests/Nota.ArchitectureTests -c Release -- --check
```

Expected: green; the smoke test lists the `TransientTests` checks as passed; the architecture
check has rows for the new classes.

## 2. Native DSP checks

```sh
cmake --build src/native/nota.engine/build --target catch2_test_devices_transient
ctest --test-dir src/native/nota.engine/build -R transient
```

Expected (synthetic identical hits at 48 kHz): SC-001 (Attack +50 % raises the peak ≥ 3 dB, tail at
200 ms moves < 0.5 dB; Sustain −50 % the reverse), SC-002 (the same gain within 0.5 dB at two
levels 20 dB apart), SC-003 (neutral settings and Dry/Wet 0 return the input in every Focus
mode), SC-004 (Clip on: no sample above 1.0), SC-005 (latency 0, or 20 ms with Lookahead and
the output delayed by exactly that), SC-010 (Rise 0 unchanged, Rise delays the boost, Lookahead
has it in on the hit), SC-006 (Focus
Low 150 Hz: content above 1 kHz within 0.5 dB), SC-007 (key HP 200 Hz: a 50 Hz burst gives
< 0.5 dB of gain).

## 3. Smoke test alone

```sh
dotnet run --project tests/Nota.SmokeTest -c Release
```

Expected: kind 31 inserts, 13 parameters, values round-trip and clone, every factory preset loads
and renders finite, non-silent audio, the MCP profile read returns every readout.

## 4. Card checks

```sh
dotnet run --project tests/Nota.ModularUiTest -c Release
```

Expected: the card builds at L and S in Studio Dark and Studio Light, both tabs, no clipped row,
no parameter bound twice; the design guard tests pass (SC-009).

## 5. In the app

1. Add an audio track with a drum loop; add Nota Transient from the browser (Dynamics).
2. Play. Attack +60 %: the hits snap, the orange line rises on each onset; Sustain −40 %: the
   tails shorten. Compare at −20 dB track gain before the device: the same picture.
3. Drag up on the graph at an onset (Attack moves), in a tail (Sustain moves); ⌥-click types.
4. Focus Low, Split 150 Hz: the hats stay put. Key tab: drag the high-pass, Listen to the key,
   pick another track as Source.
5. Pick each preset; flip S / L; save, reopen; automate Attack across a bar.
6. Ask the assistant to describe and set the device (`describe_device`, `set_device_params`,
   `get_device_state`).
7. Rise: with Attack +60 %, raise Rise to 10 ms; the click softens into a rounder punch. Turn
   Lookahead on: the punch lands on the hit again, the track stays in time with the others,
   and the Lookahead tooltip says what it does.
