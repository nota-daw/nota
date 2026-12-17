// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

// Golden fixture (specs/127 T078): a feedback delay with device state and a buffer.
let fb = 0;
const line = buffer(1.0, 2);

export default device({
  kind: "audio",
  name: "Echo",
  params: {
    time: ms(250, 10, 900),
    feedback: percent(40),
  },
  process(l, r) {
    const d = line.read(ms(time));
    line.write(l + d * feedback);
    fb = d;
    return [l + d, r + d];
  },
});
