<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
<!-- The pitch and modulation wheels of the Controller screen (specs/167), each with its own finger.
     Pitch returns to the centre when it is let go, modulation stays where it is. -->
<script lang="ts">
  import { onDestroy, untrack } from 'svelte';
  import { app } from '../lib/app.svelte';
  import { pct } from '../lib/fmt';

  let { track, mod, sustain, onsustain }: {
    /** The track the wheels play: another one ends the touches on them. */
    track: number;
    /** The track's modulation as Nota has it. */
    mod: number;
    /** The pedal under the wheels; absent when its button is elsewhere. */
    sustain?: boolean;
    onsustain?: () => void;
  } = $props();

  type Wheel = 'bend' | 'mod';
  const WHEELS: { k: Wheel; label: string; full: string; min: number; travel: number }[] = [
    { k: 'bend', label: 'Pitch', full: 'Pitch bend', min: -1, travel: 60 },
    { k: 'mod', label: 'Mod', full: 'Modulation', min: 0, travel: 120 },
  ];
  // What the wheels show while a finger is on them, and until Nota's own value has caught up.
  let local = $state<Partial<Record<Wheel, number>>>({});
  let held = $state<Partial<Record<Wheel, number>>>({});   // wheel → pointer
  const starts = new Map<Wheel, { y: number; v: number; id: number }>();
  const value = (k: Wheel) => local[k] ?? (k === 'mod' ? mod : 0);

  function down(e: PointerEvent, k: Wheel) {
    if (held[k] !== undefined) return;
    (e.currentTarget as HTMLElement).setPointerCapture(e.pointerId);
    const v = value(k);
    starts.set(k, { y: e.clientY, v, id: track });
    held[k] = e.pointerId;
    local[k] = v;
    app.wheel(k, v, 1, track);
  }
  function move(e: PointerEvent, k: Wheel, min: number, travel: number) {
    const s = starts.get(k);
    if (!s || held[k] !== e.pointerId) return;
    local[k] = Math.min(1, Math.max(min, s.v + (s.y - e.clientY) / travel));
    app.wheel(k, local[k]!, 0, s.id);
  }
  function end(k: Wheel) {
    if (held[k] === undefined) return;
    held[k] = undefined;
    if (k === 'bend') local.bend = 0;
    app.wheel(k, value(k), 2, starts.get(k)?.id);
    setTimeout(() => { if (held[k] === undefined) local[k] = undefined; }, 500);
  }
  // The track changed under the fingers: what they held stays behind, and a new press starts here.
  let shown = untrack(() => track);
  $effect(() => {
    if (track === shown) return;
    shown = track;
    untrack(() => { held = {}; local = {}; starts.clear(); });
  });
  onDestroy(() => { for (const w of WHEELS) end(w.k); });
</script>

<div class="wheels" class:pedal={onsustain}>
  {#each WHEELS as w (w.k)}
    {@const v = value(w.k)}
    <div class="well" class:held={held[w.k] !== undefined} role="slider" tabindex="0" aria-label={w.full}
      aria-valuemin={w.min * 100} aria-valuemax={100} aria-valuenow={Math.round(v * 100)} aria-valuetext={pct(v)}
      onpointerdown={(e) => down(e, w.k)} onpointermove={(e) => move(e, w.k, w.min, w.travel)}
      onpointerup={(e) => held[w.k] === e.pointerId && end(w.k)} onpointercancel={(e) => held[w.k] === e.pointerId && end(w.k)}>
      <span class="cap" style:top="{((1 - v) / (1 - w.min)) * 66}%"></span>
    </div>
  {/each}
  {#each WHEELS as w (w.k)}<span class="name">{w.label}</span>{/each}
  {#if onsustain}
    <button class="sus" class:live={sustain} aria-pressed={sustain} onclick={onsustain}>Sustain</button>
  {/if}
</div>

<style>
  .wheels { flex: none; display: grid; grid-template-columns: 36px 36px; grid-template-rows: minmax(0, 1fr) auto; gap: 4px 8px; }
  .wheels.pedal { grid-template-rows: minmax(0, 1fr) auto 32px; }
  .well { position: relative; overflow: hidden; border-radius: var(--r-card); background: var(--bg-sunken); border: 1px solid var(--seam); touch-action: none; }
  .cap { position: absolute; left: 2px; right: 2px; height: 34%; border-radius: var(--r-cell); background: repeating-linear-gradient(var(--rule) 0 1px, var(--surface-raised) 1px 6px); pointer-events: none; }
  .held .cap { box-shadow: 0 0 0 1px var(--accent); }
  .name { font-size: 10px; text-align: center; color: var(--text-tertiary); }
  .sus { grid-column: 1 / -1; border-radius: min(var(--r-group), 11px); background: var(--surface-raised); border: 1px solid var(--seam); box-shadow: var(--bevel); color: var(--text-secondary); font-size: 11px; font-weight: 500; }
  .sus.live { background: var(--accent); border-color: var(--accent); color: var(--ink-on-accent); box-shadow: none; }
</style>
