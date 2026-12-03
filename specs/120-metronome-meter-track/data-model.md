<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Meter and click data

- Meter marker holds a zero-based bar number and a signature. The first marker is bar zero and later markers occupy distinct bar numbers.
- A derived meter region has a start bar and cumulative quarter-note offset. Its bar length is numerator × 4 ÷ denominator.
- Each region has a click pattern and independent visual accents. Subdivisions are positions within a bar. Each click has one of three states.
- A preset has a name, pattern and selected sounds. Project snapshots retain the settings assigned to regions.
