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

## Newer models

Puts the best setup, `sft`, against two models that came out after ACE-Step 1.5, on 11 descriptions
of the full run, most of them ones it was weak on. Each makes two pieces of a description.

| Setup | Model | Download | Program | Makes |
|---|---|---|---|---|
| `sft` | ACE-Step 1.5 | already here | `ace-server` | loops, melodies, vocals |
| `flash` | ACE Music V1 Flash, December 2026 | 6.0 GB | `am-server` | loops, melodies, vocals |
| `stable-audio` | Stable Audio 3 Medium, May 2026 | 3.6 GB | `audiocpp_cli` | loops, melodies |

Neither is under an open-source licence. Read the
[ACE Music V1 Flash licence](https://huggingface.co/ACE-Music/ACE-Music-V1-Flash) and the
[Stability AI Community License](https://stability.ai/license) before downloading: using the
models means accepting them.

```
python trial.py download --preset flash
python trial.py download --preset stable-audio
```

Build [acemusic.cpp](https://github.com/ServeurpersoCom/acemusic.cpp) (MIT) beside acestep.cpp, with
the same graphics options as above:

```
git clone https://github.com/ServeurpersoCom/acemusic.cpp
cd acemusic.cpp
git checkout 53bc029db12cd8568658e71c077afa3a62274df2
git submodule update --init --recursive
cmake -S . -B build -DCMAKE_BUILD_TYPE=Release
cmake --build build --config Release -j 8 --target am-server
```

[audio.cpp](https://github.com/0xShug0/audio.cpp/releases/tag/v0.9.9) (Apache-2.0) has ready
programs. For a Mac with Apple silicon:

```
mkdir audio.cpp
curl -L -o audio.tar.gz https://github.com/0xShug0/audio.cpp/releases/download/v0.9.9/audio-v0.9.9-bin-macos-arm64-metal.tar.gz
shasum -a 256 audio.tar.gz
tar -xzf audio.tar.gz -C audio.cpp
```

The checksum must be `bf02f66333e74a22cf30423e9780e4a00f6de9c61ca3236073895c3ef4098e25`. Then, with
`--quick` first for one piece on each:

```
python trial.py newer --server PATH_TO/ace-server --flash PATH_TO/am-server --audiocpp PATH_TO/audiocpp_cli --quick
python trial.py newer --server PATH_TO/ace-server --flash PATH_TO/am-server --audiocpp PATH_TO/audiocpp_cli
```

That is 60 pieces. A setup whose program or models are missing is left out, so one new model can be
tried alone. Results are in `runs/newer`, apart from the earlier ones; after rating, put
`ratings.json` there and run the last command again for the count.

- Stable Audio has no setting for tempo or key: the trial writes them into the description.
- ACE Music rewords the description itself before it makes the music. That is its default, kept here.
- The program for Stable Audio starts anew for each piece, so its times include loading the model.

## Voice without backing

The other runs play vocals with their backing, so their ratings say little about Voice only. This
one gives the voice alone, made in two ways, for all six vocal descriptions:

| Setup | How the voice is made |
|---|---|
| `flash-cut`, `sft-cut` | the model makes a song, then the voice is cut out of it |
| `flash-alone`, `sft-alone` | the model is asked for a cappella; nothing is cut |

The voice is cut out with the file and the steps of Nota's Separate Stems. That needs Python 3.11 or
newer, one more package and 0.2 GB:

```
python -m pip install onnxruntime
python trial.py download --preset voice
python trial.py voice --server PATH_TO/ace-server --flash PATH_TO/am-server --quick
python trial.py voice --server PATH_TO/ace-server --flash PATH_TO/am-server
```

That is 48 pieces, in `runs/voice`. The song a voice was cut from is beside it, as `.song.wav`. For
the pieces asked for alone, `summary.txt` says how loud the backing still is against the voice:
0 dB is as loud as the voice, and the lower the better.

## King Balance

Asks whether Flash can sound better without another program in Nota. Three setups make the same
14 descriptions (4 loops, 4 melodies, all 6 vocals) from the same seeds, two pieces of each:

| Setup | What differs |
|---|---|
| `flash` | ACE Music V1 Flash as Nota runs it |
| `king` | the language model of [King Balance](https://huggingface.co/longyu1315/king-balance-preview), a fine-tune of Flash; the rest is the same files |
| `flash-abc` | Flash writes a score before the music; melodies and vocals only |

King Balance is under Flash's licence. Its makers publish no file for `am-server`, so it is converted
here, with the converter and the quantizer of acemusic.cpp. In the acemusic.cpp folder built for
[Newer models](#newer-models):

```
cmake --build build --config Release -j 8 --target quantize
```

Then, here (3.9 GB to download, 6.5 GB more while converting; `models/king-balance` can be deleted
afterwards):

```
python -m pip install gguf
python trial.py download --preset flash
python trial.py download --preset king
python trial.py convert --acemusic PATH_TO/acemusic.cpp
python trial.py king --flash PATH_TO/am-server --quick
python trial.py king --flash PATH_TO/am-server
```

That is 76 pieces, about half an hour at the speed of the earlier trial. With 8 GB of graphics memory
add `--server-arg=--low-vram`, to both `king` commands.

- Flash was usable every time in the last comparison, so here each piece is rated from 1 to 5. Which
  setup made it shows once its whole description is rated. The page plays the pieces of a description equally loud.
- After rating, put `ratings.json` into `runs/king` and run the last command again. `summary.txt` then
  counts how often a setup beat the `flash` piece from the same seed.
- A small lead is chance. Of 20 pairs with a winner, 15 have to go one way before it means something.

## 4. Listen

Open `runs/standard/report.html`, rate the variations, press **Save ratings**, put the
`ratings.json` it saves into `runs/standard/`, and run:

```
python trial.py report --preset standard
```

The result is `runs/standard/summary.txt`; `results.json` has the detail.

Vocals are heard here with their backing. To judge Voice only, use
[Voice without backing](#voice-without-backing).

## What the numbers mean

- The measurements stand in for the fit Nota will do. They stretch a piece evenly; Nota can also
  move single bars, so a piece that drifts here may still be saved by warping.
- The set is smaller than the 40 descriptions in SC-002 and SC-003. It is enough to decide
  whether to go on, not to sign the feature off.
- ACE-Step takes whole BPM only. A project at 174.5 BPM relies on the warp for the rest.

`python test_trial.py` checks the measurements against drums and chords with a known tempo and
key, and the run against a stand-in for the generator.
