using System.Collections.Generic;
using UnityEngine;
using Yujian.Player;

namespace Yujian.Prototype
{
    /// <summary>钩爪类型。数值会进存档，只追加不改已有值。</summary>
    public enum GrappleType
    {
        /// <summary>震动型：拉锯时持续掉血，适合长时间拉扯。</summary>
        Shock = 0,

        /// <summary>攻击型：每圈伤害更高，适合快进快出。</summary>
        Strike = 1,

        /// <summary>分裂型：自身分裂出多个钩头，适合站桩输出。</summary>
        Split = 2,

        /// <summary>空槽。槽位由金币购买、无上限，买来先是空的。</summary>
        None = 3,
    }

    /// <summary>可在工作间购买的通用强化项（2026-12-07）。</summary>
    public enum GrappleEnhancement
    {
        /// <summary>钩爪基础伤害。</summary>
        BaseDamage = 0,

        /// <summary>钩爪抛出力度。</summary>
        ThrowPower = 1,

        /// <summary>钩爪暴击率。</summary>
        CritChance = 2,

        /// <summary>增加获取垃圾量。</summary>
        LootGain = 3,
    }

    /// <summary>强化抽选里的一个候选项（2026-12-07）。</summary>
    public enum GrappleUpgradeOption
    {
        ShockLevel = 0,
        StrikeLevel = 1,
        SplitLevel = 2,
        BaseDamage = 3,
        ThrowPower = 4,
        CritChance = 5,
        LootGain = 6,
        HookCount = 7,
    }

