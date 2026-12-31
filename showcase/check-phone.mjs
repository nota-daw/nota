// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// Goes through every page of the gallery on the Android emulator or iOS simulator that is running:
//   node showcase/check-phone.mjs android <the .apk> <folder for pictures>
//   node showcase/check-phone.mjs ios <the .app> <folder for pictures>
// The app walks by itself (Nota.UI.Showcase/Tour.cs) and says what it finds. This script takes the
// pictures and, on Android, drags with a finger. A simulator has no command for a finger.

import { execFileSync, spawn } from 'node:child_process';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { createInterface } from 'node:readline';

const [platform, app, pictures] = process.argv.slice(2);
const id = 'org.nota.ui.showcase';
const limit = platform === 'ios' ? 420_000 : 150_000;
const taken = mkdtempSync(join(tmpdir(), 'tour-'));   // on iOS a file here tells the app that its picture is taken
const run = (tool, ...args) => execFileSync(tool, args, { maxBuffer: 1 << 26, stdio: ['ignore', 'pipe', 'inherit'] });

const phones = {
  android: {
    start() {
      // A phone that has just started still opens its home screen, which would cover the gallery.
      run('adb', 'shell', 'for i in $(seq 60); do dumpsys activity activities | grep -i topResumedActivity | grep -qi launcher && break; sleep 1; done');
      run('adb', 'install', '-r', app);
      run('adb', 'logcat', '-c');
      const log = spawn('adb', ['logcat', '-v', 'raw', '-s', 'NotaShowcase:I'], { stdio: ['ignore', 'pipe', 'inherit'] });
      console.log(run('adb', 'shell', 'am', 'start', '-W', '-n', `${id}/.MainActivity`, '--es', 'tour', '1').toString().trim());
      return log;
    },
    picture: file => writeFileSync(file, run('adb', 'exec-out', 'screencap', '-p')),
    drag: (x, y) => run('adb', 'shell', 'input', 'swipe', x, String(y), x, String(y - 180), '700'),
    trouble: () => run('adb', 'logcat', '-d', '-b', 'main,system,crash', 'AndroidRuntime:E', 'DOTNET:*', 'monodroid:W', 'mono-rt:E', 'ActivityManager:I',
      'ActivityTaskManager:I', '*:F').toString() + run('adb', 'shell', `dumpsys activity activities | grep -iE "ResumedActivity|${id}" | head -20; true`).toString(),
    stop: () => run('adb', 'shell', 'am', 'force-stop', id),
  },
  ios: {
    start() {
      run('xcrun', 'simctl', 'install', 'booted', app);
      return spawn('xcrun', ['simctl', 'launch', '--console-pty', 'booted', id],
        { stdio: ['ignore', 'pipe', 'inherit'], env: { ...process.env, SIMCTL_CHILD_NOTA_SHOWCASE_TOUR: taken } });
    },
    picture: file => run('xcrun', 'simctl', 'io', 'booted', 'screenshot', '--type=png', file),
    trouble: () => run('xcrun', 'simctl', 'spawn', 'booted', 'log', 'show', '--last', '3m', '--style', 'compact',
      '--predicate', 'process CONTAINS "Showcase" AND messageType >= 16').toString().split('\n').slice(-80).join('\n'),
    stop: () => run('xcrun', 'simctl', 'terminate', 'booted', id),
  },
};

const phone = phones[platform];
if (!phone || !app || !pictures) { console.error('usage: check-phone.mjs android|ios <app> <folder>'); process.exit(2); }
mkdirSync(pictures, { recursive: true });
let failures = 0, pages = 0, done = false;
const check = (ok, what) => { if (!ok) failures++; console.log(`  [${ok ? 'PASS' : 'FAIL'}] ${what}`); };
const pose = platform === 'ios' ? 120_000 : 6000;   // how long the app holds a page for its picture (Tour.Pose, Posed on iOS)
const picture = name => phone.picture(join(pictures, `${platform}-${name}.png`));

picture('before');   // the first picture after a phone starts can take ten seconds and would show a later page
rmSync(join(pictures, `${platform}-before.png`));
const log = phone.start();
const timer = setTimeout(() => log.kill(), limit);
for await (const raw of createInterface({ input: log.stdout })) {
  const line = raw.trim(), at = line.indexOf('TOUR ');   // iOS puts the time and the app's name before it
  if (at < 0) { if (platform === 'ios' && line) console.log('  ' + line); continue; }
  const [word, ...rest] = line.slice(at + 5).split(' ');
  const text = rest.join(' ');
  if (word === 'PASS' || word === 'FAIL') { check(word === 'PASS', text); if (text.startsWith('page ')) pages++; }
  else if (word === 'SHOT') {
    const began = Date.now();
    picture(rest[0]);
    const took = Date.now() - began;
    writeFileSync(join(taken, `${rest[0]}.taken`), '');
    if (took > pose) check(false, `the picture ${rest[0]} came too late to show its page (${took} ms)`);
  }
  else if (word === 'FINGER' && phone.drag) phone.drag(rest[1], Number(rest[2]));
  else if (word === 'AFTER' && phone.drag) {
    const [name, , before, after, , offset] = rest;
    if (name === 'knob') check(before !== after && offset === '0', `a finger turns the knob and the page stays (${before} to ${after}, page at ${offset})`);
    else check(Number(offset) > 0, `a finger beside the controls scrolls the page (to ${offset})`);
  }
  else if (word === 'DONE') { done = true; break; }
}
clearTimeout(timer);
if (!done) {
  try { picture('stopped'); } catch { /* the phone may be gone */ }
  try { console.log(phone.trouble().split('\n').slice(-200).join('\n')); } catch (e) { console.log(`no log from the phone: ${e.message}`); }
}
check(done, 'the app got to the end of the walk');
check(pages === 15, `all pages opened (${pages})`);
try { phone.stop(); } catch { /* it has ended */ }
log.kill();
console.log(failures ? `${platform.toUpperCase()} SHOWCASE: ${failures} FAILED` : `${platform.toUpperCase()} SHOWCASE OK`);
process.exit(failures ? 1 : 0);
