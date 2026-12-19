using System;
using System.Collections.Generic;

namespace Yujian.Prototype
{
    /// <summary>三选一的三个类别：钩爪 / 渔网 / 船。每次抽出的三个选项跨类别（每类 1 条）。</summary>
    public enum GrowthCategory
    {
        Hook = 0,
        Net = 1,
        Boat = 2,
    }

    /// <summary>一个三选一选项的静态定义。数值全部是 [PLACEHOLDER]，实测后调这里。</summary>
    public sealed class GrowthOption
    {
        public string id;
        public string label;
        public GrowthCategory category;

        /// <summary>每层加成：百分比项为小数（0.20 = +20%），半径项为米。</summary>
        public float value;

        public int maxStacks;
    }

    /// <summary>
    /// 出海成长选项池（设计稿 A5）：初期 6 条，每类 2 条。
    /// 注意 B5 约束：这些属性（钩住时间 / 每圈伤害 / 圆网半径 / 收网速度 / 航速 / 转向）
    /// 与回岛工作间的基础值线分开；数值合成一律加法（1 + 岛上 + 出海），禁止乘法爆炸。
    /// </summary>
    public static class PrototypeGrowthCatalog
    {
        // ---- 稳定 ID（写进存档，永不改名） ----
        public const string HookHoldTimeId = "hook_hold_time";
        public const string RevolutionDamageId = "hook_rev_damage";
        public const string NetRadiusId = "net_radius";
        public const string NetRetractSpeedId = "net_retract_speed";
        public const string BoatSpeedId = "boat_speed";
        public const string BoatTurnId = "boat_turn";

        // ---- 每层数值 [PLACEHOLDER] ----
        public const float HookHoldTimePerStack = 0.20f;
        public const float RevolutionDamagePerStack = 0.15f;
        public const float NetRadiusPerStack = 1.0f;
        public const float NetRetractSpeedPerStack = 0.5f; // 收网速度 ×1.5（每层）
        public const float BoatSpeedPerStack = 0.15f;
        public const float BoatTurnPerStack = 0.20f;

        // ---- 触发规则 [PLACEHOLDER] ----
        public const int DefaultMaxStacks = 3;
        public const int MaxTriggersPerRun = 3;
        public const int NetCatchTriggerMin = 6;
        public const int PartsPerSmash = 1;
        public const int NetCatchParts = 1;

        private static readonly GrowthOption[] options =
        {
            new GrowthOption
            {
                id = HookHoldTimeId,
                label = "钩住时间 +20%",
                category = GrowthCategory.Hook,
                value = HookHoldTimePerStack,
                maxStacks = DefaultMaxStacks,
            },
            new GrowthOption
            {
                id = RevolutionDamageId,
                label = "每圈伤害 +15%",
                category = GrowthCategory.Hook,
                value = RevolutionDamagePerStack,
                maxStacks = DefaultMaxStacks,
            },
            new GrowthOption
            {
                id = NetRadiusId,
                label = "圆网半径 +1 米",
                category = GrowthCategory.Net,
                value = NetRadiusPerStack,
                maxStacks = DefaultMaxStacks,
            },
            new GrowthOption
            {
                id = NetRetractSpeedId,
                label = "收网速度 ×1.5",
                category = GrowthCategory.Net,
                value = NetRetractSpeedPerStack,
                maxStacks = DefaultMaxStacks,
            },
            new GrowthOption
            {
                id = BoatSpeedId,
                label = "航速 +15%",
                category = GrowthCategory.Boat,
                value = BoatSpeedPerStack,
                maxStacks = DefaultMaxStacks,
            },
            new GrowthOption
            {
                id = BoatTurnId,
                label = "转向 +20%",
                category = GrowthCategory.Boat,
                value = BoatTurnPerStack,
                maxStacks = DefaultMaxStacks,
            },
        };

        public static IReadOnlyList<GrowthOption> All => options;

        public static bool TryGet(string id, out GrowthOption option)
        {
            for (int i = 0; i < options.Length; i++)
            {
                if (options[i].id == id)
                {
                    option = options[i];
                    return true;
                }
            }

            option = null;
            return false;
        }

