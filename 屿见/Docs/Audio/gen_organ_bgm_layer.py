# -*- coding: utf-8 -*-
"""屿见 · 风琴博物馆修复解锁的「簧片风琴叠加层」（与 v7 严格同源）。

设计口径（方案 C：不换曲，叠加同和声层）：
  · 与 v7 完全同规格：72 BPM / 12 小节 / 4/4 / D 大调五声 / 40.00s / 1764000 帧；
  · 和弦逐小节直接读 v7 的 compose.chord_plan(p, "triad")，保证修成后任意采样点
    相位对齐叠上去都协和（I-vi-IV-V ×3，D-Bm-G-A）；
  · 簧片风琴音色：双簧片 ±6 cents 失谐 + 1/k^1.15 谐波列 + 极轻风箱气息 +
    慢起音 28ms / 释放 90ms，比 v7 低约 10dB，退在背景；
  · 不写旋律墙：只铺和弦垫 + bar0/4/8 三个长音呼应 v7 钩子，不抢 lead 与点击音；
  · 全程 2D 立体声、首尾淡入淡出 8ms、无咔嗒、无削波。

运行：python "D:/Unity stuff/YuJianU0001/屿见/Docs/Audio/gen_organ_bgm_layer.py"
"""
from __future__ import annotations

import json
import math
import os
import sys
import wave

import numpy as np

SCRIPTS = r"C:\Users\Admit\.workbuddy\plugins\marketplaces\experts\plugins\game-music-generator\skills\game-music-toolkit\scripts"
if SCRIPTS not in sys.path:
    sys.path.insert(0, SCRIPTS)

import gmaudio.compose as compose  # noqa: E402
import gmaudio.spec as sm  # noqa: E402

PROJECT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
V7_SPEC = os.path.join(PROJECT, "Assets", "Audio", "BGM",
                       "yujian_island_bgm_v7", "yujian_island_bgm_v7.spec.json")
OUT_DIR = os.path.join(PROJECT, "Assets", "Audio", "BGM", "yujian_organ_layer")
NAME = "yujian_organ_layer"
SR = 44100
SEED = 20261226
PEAK_TARGET_DBFS = -14.0
STAGGER = 0.18
STEREO_WIDTH = 1.08


def midi_hz(midi: int) -> float:
    return 440.0 * (2.0 ** ((midi - 69) / 12.0))


def adsr(n: int, attack: float, release: float) -> np.ndarray:
    a = max(1, int(attack * SR))
    r = max(1, int(release * SR))
    env = np.full(n, 1.0, dtype=np.float64)
    env[:a] = np.linspace(0.0, 1.0, a, endpoint=True)
    env[-r:] *= np.linspace(1.0, 0.0, r, endpoint=True)
    return env


def reed_note(midi: int, dur: float, velocity: float,
              rng: np.random.Generator) -> np.ndarray:
    """自由簧片：双簧片 ±6 cents + 1/k^1.15 谐波 + 极轻风箱气息。"""
    n = int(dur * SR)
    if n < 32:
        return np.zeros(0, dtype=np.float64)
    t = np.arange(n, dtype=np.float64) / SR
    freq = midi_hz(midi)
    env = adsr(n, 0.028, 0.090)
    bellows = 1.0 + 0.03 * np.sin(2.0 * math.pi * 0.85 * t)

    out = np.zeros(n, dtype=np.float64)
    for cents in (-6.0, 6.0):
        f = freq * (2.0 ** (cents / 1200.0))
        for k in range(1, 7):
            amp = 1.0 / (k ** 1.15)
            if k >= 4:
                amp *= 0.72 ** (k - 3)
            out += amp * np.sin(2.0 * math.pi * f * k * t + 0.11 * k)
    out *= 0.5

    # 风箱气息：极轻、只在音头明显
    raw = rng.standard_normal(n)
    air = raw - np.convolve(raw, np.ones(24) / 24.0, mode="same")
    out += 0.016 * air * np.exp(-t / 0.24)
    return out * env * bellows * velocity


