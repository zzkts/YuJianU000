using System;
using System.Collections.Generic;
using UnityEngine;
using Yujian.Building;
using Yujian.UI;

namespace Yujian.Prototype
{
    /// <summary>
    /// 漂流瓶的「特殊建筑解锁」账本（2026-12-01）。
    ///
    /// 规则：**每拾取一个漂流瓶，按顺序解锁一座建筑**。
    /// 锁表由 <see cref="PrototypeBottleSystem"/> 在 Awake 里灌进来（Inspector 可配；
    /// 留空时自动取场景里 <see cref="MilestoneProgress"/> 的里程碑建筑）。
    ///
    /// 为什么是静态类：建筑栏的判定（<see cref="BuildingUI.Evaluate"/>）是实例方法，
    /// 但它读的是 <see cref="BuildingUnlockGate"/> 这个静态谓词。用静态账本，
    /// 建筑栏就不需要认识漂流瓶、不需要订阅任何事件——依赖方向是「原型 → 建筑」，不是反过来。
    ///
    /// 不写存档：原型阶段解锁只在本次运行内有效，退出 Play 即复位。
    /// 要做持久化要动 <see cref="Yujian.Save.SaveData"/> 的版本号与迁移，不属于原型范围。
    /// </summary>
    public static class PrototypeBottleUnlock
    {
        private static readonly List<BuildingData> targets = new List<BuildingData>();
        private static readonly HashSet<BuildingData> unlocked = new HashSet<BuildingData>();

        /// <summary>成功解锁一座建筑时触发，参数是那座建筑。</summary>
        public static event Action<BuildingData> Unlocked;

        /// <summary>还没解锁的数量。</summary>
        public static int RemainingCount
        {
            get
            {
                int count = 0;

                for (int i = 0; i < targets.Count; i++)
                {
                    if (!unlocked.Contains(targets[i]))
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>锁表总数。</summary>
        public static int TargetCount => targets.Count;

        /// <summary>锁表，供调试面板读。</summary>
        public static IReadOnlyList<BuildingData> Targets => targets;

        /// <summary>
        /// 灌入锁表。重复调用会覆盖旧表，但**不会**清空已解锁记录——
        /// 场景里重新配置参数时不该把玩家刚解锁的东西又锁回去。
        /// </summary>
        public static void Configure(IReadOnlyList<BuildingData> lockTargets)
        {
            targets.Clear();

            if (lockTargets == null)
            {
                return;
            }

            for (int i = 0; i < lockTargets.Count; i++)
            {
                BuildingData data = lockTargets[i];

                if (data != null && !targets.Contains(data))
                {
                    targets.Add(data);
                }
            }
        }

        /// <summary>清空锁表与解锁记录。退出 Play 后静态状态可能残留时由系统在 Awake 调用。</summary>
        public static void ResetAll()
        {
            targets.Clear();
            unlocked.Clear();
        }

        /// <summary>
        /// 给 <see cref="BuildingUnlockGate"/> 用的谓词：返回未解锁原因，已解锁返回 null。
        /// 不在锁表里的建筑一律视为已解锁——锁表只圈住「要验证的那几座」。
        /// </summary>
        public static string GetLockReason(BuildingData data)
        {
            if (data == null || targets.Count == 0)
            {
                return null;
            }

            if (!targets.Contains(data) || unlocked.Contains(data))
            {
                return null;
            }

            return "尚未解锁 · 拾取漂流瓶解锁";
        }

        /// <summary>
        /// 按锁表顺序解锁下一座。全部解锁后返回 false（调用方退回故事/金币奖励）。
        /// </summary>
        public static bool TryUnlockNext(out BuildingData data)
        {
            data = null;

            for (int i = 0; i < targets.Count; i++)
            {
                BuildingData candidate = targets[i];

                if (candidate == null || unlocked.Contains(candidate))
                {
                    continue;
                }

                unlocked.Add(candidate);
                data = candidate;

                if (Unlocked != null)
                {
                    Unlocked(candidate);
                }

                RequestBarRefresh();
                return true;
            }

            return false;
        }

        /// <summary>
        /// 让建筑栏下一帧重新评估按钮。
        /// 解锁没有对应的玩法事件（不是花钱、不是建成），所以显式喊一声；
        /// 不这么做的话，玩家解锁完会看到一个仍然灰着的按钮，以为没生效。
        /// </summary>
        public static void RequestBarRefresh()
        {
            BuildingBarUI bar = UnityEngine.Object.FindFirstObjectByType<BuildingBarUI>(
                FindObjectsInactive.Include);

            if (bar != null)
            {
                bar.MarkDirty();
            }
        }
    }
}
