// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// Starts the gallery and says so when it cannot. data-state on <html> is loading, ready or failed;
// showcase/check-web.mjs waits for it.
const page = document.documentElement;

try {
  // Imported here, not at the top, so that a missing or blocked file is caught too.
  const { dotnet } = await import('./_framework/dotnet.js');
  const { getAssemblyExports, getConfig, runMain } = await dotnet.create();
  const name = getConfig().mainAssemblyName;
  await runMain(name, []);

  // What follows # in the address is the open page: index.html#meters.
  const { Program: gallery } = await getAssemblyExports(name);
  const open = () => { document.title = `${gallery.Open(decodeURIComponent(location.hash.slice(1)))} · Nota.UI Showcase`; };
  addEventListener('hashchange', open);
  open();
  globalThis.galleryPages = gallery.Pages();
  page.dataset.state = 'ready';
} catch (error) {
  console.error(error);
  document.getElementById('say').textContent =
    'The Showcase could not start. It needs a current version of Chrome, Edge, Firefox or Safari.';
  page.dataset.state = 'failed';
}
