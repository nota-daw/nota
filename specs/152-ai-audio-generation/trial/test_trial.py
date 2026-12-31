# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
#
# Checks the trial before it judges a model: the measurements against drums and chords whose
# tempo, start and key are known, and the whole run against a stand-in for acestep.cpp's server.
# Run: python test_trial.py

import io
import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
import wave
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path
from unittest import mock
from urllib.parse import parse_qs, urlparse

import numpy as np

import fit
import voice

SR = 48000


def drums(bpm, seconds, start=0.0, drift=0.0, seed=1):
    """A two-step beat with hats; drift is the share by which the tempo speeds up at the end."""
    rng = np.random.default_rng(seed)
    n = int(seconds * SR)
    out = np.zeros(n + SR)
    t = np.arange(int(0.2 * SR)) / SR
    kick = np.sin(2 * np.pi * (50 * t + 4 * (1 - np.exp(-t * 30)))) * np.exp(-t * 18)
    snare = rng.normal(size=len(t)) * np.exp(-t * 30) * 0.5
    hat = np.diff(rng.normal(size=len(t) + 1)) * np.exp(-t * 90) * 0.15
    at, step, i = start, 60 / bpm / 4, 0
    while at < seconds:
        p, begin = i % 16, int(at * SR)
        for sound, on in ((kick, p in (0, 10)), (snare, p in (4, 12)), (hat, p % 2 == 0)):
            if on:
                out[begin : begin + len(t)] += sound
        at += step / (1 + drift * at / seconds)
        i += 1
    out = out[:n] * 0.6
    return np.stack([out, out], 1).astype(np.float32)


def chords(bpm, seconds, roots, start=0.0):
    out = np.zeros(int(seconds * SR) + SR * 4)
    bar = 4 * 60 / bpm
    t = np.arange(int(bar * SR)) / SR
    for b in range(int(seconds / bar) + 1):
        root, third = roots[b % len(roots)]
        for note in (root, root + third, root + 7, root + 12):
            f = 440 * 2 ** ((note - 69) / 12)
            tone = sum(np.sin(2 * np.pi * f * h * t) / h**2 for h in (1, 2, 3)) * np.exp(-t * 1.5)
            begin = int((start + b * bar) * SR)
            out[begin : begin + len(t)] += 0.12 * tone[: max(0, len(out) - begin)]
    out = out[: int(seconds * SR)]
    return np.stack([out, out], 1).astype(np.float32)


class Fit(unittest.TestCase):
    def test_steady_drums_are_aligned_and_cut_on_the_downbeat(self):
        for bpm in (90, 104, 128, 140, 174):
            for start in (0.0, 0.137):
                with self.subTest(bpm=bpm, start=start):
                    a = fit.analyse(drums(bpm, 16, start), SR, bpm, 4)
                    self.assertAlmostEqual(a["fitted_bpm"], bpm, delta=0.1)
                    self.assertTrue(a["aligned"], a)
                    bars = (a["cut_s"] - start) / (240 / bpm)
                    self.assertLess(abs(bars - round(bars)) * 240 / bpm, 0.012, a)

    def test_a_wrong_tempo_is_reported(self):
        a = fit.analyse(drums(150, 16), SR, 174, 4)
        self.assertFalse(a["tempo_ok"])
        self.assertFalse(a["aligned"])

    def test_a_drifting_tempo_is_not_aligned(self):
        self.assertFalse(fit.analyse(drums(128, 16, drift=0.06), SR, 128, 4)["aligned"])

    def test_silence(self):
        a = fit.analyse(np.zeros((SR * 12, 2), np.float32), SR, 120, 4)
        self.assertTrue(a["silent"])
        self.assertFalse(a["fit"])

    def test_keys(self):
        cases = {
            "A minor": [(57, 3), (62, 3), (64, 3), (57, 3)],
            "C major": [(60, 4), (65, 4), (67, 4), (60, 4)],
            "F# minor": [(54, 3), (59, 3), (61, 3), (54, 3)],
        }
        for want, roots in cases.items():
            with self.subTest(key=want):
                self.assertTrue(fit.analyse(chords(120, 16, roots), SR, 120, 4, want)["key_ok"])
        self.assertFalse(fit.analyse(chords(120, 16, cases["C major"]), SR, 120, 4, "F# major")["key_ok"])

    def test_loop_has_exactly_the_bars(self):
        x = drums(174, 14, 0.05)
        a = fit.analyse(x, SR, 174, 4)
        self.assertAlmostEqual(len(fit.cut_loop(x, SR, a)) / SR, 2 * 4 * 240 / a["fitted_bpm"], places=3)


