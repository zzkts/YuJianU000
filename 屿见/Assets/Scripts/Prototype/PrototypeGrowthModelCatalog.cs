using System.Collections.Generic;

namespace Yujian.Prototype
{
    /// <summary>局内成长模型选项的分类（决定显示文案与叠层方式）。</summary>
    public enum GrowthModelOptionKind
    {
        /// <summary>模型① 流派专属强化：每层按 +百分比 / ×倍率 / +步数 / +系数 叠加。</summary>
        ArrowRowUpgrade = 0,

        /// <summary>模型② 武器升级：每层 = 该武器等级 +1（最高 Lv.8）。</summary>
        VampireWeapon = 1,

        /// <summary>模型② 通用强化：冷却、射程、全伤害、掉落垃圾。</summary>
        VampireCommon = 2,

        /// <summary>出海通用强化（两模型共用；tag 分 船体 / 渔网 / 钩爪）：船速 / 转向 / 拾取 / 渔网 / 钩爪通用。</summary>
        CommonUpgrade = 3,
    }

    /// <summary>局内成长模型的一个候选项（静态定义，不存盘）。数值全部 [PLACEHOLDER]。</summary>
    public sealed class GrowthModelOption
    {
        /// <summary>稳定字符串 ID（以后要进存档时不改）。</summary>
        public string id;

        /// <summary>显示文案（不含前缀，前缀由 FormatLabel 统一加）。</summary>
        public string label;

        /// <summary>所属流派 / 武器类型；通用项与流派选择项为 None。</summary>
        public GrappleType type;

        public GrowthModelOptionKind kind;

        /// <summary>通用项的分类标签（船体 / 渔网 / 钩爪），用于 FormatOptionLabel 的前缀；其它类型可空。</summary>
        public string tag;

        /// <summary>每层数值，含义见各常量注释（模型①：+% 加法 / ×倍率 / 步数 / 系数增量；模型②：层数 / 百分比 / 米 / 块）。</summary>
        public float value;

        public int maxStacks;
    }

    /// <summary>
    /// 出海战斗「局内成长模型」的选项目录与数值（2026-12-19 原型，全部 [PLACEHOLDER]）。
    ///
    /// 模型① 箭箭剑式（本趟锁定一类流派）：
    ///   震动流：震伤 +25%/层（加法，×1.25 到 3 层）；震频 tick 间隔 ×0.85/层；缠紧 耐力衰减 ×0.85/层；
    ///   攻击流：每圈伤害 +20%/层（加法）；每次回收涨槽 +1 步/层；重击倍率 +0.5/层；
    ///   分裂流：钩头 +1/层；单头伤害 +2%/层（加法）；分叉衰减系数 +0.07/层（0.75 → 0.78 …）。
    ///   每项最多 3 层；不设每趟次数上限（上限只由船体载重 PrototypeBoatCapacity 决定；第 1 次选流派 + 之后该流派强化）。
    ///
    /// 模型② 吸血鬼幸存者式（三把武器各自冷却、自动出手）：
    ///   武器 Lv.1–8，每级该武器伤害 +15%（加法）；冷却 震动 1.8s / 攻击 2.4s / 分裂 3.0s；
    ///   射程 30m；通用：冷却 -10%/层、射程 +3m/层、全伤害 +10%/层、击碎多掉 1 块垃圾/层（各最多 3 层）。
    ///   不设每趟次数上限（同上，上限只由船体载重决定）。
    /// </summary>
    public static class PrototypeGrowthModelCatalog
    {
        // ================= 垃圾累积条 / 讨海等级（2026-12-21 两模型共用触发） =================

        /// <summary>讨海等级 Lv.1 升级所需的垃圾数值（单位）。[PLACEHOLDER]：100 ≈ 2 块（每块 40~60 单位）。</summary>
        public const long GarbageLevelBase = 100L;

        /// <summary>每升一级门槛的倍率：需要 = floor(100 × 1.5^(L-1))。</summary>
        public const double GarbageLevelGrowth = 1.5d;

        // ================= 模型① 箭箭剑式 =================

        public const int ArrowRowMaxStacks = 3;

        // 选项下标（与 ArrowRowOptions 数组顺序一一对应）
        public const int ArrowShockDamage = 0;
        public const int ArrowShockFreq = 1;
        public const int ArrowShockGrip = 2;
        public const int ArrowStrikeDamage = 3;
        public const int ArrowStrikeGauge = 4;
        public const int ArrowStrikeCrit = 5;
        public const int ArrowSplitHeads = 6;
        public const int ArrowSplitPerHead = 7;
        public const int ArrowSplitDecay = 8;
        public const int ArrowRowOptionCount = 9;

