# 屿见 · 建筑现实尺寸与 Unity 比例对照

生成时间：2026-12-18。目标：让 3D 建筑与真实世界的相对体量对应，而不是全部同大同小。

## 方法

- 将每件 FBX 导入 Unity，在场景根物体上用逐轴缩放 `scale = 目标尺寸 / 模型原始渲染包围盒尺寸`，使最终世界尺寸等于下表目标值（宽 X、高 Y、深 Z）。
- 尺寸以米为单位。建筑底部贴地（y=0），并放置 1.7m 蓝色胶囊作为人形比例尺。
- 带有**公开实测/官方数据**的：八卦楼（官方数据）、海天堂构中楼（建筑面积官方，长宽按模型比例推算，高度估算）、十二洞天（占地面积公开，长宽按模型比例推算，高度估算）。
- 其余亭榭/厅堂/桥段暂无公开实测长宽，按园林建筑常见开间/亭径与现场照片人尺度估算；在场景标签里标注 `EST`（估算）或中文“估算”。后续查到测绘数据时只需改 `Assets/Editor/BuildingScaleComparison.cs` 的 `Items` 表重跑菜单即可。

## 比例对照表

| 场景标签 | 资产 | 现实对象 | 目标宽×深×高 (m) | 依据 | 说明 |
|---|---|---|---|---|---|
| FENGQING  Bagua Lou / Organ Museum | Fengqing | 八卦楼（风琴博物馆）：面宽53.5m、进深33m、高26.6m；另有2024年报道面宽53.3m、主楼建筑面积约6300㎡。 | 53.5 × 33 × 26.6 | 官方数据 | |
| HAITIAN  Haitian Tang Gou main villa | Haitian | 海天堂构中楼：两层，建筑面积1400㎡，矩形平面，据模型长宽比推算首层占地约700㎡ → 约30.3×23.1m；高度约18m为估算。 | 30.3 × 23.1 × 18 | 面积推算+高度估算 | |
| SHUZHUANG_06  Meishou Hall | Shuzhuang_06 | 眉寿堂：园林宴客厅堂，按约五至七开间厅堂估宽约24m、深约6.1m、高约7.4m（公开资料未见实测长宽）。 | 24 × 6.1 × 7.4 | 估算 | |
| SHUZHUANG_05  Twelve Caves rockery | Shuzhuang_05 | 十二洞天：公开资料占地约300㎡；按模型长宽比3.06:1推算约30.3×9.9m，高度约7.9m。 | 30.3 × 9.9 × 7.9 | 面积推算+高度估算 | |
| SHUZHUANG_07  Renqiu Pavilion | Shuzhuang_07 | 壬秋阁：重檐歇山顶临水阁，按约12.5×8.5m、高约8.2m估算（公开资料未见实测长宽）。 | 12.5 × 8.5 × 8.2 | 估算 | |
| SHUZHUANG_01  Bridge + Zhenliu Rock | Shuzhuang_01 | 四十四桥·枕流石段（石桥置石）：四十四桥全长100余米、44跨；本模型是含大石的约6跨桥段，按约16m长、6m高、11.5m宽估算。 | 11.5 × 16 × 6 | 估算 | |
| SHUZHUANG_04  Duyue Pavilion | Shuzhuang_04 | 渡月亭：半月形廊亭，按宽约9m、深约6.1m、高约5.1m估算。 | 9 × 6.1 × 5.1 | 估算 | |
| SHUZHUANG_08  Zhaoliang Fan Pavilion | Shuzhuang_08 | 招凉亭：约120°折扇形亭，按宽约7.6m、深约8.1m、高约4.2m估算。 | 7.6 × 8.1 × 4.2 | 估算 | |
| SHUZHUANG_03  Zhenluo Pavilion | Shuzhuang_03 | 真率亭：菱形状亭，按对角宽约5.0m、高约5.2m估算。 | 5 × 5 × 5.2 | 估算 | |
| SHUZHUANG_02  Qianbo Pavilion | Shuzhuang_02 | 千波亭：四角方亭，按边长约4.5m、高约3.7m估算。 | 4.5 × 4.5 × 3.7 | 估算 | |

## 主要来源

- 八卦楼：厦门市政府/央视 2021-07-28《鼓浪屿地标八卦楼8月1日启动全面修缮》— 院落面积 10880㎡，主楼建筑面积约 5789㎡（另一说约 6300㎡），附楼约 1000㎡，体量和高度均为鼓浪屿别墅之最。鼓浪屿文旅音频导览（audio.glysyw.com《八卦楼》）— 占地 11000㎡、面宽 53.5m、进深 33m、高 26.6m。腾讯新闻 2024-09-26 引厦门日报：面宽 53.3m、进深 33m、高 26.6m、主楼建筑面积约 6300㎡。
  - http://gly.xm.gov.cn/zwgk/gzdt/202107/t20210728_2570533.htm
  - http://audio.glysyw.com:823/cn/bglgxl43h.html
  - https://news.qq.com/rain/a/20240926A03D7N00
- 海天堂构：总占地 6500㎡，门楼与五座建筑群，中楼建筑面积 1400㎡、两层、矩形平面（鼓浪屿官方遗产网/申遗资料）。
  - https://www.glysyw.com/html/yczs/ycjz/2016/0314/2404.html
  - https://m.sohu.com/a/155769971_369160/
- 菽庄花园：总面积 20328㎡，水域 3352㎡，建筑物 2451㎡；藏海五景（眉寿堂、壬秋阁、真率亭、四十四桥、招凉亭）与补山五景（顽石山房、十二洞天、亦爱吾庐、听潮楼、小兰亭）。
  - https://wapbaike.baidu.com/item/%E8%8F%BD%E5%BA%84%E8%8A%B1%E5%9B%AD
- 四十四桥：浅海曲桥全长 100 多米，桥上有枕流石、观鱼台、渡月亭、千波亭、招凉亭。
  - https://m.xm.bendibao.com/tour/48586.shtm
- 十二洞天：假山溶洞景观，占地约 300㎡，十二个大小不一石洞相连。
  - https://www.loongwander.com/zh-CN/article/shuzhuang-garden
- 真率亭似菱形、千波亭为正方形、招凉亭为折扇形、渡月亭为半月形、眉寿堂为园主宴客之所、壬秋阁建于壬戌之秋、重檐歇山顶、东西两拱门。
  - https://wapbaike.baidu.com/item/%E8%8F%BD%E5%BA%84%E8%8A%B1%E5%9B%AD
  - https://www.xm.gov.cn/zjxm/mnwh/jzts/201111/t20111123_439607.htm
  - https://mp.weixin.qq.com/s/7Md369IOjSE73YDbobbQdw

## Unity 场景与截图

- 场景：`Assets/Scenes/BuildingScaleComparison.unity`
- 菜单：`Tools/屿见/生成建筑真实比例对比场景`（修改 `Assets/Editor/BuildingScaleComparison.cs` 里的 `Items` 目标尺寸后可重新生成）
- 截图：`Docs/比例对比/`
  - `01_大地标正立面.png`：八卦楼、海天堂构、眉寿堂、十二洞天、壬秋阁
  - `02_园林亭榭正立面.png`：石桥置石、渡月亭、招凉亭、真率亭、千波亭
  - `03_全部建筑斜俯视.png`：全部 10 件（含 5m 地面网格、1.7m 人形比例尺）
