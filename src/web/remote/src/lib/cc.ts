// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
export interface Slider {
  name: string;
  cc: number;
  channel: number;
  value: number;
}

// Match ctlIsReserved in the engine. Data entry and channel mode aren't standalone controls.
export const controllers = Array.from({ length: 120 }, (_, i) => i)
  .filter(i => i !== 6 && i !== 38 && (i < 96 || i > 101));

export function restoreSliders(raw: string): Slider[] {
  try {
    const list = JSON.parse(raw);
    if (Array.isArray(list) && list.every(s => s && typeof s.name === 'string' &&
        s.name.trim() && s.name.length <= 32 && controllers.includes(s.cc) &&
        Number.isInteger(s.channel) && s.channel >= 1 && s.channel <= 16 &&
        Number.isInteger(s.value) && s.value >= 0 && s.value <= 127)) return list;
  } catch { /* No saved layout yet. */ }
  return [
    { name: 'Modulation', cc: 1, channel: 1, value: 0 },
    { name: 'Expression', cc: 11, channel: 1, value: 127 },
  ];
}
