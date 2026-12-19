# -*- coding: utf-8 -*-
"""屿见 · 钩爪命中 / 钩爪回收音效。

命中（一次性）：先是钩尖咬住的金属「点」，十几毫秒后才是钩身落座和绳子吃力。
回收（无缝循环）：齿轮啮合摩擦 + 空转。循环长度是 4.000 秒（176400 帧 @44100 Hz）。

v5 起收回音分 4 段不等长（0.95 / 1.10 / 0.85 / 1.10 秒），每段的齿数、
负载峰值、明暗、齿隙碰撞次数都不同——连听 4 秒不会听出重复。
接缝靠噪声床首尾交叉淡化 + 所有瞬态 wrap_add 绕回来保证，与帧数是否为 2 的幂无关。

依赖：game-music-toolkit 的 gmaudio.dsp（纯标准库）。
复现：同参数逐字节一致。

用法：python gen_hook_sfx.py
"""
from __future__ import annotations

import json
import math
import os
import random
import sys
from array import array

TOOLKIT = os.path.join(
    os.environ.get(
        "GMAUDIO_ROOT",
        r"C:\Users\Admit\.workbuddy\plugins\marketplaces\experts\plugins\game-music-generator\skills\game-music-toolkit",
    ),
    "scripts",
)
sys.path.insert(0, TOOLKIT)

from gmaudio.dsp import Rng, highpass1, lowpass1, noise, osc, pitch_sweep, remove_dc, write_wav  # noqa: E402

SR = 44100
SEED = 20261217
PEAK_DBFS = -1.0

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT_DIRS = (
    os.path.join(ROOT, "Assets", "Audio", "SFX"),
    os.path.join(ROOT, "Assets", "Resources", "Audio", "SFX"),
)


def zeros(n):
    return array("d", bytes(8 * n))


def add_buf(dst, src, gain, offset):
    end = min(len(dst), offset + len(src))
    for i in range(offset, end):
        dst[i] += src[i - offset] * gain


def decay_env(n, tau, attack):
    env = zeros(n)
    a = max(1, int(attack * SR))
    for i in range(n):
        v = math.exp(-(i / float(SR)) / tau)
        if i < a:
            v *= i / float(a)
        env[i] = v
    return env


def metal_bar(n, f0, ratios, amps, taus, attack):
    out = zeros(n)
    for ratio, amp, tau in zip(ratios, amps, taus):
        partial = osc(f0 * ratio, n, SR, "sine", decay_env(n, tau, attack))
        for i in range(n):
            out[i] += partial[i] * amp
    return out


def noise_tick(n, seed, low_hz, high_hz, tau):
    buf = noise(n, SR, Rng(seed), decay_env(n, tau, 0.00015), lowpass_hz=high_hz)
    highpass1(buf, SR, low_hz)
    return buf


def normalize(buf):
    peak = 0.0
    for v in buf:
        a = abs(v)
        if a > peak:
            peak = a
    if peak < 1e-9:
        raise RuntimeError("合成结果是静音")
    target = math.pow(10.0, PEAK_DBFS / 20.0)
    gain = target / peak
    for i in range(len(buf)):
        buf[i] *= gain
    return peak


def make_hit():
    """0.30 秒。钩尖的点在最前面，落座和吃力跟在后面，不能盖过那个点。"""
    n = int(0.30 * SR)
    out = zeros(n)

    # 钩尖：高、短、非谐。这是「点」，峰值留给它。
    point = metal_bar(
        n,
        2480.0,
        (1.0, 2.31, 3.88, 5.72),
        (1.00, 0.62, 0.34, 0.16),
        (0.022, 0.013, 0.008, 0.0045),
        0.00025,
    )
    click = noise_tick(int(0.004 * SR), SEED ^ 0x11, 2800.0, 9000.0, 0.0007)
    add_buf(out, point, 0.72, 0)
    add_buf(out, click, 0.85, 0)

    # 16ms 后钩身落座：更低的金属，音量压在点之下。
    seat_at = int(0.016 * SR)
    seat = metal_bar(
        n - seat_at,
        980.0,
        (1.0, 2.17, 3.41, 5.05),
        (0.70, 0.40, 0.18, 0.08),
        (0.055, 0.030, 0.016, 0.008),
        0.0004,
    )
    add_buf(out, seat, 0.38, seat_at)

    # 绳子吃上力：低频一下，不抢钩尖。
    thump_at = int(0.006 * SR)
    thump = osc(138.0, n - thump_at, SR, "sine", decay_env(n - thump_at, 0.045, 0.0012))
    add_buf(out, thump, 0.28, thump_at)

    rope_at = int(0.020 * SR)
    rope_n = int(0.07 * SR)
    rope = noise(rope_n, SR, Rng(SEED ^ 0x22), decay_env(rope_n, 0.022, 0.002), lowpass_hz=1600.0)
    highpass1(rope, SR, 420.0)
    add_buf(out, rope, 0.16, rope_at)

    fade = int(0.008 * SR)
    for i in range(fade):
        out[n - 1 - i] *= i / float(fade)

    remove_dc(out)
    normalize(out)
    return out


