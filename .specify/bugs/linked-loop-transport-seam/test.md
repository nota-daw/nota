# Linked MIDI repeat transport seam verification

The focused Windows live-record suite reproduced the hanging note before the fix at beats 3.5 and 4.0. Both cases passed afterward with zero measured RMS in the silent part of the new pass. Existing live-key, chase and tail checks also passed.

The full Windows build, smoke suite, scanner checks, piano-roll viewport test, and focused Arrangement loop suite passed.

For the inactive-loop follow-up, the live key dropped from 0.0288 RMS to silence before the fix. Afterward it stayed at 0.0288 RMS through the wrap. Both active-repeat release cases still passed.

For the deactivation follow-up, the new test reproduced audio continuing through the old and new passes. After the fix it measured zero RMS both before and after the wrap. The inactive-repeat/live-key and both active-repeat seam checks also passed.

The full Windows build and smoke suite passed on the deactivation follow-up.