        // 模型① 数值 [PLACEHOLDER]
        public const float ArrowShockDamagePerStack = 0.25f;   // 加法：+25%/层（震伤）
        public const float ArrowShockFreqPerStack = 0.85f;     // 乘法：tick 间隔 ×0.85/层
        public const float ArrowShockGripPerStack = 0.85f;     // 乘法：耐力衰减 ×0.85/层（缠紧）
        public const float ArrowStrikeDamagePerStack = 0.20f;  // 加法：每圈伤害 +20%/层
        public const int ArrowStrikeGaugeStepsPerStack = 1;    // 每次回收涨槽 +1 步/层
        public const float ArrowStrikeCritPerStack = 0.5f;     // 加法：重击倍率 +0.5/层
        public const int ArrowSplitHeadsPerStack = 1;          // 钩头 +1/层
        public const float ArrowSplitPerHeadPerStack = 0.02f;  // 加法：单头伤害 +2%/层
        public const float ArrowSplitDecayPerStack = 0.07f;    // 加法：分叉衰减系数 +0.07/层（基数 0.75）

        /// <summary>
        /// 2026-12-21：模型① 选中「攻击流」那一刻就生效的基础加成 —— **所有伤害 +50%**
        /// （[PLACEHOLDER]；钩住命中 / 每圈伤害 / 重击 / 持续伤害都乘 1.5；不要求已购买攻击型）。
        /// </summary>
        public const float ArrowStrikeBaseDamageBonus = 0.5f;

        /// <summary>2026-12-21：模型① 选中「震动流」那一刻生效的基础加成 —— tick 伤害再 +25%（与「震伤」加法叠加）。</summary>
        public const float ArrowShockBaseTickBonus = 0.25f;

        /// <summary>2026-12-21：模型① 选中「分裂流」那一刻生效的基础加成 —— 额外 +1 个钩头（同时抬高满槽重击的钩头数）。</summary>
        public const int ArrowSplitBaseHeadsBonus = 1;

        public static readonly GrowthModelOption[] ArrowRowOptions =
        {
            new GrowthModelOption
            {
                id = "arrow_shock_damage",
                label = "震伤 +25%",
                type = GrappleType.Shock,
                kind = GrowthModelOptionKind.ArrowRowUpgrade,
                value = ArrowShockDamagePerStack,
                maxStacks = ArrowRowMaxStacks,
            },
            new GrowthModelOption
            {
                id = "arrow_shock_freq",
                label = "震频：tick 间隔 ×0.85",
                type = GrappleType.Shock,
                kind = GrowthModelOptionKind.ArrowRowUpgrade,
                value = ArrowShockFreqPerStack,
                maxStacks = ArrowRowMaxStacks,
            },
            new GrowthModelOption
            {
                id = "arrow_shock_grip",
                label = "缠紧：耐力衰减 ×0.85",
                type = GrappleType.Shock,
                kind = GrowthModelOptionKind.ArrowRowUpgrade,
                value = ArrowShockGripPerStack,
                maxStacks = ArrowRowMaxStacks,
            },
            new GrowthModelOption
            {
                id = "arrow_strike_damage",
                label = "每圈伤害 +20%",
                type = GrappleType.Strike,
                kind = GrowthModelOptionKind.ArrowRowUpgrade,
                value = ArrowStrikeDamagePerStack,
                maxStacks = ArrowRowMaxStacks,
            },
            new GrowthModelOption
            {
                id = "arrow_strike_gauge",
                label = "每次回收涨槽 +1 步",
                type = GrappleType.Strike,
                kind = GrowthModelOptionKind.ArrowRowUpgrade,
                value = ArrowStrikeGaugeStepsPerStack,
                maxStacks = ArrowRowMaxStacks,
            },
            new GrowthModelOption
            {
                id = "arrow_strike_crit",
                label = "重击倍率 +0.5",
                type = GrappleType.Strike,
                kind = GrowthModelOptionKind.ArrowRowUpgrade,
                value = ArrowStrikeCritPerStack,
                maxStacks = ArrowRowMaxStacks,
            },
            new GrowthModelOption
            {
                id = "arrow_split_heads",
                label = "钩头 +1",
                type = GrappleType.Split,
                kind = GrowthModelOptionKind.ArrowRowUpgrade,
                value = ArrowSplitHeadsPerStack,
                maxStacks = ArrowRowMaxStacks,
            },
            new GrowthModelOption
            {
                id = "arrow_split_perhead",
                label = "单头伤害 +2%",
                type = GrappleType.Split,
                kind = GrowthModelOptionKind.ArrowRowUpgrade,
                value = ArrowSplitPerHeadPerStack,
                maxStacks = ArrowRowMaxStacks,
            },
            new GrowthModelOption
            {
                id = "arrow_split_decay",
                label = "分叉衰减变缓：系数 +0.07",
                type = GrappleType.Split,
                kind = GrowthModelOptionKind.ArrowRowUpgrade,
                value = ArrowSplitDecayPerStack,
                maxStacks = ArrowRowMaxStacks,
            },
        };

