# Export CPU comparison

Windows x64 Release on an AMD Ryzen 9 7900X. Develop is 59d13db, Original is 9cec863 and Updated is 5723bc2. All three builds used the same benchmark harness. Each run rendered 10 seconds at 48 kHz with 16 synth tracks in 8192-frame chunks and a 2 ms pause between chunks. The bend scenario adds a 128-point pitch curve to each note.

The tables report medians. Process CPU time includes the workers. Render time excludes the pauses. The last column shows the total process cycle count from QueryProcessCycleTime during the same interval. These are different measurements. Windows process time varied considerably for short runs.

Each round used a permutation of all three builds. The sequence used all six permutations twice for the default pool and one helper, and once for the serial run. The plain and bend scenarios alternated which went first. The single-helper and serial tests called nota_engine_set_render_threads with 1 and 0 respectively.

To reproduce both workloads, build each revision in Release. Run the script from the updated revision in a developer shell.

```sh
NOTA_BENCH_SCENARIOS="inst 16 export;bend 16 export" bash scripts/bench-engine.sh -r 12 out before=/path/to/develop after=/path/to/original fixed=/path/to/updated
python scripts/bench-chart.py out before=Develop after=Original fixed=Updated
```

The script provides the CPU and elapsed measurements. For the additional cycles column, sample QueryProcessCycleTime on the current process immediately before and after the benchmark loop. Raw data is in results.csv for the default worker pool, solo.csv for one helper and serial.csv for the caller alone.

### Default worker pool

| Workload | Revision | CPU ms/s | Render ms/s | Gcycles per 10 s |
|---|---|---:|---:|---:|
| Chords | Develop | 53.10 | 6.45 | 2.904 |
| Chords | Original | 68.75 | 6.30 | 2.933 |
| Chords | Updated | 46.10 | 6.40 | 3.025 |
| Chords with pitch | Develop | 71.85 | 9.15 | 4.044 |
| Chords with pitch | Original | 82.00 | 9.35 | 3.998 |
| Chords with pitch | Updated | 88.30 | 8.35 | 4.141 |

### One helper and the caller

| Workload | Revision | CPU ms/s | Render ms/s | Gcycles per 10 s |
|---|---|---:|---:|---:|
| Chords | Develop | 48.40 | 25.35 | 2.310 |
| Chords | Original | 45.30 | 25.05 | 2.279 |
| Chords | Updated | 53.15 | 25.50 | 2.321 |
| Chords with pitch | Develop | 70.30 | 36.30 | 3.268 |
| Chords with pitch | Original | 70.30 | 36.35 | 3.230 |
| Chords with pitch | Updated | 68.80 | 35.10 | 3.197 |

### Caller alone

| Workload | Revision | CPU ms/s | Render ms/s | Gcycles per 10 s |
|---|---|---:|---:|---:|
| Chords | Develop | 27.35 | 27.10 | 1.265 |
| Chords | Original | 27.35 | 27.65 | 1.296 |
| Chords | Updated | 28.90 | 27.55 | 1.293 |
| Chords with pitch | Develop | 42.20 | 41.60 | 1.951 |
| Chords with pitch | Original | 44.55 | 42.40 | 1.990 |
| Chords with pitch | Updated | 43.00 | 41.65 | 1.956 |
