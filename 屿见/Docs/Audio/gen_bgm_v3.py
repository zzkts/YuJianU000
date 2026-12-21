#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""gen_bgm_v3.py —— 屿见·闽南海岛休闲 BGM 质感版（v3）。

在 v2（和弦错开进入、无鼓、去颗粒）基础上增加"质感"层次，同时守住
频谱重心 2000~2800Hz / RMS -14~-16dBFS / 不抢戏的边界：

  - 8 声部：低音 triangle_bass + sub 低音 sine_soft(-2 八度) + pad sine_soft
    + pad2 sine_soft(+12 半音，空气层) + mid organ + arp harp_pluck
    + counter harp_pluck(主旋律延迟半拍降八度呼应) + lead marimba_fm；
  - 和声加厚：pad / mid 的 chord_roll 每小节补第 4 音（七和弦色彩，Dmaj7/Bm7/Gmaj7/A7），
    只加在伴奏层，**不改主旋律**（chord_plan 仍按三和弦生成旋律，避免 motif 被改掉）；
  - 混响 0.30 → 0.34；密度 0.40 → 0.42；保持无鼓、chord_roll 错开、提前搭桥音；
  - 母带衰减 -3.0dB 抵消 render 强制 normalize（峰值约 -4.0dBFS，给音效留 headroom）。

