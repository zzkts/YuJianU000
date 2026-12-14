using UnityEditor;
using UnityEngine;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 修正 Waste 目录下 FBX 的导入缩放。
    ///
    /// 背景：这些模型从建模软件按**厘米**导出，Unity 的 useFileUnits 会把它们
    /// 缩到 0.01 倍 —— 一个 20cm 的瓶子进场景只剩 2 毫米，拖进 Hierarchy 后
    /// 看起来「什么都没有」。
    ///
    /// 做法不是无脑 ×100：
    ///   先量当前真实包围盒，只处理「最大边小于 5 厘米」的模型，
    ///   把它们的 globalScale 按比例抬到目标尺寸。
    /// 本来就正常的模型一根手指都不碰，避免把 1 米的道具放大成 100 米。
    /// </summary>
    public static class WasteModelFixer
    {
        private const string Folder = "Assets/modles/Waste";

        /// <summary>放大后的目标最大边（米）。瓶子、鱼这类小物件取 0.4 米。</summary>
        private const float TargetSizeMeters = 0.4f;

        /// <summary>低于这个尺寸视为「小到看不见」，需要放大。</summary>
        private const float TooSmallThreshold = 0.05f;

        /// <summary>高于这个尺寸视为「大得离谱」，需要缩小。普通的瓶子、鱼不该超过 2 米。</summary>
        private const float TooLargeThreshold = 2f;

        [MenuItem("屿见/工具/修正 Waste 模型缩放", false, 900)]
        public static void FixAll()
        {
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { Folder });

            if (guids.Length == 0)
            {
                Debug.LogWarning($"[WasteFix] {Folder} 下没有找到模型。");
                return;
            }

            int fixedCount = 0;

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;

                if (importer == null)
                {
                    continue;
                }

                float before = MeasureSize(path);

                if (before <= 0.0001f)
                {
                    Debug.LogWarning($"[WasteFix] {path}：量不到任何网格，可能是空模型。", importer);
                    continue;
                }

                if (before >= TooSmallThreshold && before <= TooLargeThreshold)
                {
                    Debug.Log($"[WasteFix] {path}：当前 {before:0.000} 米，尺寸正常，跳过。", importer);
                    continue;
                }

                float currentScale = importer.globalScale <= 0f ? 1f : importer.globalScale;
                float wantedScale = currentScale * (TargetSizeMeters / before);
                wantedScale = Mathf.Clamp(wantedScale, 0.01f, 10000f);

                importer.globalScale = wantedScale;
                importer.SaveAndReimport();

                float after = MeasureSize(path);
                fixedCount++;

                Debug.Log($"[WasteFix] {path}：{before:0.0000} 米 → {after:0.0000} 米" +
                          $"（globalScale {currentScale:0.###} → {wantedScale:0.###}）", importer);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[WasteFix] 完成：修正 {fixedCount} 个模型，目录 {Folder}。");
        }

        /// <summary>
        /// 验证 OBJ 导入结果：MeshFilter 数量 + 实际尺寸。
        /// OBJ 是兜底方案 —— 这批 ASCII FBX 在 Unity 6 里导不进网格。
        /// </summary>
        [MenuItem("屿见/工具/验证 Waste OBJ", false, 903)]
        public static void VerifyObj()
        {
            AssetDatabase.Refresh();

            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { Folder });

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);

                if (!path.EndsWith(".obj", System.StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);

                if (prefab == null)
                {
                    Debug.LogWarning($"[WasteObj] {path}: 加载失败");
                    continue;
                }

                MeshFilter[] filters = prefab.GetComponentsInChildren<MeshFilter>(true);
                Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
                float size = MeasureSize(path);

                // OBJ 的每个 usemtl 会变成一个子材质槽，这里把它数出来
                int materialSlots = 0;

                foreach (Renderer renderer in renderers)
                {
                    materialSlots += renderer.sharedMaterials.Length;
                }

                Debug.Log($"[WasteObj] {path}: MeshFilter={filters.Length}, " +
                          $"Renderer={renderers.Length}, 材质槽={materialSlots}, " +
                          $"最大边={size:0.000} 米");
            }
        }

        /// <summary>
        /// 修复：把几个会干扰网格导入的开关关掉，强制重新导入，再报告 MeshFilter 数量。
        ///
        /// 关掉的三项都有理由：
        ///   · importVisibility —— FBX 里的可见性属性为 0 时，Unity 可能整节点跳过；
        ///   · importCameras / importLights —— 这批文件是纯模型，不该带相机灯光；
        ///   · importAnimation —— 静态道具，动画通道只会让导入更慢。
        /// </summary>
        [MenuItem("屿见/工具/修复 Waste 导入设置", false, 902)]
        public static void RepairImport()
        {
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { Folder });

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;

                if (importer == null)
                {
                    continue;
                }

                Debug.Log($"[WasteRepair] {path} 处理前：" +
                          $"globalScale={importer.globalScale}, " +
                          $"useFileUnits={importer.useFileUnits}, " +
                          $"importVisibility={importer.importVisibility}, " +
                          $"importCameras={importer.importCameras}, " +
                          $"importLights={importer.importLights}");

                importer.importVisibility = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.importAnimation = false;
                importer.SaveAndReimport();

                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);

                if (prefab == null)
                {
                    Debug.LogWarning($"[WasteRepair] {path}: 重新导入后 prefab 为 null");
                    continue;
                }

                MeshFilter[] filters = prefab.GetComponentsInChildren<MeshFilter>(true);
                Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);

                Debug.Log($"[WasteRepair] {path} 结果：MeshFilter={filters.Length}, " +
                          $"Renderer={renderers.Length}, 子节点={prefab.transform.childCount}");
            }

            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// 诊断：把每个 FBX 的 prefab 层级、网格组件逐个打出来。
        /// 用来区分「网格没导入」和「网格导入了但挂在不该挂的地方」。
        /// </summary>
        [MenuItem("屿见/工具/诊断 Waste 模型结构", false, 901)]
        public static void Diagnose()
        {
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { Folder });

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);

                if (prefab == null)
                {
                    Debug.LogWarning($"[WasteDiag] {path}: LoadAssetAtPath 返回 null");
                    continue;
                }

                Transform[] all = prefab.GetComponentsInChildren<Transform>(true);
                Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);

                Debug.Log($"[WasteDiag] {path}\n" +
                          $"  根={prefab.name}  子节点={all.Length - 1}  Renderer={renderers.Length}");

                foreach (Transform t in all)
                {
                    MeshFilter filter = t.GetComponent<MeshFilter>();
                    SkinnedMeshRenderer skinned = t.GetComponent<SkinnedMeshRenderer>();

                    string meshName = "无";

                    if (filter != null && filter.sharedMesh != null)
                    {
                        meshName = $"{filter.sharedMesh.name}(顶点 {filter.sharedMesh.vertexCount})";
                    }
                    else if (skinned != null && skinned.sharedMesh != null)
                    {
                        meshName = $"{skinned.sharedMesh.name}(顶点 {skinned.sharedMesh.vertexCount})";
                    }

                    Debug.Log($"[WasteDiag]   - {t.name}  Mesh={meshName}  " +
                              $"activeSelf={t.gameObject.activeSelf}", t);
                }
            }
        }

        /// <summary>量出模型的最大边（米）。只取渲染器的包围盒。</summary>
        private static float MeasureSize(string assetPath)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);

            if (prefab == null)
            {
                return 0f;
            }

            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);

            if (renderers.Length == 0)
            {
                return 0f;
            }

            Bounds bounds = renderers[0].bounds;

            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            Vector3 size = bounds.size;
            return Mathf.Max(size.x, size.y, size.z);
        }
    }
}
