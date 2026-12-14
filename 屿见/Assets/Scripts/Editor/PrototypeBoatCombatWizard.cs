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

            // RequireComponent 会把 Motor / Grapple / Net / Loot 一并挂上，
            // 所以创建完就能在 Inspector 里改全部数值，不用等运行时。
            root.AddComponent<PrototypeBoatCombat>();

            Undo.RegisterCreatedObjectUndo(root, "开启开船战斗原型");

            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(root.scene);

            Debug.Log("[BoatWizard] 已放入 PrototypeBoatCombat。\n" +
                      "· **现在就在 Hierarchy 里选中它**，Inspector 里能看到 5 个组件，数值都能直接改：\n" +
                      "    Prototype Boat Combat  —— 眼高、自动生成几只、调试日志\n" +
                      "    Prototype Boat Motor   —— 航行速度、牵引系数、鼠标灵敏度、起伏\n" +
                      "    Prototype Boat Grapple —— 钩爪抛出力度/重力/抬升、伤害、攻击槽增减\n" +
                      "    Prototype Boat Net     —— 渔网点抛出力度/重力/抬升、收网公式、打碎伤害比例\n" +
                      "    Prototype Boat Loot    —— 散落数量/半径、拾取半径、上限\n" +
                      "· 按 Play：视角会切到船上（自有相机 + 自有 HUD），场景原本的 UI 会被临时隐藏。\n" +
                      "· 操作：WASD 开船（AD 左右平移）、鼠标转向、左键抛钩爪 / 拉锯时连点、右键抛渔网点、Esc 解锁鼠标。\n" +
                      "· 退出 Play 后场景会自动还原（没有修改任何既有脚本）。\n" +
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

            // 钩爪靠图层判定目标，手动摆放的怪也要进 Enemy 层，否则钩不到
            enemy.layer = PrototypeBoatLayers.Enemy;

            // 编辑态是占位 Cube；Play 时 PrototypeBoatEnemy 会自己换成垃圾团块网格
            enemy.AddComponent<PrototypeBoatEnemy>();

            Undo.RegisterCreatedObjectUndo(enemy, "生成可调聚合体");
            Selection.activeGameObject = enemy;
            EditorSceneManager.MarkSceneDirty(enemy.scene);

            Debug.Log("[BoatWizard] 已生成一只可调聚合体 `BoatEnemy_Tunable`。\n" +
                      "· 选中它，Inspector 里可以直接改：最大生命值、耐力上限/衰减/每次涨多少、复活时间、\n" +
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

        [MenuItem(MenuRoot + "⑥ 给已存在的原型补齐可调组件", false, 4)]
        public static void EnsureComponents()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("开船战斗原型", "请先退出 Play Mode。", "好");
                return;
            }

            PrototypeBoatCombat system = Object.FindFirstObjectByType<PrototypeBoatCombat>(
                FindObjectsInactive.Include);

            if (system == null)
            {
                Debug.LogWarning("[BoatWizard] 场景里没有开船战斗原型。先点「① 开启」。");
                return;
            }

            GameObject root = system.gameObject;
            int added = 0;

            added += AddIfMissing<PrototypeBoatMotor>(root);
            added += AddIfMissing<PrototypeBoatGrapple>(root);
            added += AddIfMissing<PrototypeBoatNet>(root);
            added += AddIfMissing<PrototypeBoatLoot>(root);

            if (added == 0)
            {
                Debug.Log("[BoatWizard] 四个子组件都在，没有需要补的。", root);
                return;
            }

            Undo.RegisterCompleteObjectUndo(root, "补齐原型组件");
            EditorSceneManager.MarkSceneDirty(root.scene);
            Selection.activeGameObject = root;

            Debug.Log($"[BoatWizard] 已补上 {added} 个组件。" +
                      "现在在 Hierarchy 选中它，Inspector 里就能改航行 / 钩爪 / 渔网 / 战利品的数值了。" +
                      "记得 Ctrl+S 保存。", root);
        }

        private static int AddIfMissing<T>(GameObject root) where T : Component
        {
            if (root.GetComponent<T>() != null)
            {
                return 0;
            }

            root.AddComponent<T>();
            return 1;
        }

        [MenuItem(MenuRoot + "⑦ 修正聚合体图层", false, 5)]
        public static void FixEnemyLayers()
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
                Debug.Log("[BoatWizard] 场景里没有手动摆放的聚合体，不需要修。");
                return;
            }

            int layer = PrototypeBoatLayers.Enemy;
            string layerName = LayerMask.LayerToName(layer);
            int fixedCount = 0;

            for (int i = 0; i < enemies.Length; i++)
            {
                GameObject target = enemies[i].gameObject;

                if (target.layer == layer)
                {
                    continue;
                }

                Undo.RecordObject(target, "修正聚合体图层");
                target.layer = layer;
                EditorUtility.SetDirty(target);
                fixedCount++;
            }

            if (fixedCount == 0)
            {
                Debug.Log($"[BoatWizard] {enemies.Length} 只聚合体都已经在「{layerName}」层。");
                return;
            }

            EditorSceneManager.MarkSceneDirty(enemies[0].gameObject.scene);

            Debug.Log($"[BoatWizard] 已把 {fixedCount} 只聚合体移到「{layerName}」层（共检查 {enemies.Length} 只）。" +
                      "钩爪靠这个层判定目标，记得 Ctrl+S。");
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

            string components =
                $"组件：Motor {(system.GetComponent<PrototypeBoatMotor>() != null ? "✓" : "✗ 缺")}、" +
                $"Grapple {(system.GetComponent<PrototypeBoatGrapple>() != null ? "✓" : "✗ 缺")}、" +
                $"Net {(system.GetComponent<PrototypeBoatNet>() != null ? "✓" : "✗ 缺")}、" +
                $"Loot {(system.GetComponent<PrototypeBoatLoot>() != null ? "✓" : "✗ 缺")}。" +
                (system.GetComponent<PrototypeBoatMotor>() == null ||
                 system.GetComponent<PrototypeBoatGrapple>() == null ||
                 system.GetComponent<PrototypeBoatNet>() == null ||
                 system.GetComponent<PrototypeBoatLoot>() == null
                    ? "缺的那几个用菜单「⑥」补齐，否则数值只能在 Inspector 之外改。"
                    : "在 Hierarchy 选中它即可直接改全部数值。");

            Debug.Log($"[BoatWizard] 开船战斗原型在场：{system.name}（{system.gameObject.scene.name}）。\n" +
                      components + "\n" +
                      "Play 后可用的测试手段：\n" +
                      "· 三只怪被打死后 2.5 秒在船前方重新生成；\n" +
                      "· 怪是纯靶子：只在水面上下浮，不追人、不伤人；\n" +
                      "· 单次成功 = 钩中 80 + 槽满暴击 80×2=160（倍率在 Grapple 上）；\n" +
                      "· 攻击槽 35/秒衰减、反向移动点击 +12、原地点击 +2（原地要每秒点 17.5 下才持平，等于做不到）；\n" +
                      "· 钩爪：左键抛出（55 m/s），命中才进拉锯；\n" +
                      "· 渔网：右键抛两个点（抛物线、落点围成三角），**无冷却**；只收网里的可回收垃圾，不伤聚合体；\n" +
                      "  收网速度 = 1.2 × 垃圾块数 × 10（最低 8 m/s）；\n" +
                      "· 战利品：聚合体碎掉散 4 块可回收垃圾，开船压过去（3.5 m）或渔网罩住都能收，右上角计数。", system);
        }
    }
}
