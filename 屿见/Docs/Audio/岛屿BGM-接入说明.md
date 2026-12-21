# 岛屿氛围 BGM 接入说明（2026-12-21）

## 接了什么

把 `yujian_island_bgm_v4.wav`（闽南五声 + 海岛意象、40 秒无缝循环、8 声部质感版）接进游戏，作为**岛屿建设/探索氛围曲**。

版本沿革：
- v2：5 声部、chord_roll 错开和弦、无鼓、重心 2272Hz、RMS −14.5dBFS；
- v3：8 声部（加 sub 低音、pad2 高八度空气层、harp counter 呼应），
  pad/mid 补七和弦色彩，混响 0.34、密度 0.42；重心 2488Hz、RMS −15.7dBFS、波峰因数 11.66；
- **v4（当前，质感版）**：在 v3 基础上加三处真实质感增强——
  ① pad/pad2 换成双振荡器轻微失谐的 `sine_warm`（±4 音分，弦乐群/合唱的缓慢拍频厚度）；
  ② 只对长音/垫底声部做 ±5.5% 力度呼吸（短音高频瞬态完全保留）；
  ③ 渲染后 mid/side 立体声场宽 W=1.18（左右声道相关系数 0.9943 → 0.9830，声场确实拉开）。
  指标：重心 2556Hz、RMS −16.1dBFS、峰值 −4.0dBFS、波峰因数 12.11、接缝 0.126，体检全通过。
- v2/v3 保留在 `Assets/Audio/BGM/yujian_island_bgm_v2|v3/` 与 `Resources/Audio/BGM/` 同名 wav，可随时回滚。

## 为什么不用 AudioManager.PlayMusic

项目已有音乐系统（`AudioManager.PlayMusic` + `AudioCatalog` + 区域切换），但：

1. `Assets/Data/Audio/AudioCatalog.asset` 的 `entries: []` 是空的，本来就没配任何音乐；
2. `HandleAreaChanged` 只处理 Mining/Building/Shop，**没有 Observation**——而开局 `startArea: 3` 正是 Observation，直接配 catalog 会导致开局静音；
3. 切曲时会淡出旧曲再从头播，战斗来回切换会把循环点重置，40 秒曲子始终听不到后半段；
4. 叙事要求这首曲子不能盖住战斗（Mining 区的"大数值刷敌爽快感"是核心体验之一）。

因此用独立的自举播放器 `IslandBgmPlayer.cs`，职责单一：一首氛围曲的在场/离场。

## 播放规则

| 区域 | 行为 |
|---|---|
| Observation（开局）| 淡入播放 |
| Building（建筑）| 淡入播放 |
| Shop（商店）| 淡入播放 |
| Mining（清洁/战斗）| 淡出静音，把空间让给战斗音效 |

- 淡出**不 Stop**，只是压音量，回到非战斗区时循环位置连续，不会跳回开头。
- 淡入淡出 1.2 秒（`fadeSeconds` 可调）。
- 音量 = AudioManager 主音量 × 音乐音量；没有 AudioManager 时照常响。
- 素材已按 −4.0 dBFS 峰值母带处理，给音效留了 headroom，不要再放大。

## 文件清单

| 文件 | 作用 |
|---|---|
| `Assets/Scripts/Audio/IslandBgmPlayer.cs` | 自举播放器（零配置，进 Play 自建「IslandBgm (Auto)」） |
| `Assets/Resources/Audio/BGM/yujian_island_bgm_v4.wav` | 运行时加载的素材（当前版本） |
| `Assets/Audio/BGM/yujian_island_bgm_v4/` | 生成源目录（WAV/MIDI/preview/spec/report） |
| `Docs/Audio/gen_bgm_v4.py` | 可复现生成脚本（v4，质感版） |
| `Docs/Audio/diag_v4.py` | 质感增强的逐项诊断脚本（定位重心变化来源） |
| `Assets/Audio/BGM/yujian_island_bgm_v3/` + `Docs/Audio/gen_bgm_v3.py` | v3，留作回滚 |
| `Assets/Audio/BGM/yujian_island_bgm_v2/` + `Docs/Audio/gen_bgm_v2.py` | v2，留作回滚 |

## 导入设置

两处 WAV 的 `.meta` 都已设为：`compressionFormat: 0`（PCM，Vorbis 会破坏循环接缝）、`normalize: 0`（保留 −4.0 dBFS headroom）、`preloadAudioData: 1`、`3D: 0`。

## 怎么还原（一键）

本接入**零侵入**：没改场景、没改 AudioCatalog、没改 AudioManager。要完全还原：

1. 删 `Assets/Scripts/Audio/IslandBgmPlayer.cs`（及其 `.meta`）；
2. 删 `Assets/Resources/Audio/BGM/` 目录（整个删，包括 `.meta`）；
3. 生成源目录 `Assets/Audio/BGM/yujian_island_bgm_v4/` 可留可删——留着只是源素材，不会被运行时加载。

还原后游戏回到"没有 BGM"的状态，其余系统不受影响。

## 验证状态

- ✅ C# 独立编译：0 错误（205 个存量 warning）。
- ✅ 资源两处哈希一致、导入设置一致、guid 唯一。
- ⚠️ **未 Play 验收**：实际听感、区域切换淡入淡出、战斗静音是否生效，需在 Unity 里 Play 确认。
