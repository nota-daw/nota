// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// Golden fixture (specs/127 T078): an LFO tremolo with a choice of shape.
export default device({
  kind: "audio",
  name: "Tremolo",
  params: {
    rate: hz(4, 0.1, 20),
    depth: percent(50),
    shape: choice(["Sine", "Triangle"], 0),
  },
  process(l, r) {
    const g = 1 - depth * (0.5 + 0.5 * lfo(rate, shape));
    return [l * g, r * g];
  },
});
