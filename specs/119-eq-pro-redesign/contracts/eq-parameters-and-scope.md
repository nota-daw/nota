<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Contracts: Parameters & Telemetry Scope Layout (#1151)

## 1. `Nota EQ-8` (`builtinKind() == 0`)

### Parameters (`kNumParams = 75`)
- `0..39`: Bands 1..8 (`On` 0..1, `Type` 0..9, `Freq` 20..20000 Hz, `Gain` -30..+30 dB, `Q` 0.025..40)
- `40..47`: `1..8 Slope` (`0..8`, legacy `0=12, 1=24, 2=48`)
- `48..55`: `1..8 Channel` (`0..4`: Stereo, Mid, Side, Left, Right)
- `56`: `Scale` (`0..200 %`, def 100)
- `57`: `Output` (`-24..+24 dB`, def 0; legacy `±12` compatible)
- `58`: `Auto Gain` (`0..1`, def 0)
- `59`: `Analyzer` (`0=Pre, 1=Post, 2=Off`, def 1)
- `60`: `Analyzer Range` (`0=60, 1=90, 2=120`, def 1)
- `61`: `Analyzer Peak` (`0..1`, def 0)
- `62`: `Labels` (`0..1`, def 1)
- `63`: `View` (`0=L, 1=S, 2=XL`, def 0)
- `64`: `Phase Mode` (`0=Zero, 1=Natural, 2=Linear`, def 0, latency config)
- `65`: `Linear Quality` (`0=Low, 1=Med, 2=High, 3=Max`, def 1, latency config)
- `66`: `Graph Range` (`0=±3, 1=±6, 2=±12, 3=±18, 4=±30 dB`, def 3, display-only)
- `67`: `Analyzer Tilt` (`0=0, 1=1.5, 2=3.0, 3=4.5, 4=6.0 dB/oct`, def 3 = 4.5 dB/oct, display-only)
- `68`: `Analyzer Speed` (`0=Slow, 1=Med, 2=Fast`, def 1, display-only)
- `69`: `Analyzer Freeze` (`0..1`, def 0, display-only)
- `70`: `Collision` (`0..1`, def 1, display-only)
- `71`: `Piano Ruler` (`0..1`, def 0, display-only)
- `72`: `Solo Band` (`0=Off, 1..8=Band N`, def 0, snapshot-excluded)
- `73`: `Adaptive Q` (`0..1`, def 0)
- `74`: `Character` (`0=Clean, 1=Warm`, def 0)

### Telemetry (`Eq::scopeRead`)
- `0..15` (`kTele = 16`): `S_InPeak`, `S_OutPeak`, `S_AutoGain`, `S_SampleRate`, `S_Cpu`, `S_Analysed`, `S_Latency`, `S_Bands` (256), `S_ScValid` (slot 8), `S_KeyLive` (slot 9).
- `16..271` (`kPreAt`): 256-pt Pre spectrum (dBFS).
- `272..527` (`kPostAt`): 256-pt Post spectrum (dBFS).
- `528..783` (`kPeakAt`): 256-pt Peak hold (dBFS).
- `784..1039` (`kScAt`, appended): 256-pt External Sidechain spectrum (dBFS) when sidechain routed & live (`kScope = 1040`, existing callers requesting `784` continue to receive the exact legacy prefix!).

---

## 2. `Nota Dynamic EQ-8` (`builtinKind() == 13`)

### Parameters (`kNumParams = 136`)
- `0..79`: Bands 1..8 (`On` 0..1, `Type` 0..9, `Freq` 20..20000 Hz, `Gain` -30..+30 dB, `Q` 0.025..40, `Mode` 0..2, `Thr` -60..+6 dB, `Rng` -30..+30 dB, `Atk` 0.1..300 ms, `Rel` 5..2000 ms)
- `80`: `Output` (`-18..+18 dB`, def 0)
- `81`: `Sidechain` (`0..1` legacy all-ext, def 0)
- `82`: `Solo` (`0..8`, def 0, snapshot-excluded)
- `83`: `Dynamics` (`0..1`, def 1)
- `84..91`: `1..8 Key` (`0..1`, def 0)
- `92`: `View` (`0=L, 1=S, 2=XL`, def 0)
- `93..100`: `1..8 Slope` (`0..8`, def 0 = 12 dB/oct)
- `101..108`: `1..8 Channel` (`0..4`, def 0 = Stereo)
- `109..116`: `1..8 Auto Thresh` (`0..1`, def 0 for legacy compat via `paramsRestored`, 1 opt-in)
- `117..124`: `1..8 Knee` (`0..18 dB`, def 6.0)
- `125`: `Analyzer` (`0=Pre, 1=Post, 2=Off`, def 1)
- `126`: `Analyzer Range` (`0=60, 1=90, 2=120`, def 1)
- `127`: `Analyzer Peak` (`0..1`, def 0)
- `128`: `Analyzer Tilt` (`0..4`, def 3 = 4.5 dB/oct)
- `129`: `Analyzer Freeze` (`0..1`, def 0)
- `130`: `Collision` (`0..1`, def 1)
- `131`: `Graph Range` (`0..4`, def 3 = ±18 dB)
- `132`: `Piano Ruler` (`0..1`, def 0)
- `133`: `Labels` (`0..1`, def 1)
- `134`: `Phase Mode` (`0=Zero Latency, 1=Natural Phase`, def 0)
- `135`: `Lookahead` (`0..1`, def 0, latency config = 3 ms when active)

### Telemetry (`DynamicEq::scopeRead`)
- `0..31` (`kTele = 32`): `S_Gain[8]`, `S_Level[8]`, `S_SampleRate(16)`, `S_Cpu(17)`, `S_Analysed(18)`, `S_InPeak(19)`, `S_OutPeak(20)`, `S_KeyLive(21)`, `S_Bands(22 = 256 for extended read, 96 for legacy?)`, `S_Latency(23)`, `S_ScValid(24)`.
- **Compatibility note**: Legacy callers requesting `32 + 96 = 128` floats (e.g., `Program.cs:5853` / `ReadDynamicEq`) receive `96`-bin Post spectrum at `32..127` when `maxSamples == 128`, OR `256`-bin `Pre/Post/Peak/Sc` when requesting `kExtendedScope = 32 + 4 * 256 = 1056`! That guarantees zero breakage for legacy `128`-sample readers while giving the upgraded UI full 256-pt `Pre / Post / Peak / Sidechain` resolution!
