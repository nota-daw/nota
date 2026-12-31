// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
// The tracks a phone can open, as its track list shows them (specs/163).
import type { Track } from './types.ts';

/** Every track but the returns: a group has no instrument, but it has a chain, a level and a display. */
export function openable(tracks: Track[]): Track[] {
  return tracks.filter((t) => t.kind !== 'return');
}

/** Nothing to play on Keys, Pads or CC: an audio track or a group. */
export function silent(t: Track | null | undefined): boolean {
  return t?.kind === 'audio' || t?.kind === 'group';
}

/** How many groups each track sits in, by id (a broken ring of groups stops at the first repeat). */
export function depths(tracks: Track[]): Record<number, number> {
  const byId = new Map(tracks.map((t) => [t.id, t]));
  const out: Record<number, number> = {};
  for (const t of tracks) {
    const seen = new Set([t.id]);
    let p = byId.get(t.grp);
    while (p?.kind === 'group' && !seen.has(p.id)) {
      seen.add(p.id);
      p = byId.get(p.grp);
    }
    out[t.id] = seen.size - 1;
  }
  return out;
}
