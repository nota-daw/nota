# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
#
# Measures how well a generated piece can be fitted to a project: its tempo and beat grid, the
# downbeat, how far its bar lines drift from an even grid, its key, and the best run of whole
# bars to cut. A stand-in for the fit Nota will do itself, so the trial can judge a model
# before any of it is built. Needs numpy only.

import wave

import numpy as np

HOP_S = 0.005
# Raise when a measurement changes: older results are then measured again from their audio.
VERSION = 2
NAMES = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"]
MAJOR = np.array([6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88])
MINOR = np.array([6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17])


def read_wav(path):
    with wave.open(str(path), "rb") as w:
        if w.getsampwidth() != 2:
            raise ValueError(f"{path}: expected 16-bit PCM")
        x = np.frombuffer(w.readframes(w.getnframes()), "<i2").astype(np.float32) / 32768
        return x.reshape(-1, w.getnchannels()), w.getframerate()


def write_wav(path, x, sr):
    with wave.open(str(path), "wb") as w:
        w.setnchannels(x.shape[1])
        w.setsampwidth(2)
        w.setframerate(sr)
        w.writeframes((np.clip(x, -1, 1) * 32767).astype("<i2").tobytes())


def _frames(mono, size, hop):
    pad = np.pad(mono, (size // 2, size))
    n = len(mono) // hop + 1
    return np.lib.stride_tricks.sliding_window_view(pad, size)[::hop][:n]


def onsets(mono, sr):
    """Spectral flux every 5 ms: the whole band, below 150 Hz, and above 1.5 kHz."""
    size, hop = 1024, round(sr * HOP_S)
    spec = np.abs(np.fft.rfft(_frames(mono, size, hop) * np.hanning(size), axis=1))
    logs = np.log1p(100 * spec / (spec.max() + 1e-9))
    flux = np.maximum(0, np.diff(logs, axis=0, prepend=logs[:1]))
    f = np.fft.rfftfreq(size, 1 / sr)
    return flux.sum(1), flux[:, f < 150].sum(1), flux[:, f > 1500].sum(1)


def _comb(env, bpms):
    """How strongly the onsets repeat at each tempo: the beat, the 8ths and the 16ths."""
    t = np.arange(len(env)) * HOP_S
    x = (env - env.mean()) * np.hanning(len(env))
    out = np.zeros(len(bpms))
    for k in (1, 2, 4):
        # Summed by hand, not with @: Apple's Accelerate warns, and may answer wrongly, on a
        # complex matrix times a vector.
        angle = 2 * np.pi * k * np.outer(bpms / 60, t)
        out += np.hypot((np.cos(angle) * x).sum(1), (np.sin(angle) * x).sum(1))
    return out / (np.abs(x).sum() + 1e-9)


def tempo(env, target):
    """(tempo heard on its own, the same folded by octaves towards the target and refined)."""
    coarse = np.arange(60, 220, 0.25)
    heard = float(coarse[np.argmax(_comb(env, coarse))])
    folded = min((heard * 2.0**n for n in range(-2, 3)), key=lambda b: abs(np.log(b / target)))
    fine = np.arange(folded - 1, folded + 1, 0.02)
    return heard, float(fine[np.argmax(_comb(env, fine))])


def _at(env, times):
    return np.interp(times, np.arange(len(env)) * HOP_S, env, left=0, right=0)


def grid(env, low, high, bpm, beats_per_bar=4):
    """The time of the first downbeat, from an even 16th grid at this tempo."""
    step = 60 / bpm / 4
    total = len(env) * HOP_S
    offsets = np.arange(0, step, 0.001)
    lines = np.arange(0, total, step)
    phase = offsets[np.argmax([_at(env, lines + o).sum() for o in offsets])]
    per_bar = beats_per_bar * 4
    bars = max(1, int((total - phase) / (step * per_bar)))

    def fold(e):
        v = _at(e, phase + step * np.arange(bars * per_bar)).reshape(bars, per_bar).mean(0)
        return v / (v.max() + 1e-9)

    lo, hi, full = fold(low), fold(high), fold(env)
    # Low hits on the one, bright hits on two and four; the model tends to start on a downbeat.
    start = np.argmax(env > 0.2 * env.max()) * HOP_S
    first = int(round((start - phase) / step)) % per_bar
    score = [
        lo[d] + 0.5 * full[d] - 0.5 * lo[(d + 4) % per_bar]
        + 0.4 * (hi[(d + 4) % per_bar] + hi[(d + 12) % per_bar])
        + (0.8 if d == first else 0)
        for d in range(per_bar)
    ]
    return float(phase + step * int(np.argmax(score)))


def bar_errors(env, first, bpm, bars, beats_per_bar=4):
    """Distance in ms from each bar line to the hit nearest it; None where a bar has no hit."""
    length = beats_per_bar * 60 / bpm
    strong = np.percentile(env, 99) * 0.25
    out = []
    for b in range(bars + 1):
        centre = (first + b * length) / HOP_S
        lo, hi = int(max(1, centre - 12)), int(min(len(env) - 2, centre + 13))
        if hi - lo < 3:
            out.append(None)
            continue
        i = lo + int(np.argmax(env[lo:hi]))
        if env[i] < strong:
            out.append(None)
            continue
        a, c, d = env[i - 1], env[i], env[i + 1]
        shift = 0.5 * (a - d) / (a - 2 * c + d) if a - 2 * c + d else 0
        out.append(round(float((i + np.clip(shift, -0.5, 0.5) - centre) * HOP_S * 1000), 1))
    return out


def best_bars(mono, sr, first, bpm, want, beats_per_bar=4):
    """The start bar whose following bar sounds most like it, so that the cut repeats well."""
    n = int(sr * beats_per_bar * 60 / bpm)
    begin = int(first * sr)
    have = (len(mono) - begin) // n
    if have < want:
        return None

    def print_of(b):
        seg = mono[begin + b * n : begin + (b + 1) * n]
        spec = np.abs(np.fft.rfft(_frames(seg, 2048, 1024) * np.hanning(2048), axis=1))[:, :400]
        return np.log1p(spec).ravel(), float(np.sqrt((seg**2).mean()))

    prints = [print_of(b) for b in range(have)]
    loudest = max(p[1] for p in prints) + 1e-9
    best, best_score = 0, -9.0
    for s in range(have - want + 1):
        level = min(p[1] for p in prints[s : s + want]) / loudest
        after = prints[s + want][0] if s + want < have else None
        same = float(np.corrcoef(prints[s][0], after)[0, 1]) if after is not None else 0.0
        score = same + 0.5 * level
        if score > best_score:
            best, best_score = s, score
    return best


def key(mono, sr):
    """(name, how far it leads the best key that is neither it nor its relative)."""
    size = 8192
    spec = np.abs(np.fft.rfft(_frames(mono, size, 4096) * np.hanning(size), axis=1)).mean(0)
    f = np.fft.rfftfreq(size, 1 / sr)
    use = (f > 80) & (f < 2000)
    pitch = np.round(12 * np.log2(f[use] / 440) + 69).astype(int) % 12
    chroma = np.bincount(pitch, np.sqrt(spec[use]), 12)
    chroma -= chroma.min()
    scores = {}
    for i in range(12):
        scores[(i, "major")] = np.corrcoef(np.roll(MAJOR, i), chroma)[0, 1]
        scores[(i, "minor")] = np.corrcoef(np.roll(MINOR, i), chroma)[0, 1]
    top = max(scores, key=scores.get)
    lead = scores[top] - max(v for k, v in scores.items() if k not in (top, relative(top)))
    return top, float(lead)


def relative(k):
    return ((k[0] + 9) % 12, "minor") if k[1] == "major" else ((k[0] + 3) % 12, "major")


def key_name(k):
    return f"{NAMES[k[0]]} {k[1]}"


def parse_key(text):
    note, mode = text.split()
    return NAMES.index(note), mode


def analyse(x, sr, bpm, bars, want_key=None):
    mono = x.mean(1)
    half = len(mono) // 2
    level = [float(np.sqrt((p**2).mean() + 1e-12)) for p in (mono[:half], mono[half:])]
    out = {"fit_version": VERSION, "peak": float(np.abs(x).max()), "silent": min(level) < 0.003}
    if max(level) < 0.003:
        out["fit"] = False
        return out
    env, low, high = onsets(mono, sr)
    heard, fitted = tempo(env, bpm)
    first = grid(env, low, high, fitted)
    start = best_bars(mono, sr, first, fitted, bars)
    out |= {"heard_bpm": round(heard, 2), "fitted_bpm": round(fitted, 2)}
    out["tempo_ok"] = abs(fitted / bpm - 1) < 0.04
    out["fit"] = start is not None
    if start is not None:
        cut = first + start * 4 * 60 / fitted
        errors = bar_errors(env, cut, fitted, bars)
        known = [abs(e) for e in errors if e is not None]
        out |= {"cut_s": cut, "cut_len_s": bars * 4 * 60 / fitted, "bar_errors_ms": errors}
        # Enough bar lines carry a hit to judge, and every one of them is within 15 ms.
        out["measurable"] = len(known) * 2 >= len(errors)
        out["aligned"] = bool(out["tempo_ok"] and out["measurable"] and max(known) <= 15)
    k, lead = key(mono, sr)
    out |= {"key": key_name(k), "key_lead": round(lead, 3)}
    if want_key:
        want = parse_key(want_key)
        out["key_ok"] = k in (want, relative(want))
    return out


def cut_loop(x, sr, a, repeats=2, click=False):
    """The chosen bars, repeated end to end as a loop would play, with or without a click."""
    begin, n = max(0, round(a["cut_s"] * sr)), round(a["cut_len_s"] * sr)
    seg = x[begin : begin + n].copy()
    fade = min(len(seg) // 2, round(0.002 * sr))
    ramp = np.linspace(0, 1, fade)[:, None]
    seg[:fade] *= ramp
    seg[-fade:] *= ramp[::-1]
    out = np.tile(seg, (repeats, 1))
    if click:
        out *= 0.7
        t = np.arange(round(0.03 * sr)) / sr
        beat = a["fitted_bpm"]
        for b in range(round(len(out) / sr * beat / 60)):
            tick = 0.35 * np.sin(2 * np.pi * (1600 if b % 4 == 0 else 1000) * t) * np.exp(-t * 150)
            i = round(b * 60 / beat * sr)
            out[i : i + len(tick)] += tick[: max(0, len(out) - i), None]
    return out
