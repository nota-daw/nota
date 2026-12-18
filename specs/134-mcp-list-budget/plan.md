<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Verification plan

Use the MCP SDK in the existing assistant parity smoke test. Follow cursors
and sum each result serialized with the SDK JSON options. Reject repeated
cursors. Keep measurements local to the test process. No new dependencies,
audio-thread work, server changes or separate CI jobs are required.

Run Nota.SmokeTest with `--assistant-model` to establish the baseline.
Check that a deliberately smaller budget fails and restore the reviewed
limit. The same tests run in the default smoke suite on all three platforms.

## Proposed limit

Windows Release at `22622ff6` listed 405 tools using 261,661 bytes.
264 KiB (270,336 bytes) leaves 8,675 bytes for small additions. A change
above that should first check for redundant descriptions and schemas.
Document the measured delta and rationale for any proposed increase.
