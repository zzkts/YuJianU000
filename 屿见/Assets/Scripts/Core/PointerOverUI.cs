using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Yujian.Core
{
    /// <summary>
    /// 判断屏幕坐标是否落在 UI 上的唯一实现。
    ///
    /// 之前 MiningInput / BuildingPlacement / BuildingCameraController 各自复制了一份
    /// EventSystem.RaycastAll 写法。三份逻辑一旦要改（例如排除某个透明遮罩、支持多点触控），
    /// 很容易只改一处，表现为“挖矿挡住了、建造没挡住”这种极难定位的差异。统一放在这里。
    ///
    /// 为什么不用 EventSystem.IsPointerOverGameObject()：
    ///   · 它只认当前鼠标位置，触屏要额外传 fingerId；
    ///   · 结果受 EventSystem 与调用方的执行顺序影响（本帧的 UI 状态可能还没刷新）。
    /// 按坐标自己射线，每个指尖传各自的屏幕坐标即可支持多指。
    /// </summary>
    public static class PointerOverUI
    {
        // 复用一个列表，避免每次点击都分配。UI 射线只在点击 / 拖拽开始时调用，频率极低
        private static readonly List<RaycastResult> results = new List<RaycastResult>();

        /// <summary>
        /// 被主动排除的 UI 根（连同子树）。用于「面板挡在战场上，但仍要能把建筑放到它后面」：
        /// 例如金币建造模式下只剩标题与价格、没有任何可点内容的建造面板。
        /// 只影响本类，不影响 EventSystem 本身——按钮该响应照常响应。
        /// </summary>
        private static readonly List<GameObject> ignoredRoots = new List<GameObject>();

        /// <summary>
        /// 把一个 UI 根（含子树）从「点在 UI 上」的判定里排除 / 恢复。
        /// 重复调用同一个值没有副作用；根为空时忽略。
        /// </summary>
        public static void SetIgnored(GameObject root, bool ignored)
        {
            if (root == null)
            {
                return;
            }

            int index = ignoredRoots.IndexOf(root);

            if (ignored)
            {
                if (index < 0)
                {
                    ignoredRoots.Add(root);
                }
            }
            else if (index >= 0)
            {
                ignoredRoots.RemoveAt(index);
            }
        }

        /// <summary>屏幕坐标是否落在任意 UI 上（被排除的根不算）。没有 EventSystem 时返回 false。</summary>
        public static bool IsOver(Vector2 screenPosition)
        {
            EventSystem eventSystem = EventSystem.current;

            if (eventSystem == null)
            {
                return false;
            }

            return RaycastHasHit(eventSystem, screenPosition);
        }

        /// <summary>
        /// 带“缺 EventSystem”警告的版本。每个调用方传自己的 <paramref name="alreadyWarned"/>，
        /// 保证同一条警告只打一次，同时报错信息仍能指向具体脚本。
        /// </summary>
        /// <param name="screenPosition">要判定的屏幕坐标。</param>
        /// <param name="context">打印警告时关联的组件，可为 null。</param>
        /// <param name="alreadyWarned">调用方自己的“已警告过”标记。</param>
        public static bool IsOver(Vector2 screenPosition, Object context, ref bool alreadyWarned)
        {
            EventSystem eventSystem = EventSystem.current;

            if (eventSystem == null)
            {
                // 没有 EventSystem 就说明场景里没有能吃掉点击的 UI，放行即可。
                // 但场景里明明有面板却漏了 EventSystem 时，这一点必须喊出来，否则只会表现为“点 UI 没反应”。
                if (!alreadyWarned)
                {
                    alreadyWarned = true;
                    Debug.LogWarning("[PointerOverUI] 场景中没有 EventSystem，无法判断点击是否落在 UI 上；" +
                                     "后续点击一律不做 UI 屏蔽。若已有面板，请补一个 EventSystem。", context);
                }

                return false;
            }

            return RaycastHasHit(eventSystem, screenPosition);
        }

        /// <summary>
        /// 当前屏幕坐标下最顶层的 UI 名称，用于排查「蓝图被 UI 挡住」。
        /// 没有命中返回“没有命中任何 UI”；命中的是已排除的根时会在后面标注。
        /// </summary>
        public static string DescribeTop(Vector2 screenPosition)
        {
            EventSystem eventSystem = EventSystem.current;

            if (eventSystem == null)
            {
                return "没有 EventSystem";
            }

            PointerEventData eventData = new PointerEventData(eventSystem)
            {
                position = screenPosition,
            };

            results.Clear();
            eventSystem.RaycastAll(eventData, results);

            if (results.Count == 0)
            {
                return "没有命中任何 UI";
            }

            GameObject top = results[0].gameObject;

            if (top == null)
            {
                return "命中了已销毁的 UI 对象";
            }

            return BuildPath(top.transform) + (IsIgnored(top) ? "（已排除，不挡建造）" : string.Empty);
        }

        private static bool RaycastHasHit(EventSystem eventSystem, Vector2 screenPosition)
        {
            PointerEventData eventData = new PointerEventData(eventSystem)
            {
                position = screenPosition,
            };

            results.Clear();
            eventSystem.RaycastAll(eventData, results);

            for (int i = 0; i < results.Count; i++)
            {
                if (!IsIgnored(results[i].gameObject))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsIgnored(GameObject target)
        {
            if (target == null)
            {
                return false;
            }

            // 倒序遍历：被排除的根通常很少，后加入的往往是当前最关心的那个
            for (int i = ignoredRoots.Count - 1; i >= 0; i--)
            {
                GameObject root = ignoredRoots[i];

                if (root == null)
                {
                    ignoredRoots.RemoveAt(i);
                    continue;
                }

                if (target == root || target.transform.IsChildOf(root.transform))
                {
                    return true;
                }
            }

            return false;
        }

        private static string BuildPath(Transform transform)
        {
            string path = transform.name;

            while (transform.parent != null)
            {
                transform = transform.parent;
                path = transform.name + "/" + path;
            }

            return path;
        }
    }
}
