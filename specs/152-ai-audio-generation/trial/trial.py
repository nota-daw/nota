# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
#
# The model trial of specs/152: runs a fixed set of descriptions through ACE-Step 1.5 the way
# Nota would (acestep.cpp in a process of its own), measures how well the results fit a grid
# and a key, and makes a page for judging them by ear. `newer` puts the best ACE-Step set
# against models that came out after it; `voice` tries two ways to a voice without backing;
# `king` puts a fine-tuned language model and a score written first against Flash as Nota runs it.
# See README.md for the steps.

import argparse
import hashlib
import html
import importlib.util
import json
import platform
import shutil
import subprocess
import sys
import threading
import time
import urllib.error
import urllib.request
from pathlib import Path

import fit

HERE = Path(__file__).resolve().parent
REPO = "https://huggingface.co/Serveurperso/ACE-Step-1.5-GGUF/resolve/666ac70204440867d8c01ba4b119cc79c95b370a/"
FILES = {
    "vae-BF16.gguf": (337420928, "0599862ac5d15cd308e1d2e368373aea6c02e25ebd1737ad4a4562a0901b0ef8"),
    "Qwen3-Embedding-0.6B-Q8_0.gguf": (784144960, "972f23255e46adfe744a0eb9a0039f3c63988f65753b0968d776e8b27168c321"),
    "acestep-5Hz-lm-0.6B-Q8_0.gguf": (709846656, "bdaf9e292d4470f31c19cafeaca1b74936a114667e3a85e5d33b65247e9908ec"),
    "acestep-5Hz-lm-1.7B-Q8_0.gguf": (1975837568, "726f99a82f050b32ebc5c5e36acaa9d7acd06bfe5e579a62b00e0d0d6d0b7ec6"),
    "acestep-5Hz-lm-4B-Q5_K_M.gguf": (3025965984, "938ed7067c8897f66acf4c3a86fc1fa8113d5cd1a5f13e6edec2e03207514e2d"),
    "acestep-v15-sft-Q8_0.gguf": (2549527936, "17f1984e48aaab27b3eb8ccbf0b754a6656e677884c60ea7003845cfc0059b70"),
    "acestep-v15-xl-sft-Q4_K_M.gguf": (2989922656, "fa144d3ea8a892a11a43753070e40bb2105c5bfddb57c99d542fda22297bb1b5"),
    "acestep-v15-turbo-Q4_K_M.gguf": (1445710272, "55b4d8514850f3d0f82536f37e99673aaf48df802b5ae5b153eea32a2e2daa5e"),
    "acestep-v15-turbo-Q8_0.gguf": (2549528000, "288f708a61cfc241013a98a62f98ba331f83fe34d0d3559acdd9b0f6a2f7cd6b"),
}
SHARED = ["vae-BF16.gguf", "Qwen3-Embedding-0.6B-Q8_0.gguf"]
PRESETS = {
    "compact": {"lm": "acestep-5Hz-lm-0.6B-Q8_0.gguf", "dit": "acestep-v15-turbo-Q4_K_M.gguf"},
    "standard": {"lm": "acestep-5Hz-lm-1.7B-Q8_0.gguf", "dit": "acestep-v15-turbo-Q8_0.gguf"},
    "sft": {"lm": "acestep-5Hz-lm-1.7B-Q8_0.gguf", "dit": "acestep-v15-sft-Q8_0.gguf"},
    "large": {"lm": "acestep-5Hz-lm-4B-Q5_K_M.gguf", "dit": "acestep-v15-xl-sft-Q4_K_M.gguf"},
}
# What `compare` tries: a model set, and how the description reaches the music model.
SETUPS = {
    "compact": {"preset": "compact", "about": "0.6B language model, turbo (8 steps)"},
    "standard": {"preset": "standard", "about": "1.7B language model, turbo (8 steps)"},
    "sft": {"preset": "sft", "about": "1.7B language model, sft (50 steps)"},
    "sft-expanded": {"preset": "sft", "expand": True, "about": "as sft, the description rewritten by the language model"},
    "sft-direct": {"preset": "sft", "direct": True, "about": "sft from the description alone, no language model"},
    "large": {"preset": "large", "about": "4B language model, xl-sft (50 steps)"},
}
# Models newer than ACE-Step 1.5, each with the program that runs it. Name: size, SHA-256, address.
FLASH = "https://huggingface.co/Serveurperso/ACE-Music-V1-Flash-GGUF/resolve/ecafd84bdfeb3335ef97736c56b1cd21bada8000/"
STABLE = "https://huggingface.co/audio-cpp/audio.cpp-gguf/resolve/b0cc520b36ebcf0434a97184224a670677379895/Stable-Audio-3-Medium-GGUF/"
KING = "https://huggingface.co/longyu1315/king-balance-preview/resolve/877ee9be0a0e734f426af04c012942f57e3fcbbf/"
NEWER_FILES = {
    "flash": {
        "ACE-Music-V1-Flash-lm-Q8_0.gguf": (2088167040, "1d8fedee9a141795eabfea791eddfc0d6dead336fa368bc1a4a62ccdbe9de437", FLASH),
        "ACE-Music-V1-Flash-dit-Q8_0.gguf": (3195109792, "aee4b1d7563513e9a8486324fcfbcd0dcae105fa698b9fcbfad76fc7061c6f67", FLASH),
        "ACE-Music-V1-Flash-decoder-F32.gguf": (724339840, "1cf44fe9b25ac5c0e077fabd1a98318120237b4c59566a4c83d34cc71a700a05", FLASH),
    },
    "stable-audio": {
        "stable-audio-3-medium-q8_0.gguf": (3582601408, "d239eba564bd049b6fc0b103ee51cf179dc1a836ac7904c0d50088c6d45018a3", STABLE),
    },
    # The file Nota's own Separate Stems uses.
    "voice": {
        "htdemucs.onnx": (174264717, "04c2b1a149788d048f710a6140446a72f7b4bab3171bc42189176a64ed609c78",
                          "https://github.com/nota-daw/nota-models/releases/download/htdemucs-v1/"),
    },
    # Only the language model: King Balance's other files are Flash's own, byte for byte. `convert`
    # makes KING_LM out of these.
    "king": {
        "king-balance/lm/config.json": (2731, "cf5d9a02af405fa21016619626f4fdc15ac7aa74f16b4b4e21dc2042fa686b05", KING),
        "king-balance/lm/tokenizer.json": (26084173, "180dc437638af067d84fa6fc44cc14a0073785b6451684dd2a0c25115b4814e9", KING),
        "king-balance/lm/loop/config.json": (105, "f29204824559f53becbb0ac54f29e12ffcc2ea61339c6b63314dbffe9e66a4cf", KING),
        "king-balance/lm/loop/weights.safetensors": (8397032, "c89242cc2f040dc5c845f7c200cc2eb699a5158362968727b1d09ee0beb42c75", KING),
        "king-balance/lm/model.safetensors": (3896914424, "0cd1714d0faee9cbfa2184f27de17abdead38557e89ad9b6884202d81749d3f0", KING),
    },
}
FLASH_LM, FLASH_DIT, FLASH_DECODER = NEWER_FILES["flash"]
KING_LM = "king-balance-lm-Q8_0.gguf"
NEWER = {
    "sft": {"preset": "sft", "about": "ACE-Step 1.5, the best set of the first comparison"},
    "flash": {"program": "flash", "about": "ACE Music V1 Flash, December 2026"},
    "stable-audio": {"program": "stable", "kinds": ("loop", "melody"), "about": "Stable Audio 3 Medium, May 2026; no vocals"},
}
# Two ways to a voice without backing: cut it out of a whole song, or ask for it alone.
ALONE = "A cappella, {}, solo voice only, dry studio recording, no instruments, no drums, no backing music"
VOICES = {
    "flash-cut": {"program": "flash", "preset": "flash", "voice": "cut", "about": "ACE Music V1 Flash, the voice cut out of a song"},
    "flash-alone": {"program": "flash", "preset": "flash", "voice": "alone", "about": "ACE Music V1 Flash, asked for a cappella"},
    "sft-cut": {"preset": "sft", "voice": "cut", "about": "ACE-Step 1.5, the voice cut out of a song"},
    "sft-alone": {"preset": "sft", "voice": "alone", "about": "ACE-Step 1.5, asked for a cappella"},
}
# What could improve Flash without another program. The same seeds for all, so pieces pair up.
KINGS = {
    "flash": {"program": "flash", "preset": "flash", "about": "ACE Music V1 Flash as Nota runs it"},
    "king": {"program": "king", "files": [KING_LM, FLASH_DIT, FLASH_DECODER], "about": "Flash with King Balance's language model"},
    # Drums alone have no melody or chords to write down.
    "flash-abc": {"program": "flash", "preset": "flash", "abc": True, "kinds": ("melody", "vocal"),
                  "about": "Flash, a score written before the music"},
}
VARIATIONS = {"loop": 4, "melody": 2, "vocal": 2}
AROUND = {
    "loop": "{}, drum loop, solo drums and percussion, no bass, no melody, instrumental",
    "melody": "{}, solo instrument, no drums, instrumental",
    "vocal": "{}",
}


