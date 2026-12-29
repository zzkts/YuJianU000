#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""gen_combat_samples.py —— 屿见·休闲战斗音乐风格候选样稿（A5 / B1 / C1 / D1）。

用途：供用户 A/B 试听筛选，不接入游戏（不进 Resources，不动 v7）。

统一基线（把调性与时长变量锁死，只听风格差异）：
  - 调性：D 大调五声（majorPentatonic），与现有氛围曲 v7 同调；
  - 和声：happy 明亮大调进行（I-IV-V-I / I-V-vi-IV / I-vi-ii-V），
    避开史诗/黑暗/紧张母题，服务「清扫无意志垃圾堆」而非「打怪」；
  - 长度：BPM 取 6 的倍数，bars = BPM/6，精确 40.00s / 1764000 帧无缝循环；
  - 母带：峰值 -4.0dBFS、无削波、接缝 spike < 4.0、立体声场宽 1.14；
  - 前景避让：不用 harp_pluck 做主打（单独重心 7840~8914Hz，v4/v6 踩过坑），
    鼓件用 soft 变体与低通 pluck，给钩爪/回收/点击音留 1~3kHz 空间。

四份风格：
  A5_lofi         84BPM / 14 小节 · 去颗粒 Lo-fi 慢拍（软鼓 + 电钢 + 切分，无底噪）
  B1_synth_arp    120BPM / 20 小节 · 合成器琶音（十六分 pluck + 四拍底鼓）
  C1_percussion   108BPM / 18 小节 · 纯打击驱动（复合鼓组 + 低频脉冲，无旋律墙）
  D1_pop          114BPM / 19 小节 · 五声流行（马林巴钩子 + 轻鼓 + 拨弦）

