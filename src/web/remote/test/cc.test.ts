// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
import test from 'node:test';
import assert from 'node:assert/strict';
import { restoreSliders, controllers } from '../src/lib/cc.ts';

test('independent channels, endpoints and deliberate empty layout survive reconnect', () => {
  const pair = [{ name: 'A', cc: 1, channel: 1, value: 0 }, { name: 'B', cc: 1, channel: 16, value: 127 }];
  assert.deepEqual(restoreSliders(JSON.stringify(pair)), pair);
  assert.deepEqual(restoreSliders('[]'), []);
});

test('reject reserved CCs and recover safely from corrupt settings', () => {
  for (const n of [6, 38, 96, 98, 101, 120, 127]) assert.ok(!controllers.includes(n));
  for (const bad of [{ channel: 0 }, { channel: 17 }, { cc: 6 }, { value: 128 }, { value: 1.5 }]) {
    const saved = [{ ...restoreSliders('')[0], ...bad }];
    assert.deepEqual(restoreSliders(JSON.stringify(saved)), restoreSliders('{'));
  }
});
