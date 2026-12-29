# -*- coding: utf-8 -*-
"""屿见 · 风琴音色对照样稿（不接入游戏，仅试听选方向）。

【假设 H1】用户说的「风琴」尚未指定种类，先出两版同一旋律的 A/B 对照：
  · reed_organ_probe.wav    —— 簧片风琴（手风琴 / 口风琴方向）：双簧片失谐 + 谐波列
                              + 极轻风箱气息 + 慢起音；温暖、贴近闽南侨乡气质。
  · drawbar_organ_probe.wav —— 拉杆风琴（gmaudio 现成 organ 波形：sin + 0.5sin2
                              + 0.25sin3）：干净但偏教堂 / 电风琴，供对比排除。

旋律：A 大调五声 A4 - B4 - C#5 - E5 - F#5 - E5，与 v7 海岛 BGM 及点击音 A5/C#6/E6 协和。
规格：44100Hz / 16-bit / mono / 峰值 -4 dBFS / 4.00s。
"""
from __future__ import annotations

import json
import math
import os
import sys
import wave

import numpy as np

SR = 44100
SEED = 20261226
TARGET_PEAK_DBFS = -4.0
NOTES = [
    ("A4", 440.000),
    ("B4", 493.883),
    ("C#5", 554.365),
    ("E5", 659.255),
    ("F#5", 739.989),
    ("E5", 659.255),
]
STEP = 0.55
TAIL = 0.70
DURATION = STEP * len(NOTES) + TAIL


def adsr(n: int, attack: float, release: float, sustain: float = 1.0) -> np.ndarray:
    a = max(1, int(attack * SR))
    r = max(1, int(release * SR))
    env = np.full(n, sustain, dtype=np.float64)
    env[:a] = np.linspace(0.0, 1.0, a, endpoint=True)
    env[-r:] *= np.linspace(1.0, 0.0, r, endpoint=True)
    return env


def reed_voice(freq: float, dur: float, rng: np.random.Generator) -> np.ndarray:
    """自由簧片近似：双簧片 ±6 cents 失谐 + 1/n^1.15 谐波列 + 风箱气息。"""
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    env = adsr(n, 0.028, 0.095)

    # 风箱起伏：极轻的慢速振幅摆动，手风琴的呼吸感
    bellows = 1.0 + 0.035 * np.sin(2.0 * math.pi * 0.85 * t)

    out = np.zeros(n, dtype=np.float64)
    for detune_cents in (-6.0, 6.0):
        f = freq * (2.0 ** (detune_cents / 1200.0))
        for k in range(1, 7):
            amp = 1.0 / (k ** 1.15)
            # 高次谐波在木质腔体里衰减更多
            if k >= 4:
                amp *= 0.72 ** (k - 3)
            out += amp * np.sin(2.0 * math.pi * f * k * t + 0.13 * k)
    out *= 0.5  # 两片簧片

    # 风箱气息：带通气流声，只跟着音头与包络，幅度压在 -30dB 以下
    raw = rng.standard_normal(n)
    air = raw - np.convolve(raw, np.ones(24) / 24.0, mode="same")
    air_env = adsr(n, 0.010, 0.07) * np.exp(-t / 0.28)
    out += 0.018 * air * air_env
    return out * env * bellows


def drawbar_voice(freq: float, dur: float) -> np.ndarray:
    """gmaudio 现成 organ 波形：sin + 0.5*sin2 + 0.25*sin3，无失谐无气息。"""
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    env = adsr(n, 0.020, 0.120)
    raw = (np.sin(2.0 * math.pi * freq * t) +
           0.5 * np.sin(2.0 * math.pi * 2 * freq * t) +
           0.25 * np.sin(2.0 * math.pi * 3 * freq * t)) / 1.75
    return raw * env


def render(voice_fn, rng: np.random.Generator) -> np.ndarray:
    n = int(DURATION * SR)
    out = np.zeros(n, dtype=np.float64)

    # 极轻的低八度 A3 + E4 持续风琴垫，给短句一点「风箱托底」而不铺满
    pad_n = int((STEP * len(NOTES) + 0.25) * SR)
    pad_t = np.arange(pad_n, dtype=np.float64) / SR
    pad_env = adsr(pad_n, 0.06, 0.20)
    pad = (np.sin(2.0 * math.pi * 220.0 * pad_t) +
           0.6 * np.sin(2.0 * math.pi * 329.628 * pad_t)) * pad_env
    out[:pad_n] += 0.12 * pad

    for i, (_, freq) in enumerate(NOTES):
        start = int(i * STEP * SR)
        dur = min(STEP + 0.16, DURATION - i * STEP)
        seg = voice_fn(freq, dur, rng) if voice_fn is reed_voice else voice_fn(freq, dur)
        end = min(start + len(seg), n)
        out[start:end] += seg[:end - start]

    fade_out = int(0.015 * SR)
    out[-fade_out:] *= np.linspace(1.0, 0.0, fade_out)
    peak = float(np.max(np.abs(out)))
    out *= 10.0 ** (TARGET_PEAK_DBFS / 20.0) / max(peak, 1e-12)
    return out


def write_wav(path: str, buf: np.ndarray) -> None:
    pcm = np.round(np.clip(buf, -1.0, 1.0) * 32767.0).astype("<i2")
    with wave.open(path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())


def metrics(buf: np.ndarray) -> dict:
    rms = float(np.sqrt(np.mean(buf ** 2)))
    peak = float(np.max(np.abs(buf)))
    spec = np.abs(np.fft.rfft(buf))
    freqs = np.fft.rfftfreq(len(buf), 1.0 / SR)
    power = spec ** 2
    total = max(power.sum(), 1e-12)
    return {
        "durationSeconds": round(len(buf) / SR, 4),
        "rmsDbfs": round(20.0 * math.log10(max(rms, 1e-12)), 2),
        "peakDbfs": round(20.0 * math.log10(max(peak, 1e-12)), 2),
        "energyCentroidHz": round(float((power * freqs).sum() / total), 1),
        "clippedSamples": int(np.sum(np.abs(buf) >= 0.999)),
        "firstSample": round(float(buf[0]), 6),
        "lastSample": round(float(buf[-1]), 6),
    }


def main(out_dir: str) -> None:
    os.makedirs(out_dir, exist_ok=True)
    rng = np.random.default_rng(SEED)
    report = {}
    for name, fn in (("reed_organ_probe", reed_voice), ("drawbar_organ_probe", drawbar_voice)):
        buf = render(fn, rng)
        write_wav(os.path.join(out_dir, name + ".wav"), buf)
        report[name] = metrics(buf)
        print(name, json.dumps(report[name], ensure_ascii=False))
    with open(os.path.join(out_dir, "organ_probe.report.json"), "w", encoding="utf-8") as fh:
        json.dump({"seed": SEED, "notes": [n for n, _ in NOTES], "results": report},
                  fh, ensure_ascii=False, indent=2)


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else "out")
