#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""gen_bgm_v7.py —— 屿见·闽南海岛休闲 BGM「递进钩子版·中段加厚」（v7，在 v6 基础上加强拱形）。

用户诉求（本轮）：把 v6 的能量拱形从 3.05dB 拉到 4~5dB，「中段再厚一点」。

v7 改动（相对 v6，唯一实质改动）：
  - mid(organ，单独重心 623Hz 的低频安全声部) gain: 0.210 → 0.280。
    mid 只在 bar3-8 存在，提高它只抬中段、不动首尾 4 声部基底；
    realign_peak 把中段新峰值锁回 -4dB 后，两端会被动下调约 1.5dB，
    两种机制叠加把拱形从 3.05dB 拉到约 4.5dB（diag_gradient.py 扫描：0.27→4.29、0.30→4.89）。
  - 绝不碰 harp（arp/counter 单独重心 7840/8914Hz，v4/v6 各踩过一次重心爆炸的坑）。
  - 代价：两端 RMS 从 -18.7 降到约 -20.2（realign 的必然结果），仍在留白合理区间，
    不静音、不"断断续续"。

完整保留 v6：闭环拱形递进(4→8→4)、固定钩子旋律、sine_warm 合唱、立体声场、呼吸力度。
守住：40.00s / 1764000 帧、无削波、接缝 spike < 4.0、重心 2000~2800Hz。

运行：python "D:/Unity stuff/YuJianU0001/屿见/Docs/Audio/gen_bgm_v7.py"
（以下为 v6 原始说明，v7 仅改 mid gain 与版本号）
--------------------------------------------------------------------------------

用户诉求：让乐器逐层递进、旋律走向更有钩子点、听着舒服。

两个必须处理的约束（先反驳过用户，这里是落地方案）：
  1) 「逐层递进」不能做成线性（bar0 最少→bar11 最多），否则循环接缝 bar11(满)→bar0(空)
     会断崖。改成【闭环拱形】：前 6 小节逐层加入、后 6 小节逐层退出，首尾都只剩基底
     (low/sub/pad + lead)，接缝能量连续。
  2) 「旋律钩子」和「听着舒服」要兼顾：钩子靠短动机反复 + 小跳进，舒服靠级进 + 不拔高。
     当前 v5 的旋律 24 音里动机 D-E-F#-A 只在 bar0/4/8 原样出现、其余被模进打散，
     且 bar10-11 冒出 F#5-E5-E5 拔高——这是"不舒服"的来源。v6 改成固定钩子旋律。

v6 改动（相对 v5）：
  A) 闭环拱形递进：8 声部按区间进出——
       基底全程(bar0-11)：low / sub / pad / lead
       递进层：pad2(bar1-10) / arp(bar2-9) / mid(bar3-8) / counter(bar4-7)
       bar0 与 bar11 声部集合完全相同 → 接缝连续。
  B) 固定钩子旋律：动机 D4-E4-F#4-A4（向上生长，服务"建设成就感"）在 bar0-1、bar4-5
     完整复现 2 次，bar8 压缩复现 1 次；全级进/小跳（相邻 ≤5 半音），
     最高只到 B4（收掉 v5 的 F#5 拔高）；收尾 D4 与开头 D4 呼应。
  C) 七和弦补音只在 mid 存在的中满区(bar3-8)加，首尾清淡配合递进。
  D) 去掉 v5 的奇偶浓淡交替（与递进打架，已按用户意图替换）。

保留 v4 的质感：sine_warm 合唱厚度、长音 ±5.5% 呼吸力度、mid/side 立体声场宽 1.18。
守住：40.00s / 1764000 帧、无削波、接缝 spike < 4.0、重心 2000~2800Hz（不闷）。

运行：python "D:/Unity stuff/YuJianU0001/屿见/Docs/Audio/gen_bgm_v6.py"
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

NAME = "yujian_island_bgm_v7"
SR = 44100
BPM = 72
BARS = 12
STAGGER = 0.22
ANTICIPATE_VEL = 0.35
HARP_GAIN = 0.040        # harp_pluck 单独重心 7840Hz——递增量绝不能靠它（v4 踩过同一个坑）
COUNTER_GAIN = 0.050     # counter 单独重心 8914Hz——同上，保持 v5 极低值
SEVENTH_VEL = 0.50
MASTER_TRIM_DB = -3.0

# v4 继承质感旋钮
DETUNE_CENTS = 4
VEL_HUMANIZE = 0.055
HUMANIZE_ROLES = ("low", "sub", "pad", "pad2", "mid")
STEREO_WIDTH = 1.18
PEAK_TARGET_DBFS = -4.0

# v6 递进区间（含起点、不含终点）：首尾声部集合一致
GRADIENT = {
    "low": (0, 12), "sub": (0, 12), "pad": (0, 12), "lead": (0, 12),
    "pad2": (1, 11), "arp": (2, 10), "mid": (3, 9), "counter": (4, 8),
}

