# Shuzhuang_08 · 招凉亭

- 来源：`Meshy_AI_Zhaoliang_Pavilion_120deg_Ultra_20261218`（image-to-3d-texture）
- 统计：单网格 `Mesh_0` + 单材质 `Material.001`；726,463 顶点 / 1,453,062 三角面；尺寸 1.767 × 1.878 × 0.974（Unity 导入后按目标尺寸缩放）
- 贴图：`textures/basecolor.png`（4096²，已修补）；`normal.png`、`roughness.png`、`metallic.png` 为原文件，未改动

## 修缮内容（对照示意图，保持原建模与配色）

1. **宝顶鼓座橙色串色**：原 basecolor 图集中鼓座 UV 区域被涂成橙红色，呈块状露在宝顶底部。已按鼓座 UV footprint 将该橙红区域修补为邻近米白渐变，宝顶恢复通体米白。
2. **屋顶米白脊条浅绿/橄榄色污染**：宝顶右前方脊条上一大片发灰绿的斑块。修补 basecolor 图集内米白带上的橄榄色斑块为米白色，消除屋顶“绿色突出块”，脊条与绿瓦分界不再有锯齿。
3. **脊侧面深绿串色块**：右侧近宝顶脊条侧面的深绿色斑块（原 UV 采样到图集里误绘的绿色小块），已把该图集小块修补为米白色。

- 几何体、UV、模型比例与法线/粗糙度/金属度贴图**全部保持原样**。
- 绿瓦、红柱、红斗拱、米白栏杆平台等其余原配色未改动。

## 预览

- `preview.png`：修复后整体渲染
- `preview_apex.png`：屋顶近景修复前后对比

## Unity 导入

- Meshy 导出为 Y-up，导入 Unity 不要转 -90°；每件单网格 + 单材质 `Material.001`，贴图挂 `_MainTex`（basecolor）与 `_BumpMap`（normal）。
- 建议目标最大边约 12m（宽向），Scale Factor ≈ 0.064。
