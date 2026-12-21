# yujian_island_bgm_soft —— 生成产物说明

由 game-music-toolkit v1.0.0 生成。生成参数见 `yujian_island_bgm_soft.spec.json`，完整指标见 `yujian_island_bgm_soft.report.json`。

## 这是什么音乐

- 风格 / 情绪：ambient / calm
- 调性：D majorPentatonic（干净、无冲突）
- 速度 / 拍号：72 BPM，4/4
- 结构：12 小节，约 40.0 秒，可无缝循环
- 和声进行：D → Bm → G → A → D → Bm → G → A → D → Bm → G → A
- 编制：saw_pad、sine_soft、bell_fm、sine_soft

## 技术指标

- 采样率 / 声道：44100 Hz / 立体声 16bit
- 时长：40.000 秒
- 峰值 / RMS：-1.0 dBFS / -14.715 dBFS
- 波峰因数：13.71 dB
- 削波样本：0
- 静音比例：0.35%
- 循环点：帧 0 → 1764000（已写入 smpl 块）

## 文件

| 文件 | 大小 |
|---|---|
| `unity\GameMusicPlayer.cs` | 9.4 KB |
| `unity\IMPORT.md` | 3.0 KB |
| `yujian_island_bgm_soft.mid` | 1.1 KB |
| `yujian_island_bgm_soft.preview.png` | 20.8 KB |
| `yujian_island_bgm_soft.spec.json` | 0.4 KB |
| `yujian_island_bgm_soft.wav` | 6890.7 KB |
| `yujian_island_bgm_soft.report.json` | 本报告（含全部指标与校验结论） |
| `README.md` | 本说明 |

## 自检结论

- 结果：通过
- 结论项：通过

## 复现

```bash
python musicgen.py --spec yujian_island_bgm_soft.spec.json --out ./rerun
```

同 seed 同 spec 重新生成，音频逐字节一致。

## 引擎接入

各引擎目录下的 IMPORT.md 写了导入步骤与参数建议（BGM 用流式/压缩播放，音效用 Decompress On Load 并预加载）。
