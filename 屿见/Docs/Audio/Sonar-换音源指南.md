# Sonar 换音源指南（v3 MIDI → 真实乐器）

> 用途：把 `yujian_island_bgm_v3.mid` 丢进 Cakewalk Sonar，把合成音色换成真实采样音源，
> 再把导出的 WAV 换回游戏。
>
> 本机已确认：Cakewalk Sonar 2026.07（64 位）已安装；Studio Instruments（SI-String Section /
> SI-Bass Guitar / SI-Electric Piano，约 1.3 GB）已安装；VST3 目录目前只有 Reaktor 6 与
> NeuralNote（不是乐器）。**机器上还没有任何民乐音源。**

---

## 一、MIDI 基本信息

| 项 | 值 |
|---|---|
| 文件 | `Assets/Audio/BGM/yujian_island_bgm_v3/yujian_island_bgm_v3.mid` |
| 格式 | SMF Format 1，480 PPQ，9 轨（1 轨速度/拍号 + 8 轨乐器） |
| 速度 | 72 BPM（写在 MIDI 里，Sonar 打开即生效） |
| 拍号 | 4/4 |
| 长度 | 12 小节 = 40.00 秒 |
| 调性 | D 宫五声（D majorPentatonic），和弦 D → Bm → G → A 循环 |
| 循环 | 整段 12 小节循环，**不要裁首尾** |

## 二、8 条轨道 → 建议音源（按轨对照）

GM 号是 MIDI 里带的程序号（0 起）。轨道名形如 `low / triangle_bass`，在 Sonar 里一眼能认。

| # | 轨道名 | 角色 | 音符数 / 平均时值 | GM 号 | 建议替换（闽南/国风优先） | 免费/零成本替代 |
|---|---|---|---|---|---|---|
| 2 | `low / triangle_bass` | 低音根音 | 12 / 4.0 拍 | 38 Synth Bass | 低音提琴或大提琴长音 | Sonar 自带 SI-Bass Guitar（把音色调暗） |
| 3 | `sub / sine_soft` | 超低音铺底 | 12 / 4.0 拍 | 88 Pad | **保留正弦 sub**（合成最干净） | 任意 sine / sub 合成 |
| 4 | `pad / sine_soft` | 柔和铺底 | 48 / 3.6 拍 | 88 Pad | 柔和弦乐群 | SI-String Section / Spitfire LABS Strings |
| 5 | `pad2 / sine_soft` | 高八度空气层 | 36 / 3.7 拍 | 88 Pad | 高音弦乐 / 柔合唱 / 空气 pad | LABS Strings 高八度 |
| 6 | `mid / organ` | 中频和声 | 48 / 3.6 拍 | 16 Drawbar Organ | 簧风琴 / 管风琴（契合岛上风琴意象） | TTS-1 Organ 或任意 tonewheel organ |
| 7 | `arp / harp_pluck` | 分解和弦 | 96 / **0.45 拍**（短） | 46 Harp | **琵琶 / 古筝 / 扬琴**（弹拨最合适） | VSCO 竖琴 / LABS |
| 8 | `counter / harp_pluck` | 对位呼应（延迟半拍、低八度） | 23 / 1.5 拍 | 46 Harp | 二胡 / 高胡 或 洞箫低八度 | 竖琴 |
| 9 | `lead / marimba_fm` | 主旋律 | 23 / **2.9 拍**（长） | 12 Marimba | **洞箫 / 南箫**（南音标志），或笛子 | 马林巴 / 琵琶（长音会被拉成串拨） |

**选型依据**（音符时值统计自 MIDI）：
- `arp` 全是 0.45 拍的短音 → 适合弹拨（琵琶/古筝/扬琴/竖琴），换长音色会糊。
- `lead` 平均 2.9 拍的长音 → 适合吹管（洞箫/南箫/笛子），换弹拨会变成一串拨弦。
- `counter` 是主旋律延迟 0.5 拍、降八度的呼应 → 二胡/高胡最贴，洞箫次之。
- `mid` 用风琴不是随便选的——岛上有风琴意象，簧风琴/管风琴比钢琴更合。
- `sub` 建议保留合成正弦：超低频用采样反而容易糊。

## 三、推荐音源（免费 → 商业）

> 价格与授权以官网为准（本次检索到的大致区间，未逐个核验）；商业使用前自行确认授权条款。