运行：python "D:/Unity stuff/YuJianU0001/屿见/Docs/Audio/gen_combat_samples.py"
"""
from __future__ import annotations

import hashlib
import json
import math
import os
import shutil
import subprocess
import sys

SCRIPTS = r"C:\Users\Admit\.workbuddy\plugins\marketplaces\experts\plugins\game-music-generator\skills\game-music-toolkit\scripts"
if SCRIPTS not in sys.path:
    sys.path.insert(0, SCRIPTS)

import gmaudio.compose as compose  # noqa: E402
from gmaudio import dsp, midi, render, spec as sm, view  # noqa: E402

SR = 44100
KEY = "D"
SCALE = "majorPentatonic"
MOOD = "happy"
SEED = 20260927
STAGGER = 0.18
STEREO_WIDTH = 1.14
PEAK_TARGET_DBFS = -4.0
MASTER_TRIM_DB = -2.0
PROJECT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
ROOT = os.path.join(PROJECT, "Assets", "Audio", "BGM", "combat_samples")

_ORIG_MAKE_CHORDS = compose.make_chords
_ORIG_MAKE_MELODY = compose.make_melody


# --------------------------------------------------------------------------
# 自定义音色：全部为低通受控的程序化合成，避免高频刺耳
# --------------------------------------------------------------------------
def install_custom_instruments():
    compose.INSTRUMENTS["sine_warm"] = {
        "engine": "osc", "shape": "sine", "voices": 2, "detune": 4,
        "attack": 0.22, "decay": 0.40, "sustain": 0.80, "release": 0.55,
        "lowpass": (4200, 4200),
    }
    # FM 电钢：比纯正弦泛音丰富，避免整曲重心发闷
    compose.INSTRUMENTS["epiano"] = {
        "engine": "fm2", "ratio": 2.0, "index": 1.1, "shape": "sine",
        "attack": 0.006, "decay": 0.34, "sustain": 0.40, "release": 0.22,
        "lowpass": (5200, 5200),
    }
    compose.INSTRUMENTS["pluck_synth"] = {
        "engine": "osc", "shape": "pulse25", "attack": 0.003, "decay": 0.11,
        "sustain": 0.18, "release": 0.06, "lowpass": (5200, 5200),
    }
    compose.INSTRUMENTS["lead_synth"] = {
        "engine": "osc", "shape": "pulse25", "attack": 0.006, "decay": 0.09,
        "sustain": 0.65, "release": 0.07, "lowpass": (5800, 5800),
    }
    compose.INSTRUMENTS["wood_click"] = {
        "engine": "osc", "shape": "triangle", "attack": 0.001, "decay": 0.045,
        "sustain": 0.04, "release": 0.02, "lowpass": (3800, 3800),
    }
    # 明亮木质敲击（木琴/竹梆）：FM 非谐泛音 3.5 倍 + 快速衰减，
    # 低通 7000Hz 控住高频毛刺，比 marimba_fm 更亮、更短促，不与 1~3kHz 钩爪音抢位置。
    compose.INSTRUMENTS["wood_bright"] = {
        "engine": "fm2", "ratio": 3.5, "index": 1.6, "shape": "sine",
        "percussive": 0.45, "attack": 0.002, "lowpass": (7000, 7000),
    }
    # 稳定版尼龙拨弦：库内 guitar_pluck 的 damping=0.62 使 2*damping*decay>1 会发散，
    # 这里 damping=0.50 保证 2*0.5*0.9965=0.9965<1，与 harp_pluck 同样收敛。
    compose.INSTRUMENTS["nylon_pluck"] = {
        "engine": "karplus", "decay": 0.9965, "damping": 0.50,
        "attack": 0.002, "release": 0.05,
    }


def make_chords_roll(params, chords, pattern):
    """和弦错开进入（避免整块和弦一起摁），尾音不越小节边界。"""
    if pattern != "chord_roll":
        return _ORIG_MAKE_CHORDS(params, chords, pattern)
    bpb = params["beats_per_bar"]
    out = []
    for bar, (_token, chord) in enumerate(chords):
        s = bar * bpb
        for i, pitch in enumerate(chord):
            out.append((s + i * STAGGER, bpb * 0.96 - i * STAGGER, pitch, 0.85))
    return out


# --------------------------------------------------------------------------
# 固定钩子旋律（D1 用，与 v7 同动机，收掉突兀拔高）
# D4=62 E4=64 F#4=66 A4=69 B4=71
# --------------------------------------------------------------------------
D1_HOOK = {
    0:  [(0, 62, 0.9, 0.58), (2, 64, 0.9, 0.44)],
    1:  [(0, 66, 0.9, 0.58), (2, 69, 0.9, 0.46)],
    2:  [(0, 69, 0.9, 0.52), (2, 66, 0.9, 0.42)],
    3:  [(0, 64, 0.9, 0.50), (2, 62, 0.9, 0.44)],
    4:  [(0, 62, 0.9, 0.58), (2, 64, 0.9, 0.44)],
    5:  [(0, 66, 0.9, 0.58), (2, 69, 0.9, 0.46)],
    6:  [(0, 71, 0.9, 0.52), (2, 69, 0.9, 0.44)],
    7:  [(0, 66, 0.9, 0.50), (2, 64, 0.9, 0.42)],
    8:  [(0, 62, 0.9, 0.54), (2, 66, 0.9, 0.44)],
    9:  [(0, 69, 0.9, 0.54), (2, 71, 0.9, 0.46)],
    10: [(0, 69, 0.9, 0.50), (2, 66, 0.9, 0.42)],
    11: [(0, 64, 0.9, 0.48), (2, 62, 0.9, 0.42)],
}


def make_melody_d1_hook(params, chords, motif=None, register=5):
    """19 小节：前 18 小节循环 12 小节钩子，末小节收回 D4 保证接缝。"""
    bpb = params["beats_per_bar"]
    out = []
    for bar in range(params["bars"]):
        src = D1_HOOK[bar % 12] if bar < params["bars"] - 1 else {
            0: [(0, 64, 0.9, 0.44), (2, 62, 0.9, 0.42)]
        }[0]
        for off, dur, pitch, vel in src:
            out.append((bar * bpb + off, dur, pitch, vel))
    return sorted(out)


# --------------------------------------------------------------------------
# 四份自定义鼓事件：首尾小节鼓型完全一致，不在 bar0 放 crash（保接缝）
# --------------------------------------------------------------------------
def drums_a5(bars, bpb, vel):
    """A5 去颗粒 Lo-fi：软 backbeat，每小节 8 击。"""
    ev = []
    for bar in range(bars):
        s = bar * bpb
        for off, kit, v in ((0, "kick", 0.72), (1, "snare_soft", 0.58),
                            (2, "kick", 0.62), (3, "snare_soft", 0.62),
                            (0.5, "hat_soft", 0.40), (1.5, "hat_soft", 0.34),
                            (2.5, "hat_soft", 0.40), (3.5, "hat_soft", 0.34)):
            ev.append((s + off, kit, v * vel))
    return sorted(ev)


def drums_b1(bars, bpb, vel):
    """B1 合成器琶音：四拍底鼓 + 反拍 hat + 每 4 小节轻加花，每小节 10 击。"""
    ev = []
    for bar in range(bars):
        s = bar * bpb
        for off, kit, v in ((0, "kick", 0.95), (1, "kick", 0.82),
                            (2, "kick", 0.95), (3, "kick", 0.82),
                            (1, "snare", 0.78), (3, "snare", 0.82),
                            (0.5, "hat_soft", 0.52), (1.5, "hat_soft", 0.52),
                            (2.5, "hat_soft", 0.52), (3.5, "hat_soft", 0.52)):
            ev.append((s + off, kit, v * vel * 0.68))
        if bar % 4 == 3 and bar < bars - 1:
            for i, kit in enumerate(("tom_high", "tom", "rim")):
                ev.append((s + 3.25 + i * 0.25, kit, (0.45 + 0.08 * i) * vel * 0.68))
    return sorted(ev)


def drums_c1(bars, bpb, vel):
    """C1 纯打击驱动：复合鼓组 + 木鱼 rim，每小节 14 击，无连续旋律。"""
    ev = []
    for bar in range(bars):
        s = bar * bpb
        for off, kit, v in ((0, "kick", 0.92), (0.5, "hat", 0.42),
                            (0.75, "rim", 0.82), (1, "tom_high", 0.78),
                            (1.5, "kick_soft", 0.62), (1.5, "hat", 0.38),
                            (1.75, "rim", 0.62), (2, "tom", 0.80),
                            (2.5, "rim", 0.80), (2.5, "hat", 0.42),
                            (3, "kick", 0.90), (3.5, "tom_high", 0.72),
                            (3.5, "hat", 0.38), (3.75, "rim", 0.62)):
            ev.append((s + off, kit, v * vel))
        if bar % 4 == 3 and bar < bars - 1:
            ev.append((s + 3.5, "snare_soft", 0.55 * vel))
    return sorted(ev)


def drums_d1(bars, bpb, vel):
    """D1 五声流行：轻 pop backbeat + 切分低鼓，每小节 9 击。"""
    ev = []
    for bar in range(bars):
        s = bar * bpb
        for off, kit, v in ((0, "kick", 0.92), (1, "snare", 0.76),
                            (2, "kick", 0.88), (2.5, "kick_soft", 0.48),
                            (3, "snare", 0.80),
                            (0.5, "hat_soft", 0.46), (1.5, "hat_soft", 0.42),
                            (2.5, "hat_soft", 0.46), (3.5, "hat_soft", 0.42)):
            ev.append((s + off, kit, v * vel))
    return sorted(ev)


def make_c1_wood_layer(params, chords):
    """C1 明亮木质层：只在鼓点空隙（.25 拍）落短促木质敲击，每小节 4 音。

    音高取当小节和弦音 +24（约 D5~A5），不写连续旋律，保持「打击驱动」定位；
    所有小节骨架一致，保证 40s 无缝循环接缝稳定。
    """
    bpb = params["beats_per_bar"]
    pattern = ((0.25, 0, 0.74), (1.25, 2, 0.58),
               (2.25, 1, 0.68), (3.25, 0, 0.52))
    out = []
    for bar, (_token, chord) in enumerate(chords):
        s = bar * bpb
        for off, idx, vel in pattern:
            pitch = chord[idx % len(chord)] + 24
            if pitch > 84:
                pitch -= 12
            out.append((s + off, 0.30, pitch, vel))
    return out


# --------------------------------------------------------------------------
# 风格配置
# --------------------------------------------------------------------------
CONFIGS = [
    {
        "code": "A5_lofi",
        "label": "A5 · Lo-fi 慢拍（去颗粒版）",
        "bpm": 84, "bars": 14,
        "style": "menu", "density": 0.34, "reverb": 0.24,
        "swing": 0.08, "saturation": 1.0, "velocity_scale": 0.78,
        "motif": ["D4", "F#4", "A4", "E4"],
        "tracks": (
            ("keys", "epiano", "chord_roll", 0.20, -0.16, 0),
            ("bass", "triangle_bass", "bass_walk", 0.16, 0.0, -1),
            ("lead", "marimba_fm", "melody_sparse", 0.16, 0.20, 0),
            ("pad", "sine_warm", "chord_hold", 0.045, 0.16, 0),
        ),
        "drums_fn": drums_a5, "drum_kit": "soft",
        "melody_hook": None,
        "note": "去底噪、去颗粒；仅保留软鼓 + 电钢 + 松弛切分，84BPM",
    },
    {
        "code": "B1_synth_arp",
        "label": "B1 · 合成器琶音",
        "bpm": 120, "bars": 20,
        "style": "battle", "density": 0.66, "reverb": 0.18,
        "swing": 0.0, "saturation": 1.0, "velocity_scale": 0.86,
        "motif": ["D4", "A4", "F#4", "E4", "A4"],
        "tracks": (
            ("arp", "pluck_synth", "arp_16", 0.20, -0.30, 1),
            ("bass", "saw_bass", "bass_octave_drive", 0.17, 0.0, -1),
            ("stab", "string_ensemble", "chord_stab", 0.115, 0.16, 0),
            ("lead", "lead_synth", "melody", 0.16, 0.10, 0),
        ),
        "drums_fn": drums_b1, "drum_kit": "acoustic",
        "melody_hook": None,
        "note": "十六分合成 pluck 低通 2800Hz + 四拍底鼓，推进感最强",
    },
    {
        "code": "C1_percussion",
        "label": "C1 · 打击驱动 + 明亮木质层",
        "bpm": 108, "bars": 18,
        "style": "menu", "density": 0.30, "reverb": 0.16,
        "swing": 0.0, "saturation": 1.0, "velocity_scale": 0.88,
        "motif": ["D4"],
        "tracks": (
            ("low", "triangle_bass", "bass_pump", 0.12, 0.0, -1),
            ("sub", "sine_soft", "bass_whole", 0.05, 0.0, -2),
            ("wood", "wood_click", "arp_8", 0.10, -0.20, 2),
        ),
        "extra_tracks": (("wood_bright", make_c1_wood_layer, 0.34, 0.24),),
        "drums_fn": drums_c1, "drum_kit": "acoustic",
        "melody_hook": None,
        "note": "无旋律墙，复合打击 + 低频脉冲；新增 .25 拍空隙的明亮木质敲击（wood_bright），与 wood_click 左右呼应；手鼓/木箱为合成近似",
        "backup_previous": "C1_percussion_pre_wood.wav",
    },
    {
        "code": "D1_pop",
        "label": "D1 · 五声流行",
        "bpm": 114, "bars": 19,
        "style": "puzzle", "density": 0.48, "reverb": 0.26,
        "swing": 0.0, "saturation": 1.0, "velocity_scale": 0.82,
        "motif": ["D4", "E4", "F#4", "A4", "F#4", "E4"],
        "tracks": (
            ("lead", "marimba_fm", "melody", 0.22, 0.05, 0),
            ("arp", "nylon_pluck", "arp_8", 0.065, -0.25, 0),
            ("bass", "triangle_bass", "bass_walk", 0.18, 0.0, -1),
            ("pad", "sine_warm", "chord_roll", 0.055, 0.20, 0),
        ),
        "drums_fn": drums_d1, "drum_kit": "acoustic",
        "melody_hook": make_melody_d1_hook,
        "note": "与 v7 同 D 五声钩子 + 轻流行鼓，衔接最顺",
    },
]


def stereo_widen(left, right, width):
    for i in range(len(left)):
        mid = (left[i] + right[i]) * 0.5
        side = (left[i] - right[i]) * 0.5
        left[i] = mid + side * width
        right[i] = mid - side * width


def realign_peak(left, right, target_dbfs):
    peak = max(max((abs(x) for x in left), default=0.0),
               max((abs(x) for x in right), default=0.0))
    if peak <= 1e-12:
        return 1.0, -120.0
    gain = (10.0 ** (target_dbfs / 20.0)) / peak
    for i in range(len(left)):
        left[i] *= gain
        right[i] *= gain
    return gain, dsp.dbfs(peak * gain)


def render_one(cfg):
    code = cfg["code"]
    out_dir = os.path.join(ROOT, code)
    os.makedirs(out_dir, exist_ok=True)
    wav = os.path.join(out_dir, code + ".wav")
    backup_name = cfg.get("backup_previous")
    if backup_name:
        backup_path = os.path.join(out_dir, backup_name)
        if os.path.exists(wav) and not os.path.exists(backup_path):
            shutil.copy2(wav, backup_path)
            print("已备份旧版 ->", backup_path, flush=True)
    spec_json = os.path.join(out_dir, code + ".spec.json")
    midi_path = os.path.join(out_dir, code + ".mid")
    preview = os.path.join(out_dir, code + ".preview.png")
    report_path = os.path.join(out_dir, code + ".report.json")

    raw = {
        "kind": "bgm", "name": code, "sampleRate": SR, "seed": SEED,
        "style": cfg["style"], "mood": MOOD, "tempo": cfg["bpm"],
        "key": KEY, "scale": SCALE, "bars": cfg["bars"],
        "timeSignature": [4, 4], "loop": True,
        "density": cfg["density"], "reverb": cfg["reverb"],
        "swing": cfg["swing"], "saturation": cfg["saturation"],
        "motif": cfg["motif"],
        "properties": {"sampleType": "combat_style_candidate", "styleCode": code,
                       "note": cfg["note"]},
    }
    s = sm.normalize(raw)
    p = compose.resolve_params(s)
    p["velocity_scale"] = cfg["velocity_scale"]
    p["arrangement"] = dict(p["arrangement"])
    p["arrangement"]["tracks"] = cfg["tracks"]
    p["arrangement"]["drums"] = cfg["drum_kit"]
    p["arrangement"]["drum_pattern"] = "none"  # 先让 build_score 出空鼓，随后替换为自定义鼓事件

    compose.make_chords = make_chords_roll
    if cfg["melody_hook"] is not None:
        compose.make_melody = cfg["melody_hook"]
    else:
        compose.make_melody = _ORIG_MAKE_MELODY
    try:
        score = compose.build_score(p, s)
    finally:
        compose.make_chords = _ORIG_MAKE_CHORDS
        compose.make_melody = _ORIG_MAKE_MELODY

    for role, ev_fn, gain, pan in cfg.get("extra_tracks", ()):
        chords = compose.chord_plan(p, "triad")
        score["tracks"].append({
            "role": role, "instrument": role, "gain": gain, "pan": pan,
            "pattern": ev_fn.__name__, "events": sorted(ev_fn(p, chords)),
        })

    bpb = p["beats_per_bar"]
    score["drums"] = cfg["drums_fn"](cfg["bars"], bpb, p["velocity_scale"])
    score["drum_kit"] = tuple()
    assert max(e[0] for t in score["tracks"] for e in t["events"]) < cfg["bars"] * bpb, \
        code + " 音符越过循环边界"
    assert score["drums"][-1][0] < cfg["bars"] * bpb, code + " 鼓越过循环边界"

    res = render.render_score(p, score, SR, loop=True, seed=s["seed"])
    # appliedGain 是渲染内部 normalize_peak 的增益；极小值意味着归一化前存在发散尖峰
    assert res["appliedGain"] > 0.02, \
        "%s 归一化前峰值异常（appliedGain=%.6f），疑似音色发散" % (code, res["appliedGain"])
    expect_frames = int(cfg["bars"] * bpb * 60.0 / cfg["bpm"] * SR)
    assert len(res["left"]) == expect_frames == 1764000, \
        "%s 帧数 %d 非 1764000" % (code, len(res["left"]))

    trim = 10.0 ** (MASTER_TRIM_DB / 20.0)
    for i in range(len(res["left"])):
        res["left"][i] *= trim
        res["right"][i] *= trim
    stereo_widen(res["left"], res["right"], STEREO_WIDTH)
    _, final_peak = realign_peak(res["left"], res["right"], PEAK_TARGET_DBFS)

    dsp.write_wav(wav, res["left"], res["right"], SR, loop=True,
                  loop_start=res["loopStart"], loop_end=res["loopEnd"])
    sm.dump_spec(s, spec_json)
    midi.write_midi(midi_path, p, score, title="屿见休闲战斗候选 " + cfg["label"])
    view.draw_preview(res["left"], res["right"], SR, preview,
                      loop={"start": res["loopStart"], "end": res["loopEnd"]})

    proc = subprocess.run(
        [sys.executable, os.path.join(SCRIPTS, "analyze_audio.py"), wav,
         "--expect-duration", "40", "--json"],
        cwd=SCRIPTS, capture_output=True, text=True, encoding="utf-8")
    if proc.returncode == 2:
        raise RuntimeError(code + " 体检无法读取 WAV: " + proc.stderr.strip())
    metrics = json.loads(proc.stdout)[0]

    bar_sec = 40.0 / cfg["bars"]
    bar_rms = []
    for k in range(cfg["bars"]):
        s0 = int(k * bar_sec * SR)
        e0 = int((k + 1) * bar_sec * SR)
        seg = res["left"][s0:e0]
        bar_rms.append(round(20 * math.log10(max(1e-12, math.sqrt(
            sum(x * x for x in seg) / len(seg)))), 2))

    report = {
        "code": code, "label": cfg["label"], "note": cfg["note"],
        "bpm": cfg["bpm"], "bars": cfg["bars"],
        "drumHits": len(score["drums"]),
        "drumsPerBar": round(len(score["drums"]) / cfg["bars"], 1),
        "notesRendered": res["notesRendered"],
        "tracks": [{"role": t["role"], "instrument": t["instrument"],
                    "gain": t["gain"], "events": len(t["events"])}
                   for t in score["tracks"]],
        "barRmsDbfs": bar_rms,
        "finalPeakDbfs": final_peak,
        "validation": metrics,
        "files": [os.path.basename(f) for f in (wav, spec_json, midi_path, preview)],
    }
    with open(report_path, "w", encoding="utf-8", newline="\n") as fh:
        json.dump(report, fh, ensure_ascii=False, indent=2)
        fh.write("\n")

    m = metrics
    print("%-14s | %.2fs/%d帧 | %s | 重心%.0fHz | RMS%.2f | 峰%.2f | 接缝%.3f | 鼓%d(%.1f/小节) | 削波%d"
          % (code, m["durationSeconds"], m["frames"],
             "PASS" if m["verdict"] == ["通过"] else str(m["verdict"]),
             m["spectralCentroidHz"], m["rmsDbfs"], m["peakDbfs"],
             m["loopSeamSpike"], len(score["drums"]),
             len(score["drums"]) / cfg["bars"], m["clippedSamples"]), flush=True)
    return m


def main():
    install_custom_instruments()
    os.makedirs(ROOT, exist_ok=True)
    only = None
    if len(sys.argv) > 1 and sys.argv[1].startswith("--only="):
        only = set(sys.argv[1].split("=", 1)[1].split(","))
    results = {}
    for cfg in CONFIGS:
        if only is not None and cfg["code"] not in only:
            continue
        results[cfg["code"]] = render_one(cfg)
    ok = all(m["verdict"] == ["通过"] and m["clippedSamples"] == 0
             and m["frames"] == 1764000 for m in results.values())
    print("=== 总体:", "全部通过" if ok else "存在未通过项", "===")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
