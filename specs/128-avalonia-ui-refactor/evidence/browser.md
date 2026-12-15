# 006 · Similar sample search

[Spec](../slices/006-search/spec.md) · [Tasks](../slices/006-search/tasks.md) · [Issue #1247](https://github.com/nota-daw/nota/issues/1247)

## Reproduction on 316e8df33766c1a6d08b9867b26af3cd3dc36557

Inject ControlledSampleIndex through the existing BrowserViewModel constructor. Start A, await its start signal, perform the second action, then release A. Use a temporary folder with a source WAV entry. Each synchronous index call has its own bounded release signal. The original implementation failed 9 of 13 controlled cases.

| Case | Second action and completion | Observed on develop | Expected |
|---|---|---|---|
| B1 | Complete B with a hit, then finish A with a hit, no hits or an exception | A replaces B or propagates IOException | Keep B's rows, reference and status |
| B2 | Clear the first pending search directly or clear a visible anchor while its replacement runs | A restores similar mode in both cases | Keep folder rows |
| B3 | Complete current A with no hits | Empty rows, anchor A and count zero | Preserve the localized empty feedback |
| B4 | Apply a replacement tree or reveal an existing sample, then complete A or throw | A replaces the context or leaks the exception | Preserve the applied context |
| B4 controls | Reveal a missing sample or finish a folder listing | A publishes normally | Keep the pending generation |
| Current failure | Throw IOException from Similar | The model propagates the exception to an async void handler | Prevent the exception escaping the UI and preserve the last committed list |

ShowSimilarAsync unconditionally applied the worker's hits. ClearSimilar returned before resetting anything without an anchor. ApplySampleTree and RevealSample cleared only the existing rows. BrowserView.ShowSimilar wrote the pending label before awaiting a count, then refreshed chips and status for every completion. The dispatcher exception handler in App handles a specific layout error only. No browser disposal hook existed. The original active failure test passed by asserting the exception. The correction uses the existing analysis-failure message.
