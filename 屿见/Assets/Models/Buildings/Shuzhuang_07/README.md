# Shuzhuang_07 · 壬秋阁（Renqiu Pavilion）

- 来源：Meshy_AI_Renqiu_Pavilion_20261217_image-to-3d-texture（image-to-3d）
- 规格：1,909,364 三角面 / 954,539 顶点，单网格 + 单材质；Y-up；尺寸约 1.90 × 1.29 × 0.96（Meshy 导出单位，与其余资产一致）
- 文件：`Shuzhuang_07.fbx`、`textures/basecolor.png`、`textures/normal.png`、`textures/roughness.png`、`textures/metallic.png`、`preview.png`、`preview_porch.png`

## 修复内容（相对 Meshy 原模）
1. 门廊台阶正前方有一根孤立米白方柱（约 x -0.071~-0.031, y -0.137~-0.080, z -0.295~-0.145），已删除并在踏板顶面封口补面（面积很小，颜色取台面米白）。
2. 上层屋脊前侧有一块穿出的红色几何（约 x -0.36~-0.30, y 0.14~0.20, z 0.256~0.289），保持原几何位置不动，仅把这小块三角面的 UV 改采样到屋脊米白色；未改动 basecolor 贴图文件。
3. 其余建筑构件、飞檐翘角、檐下红斗拱、栏杆、台阶、岩石、配色与贴图均未改动（basecolor/normal/roughness/metallic 四张贴图与原 Meshy 下载版一致）。
4. 后护栏处多余的米白立柱已整体删除：立柱底部踏板处封口补面，立柱两侧后护栏扶手与底栏的断开处用同高度、同深度的红色矩形横栏补齐；未改贴图文件。
5. 前护栏左侧靠近台阶处缺少的一段回纹护栏（bay3），已用相邻完好栏板（bay2）同款回纹几何按 0.914 宽度缩放补齐，两端嵌入立柱，红色漆面 UV 随原几何保留，其余栏杆未动。

