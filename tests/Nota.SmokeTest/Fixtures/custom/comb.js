// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

// Golden fixture (specs/127 T078): a bounded loop and a three-output filter.
export default device({
  kind: "audio",
  name: "Comb",
  params: {
    cutoff: hz(800, 20, 18000),
  },
  process(l, r) {
    let acc = 0;
    for (let i = 0; i < 4; i++) {
      acc = acc + l * (i + 1) * 0.1;
    }
    const [low, band, high] = svf(acc, cutoff, 0.7);
    return [low, high + band * 0];
  },
});
