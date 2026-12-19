# File browsing · #1247 · 020

Base 79e02bd3f, fix 7ed55e388, candidate c658f80be. macOS on Apple M4 Max,
Release .NET 10. BrowserView.Files retains picker, path bar and selection UI.
SampleFolderUi retains its dialogs and BrowserTabMemory its tab choice.

F1_OlderFolderCannotPublishAfterANewerListing deliberately completes the first
read last. Only Empty from the second request publishes. FolderListing owns
cancellation, enumeration and publication eligibility. BrowserViewModel retains
the ListBrowse entry point, index enrichment, filtered list reset and selection.
F2_RemovingTheLocationIgnoresAnOutstandingRead verifies cancellation independent
of file system timing. Both passed in FileBrowseTests. The existing --browser-files
runner retains its real directory ordering, unreadable, empty and navigation tests.

F2 in --similar-search pauses a controlled decoder during its first Step, clears
the selection, then releases that block. It waits for Dispose before shutdown
and checks that the worker never requests a second block. Removing the worker's
generation check made F2 fail even though SetItem still advanced the generation.
The player uses AudioImport for normal playback previews. The test substitutes
only the decoder and exercises the same background loop and disposal path.
CHANGELOG records the correction. BrowserViewModel's ceiling falls by 37.

## Verification on macOS

Release platform checks on Apple M4 Max. Linux and Windows were not run locally.

~~~text
100% tests passed out of 61
Passed!  - Failed:     0, Passed:   207, Skipped:     0, Total:   207, Duration: 141 ms - Nota.UnitTests.dll (net10.0)
Architecture: 1582 keys, 0 above candidate limits
SMOKE TEST PASSED
DEFAULT SCAN PATHS UPGRADE PASSED
~~~
Full platform build passed. Converged for this package.