        // ================= 模型② 吸血鬼幸存者式 =================

        public const int VampireCommonMaxStacks = 3;
        public const int VampireMaxWeaponLevel = 8;

        /// <summary>武器选项叠层上限 = 升到满级所需的级数（Lv.1 → Lv.8 共 7 层）。</summary>
        public const int VampireWeaponStacks = VampireMaxWeaponLevel - 1;

        // 选项下标
        public const int VampWeaponShock = 0;
        public const int VampWeaponStrike = 1;
        public const int VampWeaponSplit = 2;
        public const int VampCooldownDown = 3;
        public const int VampRangeUp = 4;
        public const int VampGlobalDamage = 5;
        public const int VampLootUp = 6;
        public const int VampireOptionCount = 7;

        // 模型② 数值 [PLACEHOLDER]
        public const float VampireShockCooldown = 1.8f;
        public const float VampireStrikeCooldown = 2.4f;
        public const float VampireSplitCooldown = 3.0f;
        public const float VampireRange = 30f;
        public const float VampireCooldownReducePerStack = 0.10f;   // 冷却 -10%/层（加法，最高 3 层 → ×0.7）
        public const float VampireRangePerStack = 3f;               // 射程 +3m/层
        public const float VampireGlobalDamagePerStack = 0.10f;     // 全伤害 +10%/层（加法）
        public const int VampireLootPerStack = 1;                   // 击碎多掉 1 块垃圾/层
        public const float VampireWeaponDamagePerLevel = 0.15f;     // 每级该武器伤害 +15%（加法）

        // ---- 自动回收节拍 ----
        // 提示词原定「每 0.2s 滚一格」，但现有耐力数值是「每步 +5、每秒 −35」：
        // 0.2s/格 = +25/s < 35/s，攻击槽净 −10/s，永远攒不满、重击打不出来。
        // 要让重击能出现（约 2.7s 打一记），需要 < 0.14s/格；这里默认取 0.08s/格 [PLACEHOLDER]，
        // 运行时在 PrototypeGrowthModelRunner 的 Inspector 里可改回 0.2。
        public const float VampireAutoReelStepSeconds = 0.08f;

        // ---- 自动武器的攻击系数 [PLACEHOLDER]（让三类武器手感上能区分） ----
        public const float VampireShockImpactFactor = 0.6f;   // 震动：命中偏低，靠持续 tick
        public const float VampireStrikeImpactFactor = 1.8f;  // 攻击：单发重
        public const float VampireSplitHeadFactor = 0.5f;     // 分裂：每个钩头
        public const float VampireShockTickBase = 50f;        // 震动 tick 基础伤害
        public const float VampireShockTickInterval = 0.5f;   // 震动 tick 间隔（秒）

