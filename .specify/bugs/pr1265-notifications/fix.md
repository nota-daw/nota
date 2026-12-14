# Fix for #1211, PR #1265

## Summary and changes
MidiLearnService shares ObserveIncoming between the normal queue and matched controller messages. Controller dispatch calls it once after applying all mappings. Unmapped surface messages remain private to their profiles.

## Tests added
Extended the headless MiniLab test with incoming event payloads, recent control counts, zero-valued CCs, multiple targets, unmatched controls and note releases.

## Local verification
Before the change, three new checks failed while display readback passed. See test.md for the rerun.

## Deviations from assessment
None.

## Follow-ups
Confirm CI on the updated commit.
