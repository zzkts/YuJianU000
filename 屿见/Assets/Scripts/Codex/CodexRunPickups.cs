using System;
using System.Collections.Generic;
using UnityEngine;

namespace Yujian.Codex
{
    /// <summary>
    /// 「本次出海拾取到的图鉴物品」记录（2026-12-26）。
    ///
    /// 只活一趟：每趟出海开始时由 <see cref="Yujian.Prototype.PrototypeBoatCombat.EnterBattle"/> 清空，
    /// 回岛 / 退出战斗不保留、不写存档。给右侧图鉴图标栏（<see cref="Yujian.UI.CodexBattleRailUI"/>）提供数据。
    ///
    /// 与 <see cref="CodexCollection"/> 的区别：Collection 是跨局永久解锁（图鉴页用），
    /// 这里是「这一趟捡到了什么」的流水；已解锁的物品再次拾取也会记进来（同一趟内按 id 去重，图标只占一格）。
    /// </summary>
    public static class CodexRunPickups
    {
        private static readonly List<string> ids = new List<string>();

        /// <summary>本趟已拾取的图鉴 id（按拾取顺序，不重复）。只读。</summary>
        public static IReadOnlyList<string> Ids => ids;

        /// <summary>本趟已拾取的种类数。</summary>
        public static int Count => ids.Count;

        /// <summary>列表变化（记录新物品 / 清空）时触发。UI 订阅后重画。</summary>
        public static event Action Changed;

        /// <summary>记录一件本趟拾取的图鉴物品。同一 id 本趟只记一次，返回是否新加入。</summary>
        public static bool Record(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return false;
            }

            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i] == id)
                {
                    return false;
                }
            }

            ids.Add(id);
            Changed?.Invoke();
            return true;
        }

        /// <summary>本趟是否已拾取过该物品。</summary>
        public static bool Contains(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return false;
            }

            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i] == id)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>清空（新一趟出海 / 退出战斗 / 测试）。</summary>
        public static void Reset()
        {
            if (ids.Count == 0)
            {
                return;
            }

            ids.Clear();
            Changed?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnSubsystemRegistration()
        {
            ids.Clear();
            Changed = null;
        }
    }
}