        public static readonly GrowthModelOption[] VampireOptions =
        {
            new GrowthModelOption
            {
                id = "vamp_weapon_shock",
                label = "震动型 升 1 级",
                type = GrappleType.Shock,
                kind = GrowthModelOptionKind.VampireWeapon,
                value = 1f,
                maxStacks = VampireWeaponStacks,
            },
            new GrowthModelOption
            {
                id = "vamp_weapon_strike",
                label = "攻击型 升 1 级",
                type = GrappleType.Strike,
                kind = GrowthModelOptionKind.VampireWeapon,
                value = 1f,
                maxStacks = VampireWeaponStacks,
            },
            new GrowthModelOption
            {
                id = "vamp_weapon_split",
                label = "分裂型 升 1 级",
                type = GrappleType.Split,
                kind = GrowthModelOptionKind.VampireWeapon,
                value = 1f,
                maxStacks = VampireWeaponStacks,
            },
            new GrowthModelOption
            {
                id = "vamp_cd_down",
                label = "冷却 -10%",
                type = GrappleType.None,
                kind = GrowthModelOptionKind.VampireCommon,
                value = VampireCooldownReducePerStack,
                maxStacks = VampireCommonMaxStacks,
            },
            new GrowthModelOption
            {
                id = "vamp_range_up",
                label = "射程 +3m",
                type = GrappleType.None,
                kind = GrowthModelOptionKind.VampireCommon,
                value = VampireRangePerStack,
                maxStacks = VampireCommonMaxStacks,
            },
            new GrowthModelOption
            {
                id = "vamp_global_damage",
                label = "全伤害 +10%",
                type = GrappleType.None,
                kind = GrowthModelOptionKind.VampireCommon,
                value = VampireGlobalDamagePerStack,
                maxStacks = VampireCommonMaxStacks,
            },
            new GrowthModelOption
            {
                id = "vamp_loot_up",
                label = "击碎多掉 1 块垃圾",
                type = GrappleType.None,
                kind = GrowthModelOptionKind.VampireCommon,
                value = VampireLootPerStack,
                maxStacks = VampireCommonMaxStacks,
            },
        };

        // ================= 出海通用强化（2026-12-22，两模型共用；不绑定流派） =================
        //
        // 讨海等级提升后的三选一不再只出钩爪流派/武器：以下 12 条通用项两模型都可能出
        // （模型①：本流派专属强化 + 通用项；模型②：武器/通用 + 通用项）。
        // 其中 6 条是恢复旧出海成长（A/B）的属性：钩住时间 / 每圈伤害 / 圆网半径 / 收网速度 / 航速 / 转向；
        // 另外 6 条是新补的船体/渔网/钩爪通用项。
        // 数值全部 [PLACEHOLDER]，加法合成（1 + 每层值 × 层数），每项最多 3 层，回岛清零。
        // ⚠️ 航速 / 转向统一采用旧出海成长口径（+15% / +20% 每层）。
        // ⚠️ 模型① 锁定流派时，与流派专属撞属性的两条会被剔除（见 Flow.IsCommonExcludedForLockedStream）：
        //    攻击流剔除 hook_rev_damage_up（专属「每圈伤害 +20%」）；震动流剔除 hook_hold_up（专属「缠紧」）。

        public const int CommonMaxStacks = 3;

        // 选项下标（与 CommonOptions 数组顺序一一对应）
        public const int CommonBoatSpeed = 0;
        public const int CommonBoatTurn = 1;
        public const int CommonPickupAmount = 2;
        public const int CommonPickupRange = 3;
        public const int CommonNetRadius = 4;
        public const int CommonNetRetract = 5;
        public const int CommonNetThrow = 6;
        public const int CommonHookHold = 7;
        public const int CommonHookRevDamage = 8;
        public const int CommonHookDamage = 9;
        public const int CommonHookRetract = 10;
        public const int CommonHookThrow = 11;
        public const int CommonOptionCount = 12;

        /// <summary>船体 · 航速：每层 +15%（旧出海成长口径）。</summary>
        public const float BoatSpeedPerStack = 0.15f;

        /// <summary>船体 · 转向：每层 +20%（旧出海成长口径）。</summary>
        public const float BoatTurnPerStack = 0.20f;

        /// <summary>船体 · 拾取垃圾量：每层 +5%（每块折算的垃圾数值提高）。</summary>
        public const float GarbagePickupPerStack = 0.05f;

        /// <summary>船体 · 拾取范围：每层 +0.5 米（船压过去自动收走垃圾的半径）。</summary>
        public const float PickupRangePerStack = 0.5f;

        /// <summary>渔网 · 圆网半径：每层 +1 米（旧出海成长口径）。</summary>
        public const float NetRadiusPerStack = 1f;

        /// <summary>渔网 · 收网速度：每层 +50%（旧出海成长口径）。</summary>
        public const float NetRetractSpeedPerStack = 0.5f;

        /// <summary>渔网 · 抛网力度：每层 +10%（缩放 throwSpeed，瞄准预览同步）。</summary>
        public const float NetThrowSpeedPerStack = 0.10f;

        /// <summary>钩爪 · 钩住时间：每层 +20%（旧出海成长口径；耐力衰减 ÷(1+加成)）。</summary>
        public const float HookHoldTimePerStack = 0.20f;

        /// <summary>钩爪 · 每圈伤害：每层 +15%（旧出海成长口径）。</summary>
        public const float HookRevDamagePerStack = 0.15f;

