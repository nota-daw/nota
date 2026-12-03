# Implementation plan

Add MCP tools for finding Serum 2 tracks, inspecting a page of parameters, and setting one named control. Reuse the engine's hosted identity, load status, parameter metadata and undoable write path. Keep identity and mapping rules in the MCP layer.

Use the observed instrument identity and require the expected stable ID and host name to agree before editing. Unknown identities and stale mappings get explicit errors. Expose step labels where supplied and keep normalized values as the write contract.

Host parameter access covers oscillator position and level, filter frequency, envelope and LFO settings, macro values and glide. Wavetable files, custom LFO shapes, modulation destinations, macro assignments and FX chain membership/order use separate plugin structures. The available host state is an opaque snapshot. No supported field-level state editing path was established for this scope.

Verify with automated mock-host tests and a newly loaded local Serum 2 instance. Update the English and Russian MCP pages and the release tracking files.
