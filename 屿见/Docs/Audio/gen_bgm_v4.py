#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""gen_bgm_v4.py —— 屿见·闽南海岛休闲 BGM「质感版」（v4，在 v3 基础上增强）。

v3 已达标（重心 2488Hz / RMS -15.67 / 峰值 -4.0 / 接缝 0.114 / 全通过），
但听感仍偏「电子、机械、扁」。v4 针对三个真实的质感瓶颈，不靠加响度或高频：

  1) 合唱厚度：pad / pad2 从纯正弦 sine_soft 换成 sine_warm（双振荡器 ±6 音分失谐），
     得到缓慢的拍频起伏与厚度——真实弦乐群/合唱的本质，且不抬高频谱重心；
  2) 力度人性化：只对长音/垫底声部（low/sub/pad/pad2/mid）施加 ±5.5% 力度起伏，
     营造缓慢呼吸感；短音（arp/counter/lead）的高频瞬态完全保留——diag_v4.py
     实测对短音做力度/时值微扰会把重心从 2488Hz 拉到 1781Hz，故已弃用；
  3) 立体声场：渲染后做 mid/side 宽度 W=1.18，把 v3 近乎单声道的混响拉开成有宽度的声场。

守住 v3 的边界：无鼓、chord_roll 三音错开、七和弦只加伴奏、提前搭桥音、
40.00s / 1764000 帧、重心 2000~2800Hz、RMS -14~-16dBFS、峰值约 -4dBFS、接缝不离群。