        /// <summary>钩爪 · 钩爪伤害：每层 +10%（钩住命中与重击基础同步提高）。</summary>
        public const float HookDamagePerStack = 0.10f;

        /// <summary>钩爪 · 回收速度：每层 +15%（收绳 / 附加钩爪回收的飞行速度）。</summary>
        public const float HookRetractSpeedPerStack = 0.15f;

        /// <summary>钩爪 · 抛钩力度：每层 +10%（缩放 hookSpeed，弹道预览同步）。</summary>
        public const float HookThrowSpeedPerStack = 0.10f;

        public static readonly GrowthModelOption[] CommonOptions =
        {
            new GrowthModelOption
            {
                id = "boat_speed_up",
                label = "小船移动速度 +15%",
                tag = "船体",
                type = GrappleType.None,
                kind = GrowthModelOptionKind.CommonUpgrade,
                value = BoatSpeedPerStack,
                maxStacks = CommonMaxStacks,
            },
            new GrowthModelOption
            {
                id = "boat_turn_up",
                label = "小船转向速度 +20%",
                tag = "船体",
                type = GrappleType.None,
                kind = GrowthModelOptionKind.CommonUpgrade,
                value = BoatTurnPerStack,
                maxStacks = CommonMaxStacks,
            },
            new GrowthModelOption
            {
                id = "garbage_pickup_up",
                label = "拾取垃圾量 +5%",
                tag = "船体",
                type = GrappleType.None,
                kind = GrowthModelOptionKind.CommonUpgrade,
                value = GarbagePickupPerStack,
                maxStacks = CommonMaxStacks,
            },
            new GrowthModelOption
            {
                id = "garbage_pickup_range_up",
                label = "拾取范围 +0.5m",
                tag = "船体",
                type = GrappleType.None,
                kind = GrowthModelOptionKind.CommonUpgrade,
                value = PickupRangePerStack,
                maxStacks = CommonMaxStacks,
            },
            new GrowthModelOption
            {
                id = "net_radius_up",
                label = "圆网半径 +1m",
                tag = "渔网",
                type = GrappleType.None,
                kind = GrowthModelOptionKind.CommonUpgrade,
                value = NetRadiusPerStack,
                maxStacks = CommonMaxStacks,
            },
            new GrowthModelOption
            {
                id = "net_retract_speed_up",
                label = "收网速度 +50%",
                tag = "渔网",
                type = GrappleType.None,
                kind = GrowthModelOptionKind.CommonUpgrade,
                value = NetRetractSpeedPerStack,
                maxStacks = CommonMaxStacks,
            },
            new GrowthModelOption
            {
                id = "net_throw_speed_up",
                label = "抛网力度 +10%",
                tag = "渔网",
                type = GrappleType.None,
                kind = GrowthModelOptionKind.CommonUpgrade,
                value = NetThrowSpeedPerStack,
                maxStacks = CommonMaxStacks,
            },
            new GrowthModelOption
            {
                id = "hook_hold_up",
                label = "钩住时间 +20%",
                tag = "钩爪",
                type = GrappleType.None,
                kind = GrowthModelOptionKind.CommonUpgrade,
                value = HookHoldTimePerStack,
                maxStacks = CommonMaxStacks,
            },
            new GrowthModelOption
            {
                id = "hook_rev_damage_up",
                label = "每圈伤害 +15%",
                tag = "钩爪",
                type = GrappleType.None,
                kind = GrowthModelOptionKind.CommonUpgrade,
                value = HookRevDamagePerStack,
                maxStacks = CommonMaxStacks,
            },
            new GrowthModelOption
            {
                id = "hook_damage_up",
                label = "钩爪伤害 +10%",
                tag = "钩爪",
                type = GrappleType.None,
                kind = GrowthModelOptionKind.CommonUpgrade,
                value = HookDamagePerStack,
                maxStacks = CommonMaxStacks,
            },
            new GrowthModelOption
            {
                id = "hook_retract_speed_up",
                label = "回收速度 +15%",
                tag = "钩爪",
                type = GrappleType.None,
                kind = GrowthModelOptionKind.CommonUpgrade,
                value = HookRetractSpeedPerStack,
                maxStacks = CommonMaxStacks,
            },
            new GrowthModelOption
            {
                id = "hook_throw_speed_up",
                label = "抛钩力度 +10%",
                tag = "钩爪",
                type = GrappleType.None,
                kind = GrowthModelOptionKind.CommonUpgrade,
                value = HookThrowSpeedPerStack,
                maxStacks = CommonMaxStacks,
            },
        };

