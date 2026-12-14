using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Yujian.BuildingRepair;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 建筑修复原型的「生成 / 还原」（2026-12-12）。
    ///
    /// 只造一栋楼（风琴博物馆：红屋顶 + 红砖墙），用来验证玩法是否成立。
    /// 还原 = 删掉遗址、UI 与那张资产，不动正式场景里的任何东西。
    /// </summary>
    public static class BuildingRepairSetupWizard
    {
        private const string MenuRoot = "屿见/建筑修复/";
        private const string AssetFolder = "Assets/ScriptableObjects/BuildingRepair";
        private const string AssetPath = AssetFolder + "/BaguaRepair.asset";
        private const string ArtFolder = "Assets/Art/BuildingRepair";
        private const string SiteName = "BuildingRepairSite_BaguaLou";
        private const string UiName = "BuildingRepairUI";

        // 八卦楼的真模型叫 Fengqing；它被塞在"风琴博物馆"预制体里，
        // 靠「模型」子物体放大 630 倍 + 上抬 4.35 才正常显示。
        private const string DisplayPrefabPath = "Assets/Prefabs/建筑/建筑_八卦楼_展示.prefab";
        private const string FengqingModelPath = "Assets/Modles/Buildings/Fengqing/Fengqing.fbx";
        private const string FengqingMaterialPath = "Assets/Materials/Buildings/Fengqing.mat";
        private const float FengqingScale = 630.639f;
        private const float FengqingLift = 4.350502f;

        // 旧版生成物（风琴博物馆），生成新内容时顺手清掉
        private const string LegacyAssetPath = AssetFolder + "/OrganMuseumRepair.asset";
        private const string LegacySiteName = "BuildingRepairSite_OrganMuseum";

        [MenuItem(MenuRoot + "① 生成八卦楼遗址（可还原）", false, 0)]
        private static void Create()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("建筑修复", "请先退出 Play 模式。", "好");
                return;
            }

            CleanUpLegacy();

            BuildingRepairDefinition definition = EnsureDefinition();
            EnsureUiObject();
            EnsureSite(definition);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

            Debug.Log("[建筑修复] 已生成测试内容：\n" +
                      $"· 资产：{AssetPath}\n" +
                      $"· 场景：{SiteName}（带碰撞的方块，点击即进修复界面）\n" +
                      $"· 界面：{UiName}（运行时自动建 Canvas）\n" +
                      "请 Ctrl+S 保存场景。还原用菜单「屿见/建筑修复/② 还原（删除测试内容）」。");
        }

        [MenuItem(MenuRoot + "② 还原（删除测试内容）", false, 1)]
        private static void Revert()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("建筑修复", "请先退出 Play 模式。", "好");
                return;
            }

            int removed = 0;

            GameObject site = GameObject.Find(SiteName);
            if (site != null)
            {
                Undo.DestroyObjectImmediate(site);
                removed++;
            }

            GameObject legacySite = GameObject.Find(LegacySiteName);
            if (legacySite != null)
            {
                Undo.DestroyObjectImmediate(legacySite);
                removed++;
            }

            GameObject ui = GameObject.Find(UiName);
            if (ui != null)
            {
                Undo.DestroyObjectImmediate(ui);
                removed++;
            }

            if (AssetDatabase.LoadAssetAtPath<BuildingRepairDefinition>(AssetPath) != null)
            {
                AssetDatabase.DeleteAsset(AssetPath);
                removed++;
            }

            if (AssetDatabase.LoadAssetAtPath<BuildingRepairDefinition>(LegacyAssetPath) != null)
            {
                AssetDatabase.DeleteAsset(LegacyAssetPath);
                removed++;
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log(removed > 0
                ? $"[建筑修复] 已还原：删除 {removed} 项。请 Ctrl+S 保存场景。"
                : "[建筑修复] 没有需要还原的内容。");
        }

        [MenuItem(MenuRoot + "③ 查看状态", false, 20)]
        private static void Report()
        {
            bool hasAsset = AssetDatabase.LoadAssetAtPath<BuildingRepairDefinition>(AssetPath) != null;
            bool hasSite = GameObject.Find(SiteName) != null;
            bool hasUi = GameObject.Find(UiName) != null;

            Debug.Log($"[建筑修复] 资产：{(hasAsset ? "有" : "无")}；遗址：{(hasSite ? "有" : "无")}；" +
                      $"界面：{(hasUi ? "有" : "无")}。");
        }

        private static void CleanUpLegacy()
        {
            GameObject legacy = GameObject.Find(LegacySiteName);

            if (legacy != null)
            {
                Undo.DestroyObjectImmediate(legacy);
            }

            if (AssetDatabase.LoadAssetAtPath<BuildingRepairDefinition>(LegacyAssetPath) != null)
            {
                AssetDatabase.DeleteAsset(LegacyAssetPath);
                Debug.Log("[建筑修复] 已清理旧的风琴博物馆测试资产。");
            }
        }

        private static BuildingRepairDefinition EnsureDefinition()
        {
            BuildingRepairDefinition existing =
                AssetDatabase.LoadAssetAtPath<BuildingRepairDefinition>(AssetPath);

            if (existing == null)
            {
                if (!AssetDatabase.IsValidFolder(AssetFolder))
                {
                    if (!AssetDatabase.IsValidFolder("Assets/ScriptableObjects"))
                    {
                        AssetDatabase.CreateFolder("Assets", "ScriptableObjects");
                    }

                    AssetDatabase.CreateFolder("Assets/ScriptableObjects", "BuildingRepair");
                }

                existing = ScriptableObject.CreateInstance<BuildingRepairDefinition>();
                AssetDatabase.CreateAsset(existing, AssetPath);
            }

            existing.buildingId = "bagua_lou";
            existing.displayName = "八卦楼";
            existing.description = "鼓浪屿八卦楼，红色穹顶配白色粉刷墙。先把屋顶盖回去，再补外墙。";
            existing.silhouetteColor = new Color(0.3f, 0.32f, 0.36f, 1f);
            existing.repairedColor = new Color(0.72f, 0.42f, 0.36f, 1f);

            existing.blueprint = LoadSprite("八卦楼蓝图.png");
            // 公告板必须用透明背景版：原图是白底，竖起来会糊一块白
            existing.repaired = LoadSprite("八卦楼线稿_透明.png");

            existing.parts = new List<BuildingPartEntry>
            {
                new BuildingPartEntry
                {
                    id = "bagua_roof",
                    displayName = "红屋顶",
                    tag = "roof",
                    sprite = LoadSprite("八卦楼线稿1.png"),      // 部位栏图标（特写）
                    overlay = LoadSprite("part_roof.png"),       // 从完整线稿切下，和蓝图对齐
                    layer = 1,                                   // 文件名数字 = 层级：1 在下
                    fullFrame = false,
                    anchor = new Vector2(0.4980f, 0.7331f),
                    size = new Vector2(0.6641f, 0.4384f),
                },
                new BuildingPartEntry
                {
                    id = "bagua_wall",
                    displayName = "粉刷墙",
                    tag = "wall",
                    sprite = LoadSprite("八卦楼线稿2.png"),
                    overlay = LoadSprite("part_wall.png"),
                    layer = 2,                                   // 2 在上，盖住屋顶底边
                    fullFrame = false,
                    anchor = new Vector2(0.5005f, 0.4162f),
                    size = new Vector2(0.8350f, 0.4036f),
                },
            };

            EditorUtility.SetDirty(existing);
            AssetDatabase.SaveAssets();
            return existing;
        }

        /// <summary>把 PNG 设为 Sprite 再加载；已经是 Sprite 的不重复导入。</summary>
        private static Sprite LoadSprite(string fileName)
        {
            string path = ArtFolder + "/" + fileName;
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;

            if (importer != null &&
                (importer.textureType != TextureImporterType.Sprite ||
                 importer.spriteImportMode != SpriteImportMode.Single))
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.maxTextureSize = 2048;
                importer.SaveAndReimport();
                Debug.Log($"[建筑修复] 已把 {path} 设为 Sprite 并重导入。");
            }

            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);

            if (sprite == null)
            {
                Debug.LogError("[建筑修复] 加载不到图片：" + path + "（路径或导入类型不对）");
            }

            return sprite;
        }

        /// <summary>
        /// 用 Fengqing.fbx 的网格 + Fengqing.mat 造一个纯展示预制体。
        /// 为什么不直接用 Fengqing.fbx：它是原始模型，尺寸极小（外层要放大 630 倍），
        /// 直接实例化在场景里只有一个看不见的小点。
        /// 为什么不直接用建筑_风琴博物馆.prefab：它带着自动攻击等建筑脚本，摆在这里会真的开火。
        /// </summary>
        private static GameObject EnsureDisplayPrefab()
        {
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(DisplayPrefabPath);

            if (existing != null)
            {
                return existing;
            }

            Mesh mesh = LoadLargestMesh(FengqingModelPath);

            if (mesh == null)
            {
                Debug.LogError("[建筑修复] Fengqing.fbx 里没找到网格，无法生成展示预制体。");
                return null;
            }

            Material material = AssetDatabase.LoadAssetAtPath<Material>(FengqingMaterialPath);

            GameObject root = new GameObject("建筑_八卦楼_展示");
            GameObject model = new GameObject("模型");
            model.transform.SetParent(root.transform, false);
            model.transform.localPosition = new Vector3(0f, FengqingLift, 0f);
            model.transform.localScale = Vector3.one * FengqingScale;

            MeshFilter filter = model.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;

            MeshRenderer renderer = model.AddComponent<MeshRenderer>();

            if (material != null)
            {
                renderer.sharedMaterial = material;
            }

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, DisplayPrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();

            Debug.Log($"[建筑修复] 已用 Fengqing 生成展示预制体：{DisplayPrefabPath}" +
                      (material == null ? "（注意：没找到材质，会是粉红色）" : ""));

            return prefab;
        }

        private static Mesh LoadLargestMesh(string path)
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(path);
            Mesh best = null;

            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Mesh mesh && (best == null || mesh.vertexCount > best.vertexCount))
                {
                    best = mesh;
                }
            }

            return best;
        }

        private static void EnsureUiObject()
        {
            if (GameObject.Find(UiName) != null)
            {
                return;
            }

            GameObject go = new GameObject(UiName);
            Undo.RegisterCreatedObjectUndo(go, "创建建筑修复界面");
            go.AddComponent<BuildingRepairUI>();
        }

        private static void EnsureSite(BuildingRepairDefinition definition)
        {
            // 已经有遗址也必须**重新接线**：否则重跑向导时新增的引用（蓝图/建筑预制体）
            // 永远不会写进旧对象里，表现为「确认修复后还是只有图片」
            GameObject existing = GameObject.Find(SiteName);

            if (existing != null)
            {
                BuildingRepairSite existingSite = existing.GetComponent<BuildingRepairSite>();

                if (existingSite == null)
                {
                    existingSite = Undo.AddComponent<BuildingRepairSite>(existing);
                }

                WireSite(existingSite, definition);
                Debug.Log("[建筑修复] 遗址已存在，已刷新引用（定义 / 蓝图预制体 / 建筑预制体）。");
                return;
            }

            Vector3 position = PickSitePosition();

            GameObject site = GameObject.CreatePrimitive(PrimitiveType.Cube);
            site.name = SiteName;
            site.transform.position = position;
            site.transform.localScale = new Vector3(3f, 2.2f, 3f);

            Undo.RegisterCreatedObjectUndo(site, "创建建筑修复遗址");

            BuildingRepairSite component = Undo.AddComponent<BuildingRepairSite>(site);
            WireSite(component, definition);

            Debug.Log($"[建筑修复] 遗址已放在 {position}（相机前方约 10 米，落在地面上）。");
        }

        /// <summary>一次性接上遗址需要的引用；重跑向导时会再调一次，保证旧对象也被刷新。</summary>
        private static void WireSite(BuildingRepairSite component, BuildingRepairDefinition definition)
        {
            SerializedObject so = new SerializedObject(component);
            so.FindProperty("definition").objectReferenceValue = definition;
            so.FindProperty("repairedSprite").objectReferenceValue = definition.repaired;
            // 未修复：先用占位（场景里的方块），等真正的残骸模型出来再挂 blueprintPrefab
            so.FindProperty("blueprintPrefab").objectReferenceValue = null;

            // 修好：用 Fengqing（八卦楼）生成的展示预制体，不带任何建筑脚本
            so.FindProperty("repairedPrefab").objectReferenceValue = EnsureDisplayPrefab();
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(component);
        }

        /// <summary>在相机前方 10 米、往下打射线贴地，避免方块埋进地形或飘在空中。</summary>
        private static Vector3 PickSitePosition()
        {
            Camera camera = Camera.main;

            if (camera == null)
            {
                return new Vector3(0f, 2f, 6f);
            }

            Vector3 target = camera.transform.position + camera.transform.forward * 10f;
            Vector3 from = new Vector3(target.x, target.y + 60f, target.z);

            if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 200f, ~0,
                    QueryTriggerInteraction.Ignore))
            {
                return hit.point + Vector3.up * 1.1f;
            }

            return new Vector3(target.x, 1.1f, target.z);
        }
    }
}
