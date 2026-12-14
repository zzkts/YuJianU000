# 全局按钮点击音（三选一）

三个音高变体，点击任意按钮随机播一个。设计说明与验收清单见
`Docs/Audio/UI按钮点击音-设计与验收.md`。

| 文件 | 音高 | 基频 | 时长 | RMS（60ms 窗） | 峰值 | 体积 |
|---|---|---|---|---|---|---|
| `sfx_ui_click_a.wav` | A5 | 880.00 Hz | 0.075 s | −19.90 dBFS | −3.00 dBFS | 6.5 KB |
| `sfx_ui_click_b.wav` | C#6 | 1108.73 Hz | 0.075 s | −20.01 dBFS | −3.00 dBFS | 6.5 KB |
| `sfx_ui_click_c.wav` | E6 | 1318.51 Hz | 0.075 s | −19.93 dBFS | −3.00 dBFS | 6.5 KB |

- 格式：16 bit / 单声道 / 44100 Hz / 无循环块（一次性播放素材）。
- 音色：噪声触击（4.5ms，0.9~6.8kHz）+ 极短共振体（13ms，1×+2× 正弦），听感接近 UI 的 click。
- 三者是 A 大三和弦的三个音级，任意顺序连播都协和；触击噪声三音共用同一条，手感统一。
- 体检：直流 ≈ 0、削波 0 个、静音比例 2.5%~3.2%、时长一致，`analyze_audio.py` 三个文件全部 PASS。

## 怎么用

**零配置：打开 Play 就能响。** 进入 Play 模式时 `UiClickSfxBinder` 会自建常驻实例，
自动给场景里所有 `Button` 挂点击监听，并**每秒补扫一次**——商店条目、建造栏格子这类运行时克隆出来的按钮
最多 1 秒内也会自动接上。素材从 `Assets/Resources/Audio/UI/` 加载（本目录有一份同源副本）。

以下三个菜单都是**可选**的：

1. `屿见/音频/① 写入按钮点击音效（三选一）` —— 写 AudioCatalog 三条，之后发声改走 AudioManager（可享受配置表的音量/冷却）。
2. `屿见/音频/② 把绑定器挂到场景 EventSystem` —— 手动固定实例；不挂也会自动创建。
3. `屿见/音频/③ 自检：按钮音效链路` —— 确认配置表 / AudioManager / 素材是否齐全。

运行时动态生成的按钮（商店列表、背包格子）会被补扫自动接上；要**零延迟**（生成即响）就在克隆处补一行
`UiClickSfxBinder.Bind(button)`，与补扫不冲突。

## 复现

生成脚本与参数：`Docs/Audio/gen_ui_clicks.py`、`Docs/Audio/ui_click_variants.json`。
同参数逐字节可复现（噪声种子固定）。

```bash
python Docs/Audio/gen_ui_clicks.py <输出目录> click    # 当前版本
python Docs/Audio/gen_ui_clicks.py <输出目录> mallet   # 第一版木琴音，回退用
```
