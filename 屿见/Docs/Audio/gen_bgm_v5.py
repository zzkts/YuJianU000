#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""gen_bgm_v5.py —— 屿见·闽南海岛休闲 BGM「留白呼吸版」（v5，在 v4 基础上做织体减法）。

v4 达标但用户反馈「背景和弦太满、要留白、契合核心体验」。诊断（report.json）证据：
  - pad / pad2 / mid 三层 firstBarStarts 完全相同 (0, 0.22, 0.44, 0.66)，
    每 0.22 拍三层同时各进一个音 → 和弦墙；
  - silentRatio 仅 0.0026（0.26%），整首几乎没有空档 → 没有呼吸。

v5 的核心：留白 = 疏密对比，不是删音符、不是降响度、不是把铺底拿掉。
  1) 浓淡交替：12 小节按奇偶分。偶数小节（浓）三层全铺；奇数小节（淡）
     和弦层削减约 64%——pad 只留根音+五音、pad2 只留根音、mid 只留根音，
     力度相应下调。bass/sub/arp/lead/旋律一律不动 → 低音连续性与五声旋律保留，
     「岛在变好」的温暖铺底仍在，服务建设/探索的成就感。
  2) 七和弦补音减半：只在浓小节加（24→12），力度 0.72→0.5，去掉冗余色彩。
  3) 声部错峰：pad2 整体延后 0.30 拍、mid 延后 0.60 拍进入，打破三层对齐，
     同一时刻不再是三音齐发。
  4) 保留 v4 全部质感：sine_warm 双振荡器合唱厚度、长音 ±5.5% 呼吸力度、
     mid/side 立体声场宽 1.18、arp 提前音 11 处、无鼓、五声旋律。

守住：40.00s / 1764000 帧、无削波、接缝 spike < 4.0、重心 2000~2800Hz（不闷）、
RMS 不过分偏低（留白允许自然下降，但不低于 -17.5dBFS）。

