#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""diag_v4.py —— 逐项关掉 v4 的增强，定位频谱重心变化来源。"""
import os
import sys

sys.path.insert(0, r"C:\Users\Admit\.workbuddy\plugins\marketplaces\experts\plugins\game-music-generator\skills\game-music-toolkit\scripts")
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import gen_bgm_v4 as g
import gmaudio.compose as compose
from gmaudio import analyze as alib, dsp, render, spec as sm

SCRIPTS = r"C:\Users\Admit\.workbuddy\plugins\marketplaces\experts\plugins\game-music-generator\skills\game-music-toolkit\scripts"


def render_variant(name, use_warm, use_humanize, use_widen):
    g.install_sine_warm()
    raw = {
        "kind": "bgm", "name": name, "sampleRate": g.SR, "seed": 20260927,
        "style": "ambient", "mood": "calm", "tempo": g.BPM, "key": "D",
        "scale": "majorPentatonic", "bars": g.BARS, "timeSignature": [4, 4],
        "loop": True, "density": 0.42, "reverb": 0.34, "swing": None, "saturation": 1.0,
        "motif": ["D4", "E4", "F#4", "A4", "F#4", "E4"],
        "properties": {"version": "diag"},
    }
    s = sm.normalize(raw)
    p = compose.resolve_params(s)
    p["arrangement"] = dict(p["arrangement"])
    pad_inst = "sine_warm" if use_warm else "sine_soft"
    p["arrangement"]["tracks"] = (
        ("low", "triangle_bass", "bass_whole", 0.24, 0.0, -1),
        ("sub", "sine_soft", "bass_whole", 0.10, 0.0, -2),
        ("pad", pad_inst, "chord_roll", 0.14, 0.20, 0),
        ("pad2", pad_inst, "chord_roll", 0.07, -0.25, 0),
        ("mid", "organ", "chord_roll", 0.10, -0.15, 0),
        ("arp", "harp_pluck", "arp_8", g.HARP_GAIN, -0.30, 0),
        ("counter", "harp_pluck", "counter", g.COUNTER_GAIN, 0.25, -1),
        ("lead", "marimba_fm", "melody_sparse", 0.13, 0.10, 0),
    )
    compose.make_chords = g.make_chords_roll
    try:
        score = compose.build_score(p, s)
    finally:
        compose.make_chords = g._ORIG_MAKE_CHORDS
    bpb = p["beats_per_bar"]
    g.add_seventh_voice(score, p)
    g.shift_pad2_octave(score)
    g.build_anticipation(score, g.BARS, bpb)
    if use_humanize:
        g.humanize(score, s["seed"], 60.0 / g.BPM, g.BARS * bpb)
    res = render.render_score(p, score, g.SR, loop=True, seed=s["seed"])
    trim = 10.0 ** (g.MASTER_TRIM_DB / 20.0)
    for i in range(len(res["left"])):
        res["left"][i] *= trim
        res["right"][i] *= trim
    if use_widen:
        g.stereo_widen(res["left"], res["right"], g.STEREO_WIDTH)
    g.realign_peak(res["left"], res["right"], g.PEAK_TARGET_DBFS)
    tmp = os.path.join(os.path.dirname(__file__), "_diag_" + name + ".wav")
    dsp.write_wav(tmp, res["left"], res["right"], g.SR, loop=True,
                  loop_start=res["loopStart"], loop_end=res["loopEnd"])
    m = alib.analyze_file(tmp, 40)
    try:
        os.remove(tmp)
    except OSError:
        pass
    return m["spectralCentroidHz"], m["rmsDbfs"], m["peakDbfs"], m["loopSeamSpike"]


print("变体                           重心Hz   RMS   峰值   接缝")
for nm, warm, hum, wid in [
    ("v3_base   ", False, False, False),
    ("warm_only ", True, False, False),
    ("humanonly ", False, True, False),
    ("widenonly ", False, False, True),
    ("warm+hum  ", True, True, False),
    ("warm+wid  ", True, False, True),
    ("hum+wid   ", False, True, True),
    ("full_v4   ", True, True, True),
]:
    c, r, pk, sp = render_variant(nm.strip(), warm, hum, wid)
    print("%s  %7.1f  %6.2f  %6.2f  %6.3f" % (nm, c, r, pk, sp))