def wav_bytes(x):
    f = io.BytesIO()
    with wave.open(f, "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes((np.clip(x, -1, 1) * 32767).astype("<i2").tobytes())
    return f.getvalue()


class Voice(unittest.TestCase):
    def test_the_spectrum_is_the_one_nota_computes(self):
        # DemucsSpec.Forward, sample by sample.
        def reflect(i, n):
            i %= 2 * (n - 1)
            return i if i < n else 2 * (n - 1) - i

        x = np.random.default_rng(1).normal(size=9000)
        ours, padded = voice.spectrum(x), 9 * 1024 + 2 * 1536
        self.assertEqual(ours.shape, (2048, 9))
        for t in (0, 4, 8):
            frame = [x[reflect(reflect((t + 2) * 1024 - 2048 + n, padded) - 1536, 9000)] * voice.WINDOW[n] for n in range(4096)]
            np.testing.assert_allclose(ours[:, t], np.fft.fft(frame)[:2048] / 64, atol=1e-9)

    def test_the_way_back(self):
        t = np.arange(50000) / 44100
        x = np.sin(2 * np.pi * 440 * t) + 0.3 * np.sin(2 * np.pi * 5000 * t)
        spec = voice.spectrum(x)
        back = voice.signal(spec, len(x))
        # Demucs fades the outer frames, which the network's other branch makes up for.
        np.testing.assert_allclose(back[4096:-4096], x[4096:-4096], atol=1e-6)
        # The ends as DemucsSpec.Inverse has them.
        le = spec.shape[1]
        ola, env = np.zeros(4096 + 1024 * (le + 3)), np.zeros(4096 + 1024 * (le + 3))
        for f in range(le + 4):
            for n in range(0, 4096, 64):
                env[f * 1024 + n] += voice.WINDOW[n] ** 2
            if 0 <= f - 2 < le:
                half = np.append(spec[:, f - 2], 0)
                half[0] = half[0].real
                whole = np.concatenate([half, np.conj(half[-2:0:-1])])
                ola[f * 1024:f * 1024 + 4096] += np.fft.ifft(whole).real * 64 * voice.WINDOW
        for i in [*range(0, 4096, 64), *range(48000, 50000)]:
            if (at := 2048 + 1536 + i) % 64 == 0 and env[at] > 1e-11:
                self.assertAlmostEqual(back[i], ola[at] / env[at], places=9)

    def test_the_voice_comes_out_whole_and_in_place(self):
        # A network that puts the left channel into the voice and the right into the bass, half
        # through each of its two branches; more than one segment long.
        class Network:
            def run(self, names, feed):
                assert names == ["spec", "wave"] and feed["mag"].shape == (1, 4, 2048, 336)
                spec, wave = np.zeros((1, 4, 4, 2048, 336)), np.zeros((1, 4, 2, voice.SEGMENT))
                for stem, side in ((3, 0), (1, 1)):
                    spec[0, stem, 2 * side:2 * side + 2] = feed["mag"][0, 2 * side:2 * side + 2] / 2
                    wave[0, stem, side] = feed["mix"][0, side] / 2
                return spec, wave

        separator = voice.Separator.__new__(voice.Separator)
        separator.session = Network()
        t = np.arange(44100 * 10) / 44100
        x = np.stack([0.5 * np.sin(2 * np.pi * 300 * t), 0.05 * np.sin(2 * np.pi * 90 * t)], 1)
        sung, rest = separator.split(x, 44100)
        np.testing.assert_allclose(sung[4096:-4096, 0], x[4096:-4096, 0], atol=1e-3)
        np.testing.assert_allclose(rest[4096:-4096, 1], x[4096:-4096, 1], atol=1e-3)
        self.assertAlmostEqual(voice.level(rest) - voice.level(sung), -20, delta=0.5)

    def test_resample(self):
        at = lambda rate: np.sin(2 * np.pi * 1000 * np.arange(rate) / rate)[:, None]  # noqa: E731
        np.testing.assert_allclose(voice.resample(at(48000), 48000, 44100), at(44100), atol=1e-6)


def sound(bpm, seconds, key, seed):
    if key:
        return chords(bpm, seconds, [(57, 3), (62, 3), (64, 3), (57, 3)])
    return drums(bpm, seconds, 0.02, seed=seed + 1)


def stand_in_stable(argv):
    """Answers as audiocpp_cli does."""
    a = dict(zip(argv[::2], argv[1::2]))
    assert a["--task"] == "gen" and a["--family"] == "stable_audio" and Path(a["--model"]).exists(), a
    text = a["--text"]
    assert text.endswith(" BPM"), text
    if "disco" in text:
        sys.exit("ggml_metal: out of memory")
    key = "A minor" if "minor, " in text or "major, " in text else ""
    Path(a["--out"]).write_bytes(wav_bytes(sound(float(text.split()[-2]), float(a["--duration-seconds"]), key, int(a["--seed"]))))


def stand_in(port, broken):
    """Answers as tools/ace-server.cpp does at the pinned commit."""
    jobs = {}

    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *_):
            pass

        def reply(self, body, code=200):
            self.send_response(code)
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)

        def do_GET(self):
            url = urlparse(self.path)
            q = parse_qs(url.query)
            if url.path == "/health":
                return self.reply(b'{"status":"ok"}')
            # acemusic.cpp gives the audio only as the job's stream; its result holds none.
            self.reply(jobs[q["id"][0]] if "result" in q or q.get("stream") == ["0"] else b'{"status":"done"}')

        def do_POST(self):
            req = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
            if broken == "flash":
                assert self.path == "/synth" and req["output_format"] == "wav16" and "lm_model" not in req
                assert req.get("use_cot_caption", True) != req["caption"].startswith("A cappella"), req
                print(json.dumps(req), flush=True)
                assert req["bpm"] and req["timesignature"] == "4" and req["lyrics"] != "[Instrumental]"
                jobs[str(len(jobs) + 1)] = wav_bytes(sound(req["bpm"], req["duration"], req["keyscale"], req["seed"]))
                return self.reply(json.dumps({"id": str(len(jobs))}).encode())
            for name in (req["lm_model"], req["synth_model"]):
                assert name.endswith(".gguf"), name
            if "4B" in req["lm_model"]:
                os._exit(9)  # as when a model does not fit in memory
            if self.path == "/lm":
                # A rewrite happens only when a field is left to fill.
                assert req["use_cot_caption"] == (not req["timesignature"])
                caption = "Rewritten: " * req["use_cot_caption"] + req["caption"]
                # The melody loops on its first seed, as a small language model does.
                loops = broken or ("solo instrument" in req["caption"] and req["lm_seed"] < 100000)
                count = int(5 * req["duration"])
                codes = ",".join(str(i % 5 if loops else 64130 if i == 9 else (i * 7919) % 64000) for i in range(count))
                out = json.dumps([{"caption": caption, "audio_codes": codes, "duration": req["duration"]}]).encode()
            else:
                assert req["output_format"] == "wav16"
                assert "audio_codes" not in req or max(map(int, req["audio_codes"].split(","))) < 64000
                x = sound(req["bpm"], req["duration"], req["keyscale"], req["seed"])
                mark = b"--ace-batch-boundary"
                out = (mark + b"\r\nContent-Type: audio/wav\r\n\r\n" + wav_bytes(x) + b"\r\n" + mark
                       + b'\r\nContent-Type: application/octet-stream\r\nContent-Disposition: form-data; name="latent"\r\n\r\n'
                       + b"\0" * 256 + b"\r\n" + mark + b"--\r\n")
            jobs[str(len(jobs) + 1)] = out
            self.reply(json.dumps({"id": str(len(jobs))}).encode())

    HTTPServer(("127.0.0.1", port), Handler).serve_forever()