### 免费（先试，零成本）
| 音源 | 内容 | 适合轨道 |
|---|---|---|
| Spitfire LABS | 免费音色库（弦乐、柔钢琴、合唱等） | pad / pad2 |
| VSCO 2 Community Edition | 免费管弦乐（含竖琴/弦乐） | arp / pad |
| DSK Asian DreamZ | 免费亚洲乐器（品质一般，入门练手） | arp / lead 先听个意思 |
| Sonar 自带 | TTS-1（GM）、SI-String Section、SI-Bass Guitar、SI-Electric Piano | 先把 MIDI 听一遍 |

### 商业（更贴近闽南/国风）
| 音源 | 开发商 | 内容 | 备注 |
|---|---|---|---|
| **ChineeNanXiao 南箫** | Kong Audio 空音 | 南箫（最接近南音洞箫） | 官方写明支持 Sonar；$99–199/件量级 |
| ChineePiPa 琵琶 / ChineeGuZheng 古筝 / ChineeYangQin 扬琴 | Kong Audio | 弹拨三件套 | 同上 |
| ChineeErHu 二胡 / ChineeSanXian 三弦 | Kong Audio | 拉弦 / 弹拨 | 三弦也是南音乐器之一 |
| Ample China 系列 | Ample Sound（北京） | 古筝、琵琶、二胡、中阮 | ¥399–699/件量级，支持滑音/揉弦 |
| Discovery Series: China | Native Instruments | 古筝、二胡、笛、锣鼓 | 约 $99，需 Kontakt/免费 Kontakt Player |
| EastWest Silk | EastWest | 亚洲乐器合集 | 订阅制 |
| Sonica Instruments Chinese | Sonica | 古筝、扬琴、笙、唢呐 | 约 $149 |
| Cat Audio（cataudio.cn） | 国产 | 三弦、竹笛、二胡、古筝、铺底 | 较新，价格待核验 |

**注意**：
- 南音专用音源（南琶、洞箫、二弦、三弦、拍板）市面上几乎没有专门库，以上都是**通用国风/民乐**近似，不等于南音乐队。
- 64 位 Sonar 不能直接加载 32 位 VST（例如免费的 Mini Erhu 是 32-bit），需要 64 位版本或桥接。
- 装完插件后 Sonar 里要重新扫描：Utilities → Plug-in Manager（或偏好设置里的 VST 路径）。

## 四、Sonar 里的导入步骤

1. **打开 MIDI**：Sonar → `File → Open`，选 `yujian_island_bgm_v3.mid`（或直接把 .mid 拖进 Sonar 窗口）。
   Sonar 会新建工程并生成 8 条 MIDI 轨；速度应为 72、拍号 4/4、共 12 小节。
2. **先听结构**：给轨道指定输出软音源（TTS-1 或 Studio Instruments），确认旋律/和声对。
3. **逐轨换音源**：在 Track Inspector 的 Output 下拉里，把每条 MIDI 轨指到对应音源（按上表）。
4. **调平衡**：保留 MIDI 里的力度；8 声部已按"不抢戏"配平，不要把所有轨都拉满。
   建议音量比例参考：low 0.24 / sub 0.10 / pad 0.14 / pad2 0.07 / mid 0.10 / arp 0.04 / counter 0.05 / lead 0.13。
5. **导出**：`File → Export → Audio`，44.1 kHz / 16-bit / 立体声 WAV，导出整 12 小节（40.00 秒）。
6. **体检**：导出后跑
   `python Docs/Audio/check_bgm.py "<导出的wav>" --expect 40`
   要求 verdict 通过、无削波、接缝不离群。
7. **换回游戏**：把通过体检的 WAV 覆盖到 `Assets/Resources/Audio/BGM/yujian_island_bgm_v3.wav`。
   **不要删同名 `.meta`**——它会保留 PCM / normalize=0 / preloadAudioData=1 / 3D=0 的导入设置；
   删了会按默认（Vorbis + normalize）重新导入，破坏循环接缝和 headroom。
   （或者把导出文件路径发我，我帮你替换并跑体检。）

## 五、我能不能直接操作 Sonar 界面？

- **当前会话不能**：Computer Use 插件存在但未启用（`supported: false`，"Enable Computer Use in settings first"）。
  要让我尝试点界面，需要在 **设置 → Agent → 计算机控制** 里开启（或安装 Computer Use 插件）。
- 即使开启，DAW 界面自动化也不稳（插件扫描弹窗、授权窗口、音频设备对话框都需要人点）。
- 我能做的：把文件准备好、给精确到菜单的步骤；或者你说一声，我帮你把 Sonar 启动并载入这个 MIDI（只能启动，界面内的点击要你操作）。