class TrialError(Exception):
    pass


class BadCodes(TrialError):
    """The language model answered, but not with music."""


def preset_files(name):
    if name == "all":
        return list(FILES)
    if name in NEWER_FILES:
        return list(NEWER_FILES[name])
    return SHARED + list(PRESETS[name].values())


def source(name):
    """Size, checksum and folder address of a model file."""
    for files in NEWER_FILES.values():
        if name in files:
            return files[name]
    return (*FILES[name], REPO)


# ---- Models -------------------------------------------------------------------------------


def checksum(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        while block := f.read(1 << 22):
            h.update(block)
    return h.hexdigest()


def download(args):
    args.models.mkdir(parents=True, exist_ok=True)
    todo = [f for f in preset_files(args.preset) if not (args.models / f).exists()]
    need = sum(source(f)[0] for f in todo)
    print(f"{len(todo)} files to download, {need / 1e9:.1f} GB")
    if shutil.disk_usage(args.models).free < need * 1.05:
        raise TrialError("Not enough free disk space for the models.")
    for name in todo:
        size, sha, address = source(name)
        part = args.models / (name + ".part")
        part.parent.mkdir(parents=True, exist_ok=True)
        have = part.stat().st_size if part.exists() else 0
        if have < size:
            req = urllib.request.Request(address + name.removeprefix("king-balance/"), headers={"Range": f"bytes={have}-"} if have else {})
            with urllib.request.urlopen(req, timeout=60) as r, open(part, "ab" if r.status == 206 else "wb") as f:
                have = have if r.status == 206 else 0
                while block := r.read(1 << 22):
                    f.write(block)
                    have += len(block)
                    print(f"\r{name}  {100 * have / size:5.1f} %", end="", flush=True)
        print(f"\r{name}  checking")
        if part.stat().st_size != size or checksum(part) != sha:
            part.unlink()
            raise TrialError(f"{name} did not match its checksum and was removed. Run the command again.")
        part.rename(args.models / name)
    print("Models are ready." if args.preset != "king" else "Downloaded. Next: python trial.py convert --acemusic PATH_TO/acemusic.cpp")


def convert(args):
    """King Balance's language model as am-server reads it, made by acemusic.cpp's own converter
    and quantizer: the way Flash's Q8 file was made, so only the training differs."""
    target, folder = args.models / KING_LM, args.models / "king-balance"
    if target.exists():
        print(f"{target} is already here.")
        return
    if any(not (args.models / f).exists() for f in NEWER_FILES["king"]):
        raise TrialError("King Balance is not here. Get it: python trial.py download --preset king")
    script = args.acemusic / "convert.py"
    places = [args.acemusic / "build" / p for p in ("Release/quantize.exe", "quantize.exe", "quantize")]
    tool = next((p for p in places if p.is_file()), None)
    if not script.is_file() or tool is None:
        raise TrialError(f"{args.acemusic} needs convert.py and a built quantize program. See README.md.")
    if shutil.disk_usage(args.models).free < 6.5e9:
        raise TrialError("Converting needs 6.5 GB of free disk space; 2.1 GB stay in use.")
    spec = importlib.util.spec_from_file_location("acemusic_convert", script)
    converter = importlib.util.module_from_spec(spec)
    try:
        spec.loader.exec_module(converter)
    except ImportError as e:
        raise TrialError(f"Converting needs one more package: python -m pip install gguf ({e})") from e
    converter.CHECKPOINT_DIR = converter.OUTPUT_DIR = str(folder)
    converter.COMPONENTS["lm"] = "lm"
    native, small = folder / "ACE-Music-V1-Flash-lm-BF16.gguf", folder / KING_LM
    try:
        converter.convert_lm()
        code = subprocess.run([str(tool), str(native), str(small), "Q8_0"], cwd=tool.parent).returncode
        want = NEWER_FILES["flash"][FLASH_LM][0]
        have = small.stat().st_size if small.exists() else 0
        # The same tensors as Flash's file, so nearly the same size.
        if code or abs(have - want) > 0.01 * want:
            raise TrialError(f"The converted model is wrong: exit code {code}, {have} bytes where about {want} were expected.")
        small.replace(target)
    finally:
        native.unlink(missing_ok=True)
        small.unlink(missing_ok=True)
    print(f"{target} is ready. {folder} is no longer needed.")


# ---- The generator ------------------------------------------------------------------------


class Server:
    """acestep.cpp's server, on this computer only, with its log kept beside the results."""

    def __init__(self, exe, models, log, port, extra):
        self.start(exe, ["--models", str(models)], log, port, extra)

    def start(self, exe, models, log, port, extra):
        self.url = f"http://127.0.0.1:{port}"
        self.log_path = log
        self.log = open(log, "wb")
        cmd = [str(exe), *models, "--host", "127.0.0.1", "--port", str(port), *extra]
        self.proc = subprocess.Popen(cmd, stdout=self.log, stderr=subprocess.STDOUT, cwd=Path(exe).parent)

    def call(self, path, body=None):
        data = json.dumps(body).encode() if body is not None else None
        req = urllib.request.Request(self.url + path, data, {"Content-Type": "application/json"} if data else {})
        try:
            with urllib.request.urlopen(req, timeout=60) as r:
                return r.read()
        except urllib.error.HTTPError as e:
            raise TrialError(f"The generator refused {path}: {e.read()[:300].decode(errors='replace')}") from e
        except OSError as e:
            self.check()
            raise TrialError(f"The generator did not answer: {e}") from e

    def check(self):
        try:
            code = self.proc.wait(timeout=1)
        except subprocess.TimeoutExpired:
            return
        raise TrialError(f"The generator stopped (exit code {code}). Its last lines:\n{self.tail()}")

    def tail(self):
        self.log.flush()
        return "\n".join(self.log_path.read_text(errors="replace").splitlines()[-15:])

    def ready(self, seconds=60):
        end = time.monotonic() + seconds
        while time.monotonic() < end:
            self.check()
            try:
                with urllib.request.urlopen(self.url + "/health", timeout=2):
                    return
            except OSError:
                time.sleep(0.3)
        raise TrialError(f"The generator did not start within {seconds} s.\n{self.tail()}")

    def job(self, path, body, limit, result="result=1"):
        begin = time.monotonic()
        job = json.loads(self.call(path, body))["id"]
        while True:
            status = json.loads(self.call(f"/job?id={job}"))["status"]
            if status == "done":
                return self.call(f"/job?id={job}&{result}"), time.monotonic() - begin
            if status != "running":
                raise TrialError(f"{path} {status}. The generator's last lines:\n{self.tail()}")
            if time.monotonic() - begin > limit:
                self.call(f"/job?id={job}&cancel=1", {})
                raise TrialError(f"{path} took longer than {limit} s and was cancelled (--limit changes this).")
            time.sleep(0.25)

    def close(self):
        if self.proc.poll() is None:
            self.proc.terminate()
            try:
                self.proc.wait(10)
            except subprocess.TimeoutExpired:
                self.proc.kill()
        self.log.close()


class AceStep(Server):
    def make(self, out, name, setup, p, seed, limit):
        return one(self, out, name, setup, p, seed, limit)


class Flash(Server):
    """acemusic.cpp's server: one step from description to audio."""

    language_model = FLASH_LM

    def __init__(self, exe, models, log, port, extra):
        lm, dit, decoder = (str(models / f) for f in (self.language_model, FLASH_DIT, FLASH_DECODER))
        self.start(exe, ["--lm", lm, "--dit", dit, "--decoder", decoder], log, port, extra)

    def make(self, out, name, setup, p, seed, limit):
        req = request(p["kind"], p, None, seed)
        # Its own names for the fields; tempo, key and metre are binding for the model's plan.
        body = {k: req[k] for k in ("caption", "bpm", "keyscale", "timesignature", "duration", "seed", "lm_seed")}
        body |= {"lyrics": p.get("lyrics", ""), "language": p.get("language", ""), "output_format": "wav16"}
        if setup.get("voice") == "alone":
            # Its own rewording could bring the instruments back.
            body["use_cot_caption"] = False
        if setup.get("abc"):
            body["abc"] = True
        # The audio is the job's first track, not its result.
        audio, seconds = self.job("/synth", body, limit, "stream=0")
        if audio[:4] != b"RIFF":
            raise TrialError("The generator answered without audio.")
        (out / f"{name}.wav").write_bytes(audio)
        return made(out, name, p, body["caption"], 0.0, seconds)


class King(Flash):
    language_model = KING_LM


class Stable:
    """audio.cpp's command line, started for each piece, so its times include loading the model."""

    def __init__(self, exe, models, log, port, extra):
        self.exe, self.log = exe, log
        self.model = models / next(iter(NEWER_FILES["stable-audio"]))

    def ready(self):
        self.log.write_bytes(b"")

    def make(self, out, name, setup, p, seed, limit):
        req = request(p["kind"], p, None, seed)
        # It has no fields for tempo and key: they go into the description, as its makers do.
        caption = f"{req['caption']}, " + (f"{p['key']}, " if p.get("key") else "") + f"{p['bpm']} BPM"
        path = out / f"{name}.wav"
        cmd = [str(self.exe), "--task", "gen", "--family", "stable_audio", "--model", str(self.model), "--backend", "best",
               "--text", caption, "--duration-seconds", str(req["duration"]), "--seed", str(seed), "--out", str(path)]
        begin = time.monotonic()
        with open(self.log, "ab") as log:
            try:
                code = subprocess.run(cmd, stdout=log, stderr=subprocess.STDOUT, timeout=limit).returncode
            except subprocess.TimeoutExpired as e:
                raise TrialError(f"A piece took longer than {limit} s and was cancelled (--limit changes this).") from e
        if code or not path.exists():
            tail = "\n".join(self.log.read_text(errors="replace").splitlines()[-15:])
            raise TrialError(f"The generator stopped (exit code {code}). Its last lines:\n{tail}")
        return made(out, name, p, caption, 0.0, time.monotonic() - begin)

    def close(self):
        pass


def audio_part(body):
    """The WAV out of the server's multipart answer (an audio part, then a latent part)."""
    start = body.find(b"\r\n\r\n") + 4
    if body[start : start + 4] != b"RIFF":
        raise TrialError("The generator answered without audio.")
    # RIFF states its own length, so binary samples that look like a boundary do not matter.
    return body[start : start + 8 + int.from_bytes(body[start + 4 : start + 8], "little")]


def request(kind, p, preset, seed):
    """At least 12 s and 4 spare bars, so there is something to choose the cut from: the model
    makes 10 s or more, and 4 bars at 174 BPM are only 5.5 s."""
    bar = 4 * 60 / p["bpm"]
    seconds = max(12.0, (p["bars"] + 4) * bar)
    return {
        "caption": p.get("caption") or AROUND[kind].format(p["text"]),
        "lyrics": p.get("lyrics", "[Instrumental]"),
        "bpm": p["bpm"], "duration": round(seconds, 2), "keyscale": p.get("key", ""), "timesignature": "4",
        "vocal_language": p.get("language", "unknown"),
        "use_cot_caption": False,
        "seed": seed, "lm_seed": seed,
        "output_format": "wav16",
    } | ({"lm_model": PRESETS[preset]["lm"], "synth_model": PRESETS[preset]["dit"]} if preset else {})


def check_codes(req):
    """Catches a language model that loops or computes garbage (acestep.cpp issue 130), and
    mends the odd code outside the 64000 the decoder knows, which the language model can pick on
    any backend (its pull request 149), by holding the code before it. Returns how many."""
    codes = [int(c) for c in req.get("audio_codes", "").split(",") if c.strip()]
    expect = 5 * req.get("duration", 0)
    bad = sum(not 0 <= c < 64000 for c in codes)
    problem = None
    if len(codes) < 0.8 * expect:
        problem = f"wrote {len(codes)} audio codes where about {expect:.0f} were expected"
    elif bad > 0.05 * len(codes):
        problem = f"wrote {bad} invalid audio codes out of {len(codes)}"
    elif len(set(codes)) < 8:
        problem = f"repeated {len(set(codes))} audio codes over and over"
    if problem:
        raise BadCodes(f"The language model {problem}.")
    req["distinct_codes"] = len(set(codes))
    if bad:
        held = next(c for c in codes if 0 <= c < 64000)
        for i, c in enumerate(codes):
            held = codes[i] = c if 0 <= c < 64000 else held
        req["audio_codes"] = ",".join(map(str, codes))
    return bad


# ---- Machine ------------------------------------------------------------------------------


def nvidia(field):
    try:
        out = subprocess.run(["nvidia-smi", f"--query-gpu={field}", "--format=csv,noheader,nounits"],
                             capture_output=True, text=True, timeout=5)
        return out.stdout.strip().splitlines()[0] if out.returncode == 0 else None
    except (OSError, IndexError, subprocess.TimeoutExpired):
        return None


class MemoryWatch(threading.Thread):
    """Peak graphics memory in use, all programs together (NVIDIA only)."""

    def __init__(self):
        super().__init__(daemon=True)
        self.peak, self.stop = 0, threading.Event()

    def run(self):
        while not self.stop.wait(1):
            used = nvidia("memory.used")
            if used is None:
                return
            self.peak = max(self.peak, int(used))


# ---- Run ----------------------------------------------------------------------------------


def run(args):
    missing = [f for f in preset_files(args.preset) if not (args.models / f).exists()]
    if missing:
        raise TrialError(f"Missing models: {', '.join(missing)}. Run: python trial.py download --preset {args.preset}")
    if not args.server.is_file():
        raise TrialError(f"No generator at {args.server}. See README.md, step 2.")
    prompts = json.loads((HERE / "prompts.json").read_text(encoding="utf-8"))
    work = []
    for kind in args.kinds:
        chosen = prompts[kind][:1] if args.quick else prompts[kind]
        for i, p in enumerate(chosen):
            for v in range(1 if args.quick else VARIATIONS[kind]):
                work.append((kind, i, v, p))
    out = args.out
    out.mkdir(parents=True, exist_ok=True)
    results_path = out / "results.json"
    data = json.loads(results_path.read_text(encoding="utf-8")) if results_path.exists() else {"items": {}}
    if data.get("preset", args.preset) != args.preset:
        raise TrialError(f"{out} holds a {data['preset']} run. Choose another --out.")
    if data["items"] and data.get("server_args", []) != args.server_arg:
        raise TrialError(f"{out} holds a run with other --server-arg settings. Choose another --out.")
    data |= {"preset": args.preset, "system": f"{platform.system()} {platform.machine()}",
             "gpu": nvidia("name") or args.gpu or "not reported", "server_args": args.server_arg}
    left = [w for w in work if f"{w[0]}-{w[1] + 1:02}-{w[2] + 1}" not in data["items"]]
    print(f"{len(left)} of {len(work)} pieces to make. Results: {out}")
    if not left:
        return report(args)
    watch = MemoryWatch()
    watch.start()
    server = Server(args.server, args.models, out / "server.log", args.port, args.server_arg)
    begin = time.monotonic()
    try:
        server.ready()
        for n, (kind, i, v, p) in enumerate(left):
            name = f"{kind}-{i + 1:02}-{v + 1}"
            req = request(kind, p, args.preset, 1000 * (i + 1) + v)
            filled, mended, lm_s, attempts, problem = compose(server, req, args.limit)
            if filled is None:
                print(f"{n + 1}/{len(left)} {name}: failed {attempts} times. {problem}", flush=True)
                data["items"][name] = {"kind": kind, "prompt": i, "variation": v, "failed": problem}
                results_path.write_text(json.dumps(data, indent=1, ensure_ascii=False), encoding="utf-8")
                if len(data["items"]) >= 3 and all("failed" in x for x in data["items"].values()):
                    raise TrialError("The model failed every time, so its graphics backend is probably computing wrongly. "
                                     "See Known faults in README.md, then start again with another --out.")
                continue
            distinct = filled.pop("distinct_codes")
            # The server may leave out fields that hold their default: ours go under its answer.
            body, synth_s = server.job("/synth", req | filled | {"output_format": "wav16"}, args.limit)
            (out / f"{name}.wav").write_bytes(audio_part(body))
            item = {"kind": kind, "prompt": i, "variation": v, "text": p["text"], "lyrics": p.get("lyrics"),
                    "bpm": p["bpm"], "bars": p["bars"], "key_wanted": p.get("key"), "mended_codes": mended,
                    "distinct_codes": distinct, "attempts": attempts,
                    "lm_s": round(lm_s, 1), "synth_s": round(synth_s, 1)}
            measure(out, name, item)
            data["items"][name] = item
            data["peak_vram_mb"] = max(data.get("peak_vram_mb") or 0, watch.peak) or None
            results_path.write_text(json.dumps(data, indent=1, ensure_ascii=False), encoding="utf-8")
            pace = (time.monotonic() - begin) / (n + 1)
            print(f"{n + 1}/{len(left)} {name}: {lm_s + synth_s:.0f} s, heard {item.get('heard_bpm', '-')} BPM, "
                  f"{item.get('key', '-')}. About {pace * (len(left) - n - 1) / 60:.0f} min left", flush=True)
    finally:
        server.close()
        watch.stop.set()
    report(args)


def compose(server, req, limit):
    """Up to three tries with other seeds, as Nota could do unseen when a small model loops."""
    spent, problem = 0.0, None
    for attempt in range(3):
        body, seconds = server.job("/lm", req | {"lm_seed": req["lm_seed"] + 100000 * attempt}, limit)
        spent += seconds
        filled = json.loads(body)[0]
        try:
            return filled, check_codes(filled), spent, attempt + 1, None
        except BadCodes as e:
            problem = str(e)
    return None, 0, spent, 3, problem


def measure(out, name, item):
    x, sr = fit.read_wav(out / f"{name}.wav")
    item |= fit.analyse(x, sr, item["bpm"], item["bars"], item["key_wanted"])
    if item["fit"]:
        fit.write_wav(out / f"{name}.loop.wav", fit.cut_loop(x, sr, item), sr)
        fit.write_wav(out / f"{name}.click.wav", fit.cut_loop(x, sr, item, click=True), sr)


# ---- Compare ------------------------------------------------------------------------------


def compare(args):
    """The same few descriptions on every ACE-Step setup whose models are here."""
    prompts = json.loads((HERE / "prompts.json").read_text(encoding="utf-8"))["compare"]
    contest(args, SETUPS, prompts, {"ace-step": (AceStep, args.server)})


def newer(args):
    """The best ACE-Step setup against newer models, on descriptions of the full run."""
    prompts = json.loads((HERE / "prompts.json").read_text(encoding="utf-8"))
    chosen = []
    for kind, numbers in prompts["newer"].items():
        for n in numbers:
            p = prompts[kind][n - 1]
            chosen.append(p | {"id": f"{kind}-{n:02}", "kind": kind, "title": p["text"]})
    programs = {"ace-step": (AceStep, args.server), "flash": (Flash, args.flash), "stable": (Stable, args.audiocpp)}
    contest(args, NEWER, chosen, programs)


def voice(args):
    """The voice alone, cut out of a song or asked for a cappella, on every vocal description."""
    model = args.models / next(iter(NEWER_FILES["voice"]))
    if not model.exists():
        raise TrialError("The model that separates the voice is not here. Get it: python trial.py download --preset voice")
    try:
        import voice as splitter
        separator = splitter.Separator(model)
    except ImportError as e:
        raise TrialError(f"Separating the voice needs one more package: python -m pip install onnxruntime ({e})") from e

    def only_voice(out, name, item, how):
        path = out / f"{name}.wav"
        began = time.monotonic()
        sung, rest = separator.split(*fit.read_wav(path))
        item["separate_s"] = round(time.monotonic() - began, 1)
        item["backing_db"] = round(splitter.level(rest) - splitter.level(sung), 1)
        # The cut loops hold the song, not the voice.
        for ext in (".loop.wav", ".click.wav"):
            (out / f"{name}{ext}").unlink(missing_ok=True)
        if how == "cut":
            path.replace(out / f"{name}.song.wav")
            fit.write_wav(path, sung, splitter.RATE)

    prompts = json.loads((HERE / "prompts.json").read_text(encoding="utf-8"))["vocal"]
    chosen = [p | {"id": f"vocal-{n:02}", "kind": "vocal", "title": p["text"]} for n, p in enumerate(prompts, 1)]
    programs = {"ace-step": (AceStep, args.server), "flash": (Flash, args.flash)}
    contest(args, VOICES, chosen, programs, only_voice)


def king(args):
    """King Balance and a score written first against Flash as it is, rated from 1 to 5: Flash was
    usable every time in the earlier comparison, so yes or no would show no difference."""
    from voice import level

    def loudness(out, name, item, how):
        # The page plays the pieces of a description equally loud, or the louder would win.
        item["level_db"] = round(float(level(fit.read_wav(out / f"{name}.wav")[0])), 1)

    prompts = json.loads((HERE / "prompts.json").read_text(encoding="utf-8"))
    # As in `newer`, but every vocal: the voice is what King Balance promises to improve.
    numbers = prompts["newer"] | {"vocal": range(1, len(prompts["vocal"]) + 1)}
    chosen = [prompts[kind][n - 1] | {"id": f"{kind}-{n:02}", "kind": kind, "title": prompts[kind][n - 1]["text"]}
              for kind, ns in numbers.items() for n in ns]
    contest(args, KINGS, chosen, {"flash": (Flash, args.flash), "king": (King, args.flash)}, loudness)


def contest(args, setups, prompts, programs, finish=None):
    out = args.out
    path = out / "results.json"
    data = json.loads(path.read_text(encoding="utf-8")) if path.exists() else {"compare": args.command, "items": {}}
    # The first comparisons wrote true.
    if {True: "compare"}.get(data.get("compare"), data.get("compare")) != args.command:
        raise TrialError(f"{out} holds another kind of run. Choose another --out.")
    if data["items"] and data["server_args"] != args.server_arg:
        raise TrialError(f"{out} holds a run with other --server-arg settings. Choose another --out.")
    data |= {"system": f"{platform.system()} {platform.machine()}", "server_args": args.server_arg, "stopped": {}}
    work = {}
    for setup in args.setups:
        about = setups[setup]
        exe = programs[about.get("program", "ace-step")][1]
        preset = about.get("preset", setup)
        if exe is None:
            print(f"Leaving out {setup}: its program was not given. See README.md.")
            continue
        if not exe.is_file():
            raise TrialError(f"No generator at {exe}. See README.md.")
        if any(not (args.models / f).exists() for f in about.get("files") or preset_files(preset)):
            if setup == "king":
                print("Leaving out king: its models are not here. See King Balance in README.md.")
                continue
            print(f"Leaving out {setup}: its models are not here. To add it: python trial.py download --preset {preset}")
            continue
        names = [(f"{p['id']}-{setup}-{v + 1}", i, v, p) for i, p in enumerate(prompts)
                 if p["kind"] in about.get("kinds", VARIATIONS) for v in range(2)]
        work[setup] = [w for w in names if w[0] not in data["items"]]
        if args.quick:
            work[setup] = work[setup][:1]
    if not work:
        raise TrialError("No setup has both its program and its models. See README.md.")
    out.mkdir(parents=True, exist_ok=True)
    total, done = sum(map(len, work.values())), 0
    print(f"{total} pieces to make on {len(work)} setups. Results: {out}")
    for setup, left in work.items():
        if not left:
            continue
        about = setups[setup]
        print(f"\n{setup}: {about['about']}", flush=True)
        program, exe = programs[about.get("program", "ace-step")]
        # A program of its own, so a setup too big for this computer does not stop the others.
        server = program(exe, args.models, out / f"server-{setup}.log", args.port, args.server_arg if program is AceStep or args.command == "king" else [])
        try:
            server.ready()
            for name, i, v, p in left:
                if about.get("voice") == "alone":
                    p = p | {"caption": ALONE.format(p["text"])}
                item = server.make(out, name, about, p, 1000 * (i + 1) + v, args.limit)
                if finish and "failed" not in item:
                    finish(out, name, item, about.get("voice"))
                data["items"][name] = {"kind": p["kind"], "prompt": i, "variation": v, "setup": setup} | item
                path.write_text(json.dumps(data, indent=1, ensure_ascii=False), encoding="utf-8")
                done += 1
                print(f"{done}/{total} {name}: " + (f"failed. {item['failed']}" if "failed" in item
                      else f"{item['lm_s'] + item['synth_s']:.0f} s"), flush=True)
        except TrialError as e:
            data["stopped"][setup] = str(e)
            print(f"{setup} stopped, going on without it. {e}", flush=True)
        finally:
            server.close()
    path.write_text(json.dumps(data, indent=1, ensure_ascii=False), encoding="utf-8")
    compare_report(out, data)


def one(server, out, name, setup, p, seed, limit):
    req = request(p["kind"], p, setup["preset"], seed)
    lm_s, attempts, extra = 0.0, 0, {}
    if not setup.get("direct"):
        if setup.get("expand"):
            # The language model rewrites the description only while it has a field to fill.
            req |= {"use_cot_caption": True, "timesignature": ""}
        filled, mended, lm_s, attempts, problem = compose(server, req, limit)
        if filled is None:
            return {"failed": problem}
        filled.pop("distinct_codes")
        extra = {"mended_codes": mended}
        req |= filled | {"output_format": "wav16"}
    body, synth_s = server.job("/synth", req, limit)
    (out / f"{name}.wav").write_bytes(audio_part(body))
    return made(out, name, p, req["caption"], lm_s, synth_s, {"attempts": attempts} | extra)


def made(out, name, p, caption, lm_s, synth_s, extra={}):
    item = {"text": p["title"], "caption": caption, "lyrics": p.get("lyrics"), "bpm": p["bpm"], "bars": p["bars"],
            "key_wanted": p.get("key"), "lm_s": round(lm_s, 1), "synth_s": round(synth_s, 1)} | extra
    measure(out, name, item)
    return item


def scores(setup, tried, ratings):
    """The mean rating, by kind too, and how the pieces did against Flash's from the same seed."""
    rated = {n: int(ratings[n]) for n in tried if n in ratings}
    if not rated:
        return "not rated yet"
    mean = lambda values: f"{sum(values) / len(values):.1f}"  # noqa: E731
    kinds = [(kind, [r for n, r in rated.items() if tried[n]["kind"] == kind]) for kind in VARIATIONS]
    text = f"mean {mean(rated.values())} of 5, {len(rated)} rated ({', '.join(f'{k}s {mean(r)}' for k, r in kinds if r)})"
    twins = [(r, int(ratings[t])) for n, r in rated.items() if (t := n.replace(f"-{setup}-", "-flash-")) in ratings]
    if setup != "flash" and twins:
        text += (f"; against flash better {sum(a > b for a, b in twins)}, same {sum(a == b for a, b in twins)}, "
                 f"worse {sum(a < b for a, b in twins)}")
    return text


def compare_report(out, data):
    items = {n: i for n, i in data["items"].items() if "failed" not in i}
    if not items:
        raise TrialError("No piece could be made. " + " ".join(data["stopped"].values()))
    ratings_path = out / "ratings.json"
    ratings = json.loads(ratings_path.read_text(encoding="utf-8")) if ratings_path.exists() else {}
    lines = []
    for setup, about in {"newer": NEWER, "voice": VOICES, "king": KINGS}.get(data["compare"], SETUPS).items():
        tried = {n: i for n, i in data["items"].items() if i["setup"] == setup}
        made = [i for i in tried.values() if "failed" not in i]
        if made:
            times = sorted(i["lm_s"] + i["synth_s"] for i in made)
            # By kind: not every model makes vocals, so one count for all would not compare.
            rated = [(kind, [ratings[n] for n, i in tried.items() if n in ratings and i["kind"] == kind]) for kind in VARIATIONS]
            usable = ", ".join(f"{kind}s {r.count('yes')} of {len(r)}" for kind, r in rated if r)
            lines.append(f"{setup} ({about['about']}): " + (scores(setup, tried, ratings) if data["compare"] == "king"
                            else f"usable {usable} rated" if usable else "not rated yet")
                         + (f"; loops on the grid {share(loops, 'aligned')}" if (loops := [i for i in made if i["kind"] == "loop"]) else "")
                         + (f"; melodies in key {share(tunes, 'key_ok')}" if (tunes := [i for i in made if i["kind"] == "melody"]) else "")
                         + (f"; backing against the voice {backing[len(backing) // 2]:.0f} dB, median"
                            if about.get("voice") == "alone" and (backing := sorted(i["backing_db"] for i in made)) else "")
                         + f"; median {times[len(times) // 2]:.0f} s; failed {len(tried) - len(made)}")
        elif tried or setup in data["stopped"]:
            lines.append(f"{setup}: made nothing")
    (out / "summary.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    # The page hides which setup made a piece until it is rated, so their order must not tell.
    blind = dict(sorted(items.items(), key=lambda x: (x[1]["prompt"], hashlib.sha256(x[0].encode()).digest())))
    page(out, blind, lines, data["compare"] == "voice", data["compare"] == "king")
    print("\n" + "\n".join(lines))
    print(f"\nListen and rate: {out / 'report.html'}")


# ---- Report -------------------------------------------------------------------------------


def share(items, field):
    return f"{100 * sum(bool(i.get(field)) for i in items) / len(items):.0f} %" if items else "no data"


def report(args):
    path = args.out / "results.json"
    if not path.exists():
        raise TrialError(f"No results in {args.out}.")
    data = json.loads(path.read_text(encoding="utf-8"))
    if data.get("compare"):
        return compare_report(args.out, data)
    everything = data["items"]
    items = {n: i for n, i in everything.items() if "failed" not in i}
    if not items:
        raise TrialError("No piece could be made, so there is nothing to report.")
    old = [n for n, i in items.items() if i.get("fit_version") != fit.VERSION and (args.out / f"{n}.wav").exists()]
    if old:
        print(f"Measuring {len(old)} earlier pieces again")
        for n in old:
            measure(args.out, n, items[n])
        path.write_text(json.dumps(data, indent=1, ensure_ascii=False), encoding="utf-8")
    loops = [i for i in items.values() if i["kind"] == "loop"]
    pitched = [i for i in items.values() if i["kind"] == "melody"]
    times = sorted(i["lm_s"] + i["synth_s"] for i in items.values())
    ratings_path = args.out / "ratings.json"
    ratings = json.loads(ratings_path.read_text(encoding="utf-8")) if ratings_path.exists() else {}
    lines = [
        f"Model set: {data['preset']}; graphics card: {data['gpu']}; peak graphics memory: "
        + (f"{data['peak_vram_mb']} MB" if data.get("peak_vram_mb") else "not measured"),
        f"Pieces: {len(items)}; time for one: median {times[len(times) // 2]:.0f} s, longest {times[-1]:.0f} s",
        f"Pieces the model could not make in 3 tries: {len(everything) - len(items)}; "
        f"made only after another try: {sum(1 for i in items.values() if i.get('attempts', 1) > 1)}",
        f"Loops with every measured bar line within 15 ms (SC-002, aim 90 %): {share(loops, 'aligned')}",
        f"Loops near the requested tempo: {share(loops, 'tempo_ok')}; too few hits on bar lines to judge: "
        f"{sum(1 for i in loops if i['fit'] and not i.get('measurable'))}",
        f"Melodies in the requested key or its relative (SC-003, aim 80 %): {share(pitched, 'key_ok')}",
        f"Pieces with a silent half: {sum(1 for i in items.values() if i['silent'])}; "
        f"with an invalid code mended: {sum(1 for i in items.values() if i.get('mended_codes'))}",
    ]
    for kind, title in (("loop", "Loop descriptions with a usable variation (SC-004, aim 70 %)"),
                        ("melody", "Melody descriptions with a usable variation"),
                        ("vocal", "Vocal descriptions with a usable variation")):
        groups = {}
        for name, i in everything.items():
            if i["kind"] == kind:
                groups.setdefault(i["prompt"], []).append("no" if "failed" in i else ratings.get(name))
        full = [g for g in groups.values() if "yes" in g or None not in g]
        if full:
            lines.append(f"{title}: {100 * sum('yes' in g for g in full) / len(full):.0f} % of {len(full)} rated, {len(groups)} in all")
        elif groups:
            lines.append(f"{title}: not rated yet")
    (args.out / "summary.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    page(args.out, items, lines)
    print("\n" + "\n".join(lines))
    print(f"\nListen and rate: {args.out / 'report.html'}")


def page(out, items, lines, voices=False, scale=False):
    choices = ([(str(n), str(n)) for n in range(1, 6)] if scale else [("yes", "Usable"), ("no", "Not usable")])
    buttons = "".join(f'<button data-r="{value}">{label}</button>' for value, label in choices)
    groups = {}
    for name, i in items.items():
        groups.setdefault((i["kind"], i["prompt"]), []).append((name, i))
    body = []
    for (kind, _), members in groups.items():
        first = members[0][1]
        quietest = min(i.get("level_db", 0) for _, i in members)
        wanted = f", {first['key_wanted']}" if first.get("key_wanted") else ""
        body.append(f"<section><h2>{html.escape(first['text'])}</h2><p>{kind.capitalize()}, {first['bars']} bars, {first['bpm']} BPM{wanted}</p>")
        if first.get("lyrics"):
            body.append(f"<pre>{html.escape(first['lyrics'])}</pre>")
        for n, (name, i) in enumerate(members):
            players = "".join(
                f'<label>{label}<audio controls preload="none" src="{name}{ext}"></audio></label>'
                # One player for a voice: the others would tell how it was made.
                for label, ext in ([("Voice", ".wav")] if voices else
                                   ([("Cut, played twice", ".loop.wav"), ("With a click", ".click.wav")] if i["fit"] else []) + [("As generated", ".wav")]))
            errors = ", ".join("no hit" if e is None else f"{e:g}" for e in i.get("bar_errors_ms", []))
            body.append(
                f'<div class="v" data-n="{name}" data-s="{i.get("setup", "")}" data-g="{10 ** ((quietest - i.get("level_db", 0)) / 20):.3f}"><b>Variation {n + 1 if "setup" in i else i["variation"] + 1}</b> <span class="who"></span><div class="p">{players}</div>'
                f'<div class="r">{buttons}</div>'
                f"<details><summary>Measurements</summary>Heard {i.get('heard_bpm', 'no')} BPM, fitted {i.get('fitted_bpm', 'no')} BPM; "
                f"key {i.get('key', 'not found')}; bar lines off by, ms: {errors or 'not measured'}"
                + (f"<br>Description used: {html.escape(i['caption'])}" if i.get("caption") else "") + "</details></div>")
        body.append("</section>")
    text = PAGE.replace("@SUMMARY@", "".join(f"<li>{html.escape(s)}</li>" for s in lines)).replace("@BODY@", "\n".join(body))
    text = text.replace("@ASK@", "Would you put this voice in a track, without its backing? Faint traces of the backing are fine."
                        if voices else "How well does it do what the description asks? 1: useless, 3: usable after an edit, 5: could go into a track as it is."
                        if scale else "Would you put this in a track, perhaps after an edit?")
    (out / "report.html").write_text(text.replace("@SCALE@", json.dumps(scale)).replace("@ID@", json.dumps(out.name)), encoding="utf-8")


PAGE = """<!doctype html>
<html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Generate audio: model trial</title>
<style>
body{margin:0 auto;max-width:900px;padding:24px;background:#1E1F22;color:#E8E9EB;font:14px/1.5 system-ui,sans-serif}
h1{font-size:20px}h2{font-size:15px;margin:0}section{background:#26282C;border-radius:9px;padding:16px;margin:16px 0}
p,pre,details{color:#A4A9B0;margin:4px 0 8px}pre{font:inherit;white-space:pre-wrap}
.v{border-top:1px solid #45484E;padding:12px 0}.p{display:flex;flex-wrap:wrap;gap:12px;margin:8px 0}
label{display:grid;gap:4px;color:#C0C4C9}audio{width:270px;height:36px}
button{font:inherit;color:#E8E9EB;background:#393C41;border:0;border-radius:7px;padding:6px 12px;margin-right:6px;cursor:pointer}
button.on{background:#4A3B28;color:#FFB547}
.who{color:#A4A9B0}table{border-spacing:16px 4px;margin-left:-16px}td,th{text-align:left}
.bar{position:sticky;top:0;background:#1E1F22;padding:12px 0;display:flex;gap:16px;align-items:center}
</style>
<h1>Generate audio: model trial</h1>
<p>Judge by ear first. @ASK@ The measurements are folded away so they do not sway you.</p>
<div class="bar"><button id="save">Save ratings</button><span id="n"></span></div>
@BODY@
<section id="tally" hidden></section>
<section><details><summary>Measured results</summary><ul>@SUMMARY@</ul></details></section>
<script>
const SCALE=@SCALE@,K="nota-trial-"+@ID@,R=JSON.parse(localStorage.getItem(K)||"{}"),V=[...document.querySelectorAll(".v")];
for(const v of V)for(const a of v.querySelectorAll("audio"))a.volume=v.dataset.g;
// On the scale a name shows only when its whole description is rated: it would give away the rest.
const open=v=>!SCALE||[...v.parentNode.querySelectorAll(".v")].every(o=>R[o.dataset.n]);
function show(){for(const v of V)for(const b of v.querySelectorAll("[data-r]"))b.classList.toggle("on",R[v.dataset.n]===b.dataset.r);
 document.getElementById("n").textContent=V.filter(v=>R[v.dataset.n]).length+" of "+V.length+" rated";
 const S={},T=document.getElementById("tally");
 for(const v of V)if(v.dataset.s){const r=R[v.dataset.n],s=S[v.dataset.s]??={yes:0,no:0,sum:0,n:0};if(r){s[r]++;s.sum+=+r;s.n++}v.querySelector(".who").textContent=r&&open(v)?v.dataset.s:""}
 T.hidden=!Object.keys(S).length||V.some(v=>!R[v.dataset.n]);
 if(SCALE)T.innerHTML="<h2>Mean rating, by setup</h2><table>"+Object.entries(S).sort((a,b)=>b[1].sum/b[1].n-a[1].sum/a[1].n).map(([k,s])=>"<tr><td>"+k+"<td>"+(s.sum/s.n).toFixed(1)+" of 5").join("")+"</table><p>Save the ratings and run the command again for the comparison piece by piece.</p>";
 else T.innerHTML="<h2>Usable, by setup</h2><table>"+Object.entries(S).sort((a,b)=>b[1].yes-a[1].yes).map(([k,s])=>"<tr><td>"+k+"<td>"+s.yes+" of "+(s.yes+s.no)).join("")+"</table>"}
document.addEventListener("click",e=>{const b=e.target.closest("[data-r]");if(b){R[b.closest(".v").dataset.n]=b.dataset.r;localStorage.setItem(K,JSON.stringify(R));show()}});
document.addEventListener("play",e=>{for(const a of document.querySelectorAll("audio"))if(a!==e.target)a.pause()},true);
document.getElementById("save").onclick=()=>{const a=document.createElement("a");a.href=URL.createObjectURL(new Blob([JSON.stringify(R,null,1)],{type:"application/json"}));a.download="ratings.json";a.click()};
show();
</script></html>
"""


def main():
    ap = argparse.ArgumentParser(description="Trial of the audio model for specs/152.")
    sub = ap.add_subparsers(dest="command", required=True)
    folder = lambda s: Path(s).resolve()  # noqa: E731
    models = argparse.ArgumentParser(add_help=False)
    models.add_argument("--models", type=folder, default=HERE / "models")
    preset = argparse.ArgumentParser(add_help=False)
    preset.add_argument("--preset", choices=PRESETS, default="standard")
    results = argparse.ArgumentParser(add_help=False)
    results.add_argument("--out", type=folder)
    making = argparse.ArgumentParser(add_help=False)
    making.add_argument("--port", type=int, default=8791)
    making.add_argument("--limit", type=int, default=600, help="seconds allowed for one step of one piece")
    making.add_argument("--server-arg", action="append", default=[], help="passed to ace-server (king: to am-server), e.g. --server-arg=--device --server-arg=CPU")
    d = sub.add_parser("download", parents=[models], help="get and verify the model files")
    d.add_argument("--preset", choices=[*PRESETS, "all", *NEWER_FILES], default="standard",
                   help="all means every ACE-Step set; the newer models are named one by one")
    ace = argparse.ArgumentParser(add_help=False)
    ace.add_argument("--server", type=folder, required=True, help="the built ace-server program")
    quick = argparse.ArgumentParser(add_help=False)
    quick.add_argument("--quick", action="store_true", help="one piece of each kind or setup, to check that everything works")
    r = sub.add_parser("run", parents=[models, preset, results, making, ace, quick], help="generate, measure and make the report; resumes a stopped run")
    r.add_argument("--kinds", nargs="+", choices=VARIATIONS, default=list(VARIATIONS))
    r.add_argument("--gpu", help="the graphics card's name, when it is not an NVIDIA one")
    c = sub.add_parser("compare", parents=[models, results, making, ace, quick], help="the same jungle and vocal descriptions on several setups")
    c.add_argument("--setups", nargs="+", choices=SETUPS, default=list(SETUPS))
    n = sub.add_parser("newer", parents=[models, results, making, quick], help="the best ACE-Step setup against newer models")
    n.add_argument("--server", type=folder, help="the built ace-server program (ACE-Step 1.5)")
    n.add_argument("--flash", type=folder, help="the built am-server program (ACE Music V1 Flash)")
    n.add_argument("--audiocpp", type=folder, help="the audiocpp_cli program (Stable Audio 3)")
    n.add_argument("--setups", nargs="+", choices=NEWER, default=list(NEWER))
    v = sub.add_parser("voice", parents=[models, results, making, quick], help="a voice without backing: cut out of a song, or asked for alone")
    v.add_argument("--server", type=folder, help="the built ace-server program (ACE-Step 1.5)")
    v.add_argument("--flash", type=folder, help="the built am-server program (ACE Music V1 Flash)")
    v.add_argument("--setups", nargs="+", choices=VOICES, default=list(VOICES))
    k = sub.add_parser("king", parents=[models, results, making, quick], help="King Balance and a score written first against Flash as it is")
    k.add_argument("--flash", type=folder, required=True, help="the built am-server program (ACE Music V1 Flash)")
    k.add_argument("--setups", nargs="+", choices=KINGS, default=list(KINGS))
    q = sub.add_parser("convert", parents=[models], help="make the King Balance download readable for am-server")
    q.add_argument("--acemusic", type=folder, required=True, help="the acemusic.cpp folder, with quantize built")
    sub.add_parser("report", parents=[preset, results], help="make the report again, with ratings.json from the page")
    args = ap.parse_args()
    if args.command in ("compare", "newer", "voice", "king"):
        args.out = args.out or HERE / "runs" / args.command
    elif args.command not in ("download", "convert"):
        args.out = args.out or HERE / "runs" / (args.preset + ("-quick" if getattr(args, "quick", False) else ""))
    try:
        {"download": download, "convert": convert, "run": run, "compare": compare, "newer": newer, "voice": voice, "king": king,
         "report": report}[args.command](args)
    except TrialError as e:
        sys.exit(f"\n{e}")
    except KeyboardInterrupt:
        sys.exit("\nStopped. Run the same command to continue.")


if __name__ == "__main__":
    main()
