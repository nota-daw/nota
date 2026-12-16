<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Plan and acceptance checks

Extend get_plugin_params and set_plugin_param with optional arguments.
Keep profile matching in managed MCP code. Resolve the live host index
inside the existing dispatched mutation after the load and identity checks.
No new dependency or processing on the audio thread.

Use synthetic descriptors to check matching, shifted indices, stale IDs,
ambiguous mappings and unsupported controls. Run the assistant smoke suite
to check catalog parity, unchanged tool count and slot replacement handling.
Real plug-in verification remains separate from fixture coverage.

Run `Nota.SmokeTest --plugin-profile-serum <plugins.xml>` with one scanned
Serum 2 instrument in the catalog. The check copies the catalog into a
temporary directory, creates a disposable track and verifies state equality
after inspection, filtered pagination, writes, readback and undo.
Windows with Serum 2.1.5 exposed 2,623 parameters and passed all 30 mappings.
