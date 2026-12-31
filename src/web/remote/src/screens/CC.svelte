<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
<script lang="ts">
  import { app, store } from '../lib/app.svelte';
  import { silent } from '../lib/tracks';
  import { controllers, restoreSliders, type Slider } from '../lib/cc';

  import Articulations from './Articulations.svelte';

  let showMaps = $state(false);
  const key = 'cc-sliders';
  let sliders = $state(restoreSliders(store.get(key)));
  let editing = $state(-1);
  let draft = $state<Slider>({ name: '', cc: 1, channel: 1, value: 0 });
  const channels = Array.from({ length: 16 }, (_, i) => i + 1);

  function save() {
    store.set(key, JSON.stringify(sliders));
    editing = -1;
  }

  function edit(i: number) {
    const cc = controllers.find(n => n >= 1 && !sliders.some(s => s.cc === n)) ?? 1;
    draft = sliders[i] ? { ...sliders[i] } : { name: '', cc, channel: 1, value: 0 };
    editing = i;
  }

  function move(s: Slider, input: HTMLInputElement) {
    const value = input.valueAsNumber;
    if (app.canControl && app.track && app.send({
      t: 'cc', id: app.track.id, cc: s.cc, channel: s.channel, value
    })) s.value = value;
    else input.valueAsNumber = s.value;
  }
</script>

{#if !app.canControl}
  <p>Enable full control in Nota to send MIDI CC.</p>
{:else if editing >= 0}
  <form onsubmit={(e) => {
    e.preventDefault();
    sliders[editing] = { ...draft, name: draft.name.trim() || 'CC ' + draft.cc };
    save();
  }}>
    <label>Name <input maxlength="32" placeholder={'CC ' + draft.cc} bind:value={draft.name} /></label>
    <label>Controller
      <select bind:value={draft.cc}>
        {#each controllers as n}<option value={n}>CC {n}</option>{/each}
      </select>
    </label>
    <label>Channel
      <select bind:value={draft.channel}>
        {#each channels as n}<option value={n}>{n}</option>{/each}
      </select>
    </label>
    <footer>
      {#if editing < sliders.length}
        <button type="button" class="btn" onclick={() => { sliders.splice(editing, 1); save(); }}>Remove</button>
      {/if}
      <button type="button" class="btn" onclick={() => editing = -1}>Cancel</button>
      <button class="btn on">Save</button>
    </footer>
  </form>
{:else}
  <nav class="seg" aria-label="MIDI controls">
    <button class:on={!showMaps} aria-pressed={!showMaps} onclick={() => showMaps = false}>CC sliders</button>
    <button class:on={showMaps} aria-pressed={showMaps} onclick={() => showMaps = true}>Articulations</button>
  </nav>
  {#if showMaps}
    <Articulations />
  {:else if silent(app.track)}
    <p>Select an instrument track to send MIDI CC.</p>
  {:else}
  <div class="bank">
    {#each sliders as s, i}
      <section>
        <button class="btn" aria-label={'Edit ' + s.name} onclick={() => edit(i)}>
          {s.name}<small>CC {s.cc} · Ch {s.channel}</small>
        </button>
        <input type="range" min="0" max="127" step="1" value={s.value}
          aria-label={s.name} aria-orientation="vertical" disabled={!app.live || !app.track}
          oninput={e => move(s, e.currentTarget)} onchange={save} />
        <output>{s.value}</output>
      </section>
    {/each}
    <button class="btn add" onclick={() => edit(sliders.length)}>+ Add slider</button>
  </div>
  {/if}
{/if}

<style>
  nav.seg { margin-bottom: 8px; flex: none; }
  nav.seg button { min-height: 40px; flex: 1; }
  .bank, form { flex: 1; min-height: 0; display: flex; gap: 8px; overflow: auto; touch-action: pan-x; }
  section { flex: 1 0 108px; max-width: 180px; display: flex; flex-direction: column; gap: 6px;
    background: var(--panel); border-radius: var(--r-group); padding: 6px; text-align: center; }
  section button.btn { display: block; height: 48px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  small { display: block; color: var(--text-muted); margin-top: 3px; }
  input[type=range] { writing-mode: vertical-lr; direction: rtl; flex: 1; min-height: 0; width: 100%;
    height: 0; accent-color: var(--accent); touch-action: none; }
  output { font-size: 20px; color: var(--picked-ink); font-variant-numeric: tabular-nums; }
  .add { flex: none; align-self: flex-start; }
  form { flex-direction: column; width: min(100%, 420px); margin: auto; touch-action: pan-y; }
  label, footer { display: flex; gap: 8px; align-items: center; justify-content: space-between; }
  select, input:not([type=range]) { background: var(--panel); border: 1px solid var(--seam);
    color: var(--text-primary); width: 64%; padding: 8px; font-size: 16px; border-radius: var(--r-field); }
  select, input:not([type=range]), .btn { min-height: 44px; }
</style>
