<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Quickstart Validation: EQ-8 & Dynamic EQ-8 (#1151)

1. Build native engine + managed app + smoke test:
   ```bash
   ./scripts/build.sh
   ```
2. Run targeted smoke checks:
   ```bash
   dotnet run --project tests/Nota.SmokeTest -- --eq-analyzer
   dotnet run --project tests/Nota.SmokeTest -- --eq-labels
   dotnet run --project tests/Nota.SmokeTest -- --design
   ```
3. Launch the app and inspect both `Nota EQ-8` and `Nota Dynamic EQ-8`:
   ```bash
   dotnet run --project src/managed/Nota.App
   ```
   - Verify `700 × 260` (`L`), `260 × 260` (`S`), `XL` panel, and `Pop-out` window across Studio Dark & Studio Light.
   - Verify all 8 band slots and 10 filter shapes in the bottom dock, `Slope` up to `96 dB/oct` + `Brickwall`, `St / M / S / L / R`, `Band Solo`, `Zero / Natural / Linear Phase` (and PDC alignment), `Auto Threshold`, `Spectrum Grab`, `Piano Ruler`, `Collision`, and `EQ Match`.
