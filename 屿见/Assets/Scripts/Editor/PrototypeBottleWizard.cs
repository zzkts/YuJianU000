using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Yujian.Prototype;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 漂流瓶原型的开关（2026-11-30）。
    ///
    /// 只做一件事：在**当前打开的场景**里放一个 <see cref="PrototypeBottleSystem"/> 根物体，或者把它删掉。
    /// 不写任何 EditorPrefs 快照、不改任何既有物体——因为这个原型**不接管任何现有系统的输入与状态**，
    /// 它自己监听点击、自己生成自己的瓶子。所以「还原」就是纯粹的删除，不存在需要恢复的现场。
    ///
    /// 与「WASD 瞄准原型」的区别：那个要改 MiningInput 的静态开关、要停 OreSpawner，所以需要快照；
    /// 这个不需要。
    /// </summary>
    public static class PrototypeBottleWizard
    {
        private const string MenuRoot = "屿见/原型/漂流瓶/";
        private const string RootName = "PrototypeBottle";

        [MenuItem(MenuRoot + "① 开启", false, 0)]
        public static void Enable()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("漂流瓶原型",
                    "请先退出 Play Mode 再开启。\n\n运行时添加的物体不会被保存，也会在退出时丢掉。", "好");
                return;
            }

            PrototypeBottleSystem existing = Object.FindFirstObjectByType<PrototypeBottleSystem>(FindObjectsInactive.Include);

            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                EditorGUIUtility.PingObject(existing.gameObject);
                Debug.Log("[BottleWizard] 场景里已经有漂流瓶系统了，没有重复创建。", existing);
                return;
            }

            GameObject root = new GameObject(RootName);
            root.AddComponent<PrototypeBottleSystem>();

            Undo.RegisterCreatedObjectUndo(root, "开启漂流瓶原型");

            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(root.scene);

            Debug.Log("[BottleWizard] 已放入 PrototypeBottle。\n" +
                      "· 按 Play，在【观察】模式下等瓶子从海面漂进来（回岛时必出一个）。\n" +
                      "· 想立刻看效果：选中 PrototypeBottle → 组件右上角 ⋮ → 「测试：立刻生成一个」。\n" +
                      "· 黄色 Gizmo = 停岸线，青色 = 生成线。海岸线对不上就改 Beach Radius Override。\n" +
                      "· 记得 Ctrl+S 保存场景；不想要了用菜单「屿见/原型/漂流瓶/② 关闭并还原」。", root);
        }

        [MenuItem(MenuRoot + "② 关闭并还原", false, 1)]
        public static void Disable()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("漂流瓶原型",
                    "请先退出 Play Mode 再关闭。", "好");
                return;
            }

            PrototypeBottleSystem[] systems = Object.FindObjectsByType<PrototypeBottleSystem>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            if (systems == null || systems.Length == 0)
            {
                Debug.Log("[BottleWizard] 场景里没有漂流瓶系统，无需还原。");
                return;
            }

            // 先把场景记下来：Undo.DestroyObjectImmediate 之后 systems[i] 已经是销毁态，再去读 gameObject 会抛异常
            UnityEngine.SceneManagement.Scene scene = systems[0].gameObject.scene;

            for (int i = 0; i < systems.Length; i++)
            {
                GameObject target = systems[i].gameObject;
                Debug.Log($"[BottleWizard] 移除「{target.name}」。", target);
                Undo.DestroyObjectImmediate(target);
            }

            EditorSceneManager.MarkSceneDirty(scene);

            Debug.Log("[BottleWizard] 已还原。本原型没有留下任何静态状态或改动的既有组件。");
        }

        [MenuItem(MenuRoot + "④ 立刻生成一个（Play 中用）", false, 2)]
        public static void SpawnNow()
        {
            PrototypeBottleSystem system = Object.FindFirstObjectByType<PrototypeBottleSystem>(
                FindObjectsInactive.Include);

            if (system == null)
            {
                Debug.LogWarning("[BottleWizard] 场景里没有漂流瓶系统。先点「① 开启」。");
                return;
            }

            if (!Application.isPlaying)
            {
                Debug.Log("[BottleWizard] 只有 Play 中才能生成——编辑态没有运行中的系统。");
                return;
            }

            bool spawned = system.TrySpawn("菜单手动生成");
            Debug.Log(spawned
                ? "[BottleWizard] 已生成一个特殊事件瓶（解锁建筑）。"
                : "[BottleWizard] 没生成：场上已达同屏上限，先拾掉一个。", system);
        }

        [MenuItem(MenuRoot + "⑤ 立刻生成普通瓶（Play 中用）", false, 3)]
        public static void SpawnNormalNow()
        {
            PrototypeBottleSystem system = Object.FindFirstObjectByType<PrototypeBottleSystem>(
                FindObjectsInactive.Include);

            if (system == null)
            {
                Debug.LogWarning("[BottleWizard] 场景里没有漂流瓶系统。先点「① 开启」。");
                return;
            }

            if (!Application.isPlaying)
            {
                Debug.Log("[BottleWizard] 只有 Play 中才能生成——编辑态没有运行中的系统。");
                return;
            }

            bool spawned = system.TrySpawn("菜单手动生成（普通瓶）", BottleKind.Normal);
            Debug.Log(spawned
                ? "[BottleWizard] 已生成一个普通瓶（金币）。"
                : "[BottleWizard] 没生成：场上已达同屏上限，先拾掉一个。", system);
        }

        [MenuItem(MenuRoot + "③ 查看状态", false, 20)]
        public static void Status()
        {
            PrototypeBottleSystem system = Object.FindFirstObjectByType<PrototypeBottleSystem>(FindObjectsInactive.Include);

            if (system == null)
            {
                Debug.Log("[BottleWizard] 当前场景没有漂流瓶系统。用「① 开启」放入。");
                return;
            }

            string runtime = Application.isPlaying
                ? $"本次运行：开过 {system.OpenedCount} 个，错过 {system.ExpiredCount} 个，" +
                  $"待解锁建筑 {PrototypeBottleUnlock.RemainingCount}/{PrototypeBottleUnlock.TargetCount} 座。"
                : "未在 Play：计数与解锁进度只在运行时有效。";

            Debug.Log($"[BottleWizard] 漂流瓶系统在场：{system.name}（{system.gameObject.scene.name}）。{runtime}\n" +
                      "触发：玩家升级 → 特殊事件瓶（解锁建筑，青蓝）；通关 → 普通瓶（大量金币，金色）；\n" +
                      "首次进观察区必出是调试开关，正式验收可以关掉。\n" +
                      "调参：漂移 0.8、停岸停留 90 秒、同屏上限 2、普通瓶金币系数 1.5。", system);
        }
    }
}
