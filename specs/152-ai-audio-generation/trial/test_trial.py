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
            self.reply(jobs[q["id"][0]] if "result" in q else b'{"status":"done"}')

        def do_POST(self):
            req = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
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
                if req["keyscale"]:
                    x = chords(req["bpm"], req["duration"], [(57, 3), (62, 3), (64, 3), (57, 3)])
                else:
                    x = drums(req["bpm"], req["duration"], 0.02, seed=req["seed"] + 1)
                mark = b"--ace-batch-boundary"
                out = (mark + b"\r\nContent-Type: audio/wav\r\n\r\n" + wav_bytes(x) + b"\r\n" + mark
                       + b'\r\nContent-Type: application/octet-stream\r\nContent-Disposition: form-data; name="latent"\r\n\r\n'
                       + b"\0" * 256 + b"\r\n" + mark + b"--\r\n")
            jobs[str(len(jobs) + 1)] = out
            self.reply(json.dumps({"id": str(len(jobs))}).encode())

    HTTPServer(("127.0.0.1", port), Handler).serve_forever()


class Run(unittest.TestCase):
    def go(self, folder, *extra, broken=False, port=8797, command=("run", "--preset", "compact"), presets=("compact",)):
        import trial

        models = Path(folder) / "models"
        models.mkdir(exist_ok=True)
        for preset in presets:
            for f in trial.preset_files(preset):
                (models / f).touch()
        real = subprocess.Popen

        def popen(cmd, **kw):
            if "--models" not in cmd:
                return real(cmd, **kw)
            # The interpreter itself, not a virtual environment's launcher: stopping the launcher
            # on Windows leaves the server running.
            env = os.environ | {"PYTHONPATH": str(Path(np.__file__).parents[1])}
            exe = getattr(sys, "_base_executable", sys.executable)
            return real([exe, __file__, "--stand-in", cmd[cmd.index("--port") + 1], str(int(broken))], env=env, **kw)

        argv = ["trial.py", *command, "--models", str(models), "--server", __file__,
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
            self.assertIn("usable 1 of 2 rated", summary)
            self.assertIn('data-s="sft-direct"', (out / "report.html").read_text(encoding="utf-8"))
            if keep := os.environ.get("KEEP_COMPARE"):
                shutil.copytree(out, keep, dirs_exist_ok=True)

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
        stand_in(int(sys.argv[2]), sys.argv[3] == "1")
    else:
        unittest.main()
