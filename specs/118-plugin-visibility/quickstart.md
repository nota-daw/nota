<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Verify

1. Run `./scripts/build.sh` and start Nota with a catalogue containing both VST2 and
   VST3 versions of the same instrument.
2. Add the VST2 instrument to a project and save it. In Settings → Plug-ins, uncheck
   VST2 and confirm the browser, palette and replace menu hide it. Reopen the project
   and verify the original instrument and state. Re-enable it in Settings.
3. Move VST3 to the top of Format priority. Review duplicates, cancel once, then review
   again and confirm. Check the preview and the resulting checkbox states.
4. Rescan and restart. Check that checkbox states and the order remain in effect.
5. Check a long catalogue at the default window size and the Studio light and dark themes.
6. Scroll the catalogue or a long duplicate preview to either end with the cursor
   over the rows. Keep scrolling and verify the Settings page stays in place.
   Move the cursor outside the table and confirm that the page scrolls.
