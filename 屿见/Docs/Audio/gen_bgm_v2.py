#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""gen_bgm_v2.py —— 屿见·闽南海岛休闲 BGM 升级版（和弦错开进入）。

直接调用 gmaudio 内部模块编制，不使用 musicgen.py CLI：
  - monkeypatch compose.make_chords 增加 chord_roll 型态（pad/mid 用）；
  - 浅拷贝 arrangement.tracks，替换为本曲 5 声部安全档；
  - 每小节末拍把 arp 原有的 3.5 拍音替换为"下一小节和弦首音"的提前音，
    不增加音符数、不跨循环边界（末小节跳过）。

输出：WAV / spec.json / MIDI / preview.png / report.json，并自动跑 analyze_audio.py 体检。
运行：python "D:/Unity stuff/YuJianU0001/屿见/Docs/Audio/gen_bgm_v2.py"
"""
from __future__ import annotations

import json
import os
import subprocess
import sys

# gmaudio 工具包脚本目录（已实测的内部 API 路径）
SCRIPTS = r"C:\Users\Admit\.workbuddy\plugins\marketplaces\experts\plugins\game-music-generator\skills\game-music-toolkit\scripts"
if SCRIPTS not in sys.path:
    sys.path.insert(0, SCRIPTS)

import gmaudio.compose as compose  # noqa: E402
from gmaudio import dsp, midi, render, spec as sm, view  # noqa: E402

NAME = "yujian_island_bgm_v2"
SR = 44100
BPM = 72
BARS = 12
STAGGER = 0.22          # 每个和弦音依次错开的拍数
ANTICIPATE_VEL = 0.35   # 提前音力度（降：避免高频搭桥音抢戏）
HARP_GAIN = 0.035       # harp_pluck 高频主因（单声部重心 5865Hz），大幅压低
MASTER_TRIM_DB = -3.5   # 母带电平衰减：render 强制 normalize 到 -1dBFS，需手动拉低 RMS 给音效留 headroom

PROJECT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT_DIR = os.path.join(PROJECT, "Assets", "Audio", "BGM", NAME)
WAV = os.path.join(OUT_DIR, NAME + ".wav")
SPEC_JSON = os.path.join(OUT_DIR, NAME + ".spec.json")
MIDI = os.path.join(OUT_DIR, NAME + ".mid")
PREVIEW = os.path.join(OUT_DIR, NAME + ".preview.png")
REPORT = os.path.join(OUT_DIR, NAME + ".report.json")

# ---------------------------------------------------------------- patch ---
_ORIG_MAKE_CHORDS = compose.make_chords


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
            # 下一小节和弦首音，抬到 arp 的上声部八度（与 arp_8 的第 4 音同音区）
            pitch = chords[bar + 1][1][0]   # 不再抬八度：原 +12 把高频搭桥音推高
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
        "loop": True, "density": 0.4, "reverb": 0.30, "swing": None,
        "saturation": 1.0,
        "motif": ["D4", "E4", "F#4", "A4", "F#4", "E4"],
        "properties": {"version": "v2", "arrangement": "chord_roll / bridged arp"},
    }
    s = sm.normalize(raw)
    p = compose.resolve_params(s)

    # 浅拷贝，绝不修改 STYLE_ARRANGEMENT 全局编制
    p["arrangement"] = dict(p["arrangement"])
    p["arrangement"]["tracks"] = (
        ("low", "triangle_bass", "bass_whole", 0.26, 0.0, -1),
        ("pad", "sine_soft", "chord_roll", 0.15, 0.20, 0),
        ("mid", "organ", "chord_roll", 0.11, -0.15, 0),
        ("arp", "harp_pluck", "arp_8", HARP_GAIN, -0.30, 0),
        ("lead", "marimba_fm", "melody_sparse", 0.13, 0.10, 0),
    )

    compose.make_chords = make_chords_roll
    try:
        score = compose.build_score(p, s)
    finally:
        compose.make_chords = _ORIG_MAKE_CHORDS

    bpb = p["beats_per_bar"]
    anticipations = build_anticipation(score, BARS, bpb)

    # 验收：pad/mid 同小节的三个音 start 必须互不相同；事件不得越出循环边界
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

    # render 末尾会 normalize 到 -1dBFS（不受声部 gain 影响），
    # 这里手动衰减母带电平，把 RMS 拉到 -14~-16，给游戏音效留 headroom。
    trim = 10.0 ** (MASTER_TRIM_DB / 20.0)
    for i in range(len(res["left"])):
        res["left"][i] *= trim
        res["right"][i] *= trim

    dsp.write_wav(WAV, res["left"], res["right"], SR, loop=True,
                  loop_start=res["loopStart"], loop_end=res["loopEnd"])
    sm.dump_spec(s, SPEC_JSON)
    midi.write_midi(MIDI, p, score, title="屿见海岛休闲 BGM v2")
    view.draw_preview(res["left"], res["right"], SR, PREVIEW,
                      loop={"start": res["loopStart"], "end": res["loopEnd"]})

    # 体检（与手工命令完全等价）
    proc = subprocess.run(
        [sys.executable, os.path.join(SCRIPTS, "analyze_audio.py"), WAV,
         "--expect-duration", "40", "--json"],
        cwd=SCRIPTS, capture_output=True, text=True, encoding="utf-8")
    if proc.returncode == 2:
        raise RuntimeError("体检无法读取 WAV: " + proc.stderr.strip())
    metrics = json.loads(proc.stdout)[0]

    report = {
        "version": "v2",
        "spec": s,
        "music": dict(compose.summary(p, score), drumHits=drum_hits,
                      anticipationNotes=anticipations),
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
          " (原版 3560 / soft 2178；目标 2000~2800)")
    print("rmsDbfs     :", metrics["rmsDbfs"])
    print("loopSeamSpike:", metrics["loopSeamSpike"])
    print("drumHits    :", drum_hits)
    print("错开校验    :", checks, " 提前音:", anticipations)
    print("输出文件    :", ", ".join(os.path.basename(f) for f in
                                 (WAV, SPEC_JSON, MIDI, PREVIEW, REPORT)))
    return 0 if metrics["verdict"] == ["通过"] else 1


if __name__ == "__main__":
    sys.exit(main())
