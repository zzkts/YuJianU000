# -*- coding: utf-8 -*-
"""屿见 · 全局按钮点击音（三选一）生成脚本。

两套音色档案：
  click  —— 默认。噪声触击 + 极短共振体，听感接近 UI 的"咔"，但保留三个音高。
  mallet —— 第一版。木琴式敲击，暖、圆、偏"咚"，适合更柔和的界面。

三音固定为 A 大三和弦的三个音级，随机播放任意顺序都协和：
  click : A5 / C#6 / E6（880.00 / 1108.73 / 1318.51 Hz）
  mallet: A4 / C#5 / E5（440.00 / 554.37 / 659.25 Hz）

依赖：game-music-toolkit 的 gmaudio.dsp（纯标准库）。
复现：同参数逐字节一致（噪声种子固定）。

用法：python gen_ui_clicks.py <输出目录> [click|mallet]
"""
from __future__ import annotations

import json
import math
import os
import struct
import sys
from array import array

TOOLKIT = os.path.join(
    os.environ.get("GMAUDIO_ROOT", r"C:\Users\Admit\.workbuddy\plugins\marketplaces\experts\plugins\game-music-generator\skills\game-music-toolkit"),
    "scripts",
)
sys.path.insert(0, TOOLKIT)

from gmaudio.dsp import Rng, highpass1, noise, osc, remove_dc  # noqa: E402

SR = 44100
SEED = 20261209
TICK_SEED = 7717          # 触击噪声三音共用，保证"咔"的那一下完全一致

VARIANTS = (
    ("sfx_ui_click_a", "A5", 880.000, "低（主音）"),
    ("sfx_ui_click_b", "C#6", 1108.731, "中（大三度）"),
    ("sfx_ui_click_c", "E6", 1318.510, "高（纯五度）"),
)

MALLET_VARIANTS = (
    ("sfx_ui_click_a", "A4", 440.000, "低（主音）"),
    ("sfx_ui_click_b", "C#5", 554.365, "中（大三度）"),
    ("sfx_ui_click_c", "E5", 659.255, "高（纯五度）"),
)

PROFILES = {
    # 噪声触击为主，共振体只负责"这是哪个音"
    "click": {
        "variants": VARIANTS,
        "duration": 0.075,
        "tick_seconds": 0.0045,
        "tick_tau": 0.0011,
        "tick_lowpass": 6800.0,
        "tick_highpass": 900.0,
        "tick_level": 1.00,
        "body_tau": 0.013,
        "body_level": 0.40,
        "partial2_tau": 0.006,
        "partial2_level": 0.10,
        "partial4_tau": 0.0,        # 0 表示不启用
        "partial4_level": 0.0,
        "attack": 0.0004,
        "fade_out": 0.004,
        "target": ("peak", -3.0),   # 触击型素材按峰值定级，RMS 随音高变化很小
    },
    # 第一版：木琴（保留以便回退）
    "mallet": {
        "variants": MALLET_VARIANTS,
        "duration": 0.12,
        "tick_seconds": 0.006,
        "tick_tau": 0.0022,
        "tick_lowpass": 5000.0,
        "tick_highpass": 700.0,
        "tick_level": 0.12,
        "body_tau": 0.042,
        "body_level": 1.00,
        "partial2_tau": 0.020,
        "partial2_level": 0.10,
        "partial4_tau": 0.010,
        "partial4_level": 0.20,
        "attack": 0.0012,
        "fade_out": 0.008,
        "target": ("rms60", -14.0),
    },
}


def decay_env(n: int, sr: int, tau: float, attack: float, fade_out: float):
    """指数衰减 + 线性起音 + 末尾淡出（避免截断咔声）。"""
    env = array("d", bytes(8 * n))
    a = max(1, int(attack * sr))
    f = max(1, int(fade_out * sr))
    for i in range(n):
        t = i / float(sr)
        v = math.exp(-t / tau)
        if i < a:
            v *= i / float(a)
        if fade_out > 0.0 and i >= n - f:
            v *= (n - i) / float(f)
        env[i] = v
    return env


