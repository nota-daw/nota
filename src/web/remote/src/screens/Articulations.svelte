<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
<script lang="ts">
  import { app } from '../lib/app.svelte';

  const state = $derived(app.articulations);
  const active = $derived(state?.id === app.track?.id ? state : null);
  const count = $derived(active?.count ?? 0);

  function assign(id: number) {
    if (!active?.revision || !count || !app.canControl) return;
    app.send({ t: 'art', id: active.id, i: id, s: active.revision });
  }
</script>

<div class="maps">
  {#if !state}
    <p>Waiting for articulation maps…</p>
  {:else if !state.maps.length}
    <p>Load an articulation map on an instrument track in Nota.</p>
  {:else}
    <label>Track and articulation map
      <select value={active?.items ? active.id : 0} disabled={!app.live}
        onchange={e => app.selectTrack(Number(e.currentTarget.value))}>
        <option value={0} disabled>Choose a loaded map</option>
        {#each state.maps as map}
          <option value={map.id}>{map.track} · {map.name || 'Untitled map'}</option>
        {/each}
      </select>
    </label>
    {#if active?.items}
      <p aria-live="polite">
        {#if count}
          {count} {count === 1 ? 'note' : 'notes'} selected{active.current === -1 ? ' · Mixed' : ''}
        {:else}
          Select notes on this track in Nota’s piano roll.
        {/if}
      </p>
      <div class="choices">
        {#each active.items as item}
          <button class="btn" class:on={count && active.current === item.id}
            aria-pressed={!!count && active.current === item.id} disabled={!count || !app.live}
            onclick={() => assign(item.id)}>
            <span class="swatch" aria-hidden="true" style:background-color={item.color}></span>
            {item.name || 'Articulation ' + item.id}
            {#if item.default}<small>Default</small>{/if}
          </button>
        {/each}
        <button class="btn" disabled={!count || !app.live || active.current === 0}
          onclick={() => assign(0)}>Clear assignment</button>
      </div>
    {/if}
  {/if}
</div>

<style>
  .maps { flex: 1; min-height: 0; overflow-y: auto; touch-action: pan-y; }
  label, p, small { font-size: 13px; color: var(--text-muted); }
  select { display: block; width: 100%; min-height: 46px; padding: 8px; margin-top: 6px;
    border: 1px solid var(--seam); border-radius: var(--r-field); font-size: 16px;
    background: var(--panel); color: var(--text-primary); }
  .choices { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(138px, 100%), 1fr)); gap: 8px; }
  .choices button { min-height: 58px; height: auto; white-space: normal; overflow-wrap: anywhere;
    display: flex; flex-direction: column; align-items: center; justify-content: center; font-size: 15px; }
  .choices button:has(.swatch) { position: relative; padding-inline: 18px; overflow: hidden; }
  .swatch { position: absolute; inset: 0 auto 0 0; width: 10px; }
  .choices button:disabled { opacity: 1; color: var(--text-muted); cursor: default; }
</style>