运行：python "D:/Unity stuff/YuJianU0001/屿见/Docs/Audio/gen_bgm_v3.py"
"""
from __future__ import annotations

import json
import os
import subprocess
import sys

SCRIPTS = r"C:\Users\Admit\.workbuddy\plugins\marketplaces\experts\plugins\game-music-generator\skills\game-music-toolkit\scripts"
if SCRIPTS not in sys.path:
    sys.path.insert(0, SCRIPTS)

import gmaudio.compose as compose  # noqa: E402
from gmaudio import dsp, midi, render, spec as sm, view  # noqa: E402

NAME = "yujian_island_bgm_v3"
SR = 44100
BPM = 72
BARS = 12
STAGGER = 0.22
ANTICIPATE_VEL = 0.35
HARP_GAIN = 0.04
COUNTER_GAIN = 0.05
SEVENTH_VEL = 0.72
MASTER_TRIM_DB = -3.0

PROJECT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT_DIR = os.path.join(PROJECT, "Assets", "Audio", "BGM", NAME)
WAV = os.path.join(OUT_DIR, NAME + ".wav")
SPEC_JSON = os.path.join(OUT_DIR, NAME + ".spec.json")
MIDI = os.path.join(OUT_DIR, NAME + ".mid")
PREVIEW = os.path.join(OUT_DIR, NAME + ".preview.png")
REPORT = os.path.join(OUT_DIR, NAME + ".report.json")

# ---------------------------------------------------------------- patch ---
_ORIG_MAKE_CHORDS = compose.make_chords
_ORIG_CHORD_PLAN = compose.chord_plan


def make_chords_roll(params, chords, pattern):
    """chord_roll：同一小节内三音依次错开进入，尾音不越过小节边界。"""
    if pattern != "chord_roll":
        return _ORIG_MAKE_CHORDS(params, chords, pattern)
    bpb = params["beats_per_bar"]
    out = []
    for bar, (_token, chord) in enumerate(chords):
        s = bar * bpb
        for i, pitch in enumerate(chord):
            out.append((s + i * STAGGER, bpb * 0.98 - i * STAGGER, pitch, 0.85))
    return out


def add_seventh_voice(score, params):
    """给 pad/mid 每小节补第 4 音（七和弦色彩）。只加伴奏，不动旋律。"""
    seventh = _ORIG_CHORD_PLAN(params, "seventh")
    bpb = params["beats_per_bar"]
    added = 0
    for trk in score["tracks"]:
        if trk["role"] not in ("pad", "mid"):
            continue
        extra = []
        for bar, (_token, chord) in enumerate(seventh):
            if len(chord) > 3:
                extra.append((bar * bpb + 3 * STAGGER, bpb * 0.98 - 3 * STAGGER,
                              chord[3], SEVENTH_VEL))
                added += 1
        trk["events"] = sorted(list(trk["events"]) + extra)
    return added


def shift_pad2_octave(score):
    """pad2 是空气层：chord_roll 忽略 octave 字段，这里手动 +12 半音。"""
    for trk in score["tracks"]:
        if trk["role"] == "pad2":
            trk["events"] = sorted((b, d, p + 12, v) for b, d, p, v in trk["events"])


def build_anticipation(score, bars, bpb):
    """把 arp 每小节 3.5 拍的原音改成下一小节和弦首音（不新增音符）。"""
    arp = next(tr for tr in score["tracks"] if tr["role"] == "arp")
    chords = score["chords"]
    hits = 0
    events = []
    for beat, dur, pitch, vel in arp["events"]:
        bar = int(beat // bpb)
        is_bar_tail = abs(beat - (bar * bpb + bpb - 0.5)) < 1e-6
        if 0 <= bar < bars - 1 and is_bar_tail:
            pitch = chords[bar + 1][1][0]
            vel = ANTICIPATE_VEL
            hits += 1
        events.append((beat, dur, pitch, vel))
    arp["events"] = sorted(events)
    return hits


def main():
    os.makedirs(OUT_DIR, exist_ok=True)

    raw = {
        "kind": "bgm", "name": NAME, "sampleRate": SR, "seed": 20260927,
        "style": "ambient", "mood": "calm", "tempo": BPM, "key": "D",
        "scale": "majorPentatonic", "bars": BARS, "timeSignature": [4, 4],
        "loop": True, "density": 0.42, "reverb": 0.34, "swing": None,
        "saturation": 1.0,
        "motif": ["D4", "E4", "F#4", "A4", "F#4", "E4"],
        "properties": {"version": "v3", "arrangement": "chord_roll + 7th pad + sub/pad2/counter"},
    }
    s = sm.normalize(raw)
    p = compose.resolve_params(s)

    p["arrangement"] = dict(p["arrangement"])
    p["arrangement"]["tracks"] = (
        ("low", "triangle_bass", "bass_whole", 0.24, 0.0, -1),
        ("sub", "sine_soft", "bass_whole", 0.10, 0.0, -2),
        ("pad", "sine_soft", "chord_roll", 0.14, 0.20, 0),
        ("pad2", "sine_soft", "chord_roll", 0.07, -0.25, 0),
        ("mid", "organ", "chord_roll", 0.10, -0.15, 0),
        ("arp", "harp_pluck", "arp_8", HARP_GAIN, -0.30, 0),
        ("counter", "harp_pluck", "counter", COUNTER_GAIN, 0.25, -1),
        ("lead", "marimba_fm", "melody_sparse", 0.13, 0.10, 0),
    )

    compose.make_chords = make_chords_roll
    try:
        score = compose.build_score(p, s)
    finally:
        compose.make_chords = _ORIG_MAKE_CHORDS

    bpb = p["beats_per_bar"]
    added_seventh = add_seventh_voice(score, p)
    shift_pad2_octave(score)
    anticipations = build_anticipation(score, BARS, bpb)

    checks = {}
    for role in ("pad", "mid"):
        trk = next(t for t in score["tracks"] if t["role"] == role)
        first_bar = [e[0] for e in trk["events"] if e[0] < bpb]
        checks[role + "FirstBarStarts"] = [round(x, 3) for x in first_bar]
        assert len(set(first_bar)) == len(first_bar), role + " 和弦没有错开"
    max_beat = max(e[0] for t in score["tracks"] for e in t["events"])
    assert max_beat < BARS * bpb, "事件越过循环边界"
    drum_hits = len(score["drums"])
    assert drum_hits == 0, "鼓声部未关闭"

    res = render.render_score(p, score, SR, loop=True, seed=s["seed"])
    assert len(res["left"]) == int(BARS * bpb * 60.0 / BPM * SR) == 1764000

    trim = 10.0 ** (MASTER_TRIM_DB / 20.0)
    for i in range(len(res["left"])):
        res["left"][i] *= trim
        res["right"][i] *= trim

    dsp.write_wav(WAV, res["left"], res["right"], SR, loop=True,
                  loop_start=res["loopStart"], loop_end=res["loopEnd"])
    sm.dump_spec(s, SPEC_JSON)
    midi.write_midi(MIDI, p, score, title="屿见海岛休闲 BGM v3")
    view.draw_preview(res["left"], res["right"], SR, PREVIEW,
                      loop={"start": res["loopStart"], "end": res["loopEnd"]})

    proc = subprocess.run(
        [sys.executable, os.path.join(SCRIPTS, "analyze_audio.py"), WAV,
         "--expect-duration", "40", "--json"],
        cwd=SCRIPTS, capture_output=True, text=True, encoding="utf-8")
    if proc.returncode == 2:
        raise RuntimeError("体检无法读取 WAV: " + proc.stderr.strip())
    metrics = json.loads(proc.stdout)[0]

    report = {
        "version": "v3",
        "spec": s,
        "music": dict(compose.summary(p, score), drumHits=drum_hits,
                      anticipationNotes=anticipations, seventhVoices=added_seventh),
        "render": {k: v for k, v in res.items() if k not in ("left", "right")},
        "validation": {"verdicts": metrics["verdict"], "metrics": metrics},
        "scoreCheck": checks,
        "files": [os.path.basename(f) for f in (WAV, SPEC_JSON, MIDI, PREVIEW)],
    }
    with open(REPORT, "w", encoding="utf-8", newline="\n") as fh:
        json.dump(report, fh, ensure_ascii=False, indent=2)
        fh.write("\n")

    print("WAV         :", WAV)
    print("时长/帧数   : %.2f s / %d" % (metrics["durationSeconds"], metrics["frames"]))
    print("verdict     :", metrics["verdict"])
    print("clippedSamples:", metrics["clippedSamples"])
    print("spectralCentroidHz:", metrics["spectralCentroidHz"],
          " (v2=2272；目标 2000~2800)")
    print("rmsDbfs     :", metrics["rmsDbfs"], "| peakDbfs:", metrics["peakDbfs"])
    print("crestFactorDb:", metrics["crestFactorDb"])
    print("loopSeamSpike:", metrics["loopSeamSpike"])
    print("drumHits    :", drum_hits, "| 七和弦音:", added_seventh)
    print("错开校验    :", checks, " 提前音:", anticipations)
    return 0 if metrics["verdict"] == ["通过"] else 1


if __name__ == "__main__":
    sys.exit(main())