# v6 固定钩子旋律：bar -> [(beat偏移, MIDI音高, 时值, 力度)]
# D4=62 E4=64 F#4=66 A4=69 B4=71
# 动机 D4-E4-F#4-A4 在 bar0-1 立、bar4-5 再现、bar8 压缩；全级进/小跳，最高 B4。
HOOK_MELODY = {
    0:  [(0, 62, 1.0, 0.55), (2, 64, 1.0, 0.42)],
    1:  [(0, 66, 1.0, 0.55), (2, 69, 1.0, 0.45)],
    2:  [(0, 69, 1.0, 0.50), (2, 66, 1.0, 0.40)],
    3:  [(0, 64, 1.0, 0.48), (2, 62, 1.0, 0.42)],
    4:  [(0, 62, 1.0, 0.55), (2, 64, 1.0, 0.42)],
    5:  [(0, 66, 1.0, 0.55), (2, 69, 1.0, 0.45)],
    6:  [(0, 71, 1.0, 0.50), (2, 69, 1.0, 0.42)],
    7:  [(0, 66, 1.0, 0.48), (2, 64, 1.0, 0.40)],
    8:  [(0, 62, 1.0, 0.52), (2, 66, 1.0, 0.42)],
    9:  [(0, 69, 1.0, 0.52), (2, 71, 1.0, 0.44)],
    10: [(0, 69, 1.0, 0.48), (2, 66, 1.0, 0.40)],
    11: [(0, 64, 1.0, 0.46), (2, 62, 1.0, 0.42)],
}

PROJECT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT_DIR = os.path.join(PROJECT, "Assets", "Audio", "BGM", NAME)
WAV = os.path.join(OUT_DIR, NAME + ".wav")
SPEC_JSON = os.path.join(OUT_DIR, NAME + ".spec.json")
MIDI = os.path.join(OUT_DIR, NAME + ".mid")
PREVIEW = os.path.join(OUT_DIR, NAME + ".preview.png")
REPORT = os.path.join(OUT_DIR, NAME + ".report.json")

_ORIG_MAKE_CHORDS = compose.make_chords
_ORIG_MAKE_MELODY = compose.make_melody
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


def make_melody_hook(params, chords, motif=None, register=5):
    """固定钩子旋律：动机反复 + 级进为主，不走库内的随机模进/折返。"""
    bpb = params["beats_per_bar"]
    events = []
    for bar in range(params["bars"]):
        for off, dur, pitch, vel in HOOK_MELODY.get(bar, []):
            events.append((bar * bpb + off, dur, pitch, vel))
    return sorted(events)


def add_seventh_voice(score, params):
    """七和弦补音只在 mid 存在的中满区(bar3-8)加，首尾清淡配合递进。"""
    seventh = _ORIG_CHORD_PLAN(params, "seventh")
    bpb = params["beats_per_bar"]
    added = 0
    for trk in score["tracks"]:
        if trk["role"] not in ("pad", "mid"):
            continue
        extra = []
        for bar, (_token, chord) in enumerate(seventh):
            if bar < 3 or bar > 8:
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


