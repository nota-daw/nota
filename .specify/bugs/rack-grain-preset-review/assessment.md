# Bug Assessment: Rack and Grain preset review

- **Slug**: rack-grain-preset-review
- **Assessed**: 2026-11-29
- **Source**: https://github.com/nota-daw/nota/pull/1104 (github.com, allowlisted)
- **Approved issue**: #1044

Grain can play after project reload while its next preset loses the sample reference. A missing rack sample also prevents recall of later Grain chains. Review identified four related paths: the effect rack's legacy parameter fallback is bypassed, the new-track rack blob is applied twice, rack chain insertion addresses the parent rack, and user Grain preview ignores the saved sample.

Use the bundled Grain sample path on project reopen and share Grain sample selection between recall and preview. Use the nested rack proxy for nested Drum Rack preset recall, keep loading the other sample entries after an error, let legacy effect rack documents through the normal parameter path, and restrict Twin state handling to Twin.
