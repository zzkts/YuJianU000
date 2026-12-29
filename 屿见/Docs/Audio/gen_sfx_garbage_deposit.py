# -*- coding: utf-8 -*-
"""屿见 · 垃圾回收「投入」按钮音效（AudioId.GarbageGain = 23）。

触发链路：
  RecyclingHudUI「投入」按钮 / 空格键 -> RecyclingSystem.DepositFromPlayer()
  -> PlayerGarbage.TrySpendGarbage() -> EventBus.Publish(GarbageChanged(delta < 0))
  -> AudioManager.HandleGarbageChanged -> Play(AudioId.GarbageGain) -> AudioCatalog #23

听感目标：沉实「咚 + 落定」，低频木质 / 纸箱感。
  · 与全局按钮点击音（880 / 1108 / 1318 Hz 的清脆 click）做频谱分离：
    主能量压在 1kHz 以下，1~3kHz 只留极轻碎屑尾韵，不抢钩爪 / 回收循环音。
  · 与 CoinGain 拉开：无金属亮音、无上扬音程，是「投进去、落定」的下沉感。
  · 无底噪、无咔嗒，首尾淡入淡出 <= 8ms。

输出：WAV 44100Hz / 16-bit / mono / 峰值 -4 dBFS，并打印体检指标。
用法：python gen_sfx_garbage_deposit.py <输出wav路径>
"""
from __future__ import annotations

import json
import math
import sys
import wave
from array import array

import numpy as np

SR = 44100
DURATION = 0.26
SEED = 20261224
TARGET_PEAK_DBFS = -4.0


def onepole_lowpass(x: np.ndarray, cutoff_hz: float) -> np.ndarray:
    """零状态一阶低通（RC），无外部依赖、无振铃。"""
    a = 1.0 - math.exp(-2.0 * math.pi * cutoff_hz / SR)
    y = np.empty_like(x)
    acc = 0.0
    for i in range(len(x)):
        acc += a * (x[i] - acc)
        y[i] = acc
    return y


def onepole_highpass(x: np.ndarray, cutoff_hz: float) -> np.ndarray:
    a = 1.0 - math.exp(-2.0 * math.pi * cutoff_hz / SR)
    y = np.empty_like(x)
    acc = 0.0
    prev = 0.0
    for i in range(len(x)):
        acc = a * (acc + x[i] - prev)
        prev = x[i]
        y[i] = acc
    return y


def band_noise(n: int, low_hz: float, high_hz: float, rng: np.random.Generator) -> np.ndarray:
    raw = rng.standard_normal(n)
    x = onepole_lowpass(raw, high_hz)
    return onepole_highpass(x, low_hz)


def env_exp(n: int, tau: float, attack: float) -> np.ndarray:
    t = np.arange(n, dtype=np.float64) / SR
    e = np.exp(-t / tau)
    a = max(1, int(attack * SR))
    e[:a] *= np.linspace(0.0, 1.0, a, endpoint=True)
    return e