        /// <summary>
        /// 跨类别抽三选一：每个类别抽 1 条，保证有取舍。
        /// canOffer 过滤掉已叠满的选项；某类没有可用选项时跳过该类（可能少于 3 条）。
        /// </summary>
        public static List<GrowthOption> DrawCrossCategory(Func<GrowthOption, bool> canOffer, Random rng = null)
        {
            Random random = rng ?? new Random();
            List<GrowthOption> drawn = new List<GrowthOption>(3);

            for (int category = 0; category <= (int)GrowthCategory.Boat; category++)
            {
                List<GrowthOption> candidates = new List<GrowthOption>(2);

                for (int i = 0; i < options.Length; i++)
                {
                    GrowthOption option = options[i];

                    if ((int)option.category != category)
                    {
                        continue;
                    }

                    if (canOffer != null && !canOffer(option))
                    {
                        continue;
                    }

                    candidates.Add(option);
                }

                if (candidates.Count == 0)
                {
                    continue;
                }

                drawn.Add(candidates[random.Next(candidates.Count)]);
            }

            return drawn;
        }

        /// <summary>类别显示名（UI 用）。</summary>
        public static string CategoryLabel(GrowthCategory category)
        {
            switch (category)
            {
                case GrowthCategory.Hook: return "钩爪";
                case GrowthCategory.Net: return "渔网";
                case GrowthCategory.Boat: return "船";
                default: return string.Empty;
            }
        }

        /// <summary>给三选一按钮用的文案，例如「【钩爪】钩住时间 +20%」。</summary>
        public static string FormatOptionLabel(GrowthOption option)
        {
            if (option == null)
            {
                return string.Empty;
            }

            return $"【{CategoryLabel(option.category)}】{option.label}";
        }
    }

    /// <summary>
    /// 当前生效的成长加成（方案 A / B / 关闭 的统一查询入口）。
    /// 由 PrototypeGrowthFlow 在出海开始时按场景里的 PrototypeGrowthMode 设定 Mode；
    /// 场景里没有 PrototypeGrowthMode 时恒为 Off：所有倍率为 1、加成为 0，不影响原有玩法。
    /// </summary>
    public static class PrototypeGrowthModifiers
    {
        public enum Mode
        {
            Off = 0,
            A = 1,
            B = 2,
        }

        /// <summary>当前生效的方案。只在出海期间非 Off。</summary>
        public static Mode ActiveMode { get; private set; } = Mode.Off;

        public static void SetMode(Mode mode)
        {
            ActiveMode = mode;
        }

        /// <summary>某选项当前生效层数：A 查本趟 RunState；B 查永久 BoatGrowth；Off 时为 0。</summary>
        public static int GetStacks(string id)
        {
            switch (ActiveMode)
            {
                case Mode.A:
                    return PrototypeRunState.GetStacks(id);
                case Mode.B:
                    return BoatGrowth.GetLevel(id);
                default:
                    return 0;
            }
        }

        /// <summary>钩住时间倍率（+20% / 层）。</summary>
        public static float HookHoldTimeScale =>
            1f + GetStacks(PrototypeGrowthCatalog.HookHoldTimeId) * PrototypeGrowthCatalog.HookHoldTimePerStack;

        /// <summary>敌人耐力衰减速度倍率：钩住时间 +20% = 耐力衰减 ÷1.2（衰减得更慢，钩得更久）。</summary>
        public static float StaminaDecayScale => 1f / HookHoldTimeScale;

        /// <summary>每圈伤害倍率（+15% / 层）。</summary>
        public static float RevolutionDamageScale =>
            1f + GetStacks(PrototypeGrowthCatalog.RevolutionDamageId) * PrototypeGrowthCatalog.RevolutionDamagePerStack;

        /// <summary>圆网半径加成（米，+1 / 层）。</summary>
        public static float NetRadiusBonus =>
            GetStacks(PrototypeGrowthCatalog.NetRadiusId) * PrototypeGrowthCatalog.NetRadiusPerStack;

        /// <summary>收网速度倍率（每层 +50%，即 ×1.5 / 层）。</summary>
        public static float NetRetractSpeedScale =>
            1f + GetStacks(PrototypeGrowthCatalog.NetRetractSpeedId) * PrototypeGrowthCatalog.NetRetractSpeedPerStack;

        /// <summary>航速倍率（+15% / 层）。</summary>
        public static float BoatSpeedScale =>
            1f + GetStacks(PrototypeGrowthCatalog.BoatSpeedId) * PrototypeGrowthCatalog.BoatSpeedPerStack;

        /// <summary>船转向倍率（+20% / 层）。</summary>
        public static float BoatTurnScale =>
            1f + GetStacks(PrototypeGrowthCatalog.BoatTurnId) * PrototypeGrowthCatalog.BoatTurnPerStack;
    }
}
