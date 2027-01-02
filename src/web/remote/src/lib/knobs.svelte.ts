// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
// The fingers on a screen's eight knobs (specs/114, specs/167): every pointer turns its own knob, a
// vertical swipe of 200 px is the full range. A press names the track, device and page on screen, so
// Nota can refuse it if the controller moved them meanwhile; the rest of a touch follows its start.
import { app } from './app.svelte';
import type { MacroKnob, Macros } from './types';

const TRAVEL = 200, SEND_MS = 30, SETTLE_MS = 500;

interface Finger { i: number; y: number; from: number; sent: number; mapped: boolean }

export class KnobTouches {
  /** What a knob shows while it is held, and until Nota's own value has caught up. */
  private local = $state<Record<number, number>>({});
  /** A mapped knob has no value of Nota's: it stays where the finger left it. */
  private left = $state<Record<number, number>>({});
  private held = $state<Record<number, boolean>>({});
  private fingers = new Map<number, Finger>();

  value(i: number, k: MacroKnob): number {
    return this.local[i] ?? (k.map ? this.left[i] ?? 0.5 : k.v ?? 0);
  }

  isHeld(i: number): boolean { return !!this.held[i]; }

  down(e: PointerEvent, i: number, m: Macros | null) {
    if (!app.canControl) return app.showToast('Nota lets this phone play notes only.');
    if (!m || this.held[i]) return;   // a second finger on the same knob waits
    (e.currentTarget as HTMLElement).setPointerCapture(e.pointerId);
    const v = this.value(i, m.k[i]);
    this.fingers.set(e.pointerId, { i, y: e.clientY, from: v, sent: 0, mapped: !!m.k[i].map });
    this.held[i] = true;
    this.local[i] = v;
    app.send({ t: 'mac', i, v, ph: 1, id: m.id, di: m.di, pg: m.pg ?? 0 });
  }

  move(e: PointerEvent) {
    const f = this.fingers.get(e.pointerId);
    if (!f) return;
    const v = Math.min(1, Math.max(0, f.from + (f.y - e.clientY) / TRAVEL));
    this.local[f.i] = v;
    if (f.mapped) this.left[f.i] = v;
    const now = performance.now();
    if (now - f.sent > SEND_MS) { f.sent = now; app.send({ t: 'mac', i: f.i, v, ph: 0 }); }
  }

  up(e: PointerEvent) { this.end(e.pointerId); }

  /** The page under the fingers changes, or the screen goes: no release of theirs would come. */
  release() { for (const id of [...this.fingers.keys()]) this.end(id); }

  private end(pointer: number) {
    const f = this.fingers.get(pointer);
    if (!f) return;
    this.fingers.delete(pointer);
    app.send({ t: 'mac', i: f.i, v: this.local[f.i], ph: 2 });
    this.held[f.i] = false;
    setTimeout(() => { if (!this.held[f.i]) delete this.local[f.i]; }, SETTLE_MS);
  }
}
