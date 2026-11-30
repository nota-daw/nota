# Bug Fix: Rack and Grain preset review

- **Slug**: rack-grain-preset-review
- **Fixed**: 2026-11-29
- **Assessment**: ./assessment.md

The Rack recall path now applies one state blob per new track, preserves the parameter fallback for older effect rack presets, addresses the nested Drum Rack when recalling to a chain, and continues after a failed sample entry. Standalone and chain Grain remember an explicitly loaded bundle sample so a later preset can refer to it. Preview uses the same file, root, and factory-sample selection as recall.
