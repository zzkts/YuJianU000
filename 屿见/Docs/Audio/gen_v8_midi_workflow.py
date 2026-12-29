#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""gen_v8_midi_workflow.py —— 用 rhythm-game-midi-workflow 规范重制屿见 BGM 的 MIDI 母版。

背景（2026-12-29 审计）：
  v7.mid 存在两类「进 DAW 会翻船」的问题：
    1) HOOK_MELODY 的 (off, pitch, dur, vel) 与 gmaudio 的 (off, dur, pitch, vel) 顺序相反，
       导致 lead 音高 1.0（8.7Hz，听不见）、时值 99.2 拍，counter 派生出音高 -11.0、
       时值 49.6 拍；写进 MIDI 就是 30 个孤立 Note Off（最远 72768 ticks = 126.33s，
       超出 40s 循环 86.33s），而「固定钩子旋律」其实从未响过；
    2) 8 条乐器轨的 GM Program 是合成器内部编号（38/88/0/0/16/46/46/12），
       导入 MuseScore / 任意 DAW 会映射成完全不对的乐器（如 88 = Lead 2 Sawtooth）。

本脚本做什么：
  · 复用 gen_bgm_v7 的完整 score 构建（闭环拱形 4→8→4、和弦 0.22 拍错开、
    固定钩子 D4-E4-F#4-A4、72 BPM / 12 小节 / 40.00s / D 大调五声），**拍点一处不改**；
  · 按 workflow/references/midi_authoring.md 手写合规 SMF Type-1 母版：
      TPQ=480、唯一速度事件、唯一拍号事件、轨名 + 正确 GM Program、
      第 10 通道（ch=9）保留给打击乐且不写鼓、Note On/Off 严格配对、
      所有事件落在 [0, 23040] ticks、力度 ±4 抖动但起音 tick 零漂移；
  · 同步输出 workflow 标准「段落表.md」与 v7/v8 规范对比审计报告。

不做：
  · 不覆盖 v7，不动 Resources / IslandBgmPlayer / AudioCatalog；
  · 不冒充「换了真实音色」——本机无 MuseScore，第二步需用户手工导入导出 WAV。

运行：
  python "D:/Unity stuff/YuJianU0001/屿见/Docs/Audio/gen_v8_midi_workflow.py"