    /// <summary>
    /// 钩爪养成（2026-12-06）。
    ///
    /// 三种类型**各自独立升级**，装备到槽位上。等级、花费、效果换算全部集中在这里，
    /// 战斗组件只查询结果 —— 避免「升级面板一套数、实战另一套数」的分叉。
    ///
    /// 花费公式（与设计文档一致）：
    ///   Cost(L) = round( Base × (1 + 0.12 × (L - 1))² × EventBonus )
    ///
    ///   Base：震动 500 / 攻击 560 / 分裂 720
    ///   EventBonus：震动、攻击在 10 的倍数加价 ×1.8；分裂在 3 的倍数加价 ×1.5
    ///
    /// 这些 Base 是按「一局约 1500 垃圾单位」标定的 [PLACEHOLDER]，
    /// 经济系统调整后需要整体重算，改动只在本文件的 GetUpgradeCost 一处。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeGrappleLoadout : MonoBehaviour
    {
        public const int MaxLevel = 30;

        [Header("等级")]
        [Tooltip("三种类型的当前等级，下标对应 GrappleType。0 表示还没买过")]
        [SerializeField] private int[] levels = new int[3];

        // 2026-12-21：模型① 流派选择的「本趟临时解锁」（不写存档、回岛清空）。
        // 未在 working shop 买过的流派被选作本趟流派时，按 Lv.1 临时可用（GetLevel/IsOwned 生效）。
        [System.NonSerialized] private bool[] runGranted = new bool[3];

        [Header("槽位（无上限）")]
        [Tooltip("每个槽里装备的类型。列表长度就是槽位数量，None = 空槽")]
        [SerializeField] private List<GrappleType> equipped = new List<GrappleType> { GrappleType.None };

        [Tooltip("第一个额外槽位的价格。第 n 个（从 0 数）槽 = 基础价 × 1.5^n")]
        [SerializeField, Min(1)] private int slotBasePrice = 10;

        [Tooltip("槽位价格每多一个乘多少。1.5 = 10 / 15 / 22 / 34 …")]
        [SerializeField, Min(1.01f)] private float slotPriceGrowth = 1.5f;

        [Header("通用强化（工作间）")]
        [Tooltip("四项强化的当前等级，下标对应 GrappleEnhancement")]
        [SerializeField] private int[] enhancementLevels = new int[4];

        [Tooltip("基础伤害：每级 +8%")]
        [SerializeField, Min(0f)] private float damagePerLevel = 0.08f;

        [Tooltip("抛出力度：每级 +4%")]
        [SerializeField, Min(0f)] private float throwPerLevel = 0.04f;

        [Tooltip("暴击率：每级 +3%")]
        [SerializeField, Min(0f)] private float critPerLevel = 0.03f;

        [Tooltip("暴击率上限。堆满也不该必爆")]
        [SerializeField, Range(0f, 1f)] private float critCap = 0.6f;

        [Tooltip("垃圾量：每几级 +1 块")]
        [SerializeField, Min(1)] private int lootLevelsPerPiece = 2;

        [Header("强化选择（花金币抽 3 选 1）")]
        [Tooltip("每次抽选的起步价格。需求：10 金币")]
        [SerializeField, Min(1)] private int rollBaseCost = 10;

        [Tooltip("每抽一次，下一次的价格乘多少。1 = 永远 10 金币")]
        [SerializeField, Min(1f)] private float rollCostGrowth = 1.15f;

        [Tooltip("一次给几个选项")]
        [SerializeField, Range(1, 4)] private int rollOptionCount = 3;

        [Header("依赖（留空自动找）")]
        [SerializeField] private PlayerCurrency currency;
        [SerializeField] private PlayerGarbage garbage;

        /// <summary>
        /// 注入依赖。运行时由 Awake 自动查找；测试与「后期才创建货币」的场景走这里。
        /// 只覆盖非空参数，传 null 不会把已有引用清掉。
        /// </summary>
        public void Initialize(PlayerCurrency currencyRef, PlayerGarbage garbageRef)
        {
            EnsureArraySizes();

            if (currencyRef != null)
            {
                currency = currencyRef;
            }

            if (garbageRef != null)
            {
                garbage = garbageRef;
            }
        }

        private void Awake()
        {
            EnsureArraySizes();

            if (currency == null)
            {
                currency = FindFirstObjectByType<PlayerCurrency>(FindObjectsInactive.Include);
            }

            if (garbage == null)
            {
                garbage = FindFirstObjectByType<PlayerGarbage>(FindObjectsInactive.Include);
            }
        }

        // ---------------- 查询 ----------------

        /// <summary>槽位数量 = 列表长度。无上限。</summary>
        public int SlotCount => equipped != null ? equipped.Count : 1;

        public int GetLevel(GrappleType type)
        {
            int index = (int)type;

            if (index < 0 || index >= levels.Length)
            {
                return 0;
            }

            int level = levels[index];

            if (level <= 0 && runGranted != null && index < runGranted.Length && runGranted[index])
            {
                return 1;   // 本趟临时解锁按 Lv.1 生效
            }

            return level;
        }

        /// <summary>某类型是否只是「本趟临时解锁」（未购买；回岛清空）。</summary>
        public bool IsRunTemporary(GrappleType type)
        {
            int index = (int)type;
            return runGranted != null && index >= 0 && index < runGranted.Length && runGranted[index];
        }

        /// <summary>
        /// 本趟临时解锁一个类型（模型① 选流派：没买过也能选，按 Lv.1 生效）。
        /// 只影响本次出海的 GetLevel / IsOwned / 装备；回岛由 ClearRunTemporary 清掉，不写存档。
        /// </summary>
        public void GrantRunTemporary(GrappleType type)
        {
            int index = (int)type;

            if (index < 0 || index > 2)
            {
                return;
            }

            if (runGranted == null || runGranted.Length != 3)
            {
                runGranted = new bool[3];
            }

            runGranted[index] = true;
        }

        /// <summary>
        /// 清掉全部本趟临时解锁（回岛 / 新一趟开始）。
        /// 同时把槽里「只是本趟临时解锁、没有真正拥有」的类型清成空槽，
        /// 否则 IsEquipped 仍为 true，下一趟没选这个流派也会吃到它的效果。
        /// </summary>
        public void ClearRunTemporary()
        {
            if (runGranted == null || runGranted.Length != 3)
            {
                runGranted = new bool[3];
            }
            else
            {
                for (int i = 0; i < runGranted.Length; i++)
                {
                    runGranted[i] = false;
                }
            }

            if (equipped != null)
            {
                for (int i = 0; i < equipped.Count; i++)
                {
                    if (equipped[i] != GrappleType.None && !IsOwned(equipped[i]))
                    {
                        equipped[i] = GrappleType.None;
                    }
                }
            }
        }

        public bool IsOwned(GrappleType type)
        {
            if (type == GrappleType.None)
            {
                return false;
            }

            return GetLevel(type) > 0;
        }

        public bool IsMaxed(GrappleType type) => levels[(int)type] >= MaxLevel;

        /// <summary>某个类型是否装备在任意一个已解锁的槽位上。</summary>
        public bool IsEquipped(GrappleType type)
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (equipped[i] == type)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>买下一个类型（0 级 → 1 级）的价格。</summary>
        public int GetUnlockCost(GrappleType type) => GetUpgradeCost(type, 1);

        /// <summary>升到下一级的价格。已满级返回 0。</summary>
        public int GetNextUpgradeCost(GrappleType type)
        {
            int level = levels[(int)type];

            if (level >= MaxLevel)
            {
                return 0;
            }

            return GetUpgradeCost(type, level + 1);
        }

        /// <summary>读某个槽位装备的类型。越界返回第一个类型，不抛异常。</summary>
        public GrappleType GetEquipped(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= SlotCount)
            {
                return GrappleType.None;
            }

            return equipped[slotIndex];
        }

