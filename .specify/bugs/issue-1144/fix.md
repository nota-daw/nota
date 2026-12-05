# Fix for the Aurora parity smoke check

- Date 2026-12-02
- Status applied
- [Assessment](assessment.md)

The Aurora fixture now renders 768 blocks and holds all 12 notes for the full window. It compares PCM bytes and requires finite, audible output and positive worker CPU time. The result reports the exact worker delta and the independent parity and finite checks. `--poly-voice-parity` runs the existing Aurora, Twin, and Consort voice-batch checks in isolation.
