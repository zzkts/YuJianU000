using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 出海战斗「拾取道具 → 局内增益」的运行时状态（2026-12-24）。
    ///
    /// 与 <see cref="PrototypeGrowthModifiers"/> 同一套写法：纯静态、局内单局重开、回岛清零。
    /// 目前只有一件道具「定潮木牌」：停船（方向键未输入）时，造成的伤害 +100%。
    ///
    /// 谁更新「是否停船」：<see cref="PrototypeBoatCombat"/> 每帧 motor.Tick 之后调 <see cref="SetStill"/>。
    /// 谁吃这个倍率：<see cref="PrototypeBoatGrapple"/> 的所有伤害结算点。
    /// </summary>
    public static class PrototypeBoatRelicBuffs
    {
        /// <summary>本趟是否已经拾到「定潮木牌」。</summary>
        public static bool HasStillTide { get; private set; }

        /// <summary>本帧方向键是否未输入（没有 WASD / 手柄摇杆的移动输入）。</summary>
        public static bool IsStill { get; private set; } = true;

        /// <summary>当前伤害倍率：拥有定潮木牌且停船 → 1 + 1.0（即 +100%）；否则 1。</summary>
        public static float DamageMultiplier =>
            HasStillTide && IsStill
                ? 1f + PrototypeBoatRelicCatalog.StillTideDamageBonus
                : 1f;

        /// <summary>每趟出海开始 / 回岛 / 场景卸载时清空。</summary>
        public static void ResetRun()
        {
            HasStillTide = false;
            IsStill = true;
        }

        /// <summary>战斗主类每帧喂一次方向键状态。</summary>
        public static void SetStill(bool still)
        {
            IsStill = still;
        }

        /// <summary>拾到「定潮木牌」。本趟已经拥有则返回 false（不重复叠加）。</summary>
        public static bool GrantStillTide()
        {
            if (HasStillTide)
            {
                return false;
            }

            HasStillTide = true;
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnDomainReload()
        {
            ResetRun();
        }
    }
}
