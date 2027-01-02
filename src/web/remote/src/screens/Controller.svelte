<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
<!-- Controller: the device page's LED display and eight knobs with keys or pads under them, so one
     hand plays while the other shapes the sound (specs/167). The device and page are the ones Macros
     shows. lib/controller.ts decides what goes where for the room there is; a track with nothing to
     play gives the keys' room to the knobs. -->
<script lang="ts">
  import { onDestroy } from 'svelte';
  import { app } from '../lib/app.svelte';
  import type { Form } from '../lib/device.svelte';
  import { SURFACES, knobSize, plan, type SurfaceMode } from '../lib/controller';
  import { KnobTouches } from '../lib/knobs.svelte';
  import { pct } from '../lib/fmt';
  import { noteName, playedKey } from '../lib/music';
  import { silent } from '../lib/tracks';
  import type { MacroKnob } from '../lib/types';
  import Led from '../components/Led.svelte';
  import PlaySurface from '../components/PlaySurface.svelte';
  import Wheels from '../components/Wheels.svelte';

  let { form }: { form: Form } = $props();

  let w = $state(0), h = $state(0);
  const mute = $derived(!app.track || silent(app.track));
  const p = $derived(w > 0 && h > 0 ? plan(w, h, form === 'tablet', mute) : null);

  // ---- the device page, as Macros has it ----
  const m = $derived(app.mac?.id === app.proj?.you ? app.mac : null);
  const pages = $derived(m?.pgs ?? []);
  const pg = $derived(m?.pg ?? 0);
  const tc = $derived(app.track?.color ?? 'var(--viz-ink)');
  const led = $derived(app.led && app.led.id === app.proj?.you ? app.led : null);
  const knobs = $derived<MacroKnob[]>(Array.from({ length: 8 }, (_, i) => m?.k[i] ?? { map: null }));
  const size = $derived(p ? knobSize(p.knobH) : 36);
  // The short caption ("2/4") where the stepper has little room beside the display.
  const short = $derived(!!p && (p.kind === 'mini' || (p.kind === 'side' && p.ledW < 290)));
  // There the name goes without the "Nota" every built-in device starts with.
  const device = $derived(m ? (m.devs[m.di] ?? 'No devices').replace(short ? /^Nota (?=\S)/ : '', '') : '—');
  const ARC = 98.9, CIRC = 131.9;

  const touches = new KnobTouches();
  // Another page under the fingers: they let go, rather than turn what is no longer shown.
  const page = $derived(m ? `${m.id} ${m.di} ${pg}` : '');
  $effect(() => { void page; return () => touches.release(); });

  // ---- what plays ----
  const drum = $derived(app.track?.kind === 'drum');
  const names = $derived(drum ? new Map(app.track?.pads ?? []) : null);
  const key = $derived(playedKey(app.prefs.key, app.proj?.key));
  const mode = $derived(app.prefs.surface);
  // Beside the pads of a tablet: the keys last chosen.
  const keysMode = $derived(mode === 'Pads' ? app.prefs.surfaceKeys : mode);
  const base = $derived(12 * (app.prefs.octave + 1));
  const padBase = $derived(drum ? 36 + 12 * Math.min(app.prefs.bank, 3) : base);
  // On a drum track − and + step the pads' bank, as Pads does.
  const banks = $derived(drum && mode === 'Pads' && !p?.both);
  const stepBank = (d: number) => (app.prefs.bank = Math.min(3, Math.max(0, app.prefs.bank + d)));
  function octave(d: number) {
    if (banks) stepBank(d);
    else app.prefs.octave = Math.min(7, Math.max(0, app.prefs.octave + d));
  }

  // ---- sustain: a latch; Nota lifts it when the track changes or the link drops ----
  let sustain = $state(false);
  const sustained = $derived(`${app.proj?.you ?? 0} ${app.live}`);
  $effect(() => { void sustained; sustain = false; });
  function toggleSustain() { sustain = !sustain; app.wheel('sus', sustain ? 1 : 0, sustain ? 1 : 2); }
  onDestroy(() => { if (sustain) app.wheel('sus', 0, 2); });
  const showWheels = $derived(!!p && !mute && (p.wheels || app.prefs.wheels));
  const WHEELS_W = 88;
