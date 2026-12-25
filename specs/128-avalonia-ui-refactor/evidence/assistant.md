# The Assistant's requests and Show me · 052

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/052-assistant/spec.md) · [Plan](../slices/052-assistant/plan.md) · [Tasks](../slices/052-assistant/tasks.md)

A confirmation is answered once or cancelled with its request. An outline goes with its control.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| Whether a request runs or stops, and the confirmation it waits for | AssistantRequest (new) | AssistantTests, AssistantUiChecks |
| Which answer a key or a button gives | ConfirmationCard | AssistantUiChecks |
| Whether a Return is an auto-repeat | HeldReturn (new) | AssistantUiChecks |
| Whether a call runs, after the answer | ToolExecutor | AssistantToolTests (smoke) |
| Which step Show me is on, and when it ends | ShowMeController | AssistantUiChecks |
| Which control is outlined, and until when | HighlightAdorner | AssistantUiChecks |

AssistantUiChecks (`--assistant-turn`) existed but no build script ran it. All three do now.

## Cases

1. **Once.** A stand-in responder asks for two confirmations in a row, as the real one does. Return, Escape, and
   Return or Space on each button give one answer each. A second answer to the same card, or one after
   the request was stopped, does nothing.
2. **Cancel.** Stop closes the card and cancels the call. Showing another chat ends Show me. The outline is
   not drawn while its control is hidden, and goes when the control does.

## Defects

16 of 38 checks failed on the base. Several share a cause.

- The theme turns keyboard focus off for buttons, so the card never had the keyboard. Return and Escape did
  nothing, although the specification of the card names them. Show me's Next and Back had the same fault.
- The outline stayed on screen over other content when the user switched the view.
- Removing an outlined control left the outline in the window's adorner layer.
- Show me went on with the steps of a chat that was no longer shown.

With the keyboard working, three more rules were needed. They are part of the fix:

- Return on Deny denies. The card used to read every Return as Allow.
- A Return that is held since the card before, or since the message, does not answer.
- The card takes the keyboard only from an empty message field or when nothing has it. Otherwise a Return
  meant for the transport or for a line of text would allow a deletion.

## Kept as it is

- Only one request runs at a time, and the next confirmation is asked after the one before is answered.
- Show me is not tied to a running request: the user starts it from a finished reply, so Stop leaves it.

## Timing

Not measured. The outline follows its control on layout passes only while it is shown.
