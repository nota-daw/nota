// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
// What the Controller screen holds at a given size (specs/167): the display, all eight knobs and a
// playing surface are always there, and what gives way is their size. Sizes are CSS px of the
// screen's own area. And the notes each surface plays.

import { chords, degreeNote, NN, noteName, type Key } from './music.ts';

export type SurfaceMode = 'Keys' | 'Pads' | 'Scale' | 'Chords';
export const SURFACES: SurfaceMode[] = ['Keys', 'Pads', 'Scale', 'Chords'];

export const GAP = 8;

export interface Plan {
  /** side: the display and the knobs beside each other. stack: one above the other. mini: the
   *  smallest phones, the steppers beside the display. */
  kind: 'side' | 'stack' | 'mini';
  /** Heights: the stepper row, the page buttons (0: a stepper in the stepper row), the strip. */
  nav: number;
  pages: number;
  strip: number;
  /** The display with its frame. */
  ledW: number;
  ledH: number;
  /** One row of knobs; there are two rows of four. */
  knobH: number;
  /** side: the height of the display and the knobs together. */
  deck: number;
  /** What is left for the keys. */
  rest: number;
  /** A tablet has keys and pads at once; wide: beside each other. */
  both: boolean;
  wide: boolean;
  /** The wheels are always there, not behind a button. */
  wheels: boolean;
}

const clamp = (v: number, lo: number, hi: number) => Math.min(hi, Math.max(lo, v));

// The display is 128 × 48 dots in a frame of 18 × 17 px.
const ledH = (w: number) => (w - 18) * 0.375 + 17;
const ledW = (h: number) => (h - 17) / 0.375 + 18;

/** The line that stands in for the surface on a track with nothing to play. */
export const SILENT_H = 28;

/** @param silent the track has no instrument: the display and the knobs take the surface's room. */
export function plan(w: number, h: number, tablet: boolean, silent: boolean): Plan {
  if (w >= 440) {
    const low = h < 330;
    const nav = low ? 34 : 44, strip = low ? 36 : 42;
    const room = silent ? Math.min(h - SILENT_H - GAP, 340) : clamp(h * (low ? 0.5 : 0.42), 116, 300);
    const lw = Math.min(ledW(room - nav - 6), w * (low ? 0.46 : 0.5));
    const deck = Math.max(ledH(lw) + nav + 6, silent ? room : 0);
    const rest = h - deck - strip - 2 * GAP;
    return {
      kind: 'side', nav, pages: 0, strip, ledW: lw, ledH: ledH(lw), knobH: deck / 2, deck, rest,
      both: tablet && rest >= 300, wide: w >= 820, wheels: (w >= 620 || tablet) && rest >= 90,
    };
  }
  const levels = [
    { nav: 44, pages: 40, knob: 72, strip: 40, least: 170 },
    { nav: 40, pages: 0, knob: 54, strip: 38, least: 88 },
    { nav: 0, pages: 0, knob: 54, strip: 36, least: 0 },
  ];
  for (const [i, l] of levels.entries()) {
    const mini = l.nav === 0;
    const lw = mini ? Math.min(206, w * 0.58) : w;
    const top = (mini ? 0 : l.nav + GAP) + ledH(lw) + GAP + (l.pages ? l.pages + GAP : 0);
    const below = silent ? SILENT_H + GAP : l.strip + 2 * GAP;
    const spare = h - top - 2 * l.knob - below;
    if (i < levels.length - 1 && spare < (silent ? 0 : l.least)) continue;
    // Room to spare goes to the knobs: all of it when there is nothing to play.
    const more = silent ? clamp(spare / 2, 0, 60) : l.pages ? clamp((spare - 230) / 3, 0, 24) : 0;
    return {
      kind: mini ? 'mini' : 'stack', nav: l.nav, pages: l.pages, strip: l.strip, ledW: lw, ledH: ledH(lw),
      knobH: l.knob + more, deck: 0, rest: silent ? 0 : Math.max(0, spare - 2 * more), both: false, wide: false, wheels: false,
    };
  }
  throw new Error('unreachable');
}

