<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Select MCP toolsets at launch

Issue [#1171](https://github.com/nota-daw/nota/issues/1171), item 3.

As an external MCP client user, I can launch Nota with only the tool groups
needed for a session. My existing launch command keeps the full catalog.

- Accept a comma-separated selection in `--mcp-toolsets=`. Include core in
  every selection. Treat empty, repeated flags and unknown names as errors.
- Restrict both listing and execution on the HTTP server. Retain feature
  gates, safety annotations and the existing server enable switch.
- Only subscribe to user-defined tools when scripting is selected and
  enabled. Do not narrow the in-process assistant.
- Keep selection static for the process. Runtime toolset switching and
  saved preference changes are outside this increment.
