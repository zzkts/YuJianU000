using System;
using UnityEngine;
using Yujian.Player;

namespace Yujian.Prototype
{
    /// <summary>
    /// 船只等级与垃圾载重（2026-12-21 局外永久，工作间升级）。
    ///
    /// 对照建筑那套「升级到一定等级 → 大额花费 → 跃迁」：
    ///   · 三档 × 每档 10 级（Lv.1–30）：
    ///       舢板 Lv.1–10（基础载重 1,000） → 跃迁 → 渔船 Lv.11–20（10,000） → 跃迁 → 大船 Lv.21–30（100,000）
    ///   · 档内每级载重 ×1.15（向下取整）；跃迁那一下直接抬到新档基础载重；
    ///   · 升级只在岛屿建设阶段的工作间进行（花金币，局外永久，随存档）；
    ///   · 外观模型（三档换船体）后续再做，本类只负责数值与跃迁点。
    ///
    /// 这个载重就是本趟出海「最多能带回多少垃圾」的上限；同时它决定本趟能拿到多少次强化
    /// （讨海等级门槛是 100×1.5^(L-1)，载重越大，一趟能升的次数越多）。
    ///
    /// 存档对接见 Save/BoatCapacitySaveParticipant.cs。
    /// </summary>
    public static class PrototypeBoatCapacity
    {
        public const int MaxLevel = 30;
        public const int LevelsPerTier = 10;
        public const int TierCount = 3;

        // ---------------- 数值 [PLACEHOLDER]（Inspector 调不了，改这里即可） ----------------

        /// <summary>三档的基础载重：舢板 1,000 / 渔船 10,000 / 大船 100,000。</summary>
        public static readonly int[] TierBaseCapacity = { 1000, 10000, 100000 };

        /// <summary>档内每升 1 级，载重 ×1.15（向下取整）。</summary>
        public const double CapacityGrowthPerLevel = 1.15d;

        /// <summary>
        /// 三档的基础升级费用：150 / 1,500 / 15,000 金币（与档位载重 ×10 对齐；档内每级 ×1.2）。
        /// 按满载收入(垃圾÷5)估算：每档升满约 8 趟 + 跃迁约 4 趟。
        /// </summary>
        public static readonly int[] TierUpgradeBaseCost = { 150, 1500, 15000 };

        /// <summary>档内每级费用 ×1.2。</summary>
        public const double UpgradeCostGrowth = 1.2d;

        /// <summary>跃迁那一下的费用 = 新档基础费用 × 2（约等于本档升满总花费的 1/3，大额）。</summary>
        public const int LeapCostMultiplier = 2;

        /// <summary>费用取整到 10 金币。</summary>
        public const int CostRoundTo = 10;

        /// <summary>档位显示名（外观模型后续再做，先给名字）。</summary>
        public static readonly string[] TierNames = { "舢板", "渔船", "大船" };

        private static int level = 1;

        // ---------------- 查询 ----------------

        /// <summary>当前船只等级（Lv.1–30）。</summary>
        public static int Level => level;

        /// <summary>当前档位下标（0 舢板 / 1 渔船 / 2 大船）。</summary>
        public static int TierIndex => Mathf.Clamp((level - 1) / LevelsPerTier, 0, TierCount - 1);

        /// <summary>当前档位名。</summary>
        public static string TierName => TierNames[TierIndex];

        /// <summary>是否已满级。</summary>
        public static bool IsMaxLevel => level >= MaxLevel;

        /// <summary>当前本趟可带回的垃圾数值上限。</summary>
        public static int Capacity => GetCapacity(level);

        /// <summary>升下一级需要的金币；已满级返回 0。</summary>
        public static int NextUpgradeCost => GetUpgradeCost(level);

        /// <summary>升下一级是否是「跃迁」（Lv.10→11 / Lv.20→21）。</summary>
        public static bool NextIsTierLeap => !IsMaxLevel && IsTierLeap(level + 1);

        /// <summary>升下一级后的载重（满级返回当前载重）。</summary>
        public static int NextCapacity => IsMaxLevel ? Capacity : GetCapacity(level + 1);

        /// <summary>升下一级后的档位名。</summary>
        public static string NextTierName =>
            IsMaxLevel ? TierName : TierNames[Mathf.Clamp(((level) / LevelsPerTier), 0, TierCount - 1)];

        // ---------------- 公式 ----------------

        /// <summary>指定等级的载重：floor(档基础载重 × 1.15^(档内偏移))。</summary>
        public static int GetCapacity(int atLevel)
        {
            int lv = Mathf.Clamp(atLevel, 1, MaxLevel);
            int tier = (lv - 1) / LevelsPerTier;
            int inTier = (lv - 1) % LevelsPerTier;
            double raw = TierBaseCapacity[Mathf.Clamp(tier, 0, TierCount - 1)]
                         * Math.Pow(CapacityGrowthPerLevel, inTier);
            return (int)Math.Floor(raw);
        }

        /// <summary>目标等级是否是某一档的第一级（Lv.11 / Lv.21）。</summary>
        public static bool IsTierLeap(int targetLevel)
        {
            return targetLevel > 1
                   && targetLevel <= MaxLevel
                   && (targetLevel - 1) % LevelsPerTier == 0;
        }

        /// <summary>
        /// 从 atLevel 升到 atLevel+1 的费用：
        ///   · 普通级：档基础费用 × 1.2^(档内偏移)，取整到 10；
        ///   · 跃迁级：新档基础费用 × 2（大额）。
        /// 已满级返回 0。
        /// </summary>
        public static int GetUpgradeCost(int atLevel)
        {
            if (atLevel < 1 || atLevel >= MaxLevel)
            {
                return 0;
            }

            int target = atLevel + 1;

            if (IsTierLeap(target))
            {
                int newTier = Mathf.Clamp((target - 1) / LevelsPerTier, 0, TierCount - 1);
                return RoundCost(TierUpgradeBaseCost[newTier] * LeapCostMultiplier);
            }

            int tier = Mathf.Clamp((atLevel - 1) / LevelsPerTier, 0, TierCount - 1);
            int inTier = (atLevel - 1) % LevelsPerTier;
            double raw = TierUpgradeBaseCost[tier] * Math.Pow(UpgradeCostGrowth, inTier);
            return RoundCost(raw);
        }

        private static int RoundCost(double raw)
        {
            int rounded = (int)Math.Round(raw / CostRoundTo) * CostRoundTo;
            return Mathf.Max(CostRoundTo, rounded);
        }

        // ---------------- 升级 ----------------

        /// <summary>在岛屿工作间花金币升一级；战斗中不允许（由 UI 层判断）。</summary>
        public static bool TryUpgrade(PlayerCurrency currency)
        {
            if (currency == null || IsMaxLevel)
            {
                return false;
            }

            int cost = GetUpgradeCost(level);

            if (cost <= 0 || !currency.TrySpendMoney(cost))
            {
                return false;
            }

            level = Mathf.Min(MaxLevel, level + 1);
            return true;
        }

        // ---------------- 存档 / 测试 ----------------

        /// <summary>读档恢复（越界夹回 1–30）。</summary>
        public static void SetLevelFromSave(int value)
        {
            level = Mathf.Clamp(value <= 0 ? 1 : value, 1, MaxLevel);
        }

        /// <summary>测试/重置：回到 1 级（无任何升级）。</summary>
        public static void Reset()
        {
            level = 1;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnSubsystemRegistration()
        {
            level = 1;
        }
    }
}
