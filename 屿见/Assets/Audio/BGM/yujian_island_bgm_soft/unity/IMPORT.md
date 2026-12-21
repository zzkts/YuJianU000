# UNITY 接入说明 —— yujian_island_bgm_soft

| 项目 | 值 |
|---|---|
| 素材 | yujian_island_bgm_soft.wav（另有同名 .mid 与 .preview.png） |
| 类型 | 背景音乐（可无缝循环） |
| 时长 | 40.000 秒 |
| 采样率 / 格式 | 44100 Hz / 16bit 立体声 |
| 风格 / 情绪 | ambient / calm |
| 调性 / 速度 | D majorPentatonic（干净、无冲突），72 BPM |
| 循环 | 是，循环区间 = 帧 0 到 1764000（整段） |

## 导入设置（决定音质与内存，别用默认值）

把 `yujian_island_bgm_soft.wav`（或转好的 `.ogg`）放进 `Assets/Audio/`，在 Inspector 里按用途设：

| 设置项 | BGM | 音效 |
|---|---|---|
| Load Type | Streaming | Decompress On Load |
| Compression Format | Vorbis（Quality 70 左右） | PCM 或 ADPCM |
| Preload Audio Data | 关 | 开 |
| Force To Mono | 关 | 建议开（省一半内存） |
| Sample Rate Setting | Preserve Sample Rate | Preserve Sample Rate |

> WebGL 平台不支持 Streaming，请改用 Decompress On Load 或把 BGM 压成较短的段落。
> 循环必须在 `AudioSource.loop` 上打开——Unity **不读** WAV 里的 smpl 循环块，
> 但本工具渲染时已把混响尾巴叠回开头，所以接缝处不会有咔嗒声。

## 用法

1. 场景里新建空物体 `AudioRoot`，挂上 `GameMusicPlayer`。
2. 把 BGM 拖到 `Bgm Tracks`，音效拖到 `Sfx Clips`。
3. 代码里调用：

```csharp
var audio = FindObjectOfType<GameMusicPlayer>();
audio.PlayMusic(0);                       // 淡入播放第 0 首 BGM
audio.CrossfadeTo(1, 1.5f);               // 1.5 秒交叉淡入到第 1 首（可无缝切换）
audio.PlaySfx(3, 0.9f);                   // 播一个音效
audio.PlaySfxByName("coin");              // 按文件名播（文件名与 clip.name 一致）
audio.FadeOutMusic(0.8f);                 // 淡出但保留播放位置
audio.StopMusic();                        // 停止并复位（下次 PlayMusic 从头开始）

// 音量分组：BGM 与音效各有独立总线，设置面板的「音乐 / 音效」两个滑杆直接接这两个
audio.SetMusicVolume(0.6f);               // 0~1，只影响 BGM
audio.SetSfxVolume(1.0f);                 // 0~1，只影响音效
```

**音量分组的用法**：`SetMusicVolume` / `SetSfxVolume` 作用于两条独立总线，不改变 `PlaySfx(index, volumeScale)` 里逐次传入的 `volumeScale`（那是单次播放的相对音量）。玩家设置面板存盘后，把值透传给这两个方法即可。

## 排错

| 现象 | 原因 | 处理 |
|---|---|---|
| 循环点有咔嗒声 | AudioSource.loop 未开，或用了被裁剪过的音频 | 打开 loop；不要手工裁掉尾巴，本工具的循环是算好的整段 |
| 音效有延迟 | Load Type 是 Streaming | 音效改 Decompress On Load + Preload |
| 手机上内存暴涨 | 音效用 PCM 且未压成单声道 | 音效 Force To Mono + ADPCM |
| 声音忽大忽小 | 多首 BGM 音量未归一 | 本工具已统一归一化到 -1 dBFS 峰值，用同一套参数生成即可 |
