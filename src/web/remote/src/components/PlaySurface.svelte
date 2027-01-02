<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
<!-- The keys of the Controller screen (specs/167): a keyboard, pads, a scale or chords, as many as
     fit. Every finger plays what is under it and can slide to the next; higher on a key is louder.
     What a finger holds is solid orange, what the track plays by itself wears its colour. -->
<script lang="ts">
  import { app } from '../lib/app.svelte';
  import { chordGrid, keyboard, padGrid, scaleGrid, touchVelocity, type Spot, type SurfaceMode } from '../lib/controller';
  import type { Key } from '../lib/music';
  import { look } from '../lib/theme.svelte';

  let { mode, w, h, base, key, names }: { mode: SurfaceMode; w: number; h: number; base: number; key: Key; names: Map<number, string> | null } = $props();

  const kb = $derived(mode === 'Keys' ? keyboard(w, base) : null);
  const grid = $derived(mode === 'Pads' ? padGrid(w, h, base, names) : mode === 'Scale' ? scaleGrid(w, h, key, base) : mode === 'Chords' ? chordGrid(w, key, base) : null);
  const spots = $derived(new Map<string, Spot>((kb ? [...kb.whites, ...kb.blacks] : grid!.cells).map((s) => [s.id, s])));
  const lit = $derived(new Set(app.lit));
  const plays = (s: Spot) => s.notes.length > 0 && s.notes.every((n) => lit.has(n));
  const color = $derived(app.track?.color ?? 'var(--accent)');
  const ink = $derived(app.track ? look.inkOn(app.track.color) : 'var(--ink-on-accent)');

  interface Finger { spot: string | null; notes: number[]; vel: number }
  const fingers = new Map<number, Finger>();
  let held = $state<Record<string, number>>({});

  function under(e: PointerEvent, root: HTMLElement): HTMLElement | null {
    const el = document.elementFromPoint(e.clientX, e.clientY)?.closest<HTMLElement>('[data-t]');
    return el && root.contains(el) ? el : null;
  }
  function press(f: Finger, id: string | null) {
    f.spot = id;
    f.notes = id ? spots.get(id)?.notes ?? [] : [];
    if (id) held[id] = (held[id] ?? 0) + 1;
    for (const n of f.notes) app.noteOn(n, f.vel);
  }
  // The notes it started, which a new octave or key may have moved from under it.
  function lift(f: Finger) {
    if (f.spot) held[f.spot] = Math.max(0, (held[f.spot] ?? 0) - 1);
    for (const n of f.notes) app.noteOff(n);
    f.spot = null;
    f.notes = [];
  }

  function down(e: PointerEvent) {
    const root = e.currentTarget as HTMLElement, el = under(e, root);
    if (!el || fingers.has(e.pointerId)) return;
    root.setPointerCapture(e.pointerId);
    const r = el.getBoundingClientRect();
    const f: Finger = { spot: null, notes: [], vel: mode === 'Pads' && app.prefs.fullVel ? 1 : touchVelocity(e.clientY, r.top, r.height) };
    fingers.set(e.pointerId, f);
    press(f, el.dataset.t!);
  }
  function move(e: PointerEvent) {
    const f = fingers.get(e.pointerId);
    if (!f) return;
    const id = under(e, e.currentTarget as HTMLElement)?.dataset.t ?? null;
    if (id === f.spot) return;
    lift(f);
    press(f, id);
  }
  function up(e: PointerEvent) {
    const f = fingers.get(e.pointerId);
    if (!f) return;
    fingers.delete(e.pointerId);
    lift(f);
  }

  // Other notes under the fingers, or no surface at all: what they held ends. By value: `key` is a
  // new object on every project message.
  const notes = $derived(`${mode} ${base} ${key.root} ${key.minor}`);
  $effect(() => {
    void notes;
    return () => {
      for (const f of fingers.values()) lift(f);
      fingers.clear();
      held = {};
    };
  });
</script>

<div class="surface" style:--tc={color} style:--tc-ink={ink} role="application" aria-label={mode}
  onpointerdown={down} onpointermove={move} onpointerup={up} onpointercancel={up} onlostpointercapture={up}>
  {#if kb}
    <div class="kb">
      {#each kb.whites as s (s.id)}
        <div class="white" class:on={held[s.id]} class:lit={plays(s)} data-t={s.id}>{s.label}</div>
      {/each}
      {#each kb.blacks as s (s.id)}
        <div class="black" class:on={held[s.id]} class:lit={plays(s)} data-t={s.id} style:left="{s.left}%" style:width="{s.width}%"></div>
      {/each}
    </div>
  {:else if grid}
    <div class="grid {mode}" style:grid-template-columns="repeat({grid.cols}, minmax(0, 1fr))">
      {#each grid.cells as s, i (i)}
        <div class="cell" class:tonic={s.tonic} class:empty={s.empty} class:on={held[s.id]} class:lit={plays(s)} data-t={s.id}><span>{s.label}</span></div>
      {/each}
    </div>
  {/if}
</div>

<style>
  .surface { flex: 1; min-width: 0; min-height: 0; display: flex; touch-action: none; }
  .surface * { pointer-events: none; }
  .surface [data-t] { pointer-events: auto; }
  /* Keys butted on seams in a group frame, as on the Keys screen. */
  .kb { flex: 1; min-width: 0; position: relative; display: flex; gap: 1px; background: var(--seam); border: 1px solid var(--seam); border-top: none; border-radius: 0 0 var(--r-group) var(--r-group); overflow: hidden; }
  .white { flex: 1; min-width: 0; position: relative; display: flex; align-items: flex-end; justify-content: center; padding-bottom: 8px; border-radius: 0 0 var(--r-fine) var(--r-fine); background: var(--mini-key-white); font-size: 10px; color: var(--text-tertiary); }
  .black { position: absolute; top: 0; height: 58%; border: 1px solid var(--seam); border-top: none; border-radius: 0 0 var(--r-fine) var(--r-fine); background: var(--mini-key-black); }
  .white.lit::after, .black.lit::after { content: ''; position: absolute; inset: auto 0 0; height: 5px; background: var(--tc); }
  .grid { flex: 1; min-width: 0; display: grid; grid-auto-rows: minmax(0, 1fr); gap: 5px; }
  .cell { min-width: 0; min-height: 0; overflow: hidden; display: flex; align-items: center; justify-content: center; border-radius: var(--r-field); background: var(--surface-raised); border: 1px solid var(--seam); box-shadow: var(--bevel); font-size: 12px; color: var(--text-secondary); }
  .cell span { max-width: 100%; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .cell.tonic { background: var(--surface-hover); color: var(--text-primary); font-weight: 600; }
  .Chords .cell { font-size: 16px; font-weight: 600; color: var(--text-primary); }
  .Pads .cell { align-items: flex-end; justify-content: flex-start; padding: 5px 6px; font-size: 11px; font-weight: 600; color: var(--text-primary); }
  .Pads .cell.empty { color: var(--text-faint); font-weight: 400; }
  .Scale .cell.lit, .Chords .cell.lit { box-shadow: inset 0 0 0 1.5px var(--tc); }
  .Pads .cell.lit { background: var(--tc); border-color: var(--tc); box-shadow: none; color: var(--tc-ink); }
  .white.on, .black.on, .grid .cell.on { background: var(--accent); border-color: var(--accent); box-shadow: none; color: var(--ink-on-accent); }
  .white.on::after, .black.on::after { content: none; }
</style>