def main() -> None:
    os.makedirs(OUT_DIR, exist_ok=True)
    spec = sm.normalize(json.load(open(V7_SPEC, encoding="utf-8")))
    p = compose.resolve_params(spec)
    chords = compose.chord_plan(p, "triad")
    bars = len(chords)
    bpb = p["beats_per_bar"]
    spb = 60.0 / p["tempo"]
    total_seconds = bars * bpb * spb
    n = int(round(total_seconds * SR))
    assert n == 1764000 and abs(total_seconds - 40.0) < 1e-9, "与 v7 时长不一致"

    rng = np.random.default_rng(SEED)
    left = np.zeros(n, dtype=np.float64)
    right = np.zeros(n, dtype=np.float64)

    def add(start_sec: float, buf: np.ndarray, pan: float, gain: float) -> None:
        s = int(round(start_sec * SR))
        if s >= n:
            return
        e = min(s + len(buf), n)
        seg = buf[:e - s] * gain
        left[s:e] += seg * (1.0 - max(0.0, pan) * 0.5)
        right[s:e] += seg * (1.0 + min(0.0, pan) * 0.5)

    bar_seconds = bpb * spb
    for bar, (_token, chord) in enumerate(chords):
        bar_start = bar * bar_seconds
        # 三音错开进入，呼应 v7 的 chord_roll 语汇；上移一个八度避开 v7 的 low/sub
        for i, pitch in enumerate(chord):
            midi = pitch + 12
            dur = max(0.4, bar_seconds - i * STAGGER - 0.08)
            note = reed_note(midi, dur, 0.85, rng)
            add(bar_start + i * STAGGER, note, (-0.22, 0.0, 0.22)[i], 0.34)
        # 低八度根音轻托底，给风琴「风箱」厚度，不进低频主基底
        root = reed_note(chord[0], bar_seconds - 0.08, 0.7, rng)
        add(bar_start, root, 0.0, 0.16)

        # 只在 bar 0/4/8 给一个长音呼应 v7 钩子（D4 / F#4 / A4 均在 D 大调五声内）
        if bar in (0, 4, 8):
            echo = {0: 62, 4: 66, 8: 69}[bar]
            note = reed_note(echo, bar_seconds * 0.92, 0.55, rng)
            add(bar_start + 0.12, note, 0.12, 0.18)

    # mid/side 轻微展开 + 峰值对齐 -14 dBFS（比 v7 低 10dB，叠加不盖原曲）
    for i in range(n):
        mid = (left[i] + right[i]) * 0.5
        side = (left[i] - right[i]) * 0.5
        left[i] = mid + side * STEREO_WIDTH
        right[i] = mid - side * STEREO_WIDTH

    peak = max(float(np.max(np.abs(left))), float(np.max(np.abs(right))))
    gain = 10.0 ** (PEAK_TARGET_DBFS / 20.0) / max(peak, 1e-12)
    left *= gain
    right *= gain

    fade = int(0.008 * SR)
    left[:fade] *= np.linspace(0.0, 1.0, fade)
    right[:fade] *= np.linspace(0.0, 1.0, fade)
    left[-fade:] *= np.linspace(1.0, 0.0, fade)
    right[-fade:] *= np.linspace(1.0, 0.0, fade)

    stereo = np.stack((left, right), axis=1)
    pcm = np.round(np.clip(stereo, -1.0, 1.0) * 32767.0).astype("<i2")
    wav_path = os.path.join(OUT_DIR, NAME + ".wav")
    with wave.open(wav_path, "wb") as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())

    mono = stereo.mean(axis=1)
    rms = float(np.sqrt(np.mean(stereo ** 2)))
    pk = float(np.max(np.abs(stereo)))
    spec_fft = np.abs(np.fft.rfft(mono))
    freqs = np.fft.rfftfreq(len(mono), 1.0 / SR)
    power = spec_fft ** 2
    total = max(power.sum(), 1e-12)
    report = {
        "name": NAME,
        "seed": SEED,
        "bpm": p["tempo"],
        "bars": bars,
        "key": spec["key"],
        "scale": spec["scale"],
        "chordProgression": [[t, notes] for t, notes in chords],
        "durationSeconds": round(n / SR, 4),
        "frames": n,
        "channels": 2,
        "sampleRate": SR,
        "rmsDbfs": round(20.0 * math.log10(max(rms, 1e-12)), 2),
        "peakDbfs": round(20.0 * math.log10(max(pk, 1e-12)), 2),
        "energyCentroidHz": round(float((power * freqs).sum() / total), 1),
        "energyBelow1kHz": round(100.0 * power[freqs < 1000].sum() / total, 2),
        "energy1to3kHz": round(100.0 * power[(freqs >= 1000) & (freqs < 3000)].sum() / total, 2),
        "clippedSamples": int(np.sum(np.abs(stereo) >= 0.999)),
        "firstFrame": [round(float(left[0]), 6), round(float(right[0]), 6)],
        "lastFrame": [round(float(left[-1]), 6), round(float(right[-1]), 6)],
    }
    with open(os.path.join(OUT_DIR, NAME + ".report.json"), "w", encoding="utf-8") as fh:
        json.dump(report, fh, ensure_ascii=False, indent=2)
    print(json.dumps(report, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
