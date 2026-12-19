#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""check_bgm.py —— BGM 一键体检入口（银橙AI / 休闲游戏口径）

回答一个问题：这首 BGM 能不能直接进 Unity 用？
检查项：时长、静音、削波、循环接缝、峰值/RMS 响度、直流偏置。

用法：
    python Docs/Audio/check_bgm.py <音频文件> [--expect 40]
    python Docs/Audio/check_bgm.py                       # 扫描常见位置，列出候选

硬限制：
    体检内核 analyze_audio.py 只读 WAV（标准库 wave）。MP3/OGG/M4A/FLAC
    必须先转成 WAV，脚本会给出可执行的转码命令，不会假装能读。

口径来源：
    银橙AI game-music-toolkit/references/delivery-spec.md：
      峰值 -1 dBFS；RMS 约 -13~-19 dBFS；循环接缝用「相邻样本差是否为
      离群值」判定（与素材自身相邻样本差 99.9 分位比）；不做 LUFS 计量。
"""
from __future__ import annotations

import argparse
import json
import os
import subprocess
import sys

TOOL = (r"C:\Users\Admit\.workbuddy\plugins\marketplaces\experts\plugins"
        r"\game-music-generator\skills\game-music-toolkit\scripts\analyze_audio.py")
PROJECT = r"D:\Unity stuff\YuJianU0001\屿见"
SCAN_DIRS = [
    os.path.join(PROJECT, "Assets", "Audio"),
    os.path.join(PROJECT, "Assets", "Resources", "Audio"),
    r"C:\Users\Admit\Downloads",
    r"C:\Users\Admit\Desktop",
    r"C:\Users\Admit\Music",
]
AUDIO_EXT = (".wav", ".mp3", ".ogg", ".m4a", ".flac", ".aif", ".aiff")
FATAL = ("几乎静音", "绝大部分是静音", "削波", "无有效音高",
         "循环点越界", "时长与规格不符")


def scan_candidates():
    """只扫固定目录的第一层和第二层，不做全盘 find。"""
    found = []
    for root in SCAN_DIRS:
        if not os.path.isdir(root):
            continue
        for dirpath, dirnames, filenames in os.walk(root):
            depth = os.path.relpath(dirpath, root).count(os.sep) + 1
            dirnames[:] = [d for d in dirnames if depth < 2 and not d.startswith("_")]
            for name in filenames:
                if name.lower().endswith(AUDIO_EXT):
                    p = os.path.join(dirpath, name)
                    try:
                        found.append((os.path.getsize(p), p))
                    except OSError:
                        pass
    found.sort(reverse=True)
    return found


def kilobytes(n):
    return "%.1f MB" % (n / 1048576.0) if n >= 1048576 else "%.0f KB" % (n / 1024.0)


def show_candidates():
    found = scan_candidates()
    if not found:
        print("没有在以下位置找到音频文件：")
        for d in SCAN_DIRS:
            print("  " + d)
        return
    print("候选音频（按体积降序；40s/44.1k/16bit/立体声 WAV 约 6.9 MB）：")
    for size, path in found[:40]:
        print("  %9s  %s" % (kilobytes(size), path))
    print("\n指定其中一个跑体检：python check_bgm.py \"<上面的路径>\" --expect 40")


def num(m, key, unit="", digits=3):
    v = m.get(key)
    return ("%.*f%s" % (digits, v, unit)) if isinstance(v, (int, float)) else "—"


def explain(m, expect):
    """输出休闲游戏 BGM 的实用判定，不重复实现内核，只解读。"""
    verdict = m.get("verdict", [])
    fatal = [v for v in verdict if v in FATAL]
    notes = [v for v in verdict if v not in FATAL and v != "通过"]

    print("\n【能不能直接用】")
    if fatal:
        print("  不能。致命项：" + "、".join(fatal))
    elif notes:
        print("  基本能用，但有提示项：" + "、".join(notes))
    else:
        print("  能。内核体检通过，无致命项 / 提示项。")

    print("\n【时长与格式】")
    print("  时长        : %s 秒%s" % (
        num(m, "durationSeconds", digits=3),
        "（与期望 %g s 相差 %s s）" % (expect, num(m, "durationDeltaSeconds", digits=3))
        if expect is not None else ""))
    print("  格式        : %s 声道 / %s Hz / %s bit" % (
        m.get("channels", "—"), m.get("sampleRate", "—"), m.get("bits", "—")))
    print("  循环块 smpl : %s" % ("有" if m.get("hasSmplChunk") else "无（Unity 里仍需设整段循环）"))

    print("\n【静音与削波】")
    silent = ("%.2f" % (m["silentRatio"] * 100)) if isinstance(m.get("silentRatio"), (int, float)) else "—"
    print("  静音比例    : %s%%（休闲 BGM 建议 < 1%%）" % silent)
    print("  削波样本    : %s 个" % m.get("clippedSamples", "—"))
    print("  直流偏置    : %s" % num(m, "dcOffset", digits=8))

    print("\n【响度】")
    peak, rms = m.get("peakDbfs"), m.get("rmsDbfs")
    print("  峰值        : %s dBFS（交付口径 -1 dBFS；削波为 0 dBFS 上限）" % num(m, "peakDbfs", digits=2))
    print("  RMS         : %s dBFS（工具实测 BGM 常见 -13 ~ -19 dBFS）" % num(m, "rmsDbfs", digits=2))
    print("  波峰因数    : %s dB" % num(m, "crestFactorDb", digits=2))
    if isinstance(peak, (int, float)) and isinstance(rms, (int, float)):
        if peak > -0.5:
            print("  → 峰值贴顶，建议整体降 1~2 dB 留 headroom。")
        elif peak < -6:
            print("  → 峰值偏低，进 Unity 后音量余量太大，可整体抬 3~5 dB。")
        if rms < -19:
            print("  → RMS 低于常见区间，可能被音效盖住。")
        elif rms > -13:
            print("  → RMS 高于常见区间，可能压过音效。")

    print("\n【循环接缝】")
    print("  首尾样本差  : %s（%s dBFS）" % (
        num(m, "loopSeamJump", digits=6), num(m, "loopSeamJumpDbfs", digits=2)))
    print("  离群倍数    : %s ×（相对素材自身相邻样本差 99.9 分位）" % num(m, "loopSeamSpike", digits=3))
    if m.get("loopSeamSpike", 0) and m["loopSeamSpike"] > 10:
        print("  → 接缝明显离群，循环点大概率有咔嗒声，需要重做首尾交叉淡化。")
    elif "循环接缝有跳跃" in verdict:
        print("  → 内核判定接缝跳跃，循环点可能有咔嗒声。")
    else:
        print("  → 接缝不是离群跳变，可直接整段循环（不要手工裁首尾）。")

    for reason in m.get("reason", []):
        print("\n  内核说明：" + reason)


def check(path, expect):
    if not os.path.isfile(path):
        print("文件不存在：" + path, file=sys.stderr)
        return 2
    ext = os.path.splitext(path)[1].lower()
    if ext != ".wav":
        print("体检内核只读 WAV，当前文件是 %s。" % (ext or "无扩展名"))
        print("请先用 Audacity / DAW 另存为 16bit PCM WAV，或装一个 ffmpeg：")
        print("  python -m pip install imageio-ffmpeg")
        print("  python -c \"import imageio_ffmpeg; print(imageio_ffmpeg.get_ffmpeg_exe())\"")
        print("  拿到 exe 路径后：")
        print("  \"<ffmpeg.exe>\" -i \"%s\" -acodec pcm_s16le -ar 44100 -ac 2 \"bgm.wav\"" % path)
        return 2
    if not os.path.isfile(TOOL):
        print("找不到体检内核：" + TOOL, file=sys.stderr)
        return 2

    cmd = [sys.executable, TOOL, path, "--json"]
    if expect is not None:
        cmd += ["--expect-duration", str(expect)]
    proc = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8")
    if proc.returncode == 2 or not proc.stdout.strip():
        print("体检失败：" + (proc.stderr.strip() or proc.stdout.strip()), file=sys.stderr)
        return 2
    try:
        metrics = json.loads(proc.stdout)[0]
    except (ValueError, IndexError) as exc:
        print("解析体检结果失败：%s" % exc, file=sys.stderr)
        return 2

    print("=" * 68)
    print("文件：" + metrics.get("path", path))
    print("=" * 68)
    explain(metrics, expect)
    print("\n原始结论：" + "；".join(metrics.get("verdict", [])))
    return 1 if any(v in FATAL for v in metrics.get("verdict", [])) else 0


def main():
    p = argparse.ArgumentParser(description="BGM 一键体检（休闲游戏口径）")
    p.add_argument("file", nargs="?", help="音频文件路径；不传则扫描候选")
    p.add_argument("--expect", type=float, default=None, help="期望时长（秒），例如 40")
    args = p.parse_args()
    if not args.file:
        show_candidates()
        return 0
    return check(args.file, args.expect)


if __name__ == "__main__":
    sys.exit(main())
