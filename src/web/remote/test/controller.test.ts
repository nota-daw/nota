// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
import test from 'node:test';
import assert from 'node:assert/strict';
import { GAP, SILENT_H, chordGrid, keyboard, padGrid, plan, scaleGrid, touchVelocity } from '../src/lib/controller.ts';

// The screen's own area on the mockup's devices, with and without the list of screens.
const AREAS: [string, number, number, boolean][] = [
  ['phone', 366, 656, false], ['in a browser', 366, 476, false], ['small', 336, 452, false], ['smallest', 336, 352, false],
  ['expanded', 366, 536, false], ['sideways', 720, 316, false], ['small sideways', 543, 300, false], ['expanded sideways', 824, 316, false],
  ['tablet', 884, 668, true], ['tablet upright', 628, 924, true],
];

test('everything fits at every size', () => {
  for (const [name, w, h, tablet] of AREAS)
    for (const silent of [false, true]) {
      const p = plan(w, h, tablet, silent);
      const below = silent ? SILENT_H + GAP : p.strip + 2 * GAP + p.rest;
      const top = p.kind === 'side' ? p.deck : (p.nav ? p.nav + GAP : 0) + p.ledH + GAP + (p.pages ? p.pages + GAP : 0) + 2 * p.knobH;
      assert.ok(top + below <= h + 0.5, `${name}${silent ? ', nothing to play' : ''}: ${top + below} in ${h}`);
      assert.ok(p.ledW <= w && p.knobH >= 50, `${name}: display ${p.ledW}, knobs ${p.knobH}`);
      if (!silent) assert.ok(p.rest >= 70, `${name}: ${p.rest} px of keys`);
    }
});

test('the layout follows the room', () => {
  assert.equal(plan(366, 656, false, false).kind, 'stack');
  assert.ok(plan(366, 656, false, false).pages > 0);
  assert.equal(plan(366, 476, false, false).pages, 0);
  assert.equal(plan(336, 352, false, false).kind, 'mini');
  assert.equal(plan(720, 316, false, false).kind, 'side');
  assert.ok(plan(884, 668, true, false).both);
  assert.ok(!plan(720, 316, false, false).both);
});

test('a keyboard has its black keys between the right white ones and stays in MIDI range', () => {
  const k = keyboard(366, 48);
  assert.deepEqual(k.whites.map((s) => s.notes[0]), [48, 50, 52, 53, 55, 57, 59, 60]);
  assert.deepEqual(k.blacks.map((s) => s.notes[0]), [49, 51, 54, 56, 58]);
  assert.deepEqual(k.whites.filter((s) => s.label).map((s) => s.label), ['C3', 'C4']);
  const high = keyboard(900, 108);
  assert.ok([...high.whites, ...high.blacks].every((s) => s.notes[0] <= 127));
});

test('scale, chords and pads start at the bottom left', () => {
  const key = { root: 9, minor: true };
  const s = scaleGrid(366, 200, key, 48);
  assert.equal(s.cells[s.cells.length - s.cols].notes[0], 57);
  assert.ok(s.cells.every((c) => [0, 2, 4, 5, 7, 9, 11].includes(c.notes[0] % 12)));
  assert.deepEqual(chordGrid(366, key, 48).cells[0].notes, [57, 60, 64]);
  const p = padGrid(366, 200, 36, new Map([[36, 'Kick']]));
  assert.equal(p.cols, 4);
  assert.deepEqual(p.cells[12], { id: 'n36', notes: [36], label: 'Kick', empty: false });
  assert.ok(p.cells[13].empty);
  assert.equal(padGrid(700, 100, 36, null).cols, 8);
});

test('a touch higher on a key is louder', () => {
  assert.equal(touchVelocity(0, 0, 100), 1);
  assert.ok(touchVelocity(90, 0, 100) < touchVelocity(40, 0, 100));
  assert.ok(touchVelocity(500, 0, 100) >= 0.2);
});
