# Arrangement split performance fix

- Audio timeline indexing skips two sorts when the clips are already ordered. The eight-split benchmark runs below the indexing threshold.
- Flat warp-cache views share the root cache's immutable marker list and PCM. Each view still records its own played range and offset. Cache equivalence resolves shared markers before comparing them. Mapped caches can retain their own marker metadata.