/** A knob's drawn size for the height of its row. */
export const knobSize = (row: number) => (row >= 104 ? 56 : row >= 84 ? 46 : row >= 68 ? 36 : row >= 58 ? 30 : 26);

// ---- surfaces -----------------------------------------------------------------------

/** One place to touch and the notes it plays. */
export interface Spot { id: string; notes: number[]; label: string; tonic?: boolean; empty?: boolean }

const WHITE = [0, 2, 4, 5, 7, 9, 11];

export interface BlackKey extends Spot { left: number; width: number }

/** A keyboard from `base` (a C): as many white keys as fit at a finger's width, one octave at least.
 *  A black key's place and width are in percent. */
export function keyboard(w: number, base: number): { whites: Spot[]; blacks: BlackKey[] } {
  const n = clamp(Math.round(w / 45), 8, 22);
  const whites: Spot[] = [], blacks: BlackKey[] = [];
  for (let k = 0; k < n; k++) {
    const note = base + WHITE[k % 7] + 12 * Math.floor(k / 7);
    if (note > 127) break;
    whites.push({ id: `n${note}`, notes: [note], label: note % 12 === 0 ? noteName(note) : '' });
  }
  for (const [k, key] of whites.entries()) {
    if (k === whites.length - 1 || ![0, 1, 3, 4, 5].includes(k % 7)) continue;
    const note = key.notes[0] + 1;
    blacks.push({ id: `n${note}`, notes: [note], label: '', left: ((k + 0.69) / whites.length) * 100, width: 62 / whites.length });
  }
  return { whites, blacks };
}

/** The notes of a key in rows a fourth apart, the lowest at the bottom left. Rows top first. */
export function scaleGrid(w: number, h: number, key: Key, base: number): { cols: number; cells: Spot[] } {
  const cols = clamp(Math.floor(w / 64), 5, 12), rows = clamp(Math.floor(h / 42), 2, 6);
  const cells: Spot[] = [];
  for (let r = rows - 1; r >= 0; r--)
    for (let c = 0; c < cols; c++) {
      const deg = r * 3 + c, note = degreeNote(key, base, deg), tonic = deg % 7 === 0;
      const empty = note > 127;
      cells.push({ id: `n${note}`, notes: empty ? [] : [note], label: empty ? '' : tonic ? noteName(note) : NN[note % 12], tonic, empty });
    }
  return { cols, cells };
}

/** The seven triads of a key. */
export function chordGrid(w: number, key: Key, base: number): { cols: number; cells: Spot[] } {
  const cells = chords(key, base).map((c, i) => ({ id: `c${i}`, notes: c.notes.filter((n) => n <= 127), label: c.name }));
  return { cols: w < 460 ? 4 : 7, cells };
}

/** Sixteen pads from `base`, the lowest at the bottom left. On a drum track (`names` given) a pad
 *  wears its sound's name, and one without a sound is drawn empty. */
export function padGrid(w: number, h: number, base: number, names: Map<number, string> | null): { cols: number; cells: Spot[] } {
  const cols = h < 150 || w > h * 2.4 ? 8 : 4, rows = 16 / cols;
  const cells: Spot[] = [];
  for (let r = rows - 1; r >= 0; r--)
    for (let c = 0; c < cols; c++) {
      const note = base + r * cols + c, past = note > 127;
      cells.push({ id: `n${note}`, notes: past ? [] : [note], label: past ? '' : names?.get(note) ?? noteName(note), empty: past || (!!names && !names.has(note)) });
    }
  return { cols, cells };
}

/** How hard a touch at `y` of a key from `top`, `h` high, plays: higher on it is louder. */
export const touchVelocity = (y: number, top: number, h: number) => clamp(1.15 - (y - top) / Math.max(1, h), 0.2, 1);