        /// <summary>槽位是否为空（没有装任何已拥有的类型）。</summary>
        public bool IsSlotEmpty(int slotIndex)
        {
            return !IsOwned(GetEquipped(slotIndex));
        }


        /// <summary>槽位无上限：只要买得起就能继续加。</summary>
        public bool IsNextSlotUnlockable() => true;

        /// <summary>买下一个槽位所需的金币：第 n 个（从 0 数）= 基础价 × 1.5^n。</summary>
        public int GetUnlockSlotCost()
        {
            int index = Mathf.Max(0, SlotCount);
            return Mathf.Max(1, Mathf.RoundToInt(slotBasePrice * Mathf.Pow(slotPriceGrowth, index)));
        }

        // ---------------- 操作 ----------------

        /// <summary>买下或升级一个类型。扣金币，成功返回 true。</summary>
        public bool TryPurchase(GrappleType type)
        {
            int level = levels[(int)type];

            if (level >= MaxLevel)
            {
                return false;
            }

            int cost = GetUpgradeCost(type, level + 1);

            if (currency == null || !currency.TrySpendMoney(cost))
            {
                return false;
            }

            levels[(int)type] = level + 1;

            // 2026-12-21：没有换槽 UI —— 每次买/升级哪只钩爪，哪只就自动安装
            // （已在槽里不动；有空槽进空槽；槽满则替换第 1 槽）
            AutoEquip(type);

            return true;
        }

        /// <summary>解锁下一个槽位。扣金币 + 检查等级门槛。</summary>
        public bool TryUnlockNextSlot()
        {
            EnsureArraySizes();

            int cost = GetUnlockSlotCost();

            if (currency == null || !currency.TrySpendMoney(cost))
            {
                return false;
            }

            equipped.Add(GrappleType.None);

            // 2026-12-21：解锁的新槽自动补装「已拥有但还没装上」的钩爪（没有换槽 UI，不让它们空占着）
            FillEmptySlotsWithUnownedOwned();
            return true;
        }

        /// <summary>把某个类型换到指定槽位。</summary>
        public bool TryEquip(int slotIndex, GrappleType type)
        {
            if (slotIndex < 0 || slotIndex >= SlotCount)
            {
                return false;
            }

            if (!IsOwned(type))
            {
                return false;
            }

            if (equipped[slotIndex] == type)
            {
                return true;
            }

            // 同一类型已经装在别的槽：交换两个槽的内容。
            // 不交换的话会出现「两个槽装同一个钩爪」，而效果是按 IsEquipped 判定的——
            // 等于白占一个槽，玩家不会明白为什么槽位变多了却没变化。
            for (int i = 0; i < SlotCount; i++)
            {
                if (i != slotIndex && equipped[i] == type)
                {
                    equipped[i] = equipped[slotIndex];
                    equipped[slotIndex] = type;
                    return true;
                }
            }

            equipped[slotIndex] = type;
            return true;
        }

