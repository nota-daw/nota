# Quickstart: validating the Assistant model

## Automated (every build)

`scripts/build.sh` (or `build-linux.sh` / `build-win.ps1`) runs the full smoke test, which now
includes `--assistant-model`. It needs no real model: an in-process fake server speaks both
protocols ([contracts/model-servers.md](contracts/model-servers.md)) with scripted replies.

```powershell
dotnet run --project tests/Nota.SmokeTest -- --assistant-model
```

Covers: address normalisation and loopback test; list/describe/chat parsing for both
protocols, including split SSE tool-call fragments; error kinds; key never in settings or logs
(SC-007); tool catalog ↔ MCP `tools/list` parity; every tool has `[ToolSafety]` and name rules;
schema validation and refusals; one Undo per request over a scripted 4-call request; Destroy
asks, *Allow for this request* covers the rest of the request only; Ask mode offers no
Change/Destroy tool; recording ⇒ search-only; fallback on timeout/500/empty reply (SC-005);
citations → links, foreign links stripped; chat files save/load/rename/delete, re-key on first
save, damaged file skipped; compaction triggers at the budget.

## Manual (with real servers)

Prerequisites: Ollama with `qwen2.5:7b-instruct` and `llama3.2:3b` pulled; LM Studio or
`llama-server --jinja` serving one model.

1. Preferences ▸ Assistant ▸ Ollama ▸ Connect → both models listed with size and *Tools: yes*;
   pick 7B; panel header shows it (US1 #2–3). Restart Nota → still active.
2. Stop Ollama, press Refresh → "couldn't reach …" (US1 #4). Start it again.
3. Ask "как сделать сайдчейн баса от бочки?" → Russian answer streams, ends with manual links,
   Show me present (US2 #1–2). Stop Ollama mid-answer → next question gets the search-only reply
   with the note (US2 #4).
4. Open the demo project `tests/Nota.SmokeTest/Fixtures/assistant-demo` (added in slice 4). Act: "add a compressor to the bass and sidechain
   it from the kick" → tool steps appear, compressor added with sidechain; one Ctrl+Z removes all
   of it (US3 #1–3).
5. "delete all clips on the Pad track" → confirmation card; *Allow for this request* → remaining
   deletions run without asking; next request asks again (US3 #4).
6. Switch to Ask, "mute the drums" → no change; reply suggests Act (US3 #8).
7. Start recording, ask anything → search-only reply, no tools (US3 #6).
8. Chats → New chat; reopen the previous chat; follow-up "now make it louder" in it works
   (FR-026). Move the project folder, reopen → chats still listed (FR-025).
9. OpenAI-compatible ▸ `http://localhost:1234/v1` ▸ Connect → list; set a remote address
   (another machine) → *Not on this computer* badge; first request asks to confirm (FR-006).
10. Play a busy project while 4–5 run → no new dropouts in the engine's xrun counter (SC-006).

## Evaluation (SC-003, SC-004)

```powershell
dotnet run --project tests/Nota.SmokeTest -- --assistant-model-eval http://localhost:11434 qwen2.5:7b-instruct
```

Runs spec 098's 40 questions and the 20-task action set (`tests/Nota.SmokeTest/Fixtures/
assistant-tasks.json`) against a live server and prints pass rates; not part of the gate.
US4's runtime benchmark reuses it with the bundled runtime.
