using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Yujian.Island;
using Yujian.Prototype;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 开船战斗原型的开关（2026-12-03）。
    ///
    /// **本原型没有修改任何既有脚本**——船、相机、HUD、敌人全部在运行时创建，
    /// 对场景的接管（隐藏 Canvas、停用点击入口）也只在 Play 期间有效。
    /// 所以「还原」只有一步：删掉这个空物体。不存在需要回滚的脚本或资产。
    ///
    /// 菜单：
    ///   ① 开启（把空物体放进当前场景）
    ///   ② 还原（删掉它）
    ///   ③ 状态
    /// </summary>
    public static class PrototypeBoatCombatWizard
    {
        private const string MenuRoot = "屿见/原型/开船战斗/";
        private const string RootName = "PrototypeBoatCombat";

        [MenuItem(MenuRoot + "① 开启", false, 0)]
        public static void Enable()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("开船战斗原型",
                    "请先退出 Play Mode 再开启。\n\n运行时添加的物体不会被保存，也会在退出时丢掉。", "好");
                return;
            }

            PrototypeBoatCombat existing = Object.FindFirstObjectByType<PrototypeBoatCombat>(
                FindObjectsInactive.Include);

            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                EditorGUIUtility.PingObject(existing.gameObject);
                Debug.Log("[BoatWizard] 当前场景已经有开船战斗原型了，没有重复创建。", existing);
                return;
            }

            string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;

            if (!string.Equals(sceneName, "Test", System.StringComparison.OrdinalIgnoreCase))
            {
                Debug.LogWarning($"[BoatWizard] 当前场景是「{sceneName}」，不是 Test。" +
                                 "这个原型原本是为 Test.unity 做的——如果你确实要放在当前场景，可以忽略这条。");
            }

            GameObject root = new GameObject(RootName);
            root.AddComponent<PrototypeBoatCombat>();

            Undo.RegisterCreatedObjectUndo(root, "开启开船战斗原型");

            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(root.scene);

            Debug.Log("[BoatWizard] 已放入 PrototypeBoatCombat。\n" +
                      "· 按 Play：视角会切到船上（自有相机 + 自有 HUD），场景原本的 UI 会被临时隐藏。\n" +
                      "· 操作：WASD 开船（AD 左右平移）、鼠标转向、左键发射钩爪 / 拉锯时连点、Esc 解锁鼠标。\n" +
                      "· 玩法：钩住垃圾聚合体 → 朝**反方向**开船 + 连点左键顶满攻击槽 → 重击。\n" +
                      "· 退出 Play 后场景会自动还原（脚本没改任何东西）。\n" +
                      "· 不想要了用菜单「屿见/原型/开船战斗/② 还原」。", root);
        }

        [MenuItem(MenuRoot + "② 还原", false, 1)]
        public static void Disable()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("开船战斗原型",
                    "请先退出 Play Mode 再还原。\n\n运行时的接管会在退出 Play 时自动还原。", "好");
                return;
            }

            PrototypeBoatCombat[] systems = Object.FindObjectsByType<PrototypeBoatCombat>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            if (systems == null || systems.Length == 0)
            {
                Debug.Log("[BoatWizard] 场景里没有开船战斗原型，无需还原。");
                return;
            }

            UnityEngine.SceneManagement.Scene scene = systems[0].gameObject.scene;

            for (int i = 0; i < systems.Length; i++)
            {
                Debug.Log($"[BoatWizard] 移除「{systems[i].name}」。", systems[i]);
                Undo.DestroyObjectImmediate(systems[i].gameObject);
            }

            EditorSceneManager.MarkSceneDirty(scene);

            Debug.Log("[BoatWizard] 已还原。本原型没有修改任何既有脚本或资产，所以不需要回滚脚本。");
        }

        [MenuItem(MenuRoot + "④ 生成一只可调聚合体", false, 2)]
        public static void SpawnTunableEnemy()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("开船战斗原型",
                    "请先退出 Play Mode。\n\n运行时生成的怪不会被保存，调完参数就丢了。", "好");
                return;
            }

            IslandDefinition island = Object.FindFirstObjectByType<IslandDefinition>(FindObjectsInactive.Include);

            Vector3 center = island != null ? island.BuildableCenter : Vector3.zero;
            float waterY = island != null ? island.WaterLevel : -1.4f;

            GameObject enemy = GameObject.CreatePrimitive(PrimitiveType.Cube);
            enemy.name = "BoatEnemy_Tunable";
            enemy.transform.position = center + new Vector3(0f, waterY + 0.15f, -100f);
            enemy.transform.localScale = new Vector3(3.4f, 2.8f, 3.4f);

            // 编辑态是占位 Cube；Play 时 PrototypeBoatEnemy 会自己换成垃圾团块网格
            enemy.AddComponent<PrototypeBoatEnemy>();

            Undo.RegisterCreatedObjectUndo(enemy, "生成可调聚合体");
            Selection.activeGameObject = enemy;
            EditorSceneManager.MarkSceneDirty(enemy.scene);

            Debug.Log("[BoatWizard] 已生成一只可调聚合体 `BoatEnemy_Tunable`。\n" +
                      "· 选中它，Inspector 里可以直接改：最大生命值、钩中伤害比例、重击伤害比例、复活时间、\n" +
                      "  常态/受击颜色、起伏幅度、是否自转。\n" +
                      "· 编辑态看到的是占位方块，Play 后会变成垃圾团块——程序化网格存不进场景，这是预期的。\n" +
                      "· 想只测这一只：把 PrototypeBoatCombat 的 Enemy Count 改成 0。\n" +
                      "· 不想要了用「⑤ 清除手动放置的聚合体」。", enemy);
        }

        [MenuItem(MenuRoot + "⑤ 清除手动放置的聚合体", false, 3)]
        public static void ClearTunableEnemies()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("开船战斗原型", "请先退出 Play Mode。", "好");
                return;
            }

            PrototypeBoatEnemy[] enemies = Object.FindObjectsByType<PrototypeBoatEnemy>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            if (enemies == null || enemies.Length == 0)
            {
                Debug.Log("[BoatWizard] 场景里没有手动放置的聚合体。");
                return;
            }

            UnityEngine.SceneManagement.Scene scene = enemies[0].gameObject.scene;

            for (int i = 0; i < enemies.Length; i++)
            {
                Debug.Log($"[BoatWizard] 移除「{enemies[i].name}」。", enemies[i]);
                Undo.DestroyObjectImmediate(enemies[i].gameObject);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[BoatWizard] 已清除 {enemies.Length} 只手动放置的聚合体（原型运行时生成的怪不在此列）。");
        }

        [MenuItem(MenuRoot + "③ 查看状态", false, 20)]
        public static void Status()
        {
            PrototypeBoatCombat system = Object.FindFirstObjectByType<PrototypeBoatCombat>(
                FindObjectsInactive.Include);

            if (system == null)
            {
                Debug.Log("[BoatWizard] 当前场景没有开船战斗原型。用「① 开启」放入。");
                return;
            }

            Debug.Log($"[BoatWizard] 开船战斗原型在场：{system.name}（{system.gameObject.scene.name}）。\n" +
                      "Play 后可用的测试手段：\n" +
                      "· 三只怪被打死后 2.5 秒在船前方重新生成；\n" +
                      "· 怪是纯靶子：只在水面上下浮，不追人、不伤人；\n" +
                      "· 单次成功 = 钩中 8% + 重击 45%，两轮打死一只；\n" +
                      "· 攻击槽 35/秒衰减、反向移动点击 +12、原地点击 +2（原地要每秒点 17.5 下才持平，等于做不到）。", system);
        }
    }
}
