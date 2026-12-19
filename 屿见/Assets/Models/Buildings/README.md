# 屿见 · 模型资产包（10 件）

按《3D 资产规范》命名完毕，可直接放进 Unity 工程 `屿见/Assets/Models/Buildings/` 下，也可直接上传 GitHub。

## 目录结构

```
Haitian/          Haitian.fbx        textures/basecolor,normal,metallic,roughness.png  preview.png
Fengqing/         Fengqing.fbx       textures/(4 张)                                   preview.png
Shuzhuang_01/     Shuzhuang_01.fbx   textures/basecolor.png                            preview.png
Shuzhuang_02/     Shuzhuang_02.fbx   textures/(4 张)                                   preview.png
Shuzhuang_03/     Shuzhuang_03.fbx   textures/(4 张)                                   preview.png
Shuzhuang_04/     Shuzhuang_04.fbx   textures/(4 张)                                   preview.png
Shuzhuang_05/     Shuzhuang_05.fbx   textures/basecolor.png                            preview.png
Shuzhuang_06/     Shuzhuang_06.fbx   textures/(4 张)                                   preview.png
Shuzhuang_07/     Shuzhuang_07.fbx   textures/(4 张)                                   preview.png
Shuzhuang_08/     Shuzhuang_08.fbx   textures/(4 张)                                   preview.png
```

`_原始压缩包/` 里是 Meshy 下载的原 zip，仅作备份，**不要上传**。

## 原名 → 规范名

| 原文件 | 规范名 | 面数 | 说明 |
|---|---|---|---|
| Meshy_AI_Haitiantang_Optimized_Building | `Haitian` | 2,285,664 | 海天堂构；114MB，最重 |
| Meshy_AI_dome_building_model | `Fengqing` | 1,051,970 | 鼓浪屿风琴博物馆 |
| Meshy_AI_lowpoly_stone_bridge_rocks | `Shuzhuang_01` | 10,139 | 菽庄花园·石桥置石 |
| Meshy_AI_Qianbo_Pavilion_LowPoly | `Shuzhuang_02` | 101,264 | 亭；屋顶是平板，需重做 |
| Meshy_AI_Zhenlu_Pavilion_Low_Poly | `Shuzhuang_03` | 184,692 | 亭；形体最完整 |
| Meshy_AI_Duyue_Pavilion_Low_Poly | `Shuzhuang_04` | 128,170 | 廊亭；矮胖，带长凳 |
| Meshy_AI_Twelve_Caves_Closed_Low_Poly | `Shuzhuang_05` | 8,032 | 菽庄花园·十二洞天假山；最轻，只有 basecolor |
| Meshy_AI_Meishou_Hall_Multi_View | `Shuzhuang_06` | 2,119,236 | 菽庄花园·眉寿堂（藏海五景之一）；basecolor 已清 UV 接缝漏黑与深色斑点；屋面顶面被 AI 脑补成米白（俯视可见），未重涂，重涂会串色 |
| Meshy_AI_Renqiu_Pavilion_20261217 | `Shuzhuang_07` | 1,909,364 | 菽庄花园·壬秋阁（藏海五景之一）；由 Meshy 原模修缮：移除门廊正中多余米白方柱并封口、屋脊处穿出的红色凸块改用米白脊色、删除后护栏多余米白立柱并补齐断开处扶手与底栏、补齐前护栏左侧台阶旁缺失的一段回纹护栏；其余几何、UV与贴图未改 |
| Meshy_AI_Zhaoliang_Pavilion_120deg_Ultra_20261218 | `Shuzhuang_08` | 1,453,062 | 菽庄花园·招凉亭（120° 折扇亭）；对照示意图修缮：保留原几何与 UV，修补 basecolor 图集串色——宝顶鼓座橙色串色改回米白、近顶脊条浅绿/橄榄色污染改回米白、脊侧面深绿块改回米白；其余配色与法线/粗糙度/金属度贴图未动 |

## 上传 GitHub 注意（重要）

- `Haitian.fbx` 是 **114MB**，超过 GitHub 单文件 100MB 上限，**必须走 Git LFS**，否则网页上传会直接失败（这很可能就是上次“看着是空文件夹”的原因之一）。
- 仓库根目录要有 `.gitattributes`：

```
*.fbx filter=lfs diff=lfs merge=lfs -text
*.png filter=lfs diff=lfs merge=lfs -text
```

- 网页端上传不支持 LFS 大文件，用 **GitHub Desktop**：拖进工作区 → Commit → Push。
- 若只是给同学看，直接把这份文件夹打包发给他更快，不必等仓库。

## Unity 导入要点

- Meshy 导出为 **Y-up**，导入 Unity **不要**再转 -90°；单位是 cm（导入后模型会在 ~190 单位量级，需要缩放到目标尺寸）。
- 每件都是**单网格 + 单材质**，材质名 `Material.001`；贴图要手动挂 basecolor 到 `_MainTex`、normal 到 `_BumpMap`。
- 目标最大边（建议）：`Haitian` 37m、`Fengqing` 30m、`Shuzhuang_01` 24m、`Shuzhuang_02` 12m、`Shuzhuang_03` 12m、`Shuzhuang_04` 12m、`Shuzhuang_05` 24m（宽向）、`Shuzhuang_06` 30m（宽向，约 Scale Factor 0.158）、`Shuzhuang_07`（壬秋阁）约 15m（宽向，Scale Factor ≈ 0.079）、`Shuzhuang_08`（招凉亭）约 12m（宽向，Scale Factor ≈ 0.064）。