def make_click(freq: float, profile: dict):
    n = int(profile["duration"] * SR)
    out = array("d", bytes(8 * n))

    # 1) 共振体：决定音高
    body = osc(freq, n, SR, "sine",
               decay_env(n, SR, profile["body_tau"], profile["attack"], profile["fade_out"]))
    for i in range(n):
        out[i] = body[i] * profile["body_level"]

    p2 = osc(freq * 2.0, n, SR, "sine",
             decay_env(n, SR, profile["partial2_tau"], profile["attack"], 0.0))
    for i in range(n):
        out[i] += p2[i] * profile["partial2_level"]

    if profile["partial4_level"] > 0.0:
        p4 = osc(freq * 4.0, n, SR, "sine",
                 decay_env(n, SR, profile["partial4_tau"], profile["attack"], 0.0))
        for i in range(n):
            out[i] += p4[i] * profile["partial4_level"]

    # 2) 触击噪声：决定"咔"的质感；三音共用同一条，保证点击手感一致
    tn = max(1, int(profile["tick_seconds"] * SR))
    tick_env = decay_env(tn, SR, profile["tick_tau"], 0.0002, 0.0)
    tick = noise(tn, SR, Rng(TICK_SEED), tick_env, lowpass_hz=profile["tick_lowpass"])
    highpass1(tick, SR, profile["tick_highpass"])
    for i in range(min(tn, n)):
        out[i] += tick[i] * profile["tick_level"]

    remove_dc(out)
    return out


def rms_db(buf, upto: int):
    total = 0.0
    count = max(1, min(upto, len(buf)))
    for i in range(count):
        total += buf[i] * buf[i]
    rms = math.sqrt(total / count)
    return 20.0 * math.log10(rms) if rms > 1e-12 else -120.0


def peak(buf):
    return max(abs(v) for v in buf)


def normalize(buf, mode: str, target_dbfs: float):
    if mode == "rms60":
        current = rms_db(buf, int(0.06 * SR))
    else:
        current = 20.0 * math.log10(max(1e-12, peak(buf)))
    gain_db = target_dbfs - current
    gain = math.pow(10.0, gain_db / 20.0)
    for i in range(len(buf)):
        buf[i] *= gain
    return gain_db


def write_wav_mono(path: str, buf, sr: int):
    n = len(buf)
    pcm = bytearray(2 * n)
    for i, v in enumerate(buf):
        s = int(max(-1.0, min(1.0, v)) * 32767.0)
        pcm[2 * i] = s & 0xFF
        pcm[2 * i + 1] = (s >> 8) & 0xFF

    def chunk(tag: bytes, payload: bytes) -> bytes:
        return tag + struct.pack("<I", len(payload)) + payload + (b"\x00" if len(payload) % 2 else b"")

    fmt = struct.pack("<HHIIHH", 1, 1, sr, sr * 2, 2, 16)
    body = b"WAVE" + chunk(b"fmt ", fmt) + chunk(b"data", bytes(pcm))
    with open(path, "wb") as fh:
        fh.write(b"RIFF" + struct.pack("<I", len(body)) + body)


def main(out_dir: str, profile_name: str = "click"):
    profile = PROFILES[profile_name]
    os.makedirs(out_dir, exist_ok=True)
    report = []
    mode, target_dbfs = profile["target"]

    for index, (name, note, freq, label) in enumerate(profile["variants"]):
        buf = make_click(freq, profile)
        gain_db = normalize(buf, mode, target_dbfs)

        path = os.path.join(out_dir, name + ".wav")
        write_wav_mono(path, buf, SR)

        report.append({
            "file": name + ".wav",
            "note": note,
            "freqHz": round(freq, 3),
            "label": label,
            "durationSeconds": round(len(buf) / float(SR), 4),
            "rmsDbfs60ms": round(rms_db(buf, int(0.06 * SR)), 2),
            "peakDbfs": round(20.0 * math.log10(peak(buf)), 2),
            "normalizeGainDb": round(gain_db, 2),
        })
        print("%-18s %-4s %8.2f Hz  RMS %6.2f dBFS  Peak %6.2f dBFS" %
              (name, note, freq, report[-1]["rmsDbfs60ms"], report[-1]["peakDbfs"]))

    print("\n变体间音程：")
    base = profile["variants"][0][2]
    for name, note, freq, _ in profile["variants"]:
        cents = 1200.0 * math.log(freq / base, 2.0)
        print("  %-18s %-4s +%7.1f 音分  频率比 %.3f" % (name, note, cents, freq / base))

    with open(os.path.join(out_dir, "ui_click_variants.json"), "w", encoding="utf-8") as fh:
        json.dump({
            "spec": {
                "profile": profile_name,
                "sampleRate": SR, "channels": 1, "bits": 16,
                "durationSeconds": profile["duration"], "seed": SEED, "tickSeed": TICK_SEED,
                "timbre": "noise tick + short resonance" if profile_name == "click" else "marimba mallet",
                "normalize": {"mode": mode, "targetDbfs": target_dbfs},
            },
            "variants": report,
        }, fh, ensure_ascii=False, indent=2)


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else "out",
         sys.argv[2] if len(sys.argv) > 2 else "click")
