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

        /// <summary>低于这个尺寸视为「小到看不见」，需要修正。</summary>
        private const float TooSmallThreshold = 0.05f;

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

                if (before >= TooSmallThreshold)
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