运行：python "D:/Unity stuff/YuJianU0001/屿见/Docs/Audio/gen_bgm_v4.py"
"""
from __future__ import annotations

import hashlib
import json
import math
import os
import subprocess
import sys

SCRIPTS = r"C:\Users\Admit\.workbuddy\plugins\marketplaces\experts\plugins\game-music-generator\skills\game-music-toolkit\scripts"
if SCRIPTS not in sys.path:
    sys.path.insert(0, SCRIPTS)

import gmaudio.compose as compose  # noqa: E402
from gmaudio import dsp, midi, render, spec as sm, view  # noqa: E402

NAME = "yujian_island_bgm_v4"
SR = 44100
BPM = 72
BARS = 12
STAGGER = 0.22
ANTICIPATE_VEL = 0.35
HARP_GAIN = 0.04
COUNTER_GAIN = 0.05
SEVENTH_VEL = 0.72
MASTER_TRIM_DB = -3.0

# v4 增强旋钮
DETUNE_CENTS = 4          # 合唱失谐量（音分，越小拍频越缓、波峰因数越接近 v3）
VEL_HUMANIZE = 0.055      # 力度微扰 ±5.5%，只作用于长音声部（呼吸感）
HUMANIZE_ROLES = ("low", "sub", "pad", "pad2", "mid")  # 长音/垫底声部
STEREO_WIDTH = 1.18       # mid/side 声场宽度
PEAK_TARGET_DBFS = -4.0   # 宽度处理后重新对齐的峰值上限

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


# --------------------------- v4 新增：质感处理 ---------------------------

def install_sine_warm():
    """注册 sine_warm：双振荡器轻微失谐，得到合唱/弦乐群的缓慢拍频厚度。

    render.py 通过 `from .compose import INSTRUMENTS` 持有同一个 dict 引用，
    这里改 compose.INSTRUMENTS 即可让 render.render_note 也用上新音色。
    """
    compose.INSTRUMENTS["sine_warm"] = {
        "engine": "osc", "shape": "sine", "voices": 2, "detune": DETUNE_CENTS,
        "attack": 0.32, "decay": 0.45, "sustain": 0.82, "release": 0.75,
        "lowpass": (4200, 4200),
    }


def _unit(key: str) -> float:
    """确定性的 [0,1) 伪随机，基于字符串 key。同一种子每次渲染结果一致。"""
    digest = hashlib.sha256(key.encode("utf-8")).digest()
    return int.from_bytes(digest[:8], "little") / float(1 << 64)


def humanize(score, seed, spb, total_beats):
    """只对长音/垫底声部做力度微扰，营造缓慢的「呼吸感」。返回力度改动数。

    关键教训（diag_v4.py 实测）：对短音声部做力度/时值微扰会把频谱重心从
    2488Hz 拉到 1781Hz（幅度加权下高频短音被压低）。因此：
      - 只对 low/sub/pad/pad2/mid 施加 ±VEL_HUMANIZE 的力度起伏；
      - arp/counter/lead 的高频瞬态完全保留，起音一律不动。
    ambient 的质感来自垫底音的强弱呼吸，而非短音的机械抖动。
    """
    vel_n = 0
    for trk in score["tracks"]:
        role = trk["role"]
        if role not in HUMANIZE_ROLES:
            continue
        ev2 = []
        for idx, (beat, dur, pitch, vel) in enumerate(trk["events"]):
            hv = _unit(f"{seed}|{role}|{idx}|vel")
            vel2 = vel * (1.0 + (hv * 2.0 - 1.0) * VEL_HUMANIZE)
            vel2 = max(0.15, min(1.0, vel2))
            if abs(vel2 - vel) > 1e-9:
                vel_n += 1
            ev2.append((beat, dur, pitch, vel2))
        trk["events"] = sorted(ev2)
    return vel_n


def stereo_widen(left, right, width):
    """mid/side 声场宽度。W=1 无变化；W>1 拉开两侧，低频（近乎单声道）不受影响。"""
    if abs(width - 1.0) < 1e-9:
        return
    for i in range(len(left)):
        mid = (left[i] + right[i]) * 0.5
        side = (left[i] - right[i]) * 0.5
        left[i] = mid + side * width
        right[i] = mid - side * width


def realign_peak(left, right, target_dbfs):
    """宽度处理后把峰值对齐到 target_dbfs，返回实际使用的增益与峰值 dBFS。"""
    peak = max(abs(x) for x in left) if left else 0.0
    peak = max(peak, max((abs(x) for x in right), default=0.0))
    if peak <= 1e-12:
        return 1.0, -120.0
    gain = (10.0 ** (target_dbfs / 20.0)) / peak
    for i in range(len(left)):
        left[i] *= gain
        right[i] *= gain
    return gain, dsp.dbfs(peak * gain)


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    install_sine_warm()

    raw = {
        "kind": "bgm", "name": NAME, "sampleRate": SR, "seed": 20260927,
        "style": "ambient", "mood": "calm", "tempo": BPM, "key": "D",
        "scale": "majorPentatonic", "bars": BARS, "timeSignature": [4, 4],
        "loop": True, "density": 0.42, "reverb": 0.34, "swing": None,
        "saturation": 1.0,
        "motif": ["D4", "E4", "F#4", "A4", "F#4", "E4"],
        "properties": {"version": "v4", "arrangement": "chord_roll + 7th pad + "
                       "sine_warm choir + humanize + stereo width"},
    }
    s = sm.normalize(raw)
    p = compose.resolve_params(s)

    p["arrangement"] = dict(p["arrangement"])
    p["arrangement"]["tracks"] = (
        ("low", "triangle_bass", "bass_whole", 0.24, 0.0, -1),
        ("sub", "sine_soft", "bass_whole", 0.10, 0.0, -2),
        ("pad", "sine_warm", "chord_roll", 0.14, 0.20, 0),
        ("pad2", "sine_warm", "chord_roll", 0.07, -0.25, 0),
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

    # v4：在结构校验之后、渲染之前施加人性化（不破坏错开/提前音/边界检查）
    spb = 60.0 / BPM
    vel_n = humanize(score, s["seed"], spb, BARS * bpb)

    res = render.render_score(p, score, SR, loop=True, seed=s["seed"])
    assert len(res["left"]) == int(BARS * bpb * 60.0 / BPM * SR) == 1764000

    # v4：立体声场宽 + 峰值重新对齐（trim 之后做，保证最终 headroom）
    trim = 10.0 ** (MASTER_TRIM_DB / 20.0)
    for i in range(len(res["left"])):
        res["left"][i] *= trim
        res["right"][i] *= trim
    stereo_widen(res["left"], res["right"], STEREO_WIDTH)
    width_gain, final_peak_dbfs = realign_peak(res["left"], res["right"], PEAK_TARGET_DBFS)

    dsp.write_wav(WAV, res["left"], res["right"], SR, loop=True,
                  loop_start=res["loopStart"], loop_end=res["loopEnd"])
    sm.dump_spec(s, SPEC_JSON)
    midi.write_midi(MIDI, p, score, title="屿见海岛休闲 BGM v4")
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
        "version": "v4",
        "spec": s,
        "enhancements": {
            "sineWarmDetuneCents": DETUNE_CENTS,
            "velHumanize": VEL_HUMANIZE, "velNotesChanged": vel_n,
            "humanizeRoles": list(HUMANIZE_ROLES),
            "stereoWidth": STEREO_WIDTH, "widthGain": round(width_gain, 6),
            "finalPeakDbfs": final_peak_dbfs,
        },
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
          " (v3=2488；目标 2000~2800)")
    print("rmsDbfs     :", metrics["rmsDbfs"], "| peakDbfs:", metrics["peakDbfs"],
          "| 宽度后对齐:", final_peak_dbfs)
    print("crestFactorDb:", metrics["crestFactorDb"])
    print("loopSeamSpike:", metrics["loopSeamSpike"], " (v3=0.114)")
    print("drumHits    :", drum_hits, "| 七和弦音:", added_seventh)
    print("人性化      : 长音声部力度改动", vel_n, "处（短音瞬态保留）")
    print("声场宽度    :", STEREO_WIDTH, "| 重新对齐增益:", round(width_gain, 6))
    return 0 if metrics["verdict"] == ["通过"] else 1


if __name__ == "__main__":
    sys.exit(main())