        // ---------------- 通用强化 ----------------

        public int GetEnhancementLevel(GrappleEnhancement item)
        {
            int index = (int)item;
            return index >= 0 && index < enhancementLevels.Length ? enhancementLevels[index] : 0;
        }

        /// <summary>钩爪伤害倍率（1 = 未强化）。</summary>
        public float GetDamageMultiplier() => 1f + GetEnhancementLevel(GrappleEnhancement.BaseDamage) * damagePerLevel;

        /// <summary>钩爪抛出力度倍率。</summary>
        public float GetThrowSpeedMultiplier() => 1f + GetEnhancementLevel(GrappleEnhancement.ThrowPower) * throwPerLevel;

        /// <summary>暴击率（0~critCap）。</summary>
        public float GetCritChance() => Mathf.Clamp(GetEnhancementLevel(GrappleEnhancement.CritChance) * critPerLevel, 0f, critCap);

        /// <summary>每只怪额外掉几块垃圾。</summary>
        public int GetLootBonus()
        {
            return GetEnhancementLevel(GrappleEnhancement.LootGain) / Mathf.Max(1, lootLevelsPerPiece);
        }

        /// <summary>升下一级强化的价格。</summary>
        public int GetNextEnhancementCost(GrappleEnhancement item)
        {
            return GetEnhancementCost(item, GetEnhancementLevel(item) + 1);
        }

        /// <summary>买一级强化。扣金币，成功返回 true。</summary>
        public bool TryPurchaseEnhancement(GrappleEnhancement item)
        {
            EnsureArraySizes();

            int index = (int)item;

            if (index < 0 || index >= enhancementLevels.Length)
            {
                return false;
            }

            int cost = GetEnhancementCost(item, enhancementLevels[index] + 1);

            if (currency == null || !currency.TrySpendMoney(cost))
            {
                return false;
            }

            enhancementLevels[index]++;
            return true;
        }

        /// <summary>
        /// 强化价格：基础 800 × 1.35^(L-1) × 波动系数。
        ///
        /// 波动是**确定性**的（同一项同等级永远是同一个价），否则每帧刷新 UI 价格都在跳。
        /// 设计上要求「与玩家能获取的金币正相关」——基数按一局约 1500 垃圾单位标定，
        /// 经济系统定稿后只改 baseCost 与 growth 两处。
        /// </summary>
        public static int GetEnhancementCost(GrappleEnhancement item, int targetLevel)
        {
            const float baseCost = 800f;
            const float growth = 1.35f;

            int level = Mathf.Max(1, targetLevel);
            float cost = baseCost * Mathf.Pow(growth, level - 1);

            // 确定性抖动：0.85 ~ 1.15
            int hash = ((int)item + 7) * 73856093 ^ level * 19349663;
            float jitter = 0.85f + Mathf.Abs(hash % 31) / 30f * 0.3f;

            return Mathf.Max(10, Mathf.RoundToInt(cost * jitter));
        }

        // ---------------- 强化选择（抽 3 选 1） ----------------

        private int rollsPurchased;

        /// <summary>本次抽选的价格。带确定性抖动，同一次数永远是同一个价。</summary>
        public int GetRollCost()
        {
            float cost = rollBaseCost * Mathf.Pow(rollCostGrowth, rollsPurchased);

            int hash = rollsPurchased * 2654435;
            float jitter = 0.9f + Mathf.Abs(hash % 21) / 20f * 0.2f;

            return Mathf.Max(1, Mathf.RoundToInt(cost * jitter));
        }

        /// <summary>已经抽过几次。</summary>
        public int RollsPurchased => rollsPurchased;