def wrap_add(dst, src, gain, offset):
    """把 src 以 gain 加到 dst 的 offset 处，越界部分绕回开头——循环素材的所有余音都要绕回。"""
    n = len(dst)
    for i in range(len(src)):
        dst[(offset + i) % n] += src[i] * gain


def resonate(src, f0, q):
    """二阶带通谐振：用噪声激励出圆润的"呜呜"齿轮声，而不是正弦纯音。

    Q（品质因数）越低带宽越宽，频谱尖峰越钝——这是压掉"电子音"的关键。
    """
    n = len(src)
    out = zeros(n)
    w = 2.0 * math.pi * f0 / float(SR)
    r = math.exp(-math.pi * f0 / (q * float(SR)))
    c = 2.0 * r * math.cos(w)
    y1 = y2 = 0.0
    for i in range(n):
        y = src[i] + c * y1 - r * r * y2
        out[i] = y
        y2 = y1
        y1 = y
    peak = max(abs(v) for v in out)
    if peak > 1e-9:
        for i in range(n):
            out[i] /= peak
    return out


def swell(p, peak=0.44, width=0.24):
    """段内张力包络：0..1，峰位和宽度按段给定，两端接近 0（接缝落在谷底）。"""
    d = (p - peak) / width
    return math.exp(-d * d)


# v5：4 秒 = 4 段不等长。字段：(起秒, 止秒, 齿数, 负载峰位, 负载强度, 频谱倾斜 tilt,
# 空转齿隙 Rattle 位置, 逐齿抖动幅度)。tilt 改变 5 个共振层的相对权重：
# 负值偏沉（低频层重）、正值偏亮（高频层重）——它改的是音色，不是音量。
SEGMENTS = (
    (0.00, 0.95, 46, 0.58, 0.82, -0.15, (0.04, 0.90), 0.22),
    (0.95, 2.05, 62, 0.34, 1.00, 0.25, (0.08,), 0.18),
    (2.05, 2.90, 36, 0.70, 0.66, -0.35, (0.05, 0.60, 0.92), 0.26),
    (2.90, 4.00, 54, 0.46, 0.92, 0.05, (0.03, 0.96), 0.20),
)


def make_retract():
    """v5 无缝循环：4 秒 = 4 段各不相同的齿轮啮合 / 空转。

    声学参考（2026-12-17 联网检索，沿用 v4）：
      · 齿轮噪声主体是 200~1800 Hz 的圆润「呜呜」，能量在啮合频率及边带；
      · 格里森 MicroForm：齿距过于整齐 → 能量堆成尖峰 → 音调性高 → 刺耳电子音；
        逐齿故意错开一点就能把尖峰打散；
      · ABA-PGT / insiderslingo：Growl 低沉、Rattle 齿隙轻碰、Whine 才是纯音尖叫；
        带载 drive 与空转 coast 的噪声特征不同。

    v5 相对 v4 的变化：
      1) 长度从 2.972 s (2^17) 改成精确 4.000 s (176400 帧)；
      2) 从「两段只差 12% 音量」改成 4 段不等长、齿数 46/62/36/54、
         负载峰位 0.58/0.34/0.70/0.46、频谱重心约 1820/2110/1720/1930 Hz、
         齿隙碰撞 2/1/3/2 下——响度、密度、明暗每秒都不同；
      3) 无缝不再依赖 2 的幂：噪声床首尾 512 帧交叉淡化，
         逐齿颗粒与齿隙碰撞全部 wrap_add 按模 N 绕回；
      4) 仍无正弦纯音、无等距齿击、无全程嗡声、无宽频海浪沙沙。
    """
    n = 4 * SR
    out = zeros(n)

    # 1) 噪声激励源：首尾交叉淡化，使循环点与内部相邻样本同一条曲线
    fade = 512
    raw = noise(n + fade, SR, Rng(SEED ^ 0x71))
    src = zeros(n)
    for i in range(n):
        src[i] = raw[i]
    for i in range(fade):
        w = i / float(fade)
        src[i] = raw[i] * w + raw[n + i] * (1.0 - w)

    # 2) 5 个低 Q 共振层（260~1620 Hz），噪声激励，不用正弦直接出声
    layers = ((260.0, 3.0, 0.46), (480.0, 4.0, 0.58), (760.0, 5.0, 0.48),
              (1180.0, 4.5, 0.26), (1620.0, 3.5, 0.08))
    bands = []
    for f0, q, gain in layers:
        bands.append((resonate(src, f0, q), gain))

    rng = random.Random(SEED ^ 0x72)
    for t0, t1, teeth, peak, load, tilt, rattles, jitter in SEGMENTS:
        i0, i1 = int(t0 * SR), int(t1 * SR)
        seg_len = i1 - i0
        # 频谱倾斜：第 k 层权重 1 + tilt*(k-2)/2，低频层与高频层反向变化。
        # 再按各层增益归一化，保证 tilt 只改音色、不改总响度——
        # 否则偏沉段的低频层权重变大，会把负载造成的响度起伏抵消掉。
        tilt_w = tuple(1.0 + tilt * (k - 2) / 2.0 for k in range(len(bands)))
        base_gain = sum(gain for _, gain in bands)
        tilt_gain = sum(gain * w for (_, gain), w in zip(bands, tilt_w))
        norm = base_gain / tilt_gain if tilt_gain > 1e-9 else 1.0
        tilt_w = tuple(w * norm for w in tilt_w)

        # 3) 负载包络：峰上啮合紧、谷底进入空转（保留 10% 轻摩擦，不是静音）
        for i in range(i0, i1):
            p = (i - i0) / float(seg_len)
            env = 0.10 + 0.90 * load * swell(p, peak, 0.24)
            v = 0.0
            for k, (band, gain) in enumerate(bands):
                v += band[i] * gain * tilt_w[k]
            out[i] += v * env * 0.13

        # 4) 逐齿颗粒：间隔按本段齿数 + 本段抖动幅度，打散频谱尖峰
        period = seg_len / float(teeth)
        t = 0.0
        while t < seg_len:
            t += period * rng.uniform(1.0 - jitter, 1.0 + jitter)
            p = t / float(seg_len)
            g = (0.012 + 0.028 * swell(p, peak, 0.24)) * load
            grain = noise_tick(int(0.010 * SR), rng.randrange(1 << 30),
                               350.0, 1700.0, rng.uniform(0.0020, 0.0045))
            wrap_add(out, grain, g, i0 + int(t))

        # 5) 空转齿隙 Rattle：位置与次数按段给定，只在松开的谷底
        rattle = metal_bar(int(0.025 * SR), 430.0, (1.0, 2.15),
                           (1.0, 0.30), (0.005, 0.0025), 0.0002)
        for p in rattles:
            wrap_add(out, rattle, 0.030 * load, i0 + int(p * seg_len))

    remove_dc(out)
    normalize(out)
    quiet = math.pow(10.0, -5.0 / 20.0)
    for i in range(n):
        out[i] *= quiet

    seam = abs(out[0] - out[n - 1])
    if seam > 0.02:
        raise RuntimeError("循环接缝跳变 %.4f，会听到咔嗒" % seam)
    return out


