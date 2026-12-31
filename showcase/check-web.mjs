// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// Opens every page of the web gallery in Chrome, Edge, Firefox and Safari's engine (specs/157
// SC-007), served as plain files from a folder below the root, as a static host would.
//
//   npm install --no-save playwright && npx playwright install chrome msedge firefox webkit
//   node showcase/check-web.mjs <published wwwroot> <folder for pictures> [browser…]

import { createServer } from 'node:http';
import { mkdir, readFile, writeFile } from 'node:fs/promises';
import { extname, join, resolve, sep } from 'node:path';
import { chromium, firefox, webkit } from 'playwright';

const [root, pictures, ...only] = process.argv.slice(2);
const browsers = {
  chrome: () => chromium.launch({ channel: 'chrome' }),
  edge: () => chromium.launch({ channel: 'msedge' }),
  firefox: () => firefox.launch(),
  safari: () => webkit.launch(),
};
const types = { '.html': 'text/html', '.js': 'text/javascript', '.wasm': 'application/wasm', '.json': 'application/json' };
const base = '/some/folder/';

// A build machine has no graphics card. Avalonia then says that it cannot use WebGL and draws in
// software, and WebKit warns about a question on the card's name.
const withoutGpu = /^Failed to create render target for mode [23] |WEBGL_debug_renderer_info not enabled/;

const server = createServer(async (request, response) => {
  const path = decodeURIComponent(new URL(request.url, 'http://x').pathname);
  try {
    if (!path.startsWith(base)) throw new Error('outside');
    const wanted = resolve(root, path.slice(base.length) || 'index.html');
    if (!wanted.startsWith(resolve(root) + sep)) throw new Error('outside');
    const file = await readFile(wanted);
    response.writeHead(200, { 'content-type': types[extname(path) || '.html'] ?? 'application/octet-stream' }).end(file);
  } catch { response.writeHead(404).end(); }
});
await new Promise(done => server.listen(0, '127.0.0.1', done));
const address = `http://127.0.0.1:${server.address().port}${base}`;

async function check(name) {
  const problems = [];
  const browser = await browsers[name]();
  try {
    const page = await browser.newPage({ viewport: { width: 1180, height: 780 } });
    page.on('pageerror', error => problems.push(`error: ${error.message}`));
    page.on('console', line => { if (line.type() === 'error' && !withoutGpu.test(line.text())) problems.push(`console: ${line.text()}`); });
    page.on('response', r => { if (r.status() >= 400) problems.push(`${r.status()}: ${r.url()}`); });
    const settled = () => page.waitForFunction(() => document.documentElement.dataset.state !== 'loading', null, { timeout: 90_000 });
    const picture = async label => {
      const image = await page.screenshot();
      await writeFile(join(pictures, `${name}-${label}.png`), image);
      return image.toString('base64');
    };

    const began = Date.now();
    await page.goto(address);
    await settled();
    const state = await page.evaluate(() => document.documentElement.dataset.state);
    if (state !== 'ready') { await page.waitForTimeout(500); await picture('failed'); throw new Error(`it is ${state}`); }
    const seconds = ((Date.now() - began) / 1000).toFixed(1);

    // Every page: its name is in the title and it does not look like any other page.
    const pages = await page.evaluate(() => globalThis.gallery.pages);
    const seen = new Map();
    for (const target of pages) {
      await page.evaluate(hash => { location.hash = hash; }, target);
      await page.waitForFunction(hash => document.title.toLowerCase().replaceAll(' ', '-').startsWith(`${hash}-·`), target, { timeout: 10_000 });
      await page.waitForTimeout(400);
      const image = await picture(target);
      if (seen.has(image)) problems.push(`${target} looks the same as ${seen.get(image)}`);
      seen.set(image, target);
    }
    if (pages.length < 10) problems.push(`only ${pages.length} pages`);

    // A click in the page list opens a page, and the address follows it.
    await page.mouse.click(100, 297);
    await page.waitForFunction(() => location.hash === '#buttons' && document.title.startsWith('Buttons'), null, { timeout: 10_000 })
      .catch(() => problems.push('a click in the page list did not open Buttons'));

    await page.setViewportSize({ width: 390, height: 780 });
    await page.waitForTimeout(600);
    await picture('narrow');

    // Without its files it says that it cannot start.
    const broken = await browser.newPage();
    await broken.route('**/dotnet.js', route => route.abort());
    await broken.goto(address);
    await broken.waitForFunction(() => document.documentElement.dataset.state === 'failed', null, { timeout: 20_000 });
    if (!await broken.getByText('could not start').isVisible()) problems.push('no message when it cannot start');
    console.log(`  [${problems.length ? 'FAIL' : 'PASS'}] ${name} ${browser.version()}: ${pages.length} pages, started in ${seconds} s`);
  } catch (error) {
    problems.push(error.message);
    console.log(`  [FAIL] ${name}`);
  } finally { await browser.close(); }
  for (const problem of new Set(problems)) console.log(`         ${problem}`);
  return problems.length === 0;
}

await mkdir(pictures, { recursive: true });
let good = true;
for (const name of only.length ? only : Object.keys(browsers)) {
  try { good = await check(name) && good; } catch (error) { good = false; console.log(`  [FAIL] ${name}: ${error.message}`); }
}
server.close();
console.log(good ? 'WEB SHOWCASE OK' : 'WEB SHOWCASE FAILED');
process.exit(good ? 0 : 1);
