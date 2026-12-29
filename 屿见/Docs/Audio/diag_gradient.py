#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""diag_gradient.py —— 扫描 mid(organ 低频)/pad2 力度对 v6 拱形/重心/RMS 的影响。

目的：找 v7「中段加厚」的最佳参数（拱形 4~5dB，目标 4.5）。
只动 mid / pad2（低频安全声部），绝不碰 harp（arp/counter 单独重心 7840/8914Hz）。
注意：gain 在 build_score 时已 copy 进 score["tracks"][i]["gain"]，渲染读的是它，
所以必须直接改 score track 的 gain，改 arrangement 无效。
"""
from __future__ import annotations

import math
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import gen_bgm_v6 as g  # noqa: E402

SCRIPTS = g.SCRIPTS
if SCRIPTS not in sys.path:
    sys.path.insert(0, SCRIPTS)
from gmaudio import spec as sm  # noqa: E402


def build_base():
    g.install_sine_warm()
    raw = {
        "kind": "bgm", "name": "x", "sampleRate": 44100, "seed": 20260927,
        "style": "ambient", "mood": "calm", "tempo": 72, "key": "D",
        "scale": "majorPentatonic", "bars": 12, "timeSignature": [4, 4],
        "loop": True, "density": 0.42, "reverb": 0.34, "swing": None,
        "saturation": 1.0,
        "motif": ["D4", "E4", "F#4", "A4", "F#4", "E4"],
    }
    s = sm.normalize(raw)
    p = g.compose.resolve_params(s)
    p["arrangement"] = dict(p["arrangement"])
    p["arrangement"]["tracks"] = (
        ("low", "triangle_bass", "bass_whole", 0.24, 0.0, -1),
        ("sub", "sine_soft", "bass_whole", 0.10, 0.0, -2),
        ("pad", "sine_warm", "chord_roll", 0.14, 0.20, 0),
        ("pad2", "sine_warm", "chord_roll", 0.095, -0.25, 0),
        ("mid", "organ", "chord_roll", 0.210, -0.15, 0),
        ("arp", "harp_pluck", "arp_8", 0.040, -0.30, 0),
        ("counter", "harp_pluck", "counter", 0.050, 0.25, -1),
        ("lead", "marimba_fm", "melody_sparse", 0.13, 0.10, 0),
    )
    g.compose.make_chords = g.make_chords_roll
    g.compose.make_melody = g.make_melody_hook
    try:
        score = g.compose.build_score(p, s)
    finally:
        g.compose.make_chords = g._ORIG_MAKE_CHORDS
        g.compose.make_melody = g._ORIG_MAKE_MELODY
    bpb = p["beats_per_bar"]
    g.add_seventh_voice(score, p)
    g.shift_pad2_octave(score)
    g.build_anticipation(score, 12, bpb)
    g.apply_gradient(score, bpb)
    g.humanize(score, s["seed"], 60.0 / 72, 12 * bpb)
    return s, p, score


def measure(p, score, mid_gain, pad2_gain):
    # 直接改 score track 的 gain（渲染读这里）
    for t in score["tracks"]:
        if t["role"] == "mid":
            t["gain"] = mid_gain
        elif t["role"] == "pad2":
            t["gain"] = pad2_gain
    r = g.render.render_score(p, score, 44100, loop=True, seed=20260927)

    trim = 10.0 ** (-3.0 / 20.0)
    L = [x * trim for x in r["left"]]
    R = [x * trim for x in r["right"]]
    g.stereo_widen(L, R, 1.18)
    g.realign_peak(L, R, -4.0)

    sr = 44100
    bar = 40.0 / 12
    vals = []
    for k in range(12):
        s0 = int(k * bar * sr)
        e0 = int((k + 1) * bar * sr)
        seg = L[s0:e0]
        vals.append(20 * math.log10(max(1e-12, math.sqrt(sum(x * x for x in seg) / len(seg)))))
    arch = sum(vals[4:8]) / 4 - (vals[0] + vals[11]) / 2

    mono = (np.array(L) + np.array(R)) / 2
    n = sr * 8
    sp = np.abs(np.fft.rfft(mono[:n]))
    fr = np.fft.rfftfreq(n, 1.0 / sr)
    centroid = float((sp * fr).sum() / sp.sum())
    rms = 20 * math.log10(max(1e-12, math.sqrt(float(np.mean(mono ** 2)))))
    peak = 20 * math.log10(max(abs(x) for x in mono))
    return arch, centroid, rms, peak, vals


if __name__ == "__main__":
    s, p, score = build_base()
    print("%-8s %-8s %-8s %-8s %-8s" % ("midGain", "pad2", "拱形dB", "重心Hz", "RMSdB"), flush=True)
    for mg, pg in [(0.210, 0.095), (0.30, 0.095), (0.38, 0.095), (0.34, 0.12)]:
        a, c, r, pk, v = measure(p, score, mg, pg)
        print("%-8.3f %-8.3f %-8.2f %-8.0f %-8.2f" % (mg, pg, a, c, r), flush=True)
        print("   每小节RMS:", [round(x, 1) for x in v], flush=True)