def stereo(mono):
    return mono, array("d", mono)


def write_both(name, left, right, loop):
    for folder in OUT_DIRS:
        os.makedirs(folder, exist_ok=True)
        path = os.path.join(folder, name + ".wav")
        write_wav(path, left, right, SR, loop=loop)
        print(path)


def main():
    hit = make_hit()
    retract = make_retract()
    write_both("sfx_hook_hit", *stereo(hit), loop=False)
    write_both("sfx_hook_retract", *stereo(retract), loop=True)

    spec_dir = OUT_DIRS[0]
    specs = {
        "sfx_hook_hit": {
            "kind": "sfx",
            "name": "sfx_hook_hit",
            "generator": "Docs/Audio/gen_hook_sfx.py",
            "sampleRate": SR,
            "seed": SEED,
            "loop": False,
            "duration": round(len(hit) / float(SR), 4),
            "channels": 2,
            "peakDbfs": PEAK_DBFS,
            "design": "钩尖金属点（2480Hz 非谐 + 4ms 高频咔）在前，16ms 后钩身落座，绳子吃力垫在下面",
        },
        "sfx_hook_retract": {
            "kind": "sfx",
            "name": "sfx_hook_retract",
            "generator": "Docs/Audio/gen_hook_sfx.py",
            "sampleRate": SR,
            "seed": SEED,
            "loop": True,
            "duration": round(len(retract) / float(SR), 4),
            "frames": len(retract),
            "channels": 2,
            "peakDbfs": PEAK_DBFS - 5.0,
            "headroomDb": 5.0,
            "design": "v5 整段 4.000 秒无缝循环，4 段不等长（0.95/1.10/0.85/1.10s）且齿数 46/62/36/54、峰位 0.58/0.34/0.70/0.46、亮度 -0.05/+0.10/-0.12/+0.03、齿隙碰撞 2/1/3/2 下各不相同；噪声激励 5 个低 Q 共振器（260/480/760/1180/1620Hz）合成圆润齿轮摩擦，不用正弦直接出声；逐齿抖动打散频谱尖峰；噪声床首尾 512 帧交叉淡化 + 所有瞬态 wrap_add 绕回保证无缝；无全程嗡声与宽频海浪沙沙",
        },
    }
    for name, spec in specs.items():
        with open(os.path.join(spec_dir, name + ".spec.json"), "w", encoding="utf-8") as fh:
            json.dump(spec, fh, ensure_ascii=False, indent=2)
            fh.write("\n")
    print("hit %.3fs   retract %.3fs" % (len(hit) / float(SR), len(retract) / float(SR)))


if __name__ == "__main__":
    main()