        /// <summary>当前还能抽到的选项（已满级的类型会被剔除）。</summary>
        public List<GrappleUpgradeOption> BuildOptionPool()
        {
            List<GrappleUpgradeOption> pool = new List<GrappleUpgradeOption>();

            if (!IsMaxed(GrappleType.Shock)) pool.Add(GrappleUpgradeOption.ShockLevel);
            if (!IsMaxed(GrappleType.Strike)) pool.Add(GrappleUpgradeOption.StrikeLevel);
            if (!IsMaxed(GrappleType.Split)) pool.Add(GrappleUpgradeOption.SplitLevel);

            pool.Add(GrappleUpgradeOption.BaseDamage);
            pool.Add(GrappleUpgradeOption.ThrowPower);

            if (GetEnhancementLevel(GrappleEnhancement.CritChance) * critPerLevel < critCap)
            {
                pool.Add(GrappleUpgradeOption.CritChance);
            }

            pool.Add(GrappleUpgradeOption.LootGain);
            pool.Add(GrappleUpgradeOption.HookCount);

            return pool;
        }

        /// <summary>
        /// 花金币抽一组不重复的强化选项。买不起或池子空了返回 false。
        /// 结果不落盘——玩家必须在本次选项里选一个，不选就作废（避免「攒着不选」）。
        /// </summary>
        public bool TryRoll(List<GrappleUpgradeOption> results)
        {
            if (results == null)
            {
                return false;
            }

            results.Clear();

            List<GrappleUpgradeOption> pool = BuildOptionPool();

            if (pool.Count == 0)
            {
                return false;
            }

            int cost = GetRollCost();

            if (currency == null || !currency.TrySpendMoney(cost))
            {
                return false;
            }

            rollsPurchased++;

            int count = Mathf.Min(rollOptionCount, pool.Count);

            for (int i = 0; i < count; i++)
            {
                int index = UnityEngine.Random.Range(0, pool.Count);
                results.Add(pool[index]);
                pool.RemoveAt(index);
            }

            return true;
        }

        /// <summary>把抽到的选项生效。</summary>
        public bool ApplyUpgradeOption(GrappleUpgradeOption option)
        {
            EnsureArraySizes();

            switch (option)
            {
                case GrappleUpgradeOption.ShockLevel:
                    return GrantTypeLevel(GrappleType.Shock);

                case GrappleUpgradeOption.StrikeLevel:
                    return GrantTypeLevel(GrappleType.Strike);

                case GrappleUpgradeOption.SplitLevel:
                    return GrantTypeLevel(GrappleType.Split);

                case GrappleUpgradeOption.BaseDamage:
                    enhancementLevels[(int)GrappleEnhancement.BaseDamage]++;
                    return true;

                case GrappleUpgradeOption.ThrowPower:
                    enhancementLevels[(int)GrappleEnhancement.ThrowPower]++;
                    return true;

                case GrappleUpgradeOption.CritChance:
                    enhancementLevels[(int)GrappleEnhancement.CritChance]++;
                    return true;

                case GrappleUpgradeOption.LootGain:
                    enhancementLevels[(int)GrappleEnhancement.LootGain]++;
                    return true;

                case GrappleUpgradeOption.HookCount:
                    equipped.Add(GrappleType.None);
                    return true;
            }

            return false;
        }

        /// <summary>免费加一级类型（抽选已经付过钱了）。</summary>
        private bool GrantTypeLevel(GrappleType type)
        {
            int index = (int)type;

            if (levels[index] >= MaxLevel)
            {
                return false;
            }

            bool wasUnowned = levels[index] == 0;
            levels[index]++;

            if (wasUnowned)
            {
                AutoEquip(type);
            }

            return true;
        }

        /// <summary>选项的显示名与数值说明。</summary>
        public static string DescribeOption(GrappleUpgradeOption option, int currentLevel)
        {
            return option switch
            {
                GrappleUpgradeOption.ShockLevel => $"震动型 升到 Lv.{currentLevel + 1}",
                GrappleUpgradeOption.StrikeLevel => $"攻击型 升到 Lv.{currentLevel + 1}",
                GrappleUpgradeOption.SplitLevel => $"分裂型 升到 Lv.{currentLevel + 1}",
                GrappleUpgradeOption.BaseDamage => "钩爪基础伤害 +8%",
                GrappleUpgradeOption.ThrowPower => "渔网点抛出力度 +4%",
                GrappleUpgradeOption.CritChance => "钩爪暴击率 +3%",
                GrappleUpgradeOption.LootGain => "增加获取垃圾量",
                _ => "钩爪数量 +1",
            };
        }

