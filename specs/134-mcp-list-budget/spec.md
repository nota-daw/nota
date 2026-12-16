<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# MCP tool list budget

Part of [#1171](https://github.com/nota-daw/nota/issues/1171), item 5.

As a contributor, I want the smoke run to show the size of the built-in tool
list so I can see when a change increases the context required for discovery.

1. Report the number of listed tools, the compact UTF-8 size of all protocol
   result pages and the byte limit. Include schemas and safety annotations.
2. Pass at the limit. Fail above it with a diagnostic that gives the overage.
3. Keep the existing catalog parity and invocation checks. The measurement
   uses the test server without user scripts and leaves client behavior intact.

HTTP framing, JSON-RPC IDs and model-specific tokenization are outside scope.
Tool grouping, plug-in profiles and migrations can ship separately.
