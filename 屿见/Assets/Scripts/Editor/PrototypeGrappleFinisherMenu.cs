using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Yujian.Prototype;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 强反馈特效的开关（2026-12-10）。
    ///
    /// 这是验证性功能，按项目惯例必须**一键还原**：
    ///   开启 → 给钩爪所在物体挂上 <see cref="PrototypeGrappleFinisher"/>；
    ///   还原 → 删掉该组件，并把 timeScale / 鼠标转向抑制 / FOV 全部复位。
    ///
    /// 组件本身是运行时读事件的，所以开启后不需要改任何场景节点、不接任何线。
    /// </summary>
    public static class PrototypeGrappleFinisherMenu
    {
        private const string MenuOn = "屿见/原型/钩爪/⑨ 开启强反馈（可还原）";
        private const string MenuOff = "屿见/原型/钩爪/⑩ 还原强反馈";

        [MenuItem(MenuOn, false, 580)]
        public static void Enable()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("钩爪强反馈", "请先退出 Play Mode 再开启。", "知道了");
                return;
            }

            PrototypeBoatGrapple grapple = Object.FindFirstObjectByType<PrototypeBoatGrapple>(
                FindObjectsInactive.Include);

            if (grapple == null)
            {
                EditorUtility.DisplayDialog("钩爪强反馈",
                    "场景里没找到 PrototypeBoatGrapple。\n先在场景里跑起开船战斗（或打开 Test 场景）。", "知道了");
                return;
            }

            PrototypeGrappleFinisher existing = grapple.GetComponent<PrototypeGrappleFinisher>();

            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                Debug.Log("[Finisher] 已经开着了，已选中。", existing);
                return;
            }

            PrototypeGrappleFinisher finisher = Undo.AddComponent<PrototypeGrappleFinisher>(grapple.gameObject);

            EditorUtility.SetDirty(finisher);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Selection.activeGameObject = grapple.gameObject;

            Debug.Log("[Finisher] 已开启。触发时机：钩爪从聚合体脱落。\n" +
                      "· 总时长 1s、慢放 0.5×、FOV 收缩到 0.62，都能在 Inspector 里调；\n" +
                      "· 要关掉请点菜单「屿见/原型/钩爪/⑩ 还原强反馈」（会删组件并复位 timeScale）。",
                finisher);
        }

        [MenuItem(MenuOff, false, 581)]
        public static void Disable()
        {
            PrototypeGrappleFinisher[] all = Object.FindObjectsByType<PrototypeGrappleFinisher>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            if (all.Length == 0)
            {
                Debug.Log("[Finisher] 场景里没有强反馈组件，无需还原。");
                return;
            }

            for (int i = 0; i < all.Length; i++)
            {
                Undo.DestroyObjectImmediate(all[i]);
            }

            // 组件被删掉时 OnDestroy 也会复位，这里再兜一次底：
            // 万一是在 Play 中被删、或创建中途异常，timeScale 不能停在 0.5
            Time.timeScale = 1f;
            PrototypeBoatGrapple.SuppressMouseTurn = false;

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

            Debug.Log($"[Finisher] 已还原：移除 {all.Length} 个组件，timeScale 复位为 1。");
        }
    }
}