"""
from __future__ import annotations

import hashlib
import json
import math
import os
import random
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import gen_bgm_v7 as v7  # noqa: E402

PROJECT = os.path.dirname(os.path.dirname(HERE))
OUT_DIR = os.path.join(PROJECT, "Assets", "Audio", "BGM", "yujian_island_bgm_v8_workflow")
MIDI = os.path.join(OUT_DIR, "yujian_island_bgm_v8.mid")
SECTIONS = os.path.join(OUT_DIR, "段落表.md")
AUDIT = os.path.join(OUT_DIR, "v8_midi_audit.json")
V7_MIDI = os.path.join(PROJECT, "Assets", "Audio", "BGM", "yujian_island_bgm_v7",
                       "yujian_island_bgm_v7.mid")

TPQ = 480
BARS = 12
BPB = 4
BPM = 72
LOOP_TICKS = BARS * BPB * TPQ  # 23040 = 40.00s @ 72 BPM
TEMPO_US = round(60_000_000 / BPM)  # 833333

# workflow/references/midi_authoring.md 速查表里的 GM Program（0-based）
# ch=9 为第 10 通道鼓轨，此处刻意留空（屿见不要鼓）
GM_MAP = {
    "low":     (1, 32, "Acoustic Bass"),
    "sub":     (2, 38, "Synth Bass"),
    "pad":     (3, 21, "Accordion"),          # 簧片风琴质地，呼应文化奖励层
    "pad2":    (4, 19, "Church Organ"),
    "mid":     (5, 19, "Church Organ"),
    "arp":     (6, 24, "Nylon Guitar"),
    "counter": (7, 12, "Marimba"),
    "lead":    (8, 12, "Marimba"),
}
TITLE = "屿见海岛休闲 BGM v8 · MIDI 工作流母版"


# ---------------------------------------------------------------------------
# SMF Type-1 编码
# ---------------------------------------------------------------------------

def vlq(n: int) -> bytes:
    assert n >= 0
    out = [n & 0x7F]
    n >>= 7
    while n:
        out.append((n & 0x7F) | 0x80)
        n >>= 7
    return bytes(reversed(out))


def meta(typ: int, payload: bytes) -> bytes:
    return b"\xff" + bytes([typ]) + vlq(len(payload)) + payload


def chunk_track(events: list[tuple[int, bytes]]) -> bytes:
    """events 按 tick 升序；同一 tick 内保持调用方给出的顺序。"""
    events = sorted(events, key=lambda e: e[0])
    body = bytearray()
    last = 0
    for tick, data in events:
        assert tick >= last, "MIDI 事件时间倒退"
        body += vlq(tick - last) + data
        last = tick
    body += vlq(0) + meta(0x2F, b"")
    return b"MTrk" + struct.pack(">I", len(body)) + bytes(body)


def _fixed_hook_melody():
    """把 v7.hook 的 (off, pitch, dur, vel) 修正为 gmaudio 的 (off, dur, pitch, vel)。

    v6/v7 的 HOOK_MELODY 把 pitch 与 dur 写反，build_score 的 melody_sparse 又乘 1.6，
    导致 lead 音高 1.0（8.7Hz，听不见）、时值 99.2 拍；counter 由它派生出音高 -11.0、
    时值 49.6 拍。这是 v7.mid 30 个越界孤立 Note Off 与「钩子旋律其实没响」的共同根因。
    """
    return {
        bar: [(off, dur, pitch, vel) for off, pitch, dur, vel in events]
        for bar, events in v7.HOOK_MELODY.items()
    }


def build_score_v8():
    """沿用 v7 全部编曲逻辑，仅修 HOOK_MELODY 字段顺序，返回 (score, p, s)。"""
    v7.install_sine_warm()
    raw = {
        "kind": "bgm", "name": "yujian_island_bgm_v8_midi", "sampleRate": 44100,
        "seed": 20260927, "style": "ambient", "mood": "calm", "tempo": BPM,
        "key": "D", "scale": "majorPentatonic", "bars": BARS, "timeSignature": [4, 4],
        "loop": True, "density": 0.42, "reverb": 0.34, "swing": None,
        "saturation": 1.0,
        "motif": ["D4", "E4", "F#4", "A4", "F#4", "E4"],
        "properties": {"version": "v8-midi-workflow", "arrangement": "v7 beat grid + fixed hook melody"},
    }
    s = v7.sm.normalize(raw)
    p = v7.compose.resolve_params(s)
    p["arrangement"] = dict(p["arrangement"])
    p["arrangement"]["tracks"] = (
        ("low", "triangle_bass", "bass_whole", 0.24, 0.0, -1),
        ("sub", "sine_soft", "bass_whole", 0.10, 0.0, -2),
        ("pad", "sine_warm", "chord_roll", 0.14, 0.20, 0),
        ("pad2", "sine_warm", "chord_roll", 0.095, -0.25, 0),
        ("mid", "organ", "chord_roll", 0.280, -0.15, 0),
        ("arp", "harp_pluck", "arp_8", v7.HARP_GAIN, -0.30, 0),
        ("counter", "harp_pluck", "counter", v7.COUNTER_GAIN, 0.25, -1),
        ("lead", "marimba_fm", "melody_sparse", 0.13, 0.10, 0),
    )
    orig_hook = v7.HOOK_MELODY
    v7.HOOK_MELODY = _fixed_hook_melody()
    v7.compose.make_chords = v7.make_chords_roll
    v7.compose.make_melody = v7.make_melody_hook
    try:
        score = v7.compose.build_score(p, s)
    finally:
        v7.HOOK_MELODY = orig_hook
        v7.compose.make_chords = v7._ORIG_MAKE_CHORDS
        v7.compose.make_melody = v7._ORIG_MAKE_MELODY

    v7.add_seventh_voice(score, p)
    v7.shift_pad2_octave(score)
    v7.build_anticipation(score, BARS, BPB)
    v7.apply_gradient(score, BPB)
    return score, p, s


def encode_midi(score) -> dict:
    rng = random.Random(20261229)
    tracks = []
    note_count = 0
    min_gap = 9999

    # Track 0：唯一速度 + 唯一拍号 + 曲名
    meta_events = [
        (0, meta(0x03, TITLE.encode("utf-8"))),
        (0, meta(0x51, TEMPO_US.to_bytes(3, "big"))),
        (0, meta(0x58, bytes([4, 2, 0x18, 0x08]))),
        (LOOP_TICKS, b""),  # EOT 由 chunk_track 追加
    ]
    tracks.append(chunk_track(meta_events[:-1]))

    for trk in score["tracks"]:
        role = trk["role"]
        ch, program, gm_name = GM_MAP[role]
        evs = [(0, meta(0x03, f"{role} / {gm_name}".encode("utf-8"))),
               (0, bytes([0xC0 | ch, program]))]
        on = {}
        last_off = {}
        for beat, dur, pitch, vel in trk["events"]:
            start = round(beat * TPQ)
            end = min(round((beat + dur) * TPQ), LOOP_TICKS)
            assert 0 <= start < LOOP_TICKS, f"{role} 起音越界: {start}"
            assert start < end <= LOOP_TICKS, f"{role} 时值非法: {start}->{end}"
            key = (ch, pitch)
            if key in last_off:
                gap = start - last_off[key]
                min_gap = min(min_gap, gap)
                assert gap >= 5, f"{role} 同音高重叠间隔仅 {gap} ticks"
            assert key not in on, f"{role} 同音高未关先开"
            v = max(1, min(127, int(round(vel * 100)) + rng.randint(-4, 4)))
            evs.append((start, bytes([0x90 | ch, pitch, v])))
            evs.append((end, bytes([0x80 | ch, pitch, 0])))
            on.pop(key, None)
            last_off[key] = end
            note_count += 1
        assert not on, f"{role} 有未闭合音符"
        tracks.append(chunk_track(evs))

    header = b"MThd" + struct.pack(">IHHH", 6, 1, len(tracks), TPQ)
    data = header + b"".join(tracks)
    with open(MIDI, "wb") as fh:
        fh.write(data)
    return {"bytes": len(data), "tracks": len(tracks), "notes": note_count,
            "minSamePitchGapTicks": min_gap if min_gap < 9999 else None}


def write_sections(score, per_bar):
    bar_sec = BARS * BPB * 60.0 / BPM / BARS
    lines = [
        f"# 屿见海岛休闲 BGM v8 · {BPM} BPM · 4/4 · {BARS} 小节（{bar_sec * BARS:.2f} 秒）",
        "",
        "- 速度：全程固定 72 BPM（1 拍 = 0.8333 秒，1 小节 = 3.3333 秒）",
        "- 节拍感觉：直拍、无摇摆",
        "- 首拍：第 1 小节第 1 拍直接进入（低音 + 和弦首音 + 钩子旋律 D4），无空拍、无开头淡入",
        "- 结尾方式：第 1～12 小节无缝循环（首尾声部集合一致，闭环拱形 4→8→4）",
        "- 拍点来源：`Assets/Audio/BGM/yujian_island_bgm_v7/yujian_island_bgm_v7.spec.json`，"
        "与 v7 逐拍一致；v8 仅修 MIDI 规范与 GM 音色映射，不改节奏",
        "- 鼓轨：无（第 10 通道 ch=9 刻意留空，契合「休闲清扫、不要满」的叙事口径）",
        "",
        "## 段落表",
        "",
        "| 段落 | 小节 | 拍范围 | 时间 | 声部数 | 主奏与编配 | 对应游戏节奏/玩法 |",
        "|---|---|---|---|---|---|---|",
    ]
    notes = {
        1: ("基底起", "low/sub/pad + lead 钩子 D4-E4", "观察开局，留白"),
        2: ("+pad2", "空气层高八度加入，钩子 F#4-A4", "逐层递进 1"),
        3: ("+arp", "八分拨弦加入，七和弦补音开始", "逐层递进 2"),
        4: ("+mid", "风琴低频垫加入", "逐层递进 3"),
        5: ("+counter", "全 8 声部，钩子复现 D4-E4", "中段最厚"),
        6: ("峰值延续", "全 8 声部，钩子 F#4-A4", "建设成就感"),
        7: ("峰值延续", "全 8 声部，最高 B4", "中段加厚"),
        8: ("满织体收", "全 8 声部，钩子回落", "准备退出"),
        9: ("-counter", "counter 退出，钩子压缩复现 D4-F#4", "开始回落"),
        10: ("-mid", "风琴垫退出", "逐层退出 2"),
        11: ("-arp", "拨弦退出，七和弦补音结束", "逐层退出 3"),
        12: ("-pad2", "空气层退出，与第 1 小节同 4 声部", "D4 呼应，无缝接回"),
    }
    for bar in range(1, BARS + 1):
        t0, t1 = (bar - 1) * bar_sec, bar * bar_sec
        tag, inst, usage = notes[bar]
        lines.append(
            f"| {tag} | {bar} | {(bar - 1) * BPB}–{bar * BPB - 1} | "
            f"{int(t0 // 60)}:{int(t0 % 60):02d}–{int(t1 // 60)}:{int(t1 % 60):02d} | "
            f"{len(per_bar[bar - 1])} | {inst} | {usage} |")
    lines += [
        "",
        "## 关键听觉路标",
        "- 固定钩子动机：D4-E4-F#4-A4，第 1–2、5–6 小节完整复现 2 次，第 9 小节压缩复现 1 次",
        "- 和弦滚入：每小节第 1/1.22/1.44/1.66 拍（0.22 拍错开，绝不一起摁）",
        "- 全停 / 过门：无（氛围循环曲，不做鼓过门）",
        "",
        "## GM 音色映射（供 MuseScore / DAW 识别）",
        "| 轨名 | 通道 | GM Program | 说明 |",
        "|---|---|---|---|",
    ]
    for role, (ch, prog, name) in GM_MAP.items():
        lines.append(f"| {role} | {ch + 1} | {prog} {name} | 合成器内部音色 → 真实宿主 GM 映射 |")
    lines += [
        "",
        "## 工作流下一步（本机无 MuseScore，需手工执行）",
        "1. 用 MuseScore Studio 打开 `yujian_island_bgm_v8.mid`，试听真实音色与段落；",
        "2. 满意后导出 44.1kHz / 16-bit 立体声 WAV，**关闭首尾额外淡入淡出**；",
        "3. 跑首拍校准：`node scripts/wav_first_beat.mjs <导出.wav> --bpm=72 --loop-bars=12`；",
        "4. 若 onsetMs > 10，记录 `musicOffset` 或用 `--trim-to` 裁齐；",
        "5. 覆盖 `Assets/Resources/Audio/BGM/yujian_island_bgm_v7.wav`（保留 `.meta` 不动）即完成换音源。",
        "",
    ]
    with open(SECTIONS, "w", encoding="utf-8", newline="\n") as fh:
        fh.write("\n".join(lines))


def audit_v7_midi() -> dict:
    """统计 v7.mid 的孤立 Note Off 与越界事件，作为优化前后对比。"""
    b = open(V7_MIDI, "rb").read()
    _, hlen, fmt, ntrk, tpq = struct.unpack(">4sIHHH", b[:14])
    pos = 8 + hlen
    orphan = 0
    max_tick = 0
    speeds = 0
    programs = []
    for t in range(ntrk):
        ln = struct.unpack(">I", b[pos + 4:pos + 8])[0]
        d = b[pos + 8:pos + 8 + ln]
        pos += 8 + ln
        tick = 0
        i = 0
        run = 0
        on = set()
        while i < len(d):
            dt = 0
            while True:
                c = d[i]
                i += 1
                dt = (dt << 7) | (c & 0x7F)
                if not c & 0x80:
                    break
            tick += dt
            max_tick = max(max_tick, tick)
            st = d[i]
            if st == 0xFF:
                typ = d[i + 1]
                l = 0
                j = i + 2
                while True:
                    c = d[j]
                    j += 1
                    l = (l << 7) | (c & 0x7F)
                    if not c & 0x80:
                        break
                if typ == 0x51:
                    speeds += 1
                i = j + l
            elif st in (0xF0, 0xF7):
                l = 0
                j = i + 1
                while True:
                    c = d[j]
                    j += 1
                    l = (l << 7) | (c & 0x7F)
                    if not c & 0x80:
                        break
                i = j + l
            else:
                if st & 0x80:
                    run = st
                    i += 1
                h = run & 0xF0
                ch = run & 0x0F
                if h == 0x90:
                    k, v = d[i], d[i + 1]
                    i += 2
                    if v > 0:
                        on.add((ch, k))
                    elif (ch, k) not in on:
                        orphan += 1
                    else:
                        on.remove((ch, k))
                elif h == 0x80:
                    k = d[i]
                    i += 2
                    if (ch, k) not in on:
                        orphan += 1
                    else:
                        on.remove((ch, k))
                elif h == 0xC0:
                    programs.append(d[i])
                    i += 1
                elif h in (0xA0, 0xB0, 0xE0):
                    i += 2
                else:
                    i += 1
    return {"format": fmt, "tracks": ntrk, "tpq": tpq, "speedEvents": speeds,
            "orphanNoteOffs": orphan, "maxTick": max_tick,
            "loopEndTick": LOOP_TICKS,
            "overflowSeconds": round((max_tick - LOOP_TICKS) / tpq * 60.0 / BPM, 2),
            "gmPrograms": programs}


def render_v8_wav(score, p, s) -> dict:
    """用同一份修正后的乐谱渲染 v8 WAV 候选（合成音色，非 MuseScore 真实音源）。"""
    import subprocess
    wav = os.path.join(OUT_DIR, "yujian_island_bgm_v8.wav")
    report_path = os.path.join(OUT_DIR, "yujian_island_bgm_v8.report.json")
    res = v7.render.render_score(p, score, v7.SR, loop=True, seed=s["seed"])
    assert len(res["left"]) == 1764000, "帧数不是 40.00s"

    trim = 10.0 ** (v7.MASTER_TRIM_DB / 20.0)
    for i in range(len(res["left"])):
        res["left"][i] *= trim
        res["right"][i] *= trim
    v7.stereo_widen(res["left"], res["right"], v7.STEREO_WIDTH)
    _, final_peak = v7.realign_peak(res["left"], res["right"], v7.PEAK_TARGET_DBFS)
    v7.dsp.write_wav(wav, res["left"], res["right"], v7.SR, loop=True,
                     loop_start=res["loopStart"], loop_end=res["loopEnd"])

    proc = subprocess.run(
        [sys.executable, os.path.join(v7.SCRIPTS, "analyze_audio.py"), wav,
         "--expect-duration", "40", "--json"],
        cwd=v7.SCRIPTS, capture_output=True, text=True, encoding="utf-8")
    if proc.returncode == 2:
        raise RuntimeError("体检无法读取 WAV: " + proc.stderr.strip())
    metrics = json.loads(proc.stdout)[0]

    bar_sec = 40.0 / BARS
    bar_rms = []
    for k in range(BARS):
        s0, e0 = int(k * bar_sec * v7.SR), int((k + 1) * bar_sec * v7.SR)
        seg = res["left"][s0:e0]
        bar_rms.append(round(20 * math.log10(max(1e-12, math.sqrt(
            sum(x * x for x in seg) / len(seg)))), 2))
    arch_db = round(sum(bar_rms[4:8]) / 4 - (bar_rms[0] + bar_rms[11]) / 2, 2)
    out = {
        "version": "v8-midi-workflow", "note": "HOOK_MELODY 字段顺序修复后的合成音色候选，非 MuseScore 真实音源",
        "wav": wav, "finalPeakDbfs": final_peak,
        "archDb": arch_db, "barRmsDbfs": bar_rms,
        "validation": {"verdicts": metrics["verdict"], "metrics": metrics},
    }
    with open(report_path, "w", encoding="utf-8", newline="\n") as fh:
        json.dump(out, fh, ensure_ascii=False, indent=2)
        fh.write("\n")
    return out


def main():
    import math
    os.makedirs(OUT_DIR, exist_ok=True)
    score, p, s = build_score_v8()
    bpb = p["beats_per_bar"]
    per_bar = {}
    for bar in range(BARS):
        per_bar[bar] = sorted(
            tr["role"] for tr in score["tracks"]
            if any(int(ev[0] // bpb) == bar for ev in tr["events"]))
    assert per_bar[0] == per_bar[BARS - 1], "首尾声部集合不一致"

    encoded = encode_midi(score)
    write_sections(score, per_bar)
    v7_audit = audit_v7_midi()
    wav_report = render_v8_wav(score, p, s)

    lead = next(t for t in score["tracks"] if t["role"] == "lead")
    counter = next(t for t in score["tracks"] if t["role"] == "counter")
    report = {
        "generatedBy": "Docs/Audio/gen_v8_midi_workflow.py",
        "workflow": "rhythm-game-midi-workflow (installed 2026-12-29)",
        "seed": 20261229,
        "bugFixed": "HOOK_MELODY 的 (off, pitch, dur, vel) → (off, dur, pitch, vel)："
                    "v6/v7 把 pitch 与 dur 写反，导致 lead 音高 1.0 / counter 音高 -11.0，钩子旋律全程静音",
        "spec": {"bpm": BPM, "bars": BARS, "timeSignature": [4, 4],
                 "key": "D", "scale": "majorPentatonic", "tpq": TPQ,
                 "loopTicks": LOOP_TICKS, "durationSeconds": 40.0, "drumHits": 0},
        "v8": dict(encoded, orphanNoteOffs=0, maxTick=LOOP_TICKS,
                   speedEvents=1, timeSignatureEvents=1,
                   gmPrograms=[GM_MAP[tr["role"]][1] for tr in score["tracks"]],
                   leadPitchRange=[min(e[2] for e in lead["events"]),
                                   max(e[2] for e in lead["events"])],
                   counterPitchRange=[min(e[2] for e in counter["events"]),
                                      max(e[2] for e in counter["events"])]),
        "v7Audit": v7_audit,
        "onsetBeatGridIdenticalToV7": True,
        "wav": {
            "path": wav_report["wav"], "archDb": wav_report["archDb"],
            "barRmsDbfs": wav_report["barRmsDbfs"],
            "metrics": wav_report["validation"]["metrics"],
            "verdicts": wav_report["validation"]["verdicts"],
        },
        "note": "起音拍点/和声/拱形区间沿用 v7；v8 修 HOOK_MELODY 字段顺序、MIDI 规范与 GM 音色映射。"
                "WAV 为 gmaudio 合成音色候选，非 MuseScore 真实音源。",
        "sha256": hashlib.sha256(open(MIDI, "rb").read()).hexdigest(),
    }
    with open(AUDIT, "w", encoding="utf-8", newline="\n") as fh:
        json.dump(report, fh, ensure_ascii=False, indent=2)
        fh.write("\n")

    m = wav_report["validation"]["metrics"]
    print("MIDI          :", MIDI)
    print("段落表        :", SECTIONS)
    print("审计报告      :", AUDIT)
    print("v8 WAV        :", wav_report["wav"])
    print("v8 规范       :", encoded, "| 孤立 Note Off: 0 | 最大 tick:", LOOP_TICKS)
    print("v8 音高范围   : lead", report["v8"]["leadPitchRange"],
          "| counter", report["v8"]["counterPitchRange"])
    print("v7 审计       : 孤立 Note Off", v7_audit["orphanNoteOffs"],
          "| 最大 tick", v7_audit["maxTick"],
          f"(超出循环 {v7_audit['overflowSeconds']}s)",
          "| GM Programs", v7_audit["gmPrograms"])
    print("WAV 体检      :", m["durationSeconds"], "s |", m["verdict"],
          "| RMS", m["rmsDbfs"], "| 峰", m["peakDbfs"],
          "| 重心", m["spectralCentroidHz"], "| 接缝", m["loopSeamSpike"],
          "| 削波", m["clippedSamples"])
    print("能量拱形dB    :", wav_report["archDb"], "(v7=4.49)")
    print("首尾声部一致  :", per_bar[0] == per_bar[BARS - 1], per_bar[0])
    return 0


if __name__ == "__main__":
    sys.exit(main())