</script>

{#snippet arrow(next: boolean)}<svg viewBox="0 0 10 10" aria-hidden="true"><path d={next ? 'M3.5 2 L6.5 5 L3.5 8' : 'M6.5 2 L3.5 5 L6.5 8'} /></svg>{/snippet}

{#snippet deviceStep()}
  {@const n = m?.devs.length ?? 0}
  <div class="step" role="group" aria-label="Device">
    <button class="arr" aria-label="Previous device" disabled={!m || m.di <= 0} onclick={() => app.nav('device', -1)}>{@render arrow(false)}</button>
    <button class="mid" aria-label="Choose a device" onclick={() => n > 1 && (app.sheet = 'devices')}>
      <span class="cap">{n > 1 ? `${short ? '' : 'Device '}${m!.di + 1}/${n}` : 'Device'}</span><span class="val">{device}</span>
    </button>
    <button class="arr" aria-label="Next device" disabled={!m || m.di >= n - 1} onclick={() => app.nav('device', 1)}>{@render arrow(true)}</button>
  </div>
{/snippet}

{#snippet pageStep()}
  <div class="step" role="group" aria-label="Page">
    <button class="arr" aria-label="Previous page" disabled={pg <= 0} onclick={() => app.nav('page', -1)}>{@render arrow(false)}</button>
    <div class="mid"><span class="cap">{pages.length > 1 ? `${short ? '' : 'Page '}${pg + 1}/${pages.length}` : 'Page'}</span><span class="val">{pages[pg] ?? '—'}</span></div>
    <button class="arr" aria-label="Next page" disabled={pg >= pages.length - 1} onclick={() => app.nav('page', 1)}>{@render arrow(true)}</button>
  </div>
{/snippet}

{#snippet expand()}
  <button class="key icon" class:on={app.expanded} aria-pressed={app.expanded} aria-label={app.expanded ? 'Show the list of screens' : 'Hide the list of screens'} onclick={() => (app.expanded = !app.expanded)}>
    <svg viewBox="0 0 14 14" aria-hidden="true"><path d={form === 'phone' ? 'M2 2 H12 V12 H2 Z M2 8.5 H12' : 'M2 2 H12 V12 H2 Z M5.5 2 V12'} /></svg>
  </button>
{/snippet}

{#snippet display()}
  <div class="display" style:width="{p!.ledW}px"><Led {led} color={app.track?.color ?? ''} dim={!app.live} /></div>
{/snippet}

{#snippet knobGrid()}
  <div class="knobs" class:small={p!.knobH < 70} style:height="{p!.knobH * 2}px" style:--tc={tc} role="group" aria-label="Knobs"
    onpointermove={(e) => touches.move(e)} onpointerup={(e) => touches.up(e)} onpointercancel={(e) => touches.up(e)}>
    {#each knobs as k, i (i)}
      {@const empty = k.n === undefined && !k.map}
      {@const v = touches.value(i, k)}
      {@const on = touches.isHeld(i)}
      {#if empty}
        <div class="knob empty"><svg width={size} height={size} viewBox="0 0 52 52" aria-hidden="true">{@render face()}</svg><span class="kn">Empty</span><span class="kv"></span></div>
      {:else}
        <div class="knob" class:on class:learnable={app.learn.on} onpointerdown={(e) => touches.down(e, i, m)} role="slider" tabindex="0"
          aria-label={k.map ?? k.n} aria-valuenow={Math.round(v * 100)} aria-valuetext={k.map ? pct(v) : k.txt}>
          {#if k.a && !k.map}<span class="auto"></span>{/if}
          <svg width={size} height={size} viewBox="0 0 52 52" aria-hidden="true">
            {@render face()}
            <circle cx="26" cy="26" r="21" class="arc" stroke-dasharray="{v * ARC} {CIRC}" transform="rotate(135 26 26)" />
            <line x1="26" y1="26" x2="26" y2="14" class="ptr" transform="rotate({-135 + 270 * v} 26 26)" />
          </svg>
          <span class="kn">{k.map ?? k.n}</span>
          <span class="kv">{k.map ? pct(v) : k.txt}</span>
        </div>
      {/if}
    {/each}
  </div>
{/snippet}

{#snippet face()}
  <circle cx="26" cy="26" r="21" class="trk" stroke-dasharray="{ARC} {CIRC}" transform="rotate(135 26 26)" />
  <circle cx="26" cy="26" r="14" class="capc" />
{/snippet}

{#snippet strip()}
  <div class="strip" style:height="{p!.strip}px">
    <div class="modes" role="group" aria-label="What to play">
      {#each p!.both ? SURFACES.filter((s) => s !== 'Pads') : SURFACES as s (s)}
        {@const on = (p!.both ? keysMode : mode) === s}
        <button class:on aria-pressed={on} onclick={() => app.setSurface(s)}>{s}</button>
      {/each}
    </div>
    <span class="space"></span>
    {#if p!.wheels}
      <button class="key" class:live={sustain} aria-pressed={sustain} onclick={toggleSustain}>Sustain</button>
    {:else}
      <button class="key icon" class:on={app.prefs.wheels} aria-pressed={app.prefs.wheels} aria-label="Pitch, modulation and sustain" onclick={() => (app.prefs.wheels = !app.prefs.wheels)}>
        <svg viewBox="0 0 14 14" aria-hidden="true"><path d="M2.5 2 H6 V12 H2.5 Z M8.5 2 H12 V12 H8.5 Z M2.5 7 H6 M8.5 9 H12" /></svg>
      </button>
    {/if}
    {#if p!.both && drum}
      <!-- Keys and pads at once: the pads' bank has buttons of its own. -->
      <div class="oct" role="group" aria-label="Pads">
        <button class="key icon" aria-label="Previous bank" disabled={app.prefs.bank <= 0} onclick={() => stepBank(-1)}><svg viewBox="0 0 14 14" aria-hidden="true"><path d="M3 7 H11" /></svg></button>
        <span class="named">Pads {noteName(padBase)}</span>
        <button class="key icon" aria-label="Next bank" disabled={app.prefs.bank >= 3} onclick={() => stepBank(1)}><svg viewBox="0 0 14 14" aria-hidden="true"><path d="M3 7 H11 M7 3 V11" /></svg></button>
      </div>
    {/if}
    <div class="oct">
      <button class="key icon" aria-label={banks ? 'Previous bank' : 'Octave down'} onclick={() => octave(-1)}><svg viewBox="0 0 14 14" aria-hidden="true"><path d="M3 7 H11" /></svg></button>
      {#if p!.kind === 'side'}<span class:named={p!.both && drum}>{p!.both && drum ? 'Keys ' : ''}{noteName(banks ? padBase : base)}</span>{/if}
      <button class="key icon" aria-label={banks ? 'Next bank' : 'Octave up'} onclick={() => octave(1)}><svg viewBox="0 0 14 14" aria-hidden="true"><path d="M3 7 H11 M7 3 V11" /></svg></button>
    </div>
  </div>
{/snippet}

{#snippet wheels()}
  {#if showWheels}<Wheels track={app.proj?.you ?? 0} mod={m?.mod ?? 0} {sustain} onsustain={p!.wheels ? undefined : toggleSustain} />{/if}
{/snippet}

{#snippet surface(s: SurfaceMode, sw: number, sh: number)}
  <PlaySurface mode={s} w={sw} h={sh} base={s === 'Pads' ? padBase : base} {key} names={s === 'Pads' ? names : null} />
{/snippet}

<div class="controller" class:narrow={w < 372} bind:clientWidth={w} bind:clientHeight={h}>
  {#if p}
    {@const keysW = w - (showWheels ? WHEELS_W : 0)}
    {#if p.kind === 'side'}
      <div class="deck" style:height="{p.deck}px">
        <div class="left" style:width="{p.ledW}px">
          <div class="row" style:height="{p.nav}px">{@render deviceStep()}{@render pageStep()}{@render expand()}</div>
          {@render display()}
        </div>
        {@render knobGrid()}
      </div>
    {:else if p.kind === 'mini'}
      <div class="row">
        {@render display()}
        <div class="beside">{@render deviceStep()}<div class="row">{@render pageStep()}{@render expand()}</div></div>
      </div>
      {@render knobGrid()}
    {:else}
      <div class="row" style:height="{p.nav}px">{@render deviceStep()}{#if !p.pages}{@render pageStep()}{/if}{@render expand()}</div>
      {@render display()}
      {#if p.pages && pages.length > 1}
        <div class="pages" style:height="{p.pages}px" role="tablist" aria-label="Pages">
          {#each pages as name, i (i)}<button role="tab" aria-selected={i === pg} class:on={i === pg} onclick={() => app.nav('pageAt', i)}>{name}</button>{/each}
        </div>
      {/if}
      {@render knobGrid()}
    {/if}

    {#if mute}
      <div class="none">This track has no instrument to play.</div>
    {:else}
      {@render strip()}
      {#if p.both && p.wide}
        <div class="bed">{@render wheels()}{@render surface(keysMode, keysW - 296, p.rest)}<div class="side-pads">{@render surface('Pads', 288, p.rest)}</div></div>
      {:else if p.both}
        <div class="bed column">{@render surface('Pads', w, 140)}<div class="bed">{@render wheels()}{@render surface(keysMode, keysW, p.rest / 2)}</div></div>
      {:else}
        <div class="bed">{@render wheels()}{@render surface(mode, keysW, p.rest)}</div>
      {/if}
    {/if}
  {/if}
</div>

<style>
  .controller { flex: 1; min-width: 0; min-height: 0; display: flex; flex-direction: column; gap: 8px; overflow: hidden; touch-action: none; }
  .controller > * { flex: none; }
  svg { display: block; }

  .deck { display: flex; gap: 8px; }
  .left { flex: none; display: flex; flex-direction: column; gap: 6px; }
  .row { display: flex; gap: 6px; }
  .beside { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 6px; }
  .beside > :global(*) { flex: 1 1 0; min-height: 0; }
  .beside .row { gap: 4px; }
  .beside .key.icon { width: 32px; }
  .display { flex: none; }

  /* A stepper reads like a raised key with arrows at its ends. */
  .step { flex: 1 1 0; min-width: 0; display: flex; align-items: stretch; background: var(--surface-raised); border: 1px solid var(--seam); box-shadow: var(--bevel); border-radius: min(var(--r-group), 14px); overflow: hidden; }
  .arr { width: 34px; flex: none; display: grid; place-items: center; color: var(--text-muted); }
  .left .arr { width: 28px; }
  .beside .arr { width: 24px; }
  .arr:active, button.mid:active { background: var(--bg-sunken); }
  .arr:disabled { color: var(--text-disabled); cursor: default; }
  .arr svg { width: 10px; height: 10px; }
  .arr path { fill: none; stroke: currentColor; stroke-width: 1.6; }
  .mid { flex: 1; min-width: 0; display: flex; flex-direction: column; justify-content: center; align-items: center; line-height: 1.15; padding: 0 3px; border-inline: 1px solid var(--seam); }
  .cap { font-size: 10px; color: var(--text-muted); white-space: nowrap; }
  .val { max-width: 100%; font-size: 12.5px; font-weight: 600; color: var(--text-primary); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }

  .key { flex: none; display: inline-flex; align-items: center; justify-content: center; padding: 0 12px; border-radius: min(var(--r-group), 13px); background: var(--surface-raised); border: 1px solid var(--seam); box-shadow: var(--bevel);
    color: var(--text-secondary); font-size: 12px; font-weight: 500; transition: background-color var(--ease), color var(--ease); }
  .key:active { background: var(--bg-sunken); box-shadow: none; }
  .key.on { background: var(--accent-soft); border-color: var(--accent-soft); color: var(--picked-ink); box-shadow: none; }
  .key.live { background: var(--accent); border-color: var(--accent); color: var(--ink-on-accent); box-shadow: none; }
  .key.icon { width: 38px; padding: 0; }
  .key svg { width: 14px; height: 14px; }
  .key path { fill: none; stroke: currentColor; stroke-width: 1.5; stroke-linecap: round; stroke-linejoin: round; }

  /* Pages and what to play: cells in a well. The modes are equal and keep their distance. */
  .pages, .modes { display: flex; gap: 2px; padding: 2px; background: var(--bg-sunken); box-shadow: var(--sunken); border-radius: min(var(--r-group), 13px); }
  .pages { overflow-x: auto; scrollbar-width: none; touch-action: pan-x; }
  .pages::-webkit-scrollbar { display: none; }
  .pages button, .modes button { min-width: 0; border-radius: min(var(--r-cell), 11px); color: var(--text-secondary); font-size: 12px; font-weight: 500; white-space: nowrap; transition: background-color var(--ease), color var(--ease); }
  .pages button { flex: 1 0 auto; padding: 0 10px; }
  .modes { flex: 999 1 0; max-width: 440px; gap: 5px; padding: 3px; }
  .modes button { flex: 1 1 0; padding: 0; }
  .narrow .modes button { font-size: 11.5px; }
  .narrow .strip .icon { width: 33px; }
  .pages button.on, .modes button.on { background: var(--accent-soft); color: var(--picked-ink); }

  .knobs { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); grid-auto-rows: minmax(0, 1fr); gap: 1px; min-width: 0; background: var(--seam); border: 1px solid var(--seam); border-radius: var(--r-card); overflow: hidden; }
  .deck .knobs { flex: 1; }
  .knob { position: relative; min-width: 0; min-height: 0; overflow: hidden; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 1px; padding: 2px 1px; background: var(--panel); touch-action: none; }
  .knob.on { background: color-mix(in srgb, var(--tc) 16%, var(--panel)); }
  .auto { position: absolute; top: 6px; right: 6px; width: 5px; height: 5px; border-radius: 50%; background: var(--text-muted); }
  .trk { fill: none; stroke: var(--bg-sunken); stroke-width: 5; stroke-linecap: round; }
  .arc { fill: none; stroke: var(--tc); stroke-width: 5; stroke-linecap: round; }
  .capc { fill: var(--surface-raised); stroke: var(--seam); }
  .ptr { stroke: var(--text-primary); stroke-width: 2.4; stroke-linecap: round; }
  .kn { font-size: 10.5px; line-height: 1.2; max-width: 96%; color: var(--text-secondary); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .kv { font-size: 11.5px; line-height: 1.2; min-height: 1.2em; font-weight: 500; color: var(--text-primary); white-space: nowrap; }
  .small .kn { font-size: 9.5px; }
  .small .kv { font-size: 10.5px; }
  .empty .kn { color: var(--text-disabled); }

  .strip { display: flex; gap: 6px; }
  .space { flex: 1; }
  .oct { display: flex; align-items: stretch; gap: 2px; }
  .oct .icon { width: 36px; }
  .oct span { min-width: 30px; align-self: center; text-align: center; white-space: nowrap; font-size: 12px; font-weight: 500; color: var(--text-primary); }
  .oct span.named { padding: 0 6px; }
  .oct .icon:disabled { color: var(--text-disabled); cursor: default; }

  .controller > .bed { flex: 1 1 0; }
  .bed { flex: 1; min-width: 0; min-height: 0; display: flex; gap: 8px; }
  .bed.column { flex-direction: column; }
  .side-pads { flex: 0 0 288px; min-width: 0; display: flex; }
  .none { height: 28px; display: flex; align-items: center; justify-content: center; font-size: 12px; color: var(--text-tertiary); }
  @media (prefers-reduced-motion: reduce) { .key, .pages button, .modes button { transition: none; } }
</style>
