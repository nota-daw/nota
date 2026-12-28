# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
#
# Takes the voice out of a generated song the way Nota's Separate Stems does: the same htdemucs
# file (Demucs v4, Meta, MIT), with the steps around the network that StemSeparator.cs and
# DemucsSpec.cs do. Needs numpy and onnxruntime.

import numpy as np

RATE = 44100
SEGMENT = 343980  # what the model was trained on: 7.8 s
STRIDE = SEGMENT * 3 // 4
N, HOP = 4096, 1024
BINS, PAD = N // 2, HOP * 3 // 2
WINDOW = 0.5 - 0.5 * np.cos(2 * np.pi * np.arange(N) / N)
VOCALS = 3  # after drums, bass and other


def resample(x, rate, to):
    if rate == to:
        return x
    n = round(len(x) * to / rate)
    spec = np.fft.rfft(x, axis=0)
    keep = np.zeros((n // 2 + 1, x.shape[1]), complex)
    m = min(len(keep), len(spec))
    keep[:m] = spec[:m]
    return np.fft.irfft(keep, n, axis=0) * n / len(x)


def _reflect(i, n):
    i = np.abs(i) % (2 * (n - 1))
    return np.where(i < n, i, 2 * (n - 1) - i)


def spectrum(x):
    """One channel to complex [bins, frames]; the top bin is dropped, as htdemucs does."""
    frames = -(-len(x) // HOP)
    at = (np.arange(frames)[:, None] + 2) * HOP - N // 2 + np.arange(N)
    at = _reflect(_reflect(at, frames * HOP + 2 * PAD) - PAD, len(x))
    return (np.fft.rfft(x[at] * WINDOW, axis=1)[:, :BINS] / np.sqrt(N)).T


def signal(spec, length):
    """Back from `spectrum`."""
    frames = spec.shape[1]
    full = np.zeros((frames, BINS + 1), complex)
    full[:, :BINS] = spec.T
    parts = np.fft.irfft(full, N, axis=1) * np.sqrt(N) * WINDOW
    # Two silent frames on either side count in the envelope only.
    out, env = np.zeros(N + HOP * (frames + 3)), np.zeros(N + HOP * (frames + 3))
    for f in range(frames + 4):
        env[f * HOP:f * HOP + N] += WINDOW ** 2
        if 2 <= f < frames + 2:
            out[f * HOP:f * HOP + N] += parts[f - 2]
    cut = slice(N // 2 + PAD, N // 2 + PAD + length)
    return np.divide(out[cut], env[cut], out=np.zeros(length), where=env[cut] > 1e-11)


class Separator:
    def __init__(self, model):
        import onnxruntime

        onnxruntime.set_default_logger_severity(3)
        self.session = onnxruntime.InferenceSession(str(model), providers=["CPUExecutionProvider"])

    def network(self, mix):
        """One segment [2, samples] to its stems [4, 2, samples]."""
        mag = np.stack([part for x in mix for s in [spectrum(x)] for part in (s.real, s.imag)])
        feed = {"mix": mix[None].astype(np.float32), "mag": mag[None].astype(np.float32)}
        spec, wave = self.session.run(["spec", "wave"], feed)
        spec, wave = spec[0].astype(float), wave[0].astype(float)
        return np.stack([[signal(s[2 * c] + 1j * s[2 * c + 1], SEGMENT) for c in range(2)] for s in spec]) + wave

    def split(self, x, rate):
        """Audio [samples, channels] to (voice, all the rest), both stereo at RATE."""
        x = resample(np.repeat(x, 2, axis=1) if x.shape[1] == 1 else x, rate, RATE)
        mono = x.mean(1)
        mean, std = mono.mean(), mono.std(ddof=1)
        if std < 1e-8:
            return np.zeros_like(x), np.zeros_like(x)
        y = ((x - mean) / std).T
        weight = np.minimum(np.arange(1, SEGMENT + 1), np.arange(SEGMENT, 0, -1)) / (SEGMENT // 2)
        out, total = np.zeros((4, *y.shape)), np.zeros(len(x))
        for offset in range(0, len(x), STRIDE):
            size = min(SEGMENT, len(x) - offset)
            trim = (SEGMENT - size) // 2
            start = offset - trim
            lo, hi = max(0, start), min(len(x), start + SEGMENT)
            mix = np.zeros((2, SEGMENT))
            mix[:, lo - start:hi - start] = y[:, lo:hi]
            out[:, :, offset:offset + size] += weight[:size] * self.network(mix)[:, :, trim:trim + size]
            total[offset:offset + size] += weight[:size]
        stems = (out / total * std + mean).transpose(0, 2, 1)
        return stems[VOCALS], stems[:VOCALS].sum(0)


def level(x):
    """Loudness in dB of the parts that sound: the 90th percentile of 50 ms blocks."""
    size = RATE // 20
    blocks = x[:len(x) // size * size].reshape(-1, size * x.shape[1])
    return 10 * np.log10(np.percentile((blocks ** 2).mean(1), 90) + 1e-12)
