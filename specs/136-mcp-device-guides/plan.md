<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Plan

Extract the existing reference text by built-in kind. Serve the same managed
data through a resource template and the reserved guide ID -1. No new
dependencies or engine changes. The static resource needs no session state.
The tool fallback uses the current device kind on the dispatch thread.

Check resource discovery and reading over loopback, unsupported IDs, matching
tool results and legacy text reads. Compare compact UTF-8 tool lists using
the Phase 1 parity test against develop 22622ff6.

## Windows Release measurements

The 405-tool smoke catalog fell from 261,661 to 249,263 compact UTF-8 bytes
on the same base, saving 12,398 bytes (4.7%). This compares tools/list pages
only. A guide lookup adds a separate request and returns one device's text.
The measurement excludes the separate plug-in adapter branch.
