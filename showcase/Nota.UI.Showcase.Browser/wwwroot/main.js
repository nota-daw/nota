// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// Starts the gallery and says so when it cannot. data-state on <html> is loading, ready or failed;
// showcase/check-web.mjs waits for it.
const page = document.documentElement;

// The app calls opened (Program.cs).
const gallery = globalThis.gallery = {
  opened(name, address) {
    document.title = `${name} · Nota.UI Showcase`;
    if (location.hash !== `#${address}`) history.replaceState(null, '', `#${address}`);
  },
};

try {
  // Imported here, not at the top, so that a missing or blocked file is caught too.
  const { dotnet } = await import('./_framework/dotnet.js');
  const { getAssemblyExports, getConfig, runMain } = await dotnet.create();
  const name = getConfig().mainAssemblyName;
  await runMain(name, []);

  // What follows # in the address is the open page: index.html#meters.
  const { Program: app } = await getAssemblyExports(name);
  const open = () => app.Open(decodeURIComponent(location.hash.slice(1)));
  addEventListener('hashchange', open);
  open();
  gallery.pages = app.Pages();
  page.dataset.state = 'ready';
} catch (error) {
  console.error(error);
  document.getElementById('say').textContent =
    'The Showcase could not start. It needs a current version of Chrome, Edge, Firefox or Safari.';
  page.dataset.state = 'failed';
}
