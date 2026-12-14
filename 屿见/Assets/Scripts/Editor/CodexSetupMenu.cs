using UnityEditor;
using UnityEngine;
using Yujian.Codex;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 图鉴的编辑器菜单：创建默认配置表、Play 中一键解锁全部（验收 UI 用）。
    /// </summary>
    public static class CodexSetupMenu
    {
        private const string ResourcesFolder = "Assets/Resources";
        private const string CatalogPath = "Assets/Resources/CodexCatalog.asset";

        /// <summary>
        /// 在 Assets/Resources 下生成一份带占位物品的配置表。
        /// 运行时 <see cref="CodexCatalog.LoadOrPlaceholder"/> 会自动加载它；
        /// 之后直接在 Inspector 里加行 / 改文案即可，不用改代码。
        /// </summary>
        [MenuItem("屿见/图鉴/创建默认图鉴配置表", false, 700)]
        public static void CreateDefaultCatalog()
        {
            CodexCatalog existing = AssetDatabase.LoadAssetAtPath<CodexCatalog>(CatalogPath);

            if (existing != null)
            {
                Selection.activeObject = existing;
                Debug.LogWarning($"[CodexSetupMenu] 配置表已存在：{CatalogPath}。已直接选中它，没有覆盖。");
                return;
            }

            if (!AssetDatabase.IsValidFolder(ResourcesFolder))
            {
                AssetDatabase.CreateFolder("Assets", "Resources");
            }

            CodexCatalog catalog = CodexCatalog.CreatePlaceholderCatalog();
            AssetDatabase.CreateAsset(catalog, CatalogPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeObject = catalog;
            Debug.Log($"[CodexSetupMenu] 已创建图鉴配置表：{CatalogPath}（{catalog.Entries.Count} 条占位物品）。" +
                      "以后直接在这张表里加行就能扩展图鉴。");
        }

        /// <summary>[调试] Play Mode 下解锁全部图鉴物品，方便一次看全解锁状态。</summary>
        [MenuItem("屿见/图鉴/调试：解锁全部（Play 中）", false, 701)]
        public static void DebugUnlockAll()
        {
            CodexCollection collection = GetCollection();

            if (collection != null)
            {
                collection.DebugUnlockAll();
            }
        }

        /// <summary>[调试] Play Mode 下只解锁一件，用来对照「已解锁 / 黑色剪影」两种状态。</summary>
        [MenuItem("屿见/图鉴/调试：只解锁旧罗盘（Play 中）", false, 702)]
        public static void DebugUnlockOne()
        {
            CodexCollection collection = GetCollection();

            if (collection != null)
            {
                collection.Unlock("relic_old_compass");
            }
        }

        /// <summary>[调试] Play Mode 下清空解锁状态，回到全剪影。</summary>
        [MenuItem("屿见/图鉴/调试：重置解锁状态（Play 中）", false, 703)]
        public static void DebugReset()
        {
            CodexCollection collection = GetCollection();

            if (collection != null)
            {
                collection.ClearAll();
                Debug.Log("[CodexSetupMenu] 已清空图鉴解锁状态。");
            }
        }

        private static CodexCollection GetCollection()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[CodexSetupMenu] 这个调试入口只能在 Play Mode 下使用。");
                return null;
            }

            CodexCollection collection = CodexCollection.Instance;

            if (collection == null)
            {
                Debug.LogError("[CodexSetupMenu] 场景里没有 CodexCollection，无法执行。");
            }

            return collection;
        }
    }
}
