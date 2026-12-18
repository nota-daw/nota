# 021 · Browser library

Compared 4e6ef9e68 with 05043c510. BrowserViewModel previously flattened both
trees and posted project metadata itself. LibraryRows now projects folders and
eligible leaves before the view model replaces each list in a batch.
ProjectSummaryRefresh captures the rows for that rebuild and checks cancellation
again at dispatch. The selected row remains independent of metadata arrival.

- SC-001 · L1_ReindexKeepsExpansionAndActiveSampleFilter hides the unmatched file
  after reindex and shows it in the expanded folder after the filter clears.
  L2_PresetSearchDoesNotPersistExpansion checks leaf and parent matches.
  B1–B4 cover superseded queries, cancellation, empty results, rebuild and reveal.
- SC-002 · ProjectSummaryTests checks metadata, unreadable projects, sorting and
  open markers. BrowserView.Projects retains row interaction and rendering.
  BrowserView and MainWindow.Browser keep controls, host actions and focus.
  TagEditorWindow retains tag input. Saved-device actions and rows use their
  own source and do not own sample expansion. No labels or saved formats change.

macOS arm64 Release passed 61 native tests, 220 managed tests, headless B1–B4
and scoped architecture (3 files, 3 keys, no excess, BrowserViewModel 1044 → 994).
The full smoke run had one failure. Overload reached 11 late blocks within 50 ms
(limit 4). A separate --perf run passed with 0 and all plugin scans passed.
T006 remains open for a clean combined run. No audio code or thresholds changed.
