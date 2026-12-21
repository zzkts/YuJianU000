using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 钩爪的伤害计算（2026-12-07）。
    ///
    /// 抽成纯函数的原因：原来这套算法散在 `EffectiveHookDamage` / `RollHookDamage` / `Smash` /
    /// `SmashTarget` 四处，其中 `Smash` 与 `SmashTarget` 是复制粘贴的同一段。改一次公式要改四遍，
    /// 而且**没有一处能被测试直接调到**（都挂在 MonoBehaviour 的私有方法上）。
    ///
    /// 现在这里只有入参与返回值，不碰 Transform、不播声音、不掷骰子（骰子由调用方掷完再传进来），
    /// 所以可以被 EditMode 用例逐个算式验证。
    /// </summary>
    public static class PrototypeGrappleDamage
    {
        /// <summary>强化后的基础伤害（不含暴击）。</summary>
        public static float BaseDamage(float hookDamage, PrototypeGrappleLoadout loadout)
        {
            float multiplier = loadout != null ? loadout.GetDamageMultiplier() : 1f;
            return hookDamage * multiplier;
        }

        /// <summary>当前暴击率（0~上限）。</summary>
        public static float CritChance(PrototypeGrappleLoadout loadout)
        {
            return loadout != null ? loadout.GetCritChance() : 0f;
        }

        /// <summary>按是否暴击给出最终伤害。</summary>
        public static float WithCrit(float baseDamage, bool crit, float critMultiplier)
        {
            return crit ? baseDamage * critMultiplier : baseDamage;
        }

        /// <summary>
        /// 槽满重击的伤害。
        ///
        /// 默认 = 基础伤害 × 暴击倍数；若装备了分裂型，改按敌人**最大生命的百分比**结算
        /// （多个钩头 0.75 递减叠加）。走百分比是因为分裂型卖的是「对高血量目标也稳定」。
        /// </summary>
        /// <param name="splitPercentOverride">
        /// 分裂流重击百分比覆写（2026-12-19 模型① 用：把钩头 / 单头 / 衰减三层强化算进去）；
        /// 负数（默认）= 沿用 loadout 的原值，保持旧调用与旧测试不变。
        /// </param>
        public static float SmashDamage(float baseDamage, float critMultiplier,
            PrototypeGrappleLoadout loadout, float enemyMaxHealth, float splitPercentOverride = -1f)
        {
            float damage = baseDamage * critMultiplier;

            if (loadout == null || enemyMaxHealth <= 0f)
            {
                return damage;
            }

            float percent = splitPercentOverride >= 0f
                ? splitPercentOverride
                : loadout.GetSplitTotalPercent();

            return percent > 0f ? enemyMaxHealth * percent : damage;
        }
    }
}
