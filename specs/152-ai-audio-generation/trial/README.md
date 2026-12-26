<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Model trial

Answers the open question of [spec.md](../spec.md) before the plan is written: is ACE-Step 1.5
good enough for loops, melodies and vocals that sit on a grid? It runs a fixed set of
descriptions, measures tempo, bar lines and key, and makes a page for judging by ear.

It needs a computer with a graphics card, Python 3.10 or newer, Git, CMake and a C++ compiler.
Nothing is sent anywhere: after the downloads it works offline.

| Model set | Download | Graphics memory (ACE-Step's guidance) |
|---|---|---|
| `--preset compact` | 3.3 GB | 6–8 GB |
| `--preset standard` | 5.6 GB | 12 GB or more |
| `--preset sft` | 5.6 GB, 2.5 GB beside standard | 12 GB or more |
| `--preset large` | 7.1 GB, 6.0 GB beside the others | not known; the most |

## 1. Models

Make a virtual environment first; inside it the command is `python` on every system. On a Mac
or Linux (`python3 --version` must say 3.10 or newer):

```
python3 -m venv .venv
source .venv/bin/activate
```

On Windows: `py -m venv .venv`, then `.venv\Scripts\activate`. Activate it again in each new
terminal window.

```
python -m pip install numpy
python trial.py download --preset standard
```

## 2. The generator

Build [acestep.cpp](https://github.com/ServeurpersoCom/acestep.cpp) (MIT) at the commit this trial
was written against. On Windows use the "x64 Native Tools Command Prompt for VS 2022".

```
git clone https://github.com/ServeurpersoCom/acestep.cpp
cd acestep.cpp
git checkout dea01b490beb0a58dfd6d4b8d37bfb8392236176
git submodule update --init --recursive
cmake -S . -B build -DCMAKE_BUILD_TYPE=Release -DGGML_CUDA=ON
cmake --build build --config Release -j 8 --target ace-server
```

`-DGGML_CUDA=ON` is for NVIDIA and needs the CUDA Toolkit. For AMD or Intel use
`-DGGML_VULKAN=ON` with the Vulkan SDK. On a Mac leave the option out;
the tools come from `xcode-select --install` and `brew install cmake`.

The program is `build/Release/ace-server.exe` on Windows, `build/ace-server` elsewhere.

## 3. Check, then run

```
python trial.py run --preset standard --server PATH_TO/ace-server --quick
python trial.py run --preset standard --server PATH_TO/ace-server
```

The first makes one piece of each kind, to see that everything works. The second makes 100
pieces: 16 loops in 4 variations, 12 melodies and 6 vocals in 2. It shows the time left, and
can be stopped with Ctrl+C and continued with the same command.

Known faults of the generator, which the trial catches:

- With Vulkan, the standard set's language model can fail: use `--preset compact`.
- If every piece fails on any system, run the models on the processor to tell a graphics fault from
  a weak model: `--server-arg=--device --server-arg=CPU --quick --out runs/cpu`. This is slow.
- Do not add `--clamp-fp16`: it is for old NVIDIA cards, and on a Mac this version needs no
  workaround.

A piece whose language model loops is tried three times, then counted as failed.

## Compare setups

When the first pieces miss the style, find out whether a stronger model set helps before running
all 100. This makes a jungle loop and a liquid drum and bass vocal, worded in different ways, twice
on each setup:

```
python trial.py download --preset all
python trial.py compare --server PATH_TO/ace-server
```

| Setup | What differs |
|---|---|
| `compact`, `standard`, `large` | the model set |
| `sft` | 50 careful steps in place of 8 quick ones, so slower |
| `sft-expanded` | the language model first rewrites the description |
| `sft-direct` | no language model: the music model reads the description itself |

That is 60 pieces. A setup whose models are not downloaded is left out, and one that does not fit
in memory is skipped; `--setups standard sft` picks some. The same command continues a stopped
run. In `runs/compare/report.html` the setup that made a piece shows only after you rate it, and
the count by setup after you rate them all.

## 4. Listen

Open `runs/standard/report.html`, rate the variations, press **Save ratings**, put the
`ratings.json` it saves into `runs/standard/`, and run:

```
python trial.py report --preset standard
```

The result is `runs/standard/summary.txt`; `results.json` has the detail.

Vocals are heard here with their backing. To judge Voice only, drag a few of them into Nota and
use Separate Stems, which is what the feature will build on.

## What the numbers mean

- The measurements stand in for the fit Nota will do. They stretch a piece evenly; Nota can also
  move single bars, so a piece that drifts here may still be saved by warping.
- The set is smaller than the 40 descriptions in SC-002 and SC-003. It is enough to decide
  whether to go on, not to sign the feature off.
- ACE-Step takes whole BPM only. A project at 174.5 BPM relies on the warp for the rest.

`python test_trial.py` checks the measurements against drums and chords with a known tempo and
key, and the run against a stand-in for the generator.