def synthesize() -> np.ndarray:
    n = int(DURATION * SR)
    t = np.arange(n, dtype=np.float64) / SR
    rng = np.random.default_rng(SEED)
    out = np.zeros(n, dtype=np.float64)

    # 1) 主「咚」：低频下扫 190 -> 108 Hz，木质闷响，0ms 起
    drop_tau = 0.030
    f_inst = 108.0 + 82.0 * np.exp(-t / drop_tau)
    phase = 2.0 * math.pi * np.cumsum(f_inst) / SR
    body = np.sin(phase) * env_exp(n, 0.048, 0.0006)
    # 非谐泛音 2.4x / 3.7x，很快衰减，给木头/纸箱的「实」而不是纯正弦的「嗡」
    body += 0.42 * np.sin(phase * 2.4 + 0.3) * env_exp(n, 0.018, 0.0006)
    body += 0.12 * np.sin(phase * 3.7 + 1.1) * env_exp(n, 0.009, 0.0004)
    out += 0.95 * body

    # 2) 袋口 / 纸箱触击：低通噪声，仅 0~30ms，给「咚」一个真实敲击瞬态
    thud = band_noise(n, 130.0, 1800.0, rng) * env_exp(n, 0.013, 0.0004)
    out += 0.45 * thud

    # 3) 落定：55ms 处第二次轻磕（138 Hz + 木质 320 Hz 泛音）
    delay = int(0.055 * SR)
    m = n - delay
    tl = np.arange(m, dtype=np.float64) / SR
    settle = (np.sin(2.0 * math.pi * 138.0 * tl) +
              0.45 * np.sin(2.0 * math.pi * 320.0 * tl + 0.6)) * env_exp(m, 0.042, 0.0008)
    out[delay:] += 0.52 * settle
    settle_tick = band_noise(m, 150.0, 1800.0, rng) * env_exp(m, 0.008, 0.0004)
    out[delay:] += 0.25 * settle_tick

    # 4) 木质 / 纸箱触击微粒：900~4200Hz 带通，仅 0~25ms，
    #    压掉 8kHz 以上的「嘶」，只给「咚」一点木质材质辨识度，避免变成纯低频嗡声
    debris = band_noise(n, 900.0, 4200.0, rng) * env_exp(n, 0.009, 0.0003)
    out += 0.85 * debris

    # 去直流 + 首尾淡入淡出
    out -= out.mean()
    fade_in = max(1, int(0.0006 * SR))
    fade_out = max(1, int(0.008 * SR))
    out[:fade_in] *= np.linspace(0.0, 1.0, fade_in)
    out[-fade_out:] *= np.linspace(1.0, 0.0, fade_out)

    # 归一化到峰值 -4 dBFS
    peak = float(np.max(np.abs(out)))
    gain = 10.0 ** (TARGET_PEAK_DBFS / 20.0) / max(peak, 1e-12)
    out *= gain
    return out


def write_wav_mono(path: str, buf: np.ndarray) -> None:
    pcm = np.clip(buf, -1.0, 1.0)
    pcm = np.round(pcm * 32767.0).astype("<i2")
    with wave.open(path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())


def metrics(buf: np.ndarray) -> dict:
    rms = float(np.sqrt(np.mean(buf ** 2)))
    peak = float(np.max(np.abs(buf)))
    # 矩形窗：短瞬态不被窗函数压掉，Parseval 下分频段能量占比准确
    spec = np.abs(np.fft.rfft(buf))
    freqs = np.fft.rfftfreq(len(buf), 1.0 / SR)
    power = spec ** 2
    total = max(power.sum(), 1e-12)
    centroid = float((power * freqs).sum() / total)
    return {
        "durationSeconds": round(len(buf) / SR, 4),
        "sampleRate": SR,
        "channels": 1,
        "bits": 16,
        "rmsDbfs": round(20.0 * math.log10(max(rms, 1e-12)), 2),
        "peakDbfs": round(20.0 * math.log10(max(peak, 1e-12)), 2),
        "spectralCentroidHz": round(centroid, 1),
        "energyBelow1kHz": round(100.0 * power[freqs < 1000].sum() / total, 3),
        "energy1to3kHz": round(100.0 * power[(freqs >= 1000) & (freqs < 3000)].sum() / total, 3),
        "energyAbove3kHz": round(100.0 * power[freqs >= 3000].sum() / total, 3),
        "clippedSamples": int(np.sum(np.abs(buf) >= 0.999)),
        "firstSample": round(float(buf[0]), 6),
        "lastSample": round(float(buf[-1]), 6),
    }


def main() -> None:
    out_path = sys.argv[1] if len(sys.argv) > 1 else "sfx_garbage_deposit.wav"
    buf = synthesize()
    write_wav_mono(out_path, buf)
    report = metrics(buf)
    print(json.dumps(report, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