        // ---------------- 效果换算 ----------------
        // 全部按「装备了才生效」查询，没装备返回中性值，调用方不用判空。

        /// <summary>震动型：每次持续伤害的数值。</summary>
        public float GetShockTickDamage()
        {
            if (!IsEquipped(GrappleType.Shock))
            {
                return 0f;
            }

            return ShockTickDamageAt(GetLevel(GrappleType.Shock));
        }

        /// <summary>震动型：持续伤害的间隔（秒）。每 10 级 ×0.85。</summary>
        public float GetShockTickInterval()
        {
            return ShockTickIntervalAt(GetLevel(GrappleType.Shock));
        }

        /// <summary>指定等级的震动 tick 伤害：50 × 1.05^(L-1)（流派选择描述用，不要求已装备）。</summary>
        public static float ShockTickDamageAt(int level)
        {
            int lv = Mathf.Max(1, level);
            return 50f * Mathf.Pow(1.05f, lv - 1);
        }

        /// <summary>指定等级的震动 tick 间隔：0.5 × 0.85^(每 10 级)（流派选择描述用）。</summary>
        public static float ShockTickIntervalAt(int level)
        {
            int lv = Mathf.Max(1, level);
            int tens = Mathf.Max(0, (lv - 1) / 10);
            return 0.5f * Mathf.Pow(0.85f, tens);
        }

        /// <summary>攻击型：每圈伤害的倍率（1 = 不变）。</summary>
        public float GetStrikeDamageMultiplier()
        {
            if (!IsEquipped(GrappleType.Strike))
            {
                return 1f;
            }

            return Mathf.Pow(1.05f, GetLevel(GrappleType.Strike) - 1);
        }

        /// <summary>攻击型：每 10 级额外增加的攻击槽获取量（个 step）。</summary>
        public int GetStrikeGaugeBonusSteps()
        {
            if (!IsEquipped(GrappleType.Strike))
            {
                return 0;
            }

            return GetLevel(GrappleType.Strike) / 10;
        }

        /// <summary>分裂型：每个钩头的基础百分比伤害。</summary>
        public float GetSplitBasePercent()
        {
            if (!IsEquipped(GrappleType.Split))
            {
                return 0f;
            }

            return SplitBasePercentAt(GetLevel(GrappleType.Split));
        }

        /// <summary>分裂型：钩头数量（含主钩头）。</summary>
        public int GetSplitHeadCount()
        {
            if (!IsEquipped(GrappleType.Split))
            {
                return 0;
            }

            return SplitHeadCountAt(GetLevel(GrappleType.Split));
        }

        /// <summary>指定等级的单头基础百分比：5% + 每级 1%（流派选择描述用）。</summary>
        public static float SplitBasePercentAt(int level)
        {
            int lv = Mathf.Max(1, level);
            return 0.05f + 0.01f * (lv - 1);
        }

        /// <summary>指定等级的钩头数量（含主钩头）：2 + 每 3 级 1 个（流派选择描述用）。</summary>
        public static int SplitHeadCountAt(int level)
        {
            int lv = Mathf.Max(1, level);
            return 2 + lv / 3;
        }

        /// <summary>
        /// 指定等级的满槽重击总百分比（多钩头 ×0.75 递减；流派选择描述用）。
        /// <paramref name="extraHeads"/> = 流派基础/临时额外钩头（如分裂流选流派 +1）。
        /// </summary>
        public static float SplitTotalPercentAt(int level, int extraHeads = 0)
        {
            int heads = SplitHeadCountAt(level) + Mathf.Max(0, extraHeads);
            float single = SplitBasePercentAt(level);
            float total = 0f;

            for (int i = 0; i < heads; i++)
            {
                total += single * Mathf.Pow(0.75f, i);
            }

            return total;
        }

