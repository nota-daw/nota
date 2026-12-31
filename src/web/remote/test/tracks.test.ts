// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
// The track list (src/lib/tracks.ts, specs/163): groups are in it, their members under them.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { depths, openable, silent } from '../src/lib/tracks.ts';
import type { Track } from '../src/lib/types.ts';

const t = (id: number, kind: Track['kind'], grp = 0): Track => ({ id, name: `T${id}`, color: '', kind, dev: '', grp });
const tracks = [t(1, 'drum'), t(2, 'group'), t(3, 'inst', 2), t(4, 'group', 2), t(5, 'audio', 4), t(6, 'return')];

test('groups can be opened, returns cannot', () => {
  assert.deepEqual(openable(tracks).map((x) => x.id), [1, 2, 3, 4, 5]);
});

test('members sit one step under their group, nested ones two', () => {
  assert.deepEqual(depths(tracks), { 1: 0, 2: 0, 3: 1, 4: 1, 5: 2, 6: 0 });
});

test('a ring of groups ends', () => {
  assert.deepEqual(depths([t(1, 'group', 2), t(2, 'group', 1)]), { 1: 1, 2: 1 });
});

test('audio tracks and groups have nothing to play', () => {
  assert.deepEqual(tracks.map(silent), [false, true, false, true, true, false]);
  assert.equal(silent(null), false);
});