        // ================= 查询 =================

        /// <summary>通用项下标；找不到返回 -1。</summary>
        public static int CommonIndexOf(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return -1;
            }

            for (int i = 0; i < CommonOptions.Length; i++)
            {
                if (CommonOptions[i].id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>流派显示名（模型①三选一的按钮文案）。</summary>
        public static string StreamLabel(GrappleType type)
        {
            switch (type)
            {
                case GrappleType.Shock: return "震动流";
                case GrappleType.Strike: return "攻击流";
                case GrappleType.Split: return "分裂流";
                default: return "未定流派";
            }
        }

        /// <summary>武器显示名（模型②）。</summary>
        public static string WeaponLabel(GrappleType type)
        {
            switch (type)
            {
                case GrappleType.Shock: return "震动型";
                case GrappleType.Strike: return "攻击型";
                case GrappleType.Split: return "分裂型";
                default: return "未知武器";
            }
        }

        /// <summary>模型②某一类武器的冷却基准（秒）。</summary>
        public static float VampireWeaponCooldown(GrappleType type)
        {
            switch (type)
            {
                case GrappleType.Shock: return VampireShockCooldown;
                case GrappleType.Strike: return VampireStrikeCooldown;
                case GrappleType.Split: return VampireSplitCooldown;
                default: return VampireStrikeCooldown;
            }
        }

        /// <summary>模型②某个类型在选项表里的下标（武器选项）；不是武器返回 -1。</summary>
        public static int VampireWeaponOptionIndex(GrappleType type)
        {
            switch (type)
            {
                case GrappleType.Shock: return VampWeaponShock;
                case GrappleType.Strike: return VampWeaponStrike;
                case GrappleType.Split: return VampWeaponSplit;
                default: return -1;
            }
        }

        /// <summary>模型②某类武器单发命中伤害系数（区分三把武器的定位）。</summary>
        public static float VampireWeaponImpactFactor(GrappleType type)
        {
            switch (type)
            {
                case GrappleType.Shock: return VampireShockImpactFactor;
                case GrappleType.Strike: return VampireStrikeImpactFactor;
                case GrappleType.Split: return VampireSplitHeadFactor;
                default: return 1f;
            }
        }

        /// <summary>模型①某流派下的 3 条专属强化（返回新列表，调用方可随意排序）。</summary>
        public static List<GrowthModelOption> GetArrowRowOptions(GrappleType stream)
        {
            List<GrowthModelOption> list = new List<GrowthModelOption>(ArrowRowMaxStacks);

            for (int i = 0; i < ArrowRowOptions.Length; i++)
            {
                if (ArrowRowOptions[i].type == stream)
                {
                    list.Add(ArrowRowOptions[i]);
                }
            }

            return list;
        }

        /// <summary>模型①选项的内部下标；找不到返回 -1。</summary>
        public static int ArrowRowIndexOf(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return -1;
            }

            for (int i = 0; i < ArrowRowOptions.Length; i++)
            {
                if (ArrowRowOptions[i].id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>模型②选项的内部下标；找不到返回 -1。</summary>
        public static int VampireIndexOf(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return -1;
            }

            for (int i = 0; i < VampireOptions.Length; i++)
            {
                if (VampireOptions[i].id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// 三选一按钮文案。
        ///   · 模型①： [震动流] 震伤 +25%
        ///   · 模型②武器：[武器] 震动型 升到 Lv.2（currentStacks = 已叠层数，0 表示当前 Lv.1）
        ///   · 模型②通用：[通用] 冷却 -10%
        /// </summary>
        public static string FormatOptionLabel(GrowthModelOption option, int currentStacks)
        {
            if (option == null)
            {
                return string.Empty;
            }

            switch (option.kind)
            {
                case GrowthModelOptionKind.ArrowRowUpgrade:
                    return $"【{StreamLabel(option.type)}】{option.label}";

                case GrowthModelOptionKind.VampireWeapon:
                    return $"【武器】{WeaponLabel(option.type)} 升到 Lv.{currentStacks + 2}";

                case GrowthModelOptionKind.VampireCommon:
                    return $"【通用】{option.label}";

                case GrowthModelOptionKind.CommonUpgrade:
                    return string.IsNullOrEmpty(option.tag)
                        ? $"【通用】{option.label}"
                        : $"【{option.tag}】{option.label}";

                default:
                    return option.label;
            }
        }
    }
}