运行：python "D:/Unity stuff/YuJianU0001/屿见/Docs/Audio/gen_bgm_v5.py"
"""
from __future__ import annotations

import hashlib
import json
import os
import subprocess
import sys

SCRIPTS = r"C:\Users\Admit\.workbuddy\plugins\marketplaces\experts\plugins\game-music-generator\skills\game-music-toolkit\scripts"
if SCRIPTS not in sys.path:
    sys.path.insert(0, SCRIPTS)

import gmaudio.compose as compose  # noqa: E402
from gmaudio import dsp, midi, render, spec as sm, view  # noqa: E402

NAME = "yujian_island_bgm_v5"
SR = 44100
BPM = 72
BARS = 12
STAGGER = 0.22
ANTICIPATE_VEL = 0.35
HARP_GAIN = 0.04
COUNTER_GAIN = 0.05
SEVENTH_VEL = 0.50          # v5:七和弦补音力度下调（v4=0.72）
MASTER_TRIM_DB = -3.0

# v4 继承质感旋钮
DETUNE_CENTS = 4
VEL_HUMANIZE = 0.055
HUMANIZE_ROLES = ("low", "sub", "pad", "pad2", "mid")
STEREO_WIDTH = 1.18
PEAK_TARGET_DBFS = -4.0

# v5 留白旋钮
THIN_PAD_VEL = 0.90         # 淡小节 pad 骨架力度系数（勿过低，否则 RMS 塌陷）
THIN_ROOT_VEL = 0.70         # 淡小节 pad2/mid 根音力度系数（留白靠减音数，不靠压力度）
SHIFT_PAD2 = 0.30           # pad2 错峰延后（拍）
SHIFT_MID = 0.60            # mid 错峰延后（拍）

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
    """v5:给 pad/mid 的【浓小节(偶数)】补第 4 音（七和弦色彩）。淡小节不加。

    只加伴奏，不动旋律。相对 v4 从 24 处减到 12 处。
    """
    seventh = _ORIG_CHORD_PLAN(params, "seventh")
    bpb = params["beats_per_bar"]
    added = 0
    for trk in score["tracks"]:
        if trk["role"] not in ("pad", "mid"):
            continue
        extra = []
        for bar, (_token, chord) in enumerate(seventh):
            if bar % 2 == 1:          # v5:淡小节不加七音
                continue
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


# --------------------------- v4 新增(v5 继承)：质感处理 ---------------------------

def install_sine_warm():
    """注册 sine_warm：双振荡器轻微失谐，得到合唱/弦乐群的缓慢拍频厚度。"""
    compose.INSTRUMENTS["sine_warm"] = {
        "engine": "osc", "shape": "sine", "voices": 2, "detune": DETUNE_CENTS,
        "attack": 0.32, "decay": 0.45, "sustain": 0.82, "release": 0.75,
        "lowpass": (4200, 4200),
    }


def _unit(key: str) -> float:
    digest = hashlib.sha256(key.encode("utf-8")).digest()
    return int.from_bytes(digest[:8], "little") / float(1 << 64)


def humanize(score, seed, spb, total_beats):
    """只对长音/垫底声部做力度微扰，营造缓慢的呼吸感。返回力度改动数。"""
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
    """mid/side 声场宽度。W=1 无变化；W>1 拉开两侧，低频不受影响。"""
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


# --------------------------- v5 新增：留白织体 ---------------------------

def apply_breathing(score, bars, bpb):
    """浓淡交替 + 声部错峰：把三层对齐的和弦墙拆成有呼吸的织体。

    偶数小节（浓）：pad/pad2/mid 全铺；pad2/mid 施加错峰延后。
    奇数小节（淡）：
      - pad  只留 根音+五音（events[0], events[2]），力度 ×THIN_PAD_VEL；
      - pad2 只留 根音，力度 ×THIN_ROOT_VEL；
      - mid  只留 根音，力度 ×THIN_ROOT_VEL。
    bass/sub/arp/counter/lead 一律不动 → 低音连续性与五声旋律保留。

    返回削掉的和弦音数量。
    """
    shifts = {"pad": 0.0, "pad2": SHIFT_PAD2, "mid": SHIFT_MID}
    removed = 0
    for trk in score["tracks"]:
        role = trk["role"]
        if role not in shifts:
            continue
        shift = shifts[role]
        bybar = {}
        for beat, dur, pitch, vel in trk["events"]:
            bybar.setdefault(int(beat // bpb), []).append((beat, dur, pitch, vel))
        ev2 = []
        for bar in sorted(bybar):
            events = sorted(bybar[bar])
            is_thin = (bar % 2 == 1)
            if is_thin and role == "pad":
                # 淡小节 pad：根音+五音（取首、尾两个三和弦音），去掉中间三音/七音
                keep = [events[0], events[2]] if len(events) >= 3 else events
                removed += len(events) - len(keep)
                for beat, dur, pitch, vel in keep:
                    ev2.append((beat + shift, dur, pitch, vel * THIN_PAD_VEL))
            elif is_thin and role in ("pad2", "mid"):
                # 淡小节 pad2/mid：只留根音，力度下调
                beat, dur, pitch, vel = events[0]
                removed += len(events) - 1
                ev2.append((beat + shift, dur, pitch, vel * THIN_ROOT_VEL))
            else:
                # 浓小节：全部保留，施加错峰
                for beat, dur, pitch, vel in events:
                    ev2.append((beat + shift, dur, pitch, vel))
        trk["events"] = sorted(ev2)
    return removed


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
        "properties": {"version": "v5", "arrangement": "breathing/negative-space: "
                       "alternating dense/thin bars + staggered voices + 7th only on dense"},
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

    # v5：结构校验之后施加留白织体（浓淡 + 错峰），再施加人性化
    removed = apply_breathing(score, BARS, bpb)
    spb = 60.0 / BPM
    vel_n = humanize(score, s["seed"], spb, BARS * bpb)

    # 错峰后再次确认起音不越界
    max_beat2 = max(e[0] for t in score["tracks"] for e in t["events"])
    assert max_beat2 < BARS * bpb, "留白错峰后事件越过循环边界"

    res = render.render_score(p, score, SR, loop=True, seed=s["seed"])
    assert len(res["left"]) == int(BARS * bpb * 60.0 / BPM * SR) == 1764000

    trim = 10.0 ** (MASTER_TRIM_DB / 20.0)
    for i in range(len(res["left"])):
        res["left"][i] *= trim
        res["right"][i] *= trim
    stereo_widen(res["left"], res["right"], STEREO_WIDTH)
    width_gain, final_peak_dbfs = realign_peak(res["left"], res["right"], PEAK_TARGET_DBFS)

    dsp.write_wav(WAV, res["left"], res["right"], SR, loop=True,
                  loop_start=res["loopStart"], loop_end=res["loopEnd"])
    sm.dump_spec(s, SPEC_JSON)
    midi.write_midi(MIDI, p, score, title="屿见海岛休闲 BGM v5 留白呼吸版")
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
        "version": "v5",
        "spec": s,
        "inheritedFromV4": {
            "sineWarmDetuneCents": DETUNE_CENTS,
            "velHumanize": VEL_HUMANIZE, "velNotesChanged": vel_n,
            "humanizeRoles": list(HUMANIZE_ROLES),
            "stereoWidth": STEREO_WIDTH, "widthGain": round(width_gain, 6),
            "finalPeakDbfs": final_peak_dbfs,
        },
        "negativeSpace": {
            "pattern": "even bars dense / odd bars thin (12 bars = 6 dense + 6 thin)",
            "thinPadVel": THIN_PAD_VEL, "thinRootVel": THIN_ROOT_VEL,
            "shiftPad2Beats": SHIFT_PAD2, "shiftMidBeats": SHIFT_MID,
            "seventhVel": SEVENTH_VEL, "seventhOnlyOnDense": True,
            "chordNotesRemoved": removed,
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
          " (v4=2556；目标 2000~2800 不闷)")
    print("rmsDbfs     :", metrics["rmsDbfs"], "| peakDbfs:", metrics["peakDbfs"],
          " (v4=-16.1)")
    print("silentRatio :", metrics["silentRatio"], " (v4=0.0026；留白应上升)")
    print("crestFactorDb:", metrics["crestFactorDb"])
    print("loopSeamSpike:", metrics["loopSeamSpike"], " (v4=0.126；<4.0)")
    print("drumHits    :", drum_hits, "| 七和弦音:", added_seventh, "(v4=24)")
    print("留白削减    : 和弦层删减", removed, "音；长音力度改动", vel_n, "处")
    print("声场宽度    :", STEREO_WIDTH, "| 重新对齐增益:", round(width_gain, 6))
    return 0 if metrics["verdict"] == ["通过"] else 1


if __name__ == "__main__":
    sys.exit(main())