class Run(unittest.TestCase):
    def go(self, folder, *extra, broken=False, port=8797, command=("run", "--preset", "compact"), presets=("compact",), server=True):
        import trial

        models = Path(folder) / "models"
        models.mkdir(exist_ok=True)
        for preset in presets:
            for f in [trial.KING_LM] if preset == "king" else trial.preset_files(preset):
                (models / f).touch()
        real = subprocess.Popen

        def popen(cmd, **kw):
            if "--models" not in cmd and "--lm" not in cmd and "--family" not in cmd:
                return real(cmd, **kw)
            self.commands = [*getattr(self, "commands", []), cmd]
            # The interpreter itself, not a virtual environment's launcher: stopping the launcher
            # on Windows leaves the server running.
            env = os.environ | {"PYTHONPATH": str(Path(np.__file__).parents[1])}
            exe = getattr(sys, "_base_executable", sys.executable)
            if "--family" in cmd:
                return real([exe, __file__, "--stand-in-stable", *cmd[1:]], env=env, **kw)
            how = "flash" if "--lm" in cmd else str(int(broken))
            return real([exe, __file__, "--stand-in", cmd[cmd.index("--port") + 1], how], env=env, **kw)

        argv = ["trial.py", *command, "--models", str(models), *(["--server", __file__] if server else []),
                "--out", str(Path(folder) / "out"), "--port", str(port), *extra]
        with mock.patch.object(trial.subprocess, "Popen", popen), mock.patch.object(sys, "argv", argv):
            trial.main()
        return Path(folder) / "out"

    def test_a_run_resumes_and_makes_the_report(self):
        with tempfile.TemporaryDirectory() as d:
            out = self.go(d, "--quick")
            data = json.loads((out / "results.json").read_text(encoding="utf-8"))
            self.assertEqual(sorted(data["items"]), ["loop-01-1", "melody-01-1", "vocal-01-1"])
            self.assertTrue(data["items"]["loop-01-1"]["aligned"])
            self.assertTrue(data["items"]["melody-01-1"]["key_ok"])
            self.assertIn("loop-01-1.loop.wav", (out / "report.html").read_text(encoding="utf-8"))
            before = (out / "loop-01-1.wav").stat().st_mtime_ns
            self.assertEqual(data["items"]["vocal-01-1"]["mended_codes"], 1)
            self.assertEqual(data["items"]["melody-01-1"]["attempts"], 2)
            self.assertEqual(data["items"]["loop-01-1"]["attempts"], 1)
            data["items"]["loop-01-1"] |= {"fit_version": 1, "aligned": False}
            (out / "results.json").write_text(json.dumps(data))
            (out / "ratings.json").write_text('{"loop-01-1": "yes"}')
            self.go(d, "--quick")
            self.assertEqual(before, (out / "loop-01-1.wav").stat().st_mtime_ns)
            again = json.loads((out / "results.json").read_text(encoding="utf-8"))
            self.assertTrue(again["items"]["loop-01-1"]["aligned"])
            self.assertIn("100 % of 1 rated", (out / "summary.txt").read_text(encoding="utf-8"))

    def test_a_failed_piece_is_reported_and_other_settings_are_refused(self):
        with tempfile.TemporaryDirectory() as d:
            out = self.go(d, "--quick", port=8796)
            data = json.loads((out / "results.json").read_text(encoding="utf-8"))
            data["items"]["vocal-01-1"] = {"kind": "vocal", "prompt": 0, "variation": 0, "failed": "looped"}
            (out / "results.json").write_text(json.dumps(data))
            self.go(d, "--quick", port=8796)
            summary = (out / "summary.txt").read_text(encoding="utf-8")
            self.assertIn("could not make in 3 tries: 1; made only after another try: 1", summary)
            self.assertIn("Vocal descriptions with a usable variation: 0 %", summary)
            with self.assertRaises(SystemExit) as e:
                self.go(d, "--quick", "--server-arg=--clamp-fp16", port=8796)
            self.assertIn("other --server-arg", str(e.exception))

    def test_compare(self):
        import trial

        def go(d, *extra, **kw):
            return self.go(d, *extra, command=("compare",), port=8795, **kw)

        with tempfile.TemporaryDirectory() as d:
            out = go(d, "--setups", "compact", "sft-expanded", "sft-direct", "large", "standard", presets=("compact", "sft", "large"))
            data = json.loads((out / "results.json").read_text(encoding="utf-8"))
            items = data["items"]
            # Five descriptions, two seeds; standard has no models, large does not fit.
            self.assertEqual({i["setup"] for i in items.values()}, {"compact", "sft-expanded", "sft-direct"})
            self.assertEqual(len(items), 30)
            self.assertIn("exit code 9", data["stopped"]["large"])
            self.assertTrue(items["jungle-sft-expanded-1"]["caption"].startswith("Rewritten: jungle break"))
            self.assertEqual(items["jungle-sft-direct-1"]["attempts"], 0)
            self.assertEqual(items["jungle-compact-1"]["caption"], trial.AROUND["loop"].format("jungle break, chopped amen, dusty and fast, ghost snares"))
            before = (out / "jungle-compact-1.wav").stat().st_mtime_ns
            (out / "ratings.json").write_text('{"jungle-compact-1": "no", "vocal-compact-2": "yes"}')
            go(d, "--setups", "compact")
            self.assertEqual(before, (out / "jungle-compact-1.wav").stat().st_mtime_ns)
            summary = (out / "summary.txt").read_text(encoding="utf-8")
            self.assertIn("usable loops 0 of 1, vocals 1 of 1 rated", summary)
            self.assertIn('data-s="sft-direct"', (out / "report.html").read_text(encoding="utf-8"))
            if keep := os.environ.get("KEEP_COMPARE"):
                shutil.copytree(out, keep, dirs_exist_ok=True)

    def newer(self, d, *extra, port=8794, **kw):
        out = self.go(d, "--flash", __file__, "--audiocpp", __file__, *extra, command=("newer",), port=port, **kw)
        return out, json.loads((out / "results.json").read_text(encoding="utf-8"))

    def test_newer(self):
        with tempfile.TemporaryDirectory() as d:
            out, data = self.newer(d, "--quick", presets=("sft", "flash", "stable-audio"))
            self.assertEqual(sorted(data["items"]), ["loop-01-flash-1", "loop-01-sft-1", "loop-01-stable-audio-1"])
            self.assertEqual(data["stopped"], {})
            self.assertTrue(data["items"]["loop-01-stable-audio-1"]["caption"].endswith("instrumental, 174 BPM"))
            before = (out / "loop-01-flash-1.wav").stat().st_mtime_ns
            # Stable Audio stops at the disco loop; what it and the others made stays.
            out, data = self.newer(d, "--setups", "stable-audio")
            self.assertEqual(len(data["items"]), 6)
            self.assertIn("out of memory", data["stopped"]["stable-audio"])
            self.assertEqual(before, (out / "loop-01-flash-1.wav").stat().st_mtime_ns)
            with self.assertRaises(SystemExit) as e:
                self.go(d, command=("compare",), port=8794)
            self.assertIn("another kind of run", str(e.exception))

    def test_newer_makes_every_kind(self):
        with tempfile.TemporaryDirectory() as d:
            out, data = self.newer(d, "--setups", "flash", port=8793, presets=("flash",))
            kinds = [i["kind"] for i in data["items"].values()]
            self.assertEqual({k: kinds.count(k) for k in kinds}, {"loop": 8, "melody": 8, "vocal": 6})
            self.assertTrue(data["items"]["loop-01-flash-1"]["aligned"])
            self.assertIn("loops on the grid 100 %", (out / "summary.txt").read_text(encoding="utf-8"))

    def test_voice(self):
        class Halves:
            def __init__(self, model):
                assert model.name == "htdemucs.onnx" and model.exists()

            def split(self, x, rate):
                y = voice.resample(np.repeat(x, 2, axis=1)[:, :2], rate, 44100)
                return y / 2, y / 20

        def go(d, *extra, presets=()):
            with mock.patch.object(voice, "Separator", Halves):
                return self.go(d, "--flash", __file__, *extra, command=("voice",), port=8792, presets=presets)

        with tempfile.TemporaryDirectory() as d:
            with self.assertRaises(SystemExit) as e:
                go(d)
            self.assertIn("download --preset voice", str(e.exception))
            out = go(d, "--quick", presets=("sft", "flash", "voice"))
            data = json.loads((out / "results.json").read_text(encoding="utf-8"))
            items = data["items"]
            self.assertEqual(data["stopped"], {})
            self.assertEqual(sorted(items), [f"vocal-01-{s}-1" for s in ("flash-alone", "flash-cut", "sft-alone", "sft-cut")])
            # A cut piece keeps its song beside it; the caption is the user's words or asks for the voice alone.
            self.assertTrue((out / "vocal-01-flash-cut-1.song.wav").exists())
            self.assertFalse((out / "vocal-01-flash-alone-1.song.wav").exists())
            self.assertEqual(fit.read_wav(out / "vocal-01-flash-cut-1.wav")[1], 44100)
            self.assertTrue(items["vocal-01-flash-cut-1"]["caption"].startswith("breathy female voice"))
            self.assertTrue(items["vocal-01-sft-alone-1"]["caption"].startswith("A cappella, breathy female voice"))
            self.assertEqual(items["vocal-01-flash-alone-1"]["backing_db"], -20)
            page = (out / "report.html").read_text(encoding="utf-8")
            self.assertEqual((page.count("<audio"), page.count(".loop.wav"), page.count(".song.wav")), (4, 0, 0))
            self.assertIn("without its backing", page)
            self.assertIn("backing against the voice -20 dB", (out / "summary.txt").read_text(encoding="utf-8"))
            # Made pieces are kept.
            before = (out / "vocal-01-flash-cut-1.wav").stat().st_mtime_ns
            go(d, "--quick", "--setups", "flash-cut")
            self.assertEqual(before, (out / "vocal-01-flash-cut-1.wav").stat().st_mtime_ns)

    def test_king(self):
        import trial

        def unmeasured(out, name, item):
            # The measurements have tests of their own, and take most of the time.
            item |= {"fit": False, "silent": False}

        def go(d, *extra, presets=(), folder="out"):
            out = Path(d) / folder
            with mock.patch.object(trial, "measure", unmeasured):
                self.go(d, "--flash", __file__, "--out", str(out), *extra, command=("king",), port=8791, presets=presets, server=False)
            return out, json.loads((out / "results.json").read_text(encoding="utf-8"))

        with tempfile.TemporaryDirectory() as d:
            # Without King Balance the rest goes on.
            out, data = go(d, "--quick", presets=("flash",))
            self.assertEqual(sorted(data["items"]), ["loop-01-flash-1", "melody-04-flash-abc-1"])
            out, data = go(d, "--server-arg=--low-vram", presets=("king",), folder="all")
            items = data["items"]
            self.assertEqual(data["stopped"], {})
            made = [(i["setup"], i["kind"]) for i in items.values()]
            self.assertEqual({k: made.count(k) for k in made}, {
                ("flash", "loop"): 8, ("flash", "melody"): 8, ("flash", "vocal"): 12,
                ("king", "loop"): 8, ("king", "melody"): 8, ("king", "vocal"): 12,
                ("flash-abc", "melody"): 8, ("flash-abc", "vocal"): 12})
            # Each setup gets its own language model, the others' DiT and seeds, and only one a score.
            models = [Path(c[c.index("--lm") + 1]).name for c in self.commands[-3:]]
            self.assertEqual(models, ["ACE-Music-V1-Flash-lm-Q8_0.gguf", "king-balance-lm-Q8_0.gguf", "ACE-Music-V1-Flash-lm-Q8_0.gguf"])
            self.assertTrue(all("--low-vram" in c and "ACE-Music-V1-Flash-dit-Q8_0.gguf" in c[c.index("--dit") + 1] for c in self.commands[-3:]))
            asked = {s: [json.loads(x) for x in (out / f"server-{s}.log").read_text().splitlines() if x.startswith("{")]
                     for s in ("flash", "king", "flash-abc")}
            self.assertEqual(asked["flash"], asked["king"])
            self.assertEqual([r | {"abc": True} for r in asked["flash"][8:]], asked["flash-abc"])
            (out / "ratings.json").write_text(json.dumps({
                "vocal-01-flash-1": "3", "vocal-01-king-1": "5", "vocal-01-flash-abc-1": "3",
                "vocal-01-flash-2": "4", "vocal-01-king-2": "2", "loop-01-king-1": "5"}))
            go(d, "--server-arg=--low-vram", folder="all")
            summary = (out / "summary.txt").read_text(encoding="utf-8")
            self.assertIn("mean 4.0 of 5, 3 rated (loops 5.0, vocals 3.5); against flash better 1, same 0, worse 1", summary)
            self.assertIn("mean 3.0 of 5, 1 rated (vocals 3.0); against flash better 0, same 1, worse 0", summary)
            page = (out / "report.html").read_text(encoding="utf-8")
            self.assertEqual((page.count('<button data-r="5">'), page.count('data-r="yes"')), (76, 0))
            self.assertNotIn("@SCALE@", page)
            if keep := os.environ.get("KEEP_KING"):
                shutil.copytree(out, keep, dirs_exist_ok=True)

    def test_convert(self):
        import trial

        def go(d):
            with mock.patch.object(sys, "argv", ["trial.py", "convert", "--models", str(d / "models"), "--acemusic", str(d / "ace")]):
                trial.main()

        with tempfile.TemporaryDirectory() as d:
            d = Path(d)
            with self.assertRaises(SystemExit) as e:
                go(d)
            self.assertIn("download --preset king", str(e.exception))
            for f in trial.NEWER_FILES["king"]:
                (d / "models" / f).parent.mkdir(parents=True, exist_ok=True)
                (d / "models" / f).write_text("x")
            with self.assertRaises(SystemExit) as e:
                go(d)
            self.assertIn("quantize", str(e.exception))
            (d / "ace/build").mkdir(parents=True)
            (d / "ace/build/quantize").touch()
            (d / "ace/convert.py").write_text(
                "import os\nCHECKPOINT_DIR = OUTPUT_DIR = ''\nCOMPONENTS = {'lm': 'ACE-Music-V1-Flash/lm'}\n"
                "def convert_lm():\n"
                "    assert os.path.exists(os.path.join(CHECKPOINT_DIR, COMPONENTS['lm'], 'model.safetensors'))\n"
                "    open(os.path.join(OUTPUT_DIR, 'ACE-Music-V1-Flash-lm-BF16.gguf'), 'w').close()\n")
            size = 1000

            def quantize(cmd, **_):
                assert Path(cmd[1]).exists() and cmd[3] == "Q8_0"
                Path(cmd[2]).write_bytes(b"0" * size)
                return mock.Mock(returncode=0)

            flash = trial.NEWER_FILES["flash"] | {trial.FLASH_LM: (1000, "", "")}
            with mock.patch.dict(trial.NEWER_FILES, flash=flash), mock.patch.object(trial.subprocess, "run", quantize), \
                    mock.patch.object(trial.shutil, "disk_usage", return_value=mock.Mock(free=1e12)):
                size = 500
                with self.assertRaises(SystemExit) as e:
                    go(d)
                self.assertIn("converted model is wrong", str(e.exception))
                self.assertFalse((d / "models" / trial.KING_LM).exists())
                size = 1001
                go(d)
            self.assertEqual((d / "models" / trial.KING_LM).stat().st_size, 1001)
            self.assertEqual(list((d / "models/king-balance").glob("*.gguf")), [])

    def test_codes(self):
        import trial

        good = [(i * 7919) % 64000 for i in range(138)]
        req = {"duration": 27.59, "audio_codes": ",".join(map(str, [64223, *good[1:50], 64130, *good[51:130]]))}
        self.assertEqual(trial.check_codes(req), 2)
        self.assertEqual(req["audio_codes"].split(",")[50], str(good[49]))
        self.assertEqual(req["audio_codes"].split(",")[0], str(good[1]))
        for codes in (good[:60], [65000] * 20 + good[20:], [5] * 138):
            with self.assertRaises(trial.TrialError):
                trial.check_codes({"duration": 27.59, "audio_codes": ",".join(map(str, codes))})

    def test_a_backend_that_computes_garbage_is_caught(self):
        with tempfile.TemporaryDirectory() as d, self.assertRaises(SystemExit) as e:
            self.go(d, "--quick", broken=True, port=8798)
        self.assertIn("failed every time", str(e.exception))


if __name__ == "__main__":
    if sys.argv[1:2] == ["--stand-in"]:
        stand_in(int(sys.argv[2]), "flash" if sys.argv[3] == "flash" else sys.argv[3] == "1")
    elif sys.argv[1:2] == ["--stand-in-stable"]:
        stand_in_stable(sys.argv[2:])
    else:
        unittest.main()