        /// <summary>
        /// 分裂型：总伤害占比。
        /// 第 N 个钩头的伤害 × 0.75^(N-1) 递减 —— 不递减的话后期会一发秒杀。
        /// </summary>
        public float GetSplitTotalPercent()
        {
            if (!IsEquipped(GrappleType.Split))
            {
                return 0f;
            }

            return SplitTotalPercentAt(GetLevel(GrappleType.Split));
        }

        // ---------------- 花费公式 ----------------

        /// <summary>
        /// 升到 <paramref name="targetLevel"/> 的价格。
        /// 设计文档唯一出处，改数值只改这里。
        /// </summary>
        public static int GetUpgradeCost(GrappleType type, int targetLevel)
        {
            float baseCost = type switch
            {
                GrappleType.Shock => 500f,
                GrappleType.Strike => 560f,
                _ => 720f,
            };

            int level = Mathf.Clamp(targetLevel, 1, MaxLevel);
            float factor = 1f + 0.12f * (level - 1);
            float cost = baseCost * factor * factor;

            // 质变节点加价：让「攒钱冲 10 级 / 冲 3 级」成为明确目标
            if (type == GrappleType.Split)
            {
                if (level % 3 == 0)
                {
                    cost *= 1.5f;
                }
            }
            else if (level % 10 == 0)
            {
                cost *= 1.8f;
            }

            return Mathf.Max(1, Mathf.RoundToInt(cost));
        }

        // ---------------- 内部 ----------------

        /// <summary>
        /// 自动安装一只钩爪（2026-12-21：取消换槽 UI，买到的直接上船）：
        ///   1. 已经装在某个槽里 → 不动；
        ///   2. 有空槽 → 装进第一个空槽；
        ///   3. 槽位已满 → 替换第 1 槽（新买的这只立即生效）。
        /// </summary>
        private void AutoEquip(GrappleType type)
        {
            if (type == GrappleType.None || equipped == null || equipped.Count == 0)
            {
                return;
            }

            for (int i = 0; i < SlotCount; i++)
            {
                if (equipped[i] == type)
                {
                    return;
                }
            }

            for (int i = 0; i < SlotCount; i++)
            {
                if (!IsOwned(equipped[i]))
                {
                    equipped[i] = type;
                    return;
                }
            }

            equipped[0] = type;
        }

        /// <summary>把「已拥有但没装进任何槽」的类型依次补进空槽（解锁新槽时用）。</summary>
        private void FillEmptySlotsWithUnownedOwned()
        {
            if (equipped == null)
            {
                return;
            }

            for (int t = 0; t < 3; t++)
            {
                GrappleType type = (GrappleType)t;

                if (!IsOwned(type) || IsEquipped(type))
                {
                    continue;
                }

                for (int i = 0; i < SlotCount; i++)
                {
                    if (!IsOwned(equipped[i]))
                    {
                        equipped[i] = type;
                        break;
                    }
                }
            }
        }

        /// <summary>按槽位顺序取出要同时发射的钩爪类型。空槽会被跳过。</summary>
        public List<GrappleType> GetEquippedTypes()
        {
            List<GrappleType> result = new List<GrappleType>();

            for (int i = 0; i < SlotCount; i++)
            {
                if (IsOwned(equipped[i]))
                {
                    result.Add(equipped[i]);
                }
            }

            return result;
        }

        private void EnsureArraySizes()
        {
            if (levels == null || levels.Length != 3)
            {
                int[] resized = new int[3];

                if (levels != null)
                {
                    for (int i = 0; i < Mathf.Min(3, levels.Length); i++)
                    {
                        resized[i] = levels[i];
                    }
                }

                levels = resized;
            }

            if (enhancementLevels == null || enhancementLevels.Length != 4)
            {
                int[] resizedEnhancements = new int[4];

                if (enhancementLevels != null)
                {
                    for (int i = 0; i < Mathf.Min(4, enhancementLevels.Length); i++)
                    {
                        resizedEnhancements[i] = enhancementLevels[i];
                    }
                }

                enhancementLevels = resizedEnhancements;
            }

            if (equipped == null)
            {
                equipped = new List<GrappleType>();
            }

            if (equipped.Count == 0)
            {
                equipped.Add(GrappleType.None);
            }
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            EnsureArraySizes();
        }
#endif
    }
}