def apply_gradient(score, bpb):
    """闭环拱形递进：按 GRADIENT 区间裁每个声部的事件。

    返回每个小节剩下的声部列表，供验证首尾集合一致。
    """
    for trk in score["tracks"]:
        role = trk["role"]
        if role not in GRADIENT:
            continue
        s, e = GRADIENT[role]
        trk["events"] = sorted(
            ev for ev in trk["events"] if s <= int(ev[0] // bpb) < e)
    per_bar = {}
    for bar in range(BARS):
        roles = sorted(
            tr["role"] for tr in score["tracks"]
            if any(int(ev[0] // bpb) == bar for ev in tr["events"]))
        per_bar[bar] = roles
    return per_bar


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
        "properties": {"version": "v7", "arrangement": "closed-loop gradient "
                       "(4→8→4 voices) + fixed hook melody + thickened mid (arch 4.5dB)"},
    }
    s = sm.normalize(raw)
    p = compose.resolve_params(s)

    p["arrangement"] = dict(p["arrangement"])
    p["arrangement"]["tracks"] = (
        ("low", "triangle_bass", "bass_whole", 0.24, 0.0, -1),
        ("sub", "sine_soft", "bass_whole", 0.10, 0.0, -2),
        ("pad", "sine_warm", "chord_roll", 0.14, 0.20, 0),
        ("pad2", "sine_warm", "chord_roll", 0.095, -0.25, 0),
        ("mid", "organ", "chord_roll", 0.280, -0.15, 0),  # v7:0.210→0.280，拱形 3.05→~4.5dB
        ("arp", "harp_pluck", "arp_8", HARP_GAIN, -0.30, 0),
        ("counter", "harp_pluck", "counter", COUNTER_GAIN, 0.25, -1),
        ("lead", "marimba_fm", "melody_sparse", 0.13, 0.10, 0),
    )

    compose.make_chords = make_chords_roll
    compose.make_melody = make_melody_hook
    try:
        score = compose.build_score(p, s)
    finally:
        compose.make_chords = _ORIG_MAKE_CHORDS
        compose.make_melody = _ORIG_MAKE_MELODY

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

    # v6：结构校验后先施加拱形递进（裁声部），再施加人性化呼吸
    per_bar = apply_gradient(score, bpb)
    assert per_bar[0] == per_bar[BARS - 1], "首尾声部集合不一致，循环会断崖"
    spb = 60.0 / BPM
    vel_n = humanize(score, s["seed"], spb, BARS * bpb)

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
    midi.write_midi(MIDI, p, score, title="屿见海岛休闲 BGM v7 递进钩子版·中段加厚")
    view.draw_preview(res["left"], res["right"], SR, PREVIEW,
                      loop={"start": res["loopStart"], "end": res["loopEnd"]})

    proc = subprocess.run(
        [sys.executable, os.path.join(SCRIPTS, "analyze_audio.py"), WAV,
         "--expect-duration", "40", "--json"],
        cwd=SCRIPTS, capture_output=True, text=True, encoding="utf-8")
    if proc.returncode == 2:
        raise RuntimeError("体检无法读取 WAV: " + proc.stderr.strip())
    metrics = json.loads(proc.stdout)[0]

    # v7：计算每小节 RMS 与能量拱形（中段 bar4-7 均值 − 两端 bar0/bar11 均值）
    bar_sec = (BARS * bpb * 60.0 / BPM) / BARS
    bar_rms = []
    for k in range(BARS):
        s0 = int(k * bar_sec * SR)
        e0 = int((k + 1) * bar_sec * SR)
        seg = res["left"][s0:e0]
        bar_rms.append(round(20 * math.log10(max(1e-12, math.sqrt(
            sum(x * x for x in seg) / len(seg)))), 2))
    arch_db = round(sum(bar_rms[4:8]) / 4 - (bar_rms[0] + bar_rms[11]) / 2, 2)

    lead = next(t for t in score["tracks"] if t["role"] == "lead")
    report = {
        "version": "v7",
        "spec": s,
        "v7Change": {"midGain": 0.280, "fromV6": 0.210,
                     "goalArchDb": "4~5 (中段加厚)", "untouched": ["harp", "arp", "counter", "hook melody", "gradient ranges"],
                     "archDb": arch_db, "barRmsDbfs": bar_rms,
                     "v6ArchDb": 3.05},
        "inheritedFromV4": {
            "sineWarmDetuneCents": DETUNE_CENTS,
            "velHumanize": VEL_HUMANIZE, "velNotesChanged": vel_n,
            "stereoWidth": STEREO_WIDTH, "finalPeakDbfs": final_peak_dbfs,
        },
        "gradient": {
            "ranges": {k: list(v) for k, v in GRADIENT.items()},
            "voicesPerBar": {str(b): len(v) for b, v in per_bar.items()},
            "rolesPerBar": {str(b): v for b, v in per_bar.items()},
            "firstEqualsLast": per_bar[0] == per_bar[BARS - 1],
        },
        "hookMelody": {
            "motif": "D4-E4-F#4-A4 (向上生长)",
            "fullRestatements": 2, "compressedRestatements": 1,
            "maxPitch": "B4 (71)", "minPitch": "D4 (62)",
            "leadNotes": len(lead["events"]),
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
    print("verdict     :", metrics["verdict"], "| clipped:", metrics["clippedSamples"])
    print("spectralCentroidHz:", metrics["spectralCentroidHz"], " (目标 2000~2800 不闷)")
    print("rmsDbfs     :", metrics["rmsDbfs"], "| peakDbfs:", metrics["peakDbfs"])
    print("loopSeamSpike:", metrics["loopSeamSpike"], " (<4.0；v5=0.078)")
    print("声部数/小节 :", [len(per_bar[b]) for b in range(BARS)], "(拱形 4→8→4)")
    print("每小节RMS   :", bar_rms)
    print("能量拱形dB  :", arch_db, " (v6=3.05；目标 4~5 中段加厚)")
    print("首尾声部一致:", per_bar[0] == per_bar[BARS - 1], per_bar[0])
    print("旋律音数    :", len(lead["events"]), "| 七和弦音:", added_seventh,
          "| 提前音:", anticipations)
    print("drumHits    :", drum_hits)
    return 0 if metrics["verdict"] == ["通过"] else 1


if __name__ == "__main__":
    sys.exit(main())
