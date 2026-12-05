# Contract: UI

Follows [`DESIGN.md`](../../../DESIGN.md) and the `nota-design` skill; extends spec 098's panel
([098 contracts/ui.md](../../098-assistant-panel/contracts/ui.md)).

## Preferences ▸ Assistant (new page, `PreferencesWindow.Assistant.cs`)

1. **Source** — segmented: *Search only* · *Ollama* · *OpenAI-compatible* · *Bundled model*
   (US4; until that slice lands, the last item is absent).
2. **Address** — text box, pre-filled for Ollama; examples line for OpenAI-compatible
   (`http://localhost:1234` LM Studio, `http://localhost:8080` llama-server). Badge right of it:
   *On this computer* / *Not on this computer* (+ *Unencrypted* for remote `http`).
3. **Key** — password box, optional; shows `••••last4` once stored; *Forget key*. Hidden for Ollama
   unless the address is remote.
4. **Connect** / **Refresh** — status line: *Connected · N models* / plain error (contracts/
   model-servers.md error kinds).
5. **Models** — searchable list: name, size, family · parameters · quantisation, context, a
   *Tools* tag (yes / no / unknown); radio-select = active model. Empty state per US1 #5. When
   the server can't list, a text box *Model name*.
6. US4 rows (Assistant entry in the model store) live on the existing **Models** page.

Remote confirmation dialog (R10) on the first request to a new non-loopback host: what is sent
(questions, manual sections, results of the project tools), where, *Allow* / *Cancel*.

## Panel header (extends 098)

- **Model picker** (dropdown): connected server's models + *Search only*; current name shown;
  *Settings…* item opens Preferences ▸ Assistant. No server configured → a link *Connect a model…*.
- **Chats** button → list of the project's chats (title, relative time); rename / delete per row;
  *New chat*. 098's *Clear* becomes *New chat*.

## Conversation (extends 098)

- Streaming reply with a caret; **Stop** replaces Send while a turn runs.
- **Tool step**: one row, collapsed: icon by safety, tool name, short result (`✓ 3 ms` / `✕ error`);
  expanded: arguments and result as formatted JSON (MarkdownView code blocks), copyable.
- **Confirmation card** (Destroy): what the call will affect, in plain words from the tool name +
  arguments (e.g. *Delete track "Bass"*), buttons *Allow* · *Allow for this request* · *Deny*.
  Keyboard: Return = Allow, Esc = Deny.
- **Fallback note** under a search-only reply: *The model didn't answer (reason) — here is what the
  manual says.*
- **Compaction marker**: thin divider *Earlier messages summarised for the model*.
- **Working state**: while a turn runs in Act mode, a slim bar *Assistant is editing — Undo stops
  it* above the input.

## Input

- **Ask / Act** switch left of Send, per chat, default Act; tooltip explains. Disabled (Ask) and
  noted while recording.

## Strings

`assistant.model.*`, `prefs.assistant.*` in `Localization/en.json` (+ RU through nota-translations).
