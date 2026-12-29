using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Yujian.Prototype
{
    /// <summary>
    /// 出海战斗「局内成长」两套对照模型的流程与状态（2026-12-19 原型）。
    ///
    ///   ① 箭箭剑式（<see cref="PrototypeGrowthModel.Model.ArrowRow"/>）：
    ///      本趟三选一上限 4 次（击碎 1 只聚合体 / 单次网住 ≥6 块触发）。
    ///      第 1 次 = 选流派（只列工作间已拥有的类型；选中即锁定并自动装备到第 1 槽），
    ///      之后每次 = 该流派专属强化 3 选 1（每项最多 3 层）。
    ///   ② 吸血鬼幸存者式（<see cref="PrototypeGrowthModel.Model.Vampire"/>）：
    ///      三类钩爪 = 三把武器，各自独立冷却、自动朝射程内最近的聚合体出手；
    ///      本趟三选一上限 6 次；武器 Lv.1–8（每级该武器伤害 +15%）+ 4 条通用强化。
    ///
    /// 两者都是「单局重开」：每趟开始 / 回岛 / 战斗物体销毁时清空。
    /// 本类与 <see cref="PrototypeGrowthModel"/> 的 ActiveModel 配套；
    /// 场景里没有 PrototypeGrowthModel 组件 → Off，什么都不做。
    /// </summary>
    public static class PrototypeGrowthModelFlow
    {
        private const float AutoReelScrollPerNotch = -120f;   // 等价 Windows 滚轮向下滚一格
        private const int AutoReelMaxStepsPerTick = 32;       // 防止超大 deltaTime 死循环

        // ---------------- 运行时状态 ----------------

        private static readonly int[] arrowStacks = new int[PrototypeGrowthModelCatalog.ArrowRowOptionCount];
        private static readonly int[] vampireStacks = new int[PrototypeGrowthModelCatalog.VampireOptionCount];

        // 2026-12-22：船体通用强化层数（两模型共用，回岛清零）
        private static readonly int[] commonStacks = new int[PrototypeGrowthModelCatalog.CommonOptionCount];
        private static readonly float[] weaponCooldownTimers = new float[3];

        private static bool runActive;
        private static int triggersDone;
        private static bool hasLockedStream;
        private static GrappleType lockedStream;

        // 2026-12-21：垃圾累积条触发（两模型共用，回岛清零）
        private static int taoHaiLevel = 1;        // 讨海等级（本趟经验等级，只决定下一档门槛）
        private static long garbageProgress;        // 当前档已累计的垃圾数值（单位）
        private static int pendingChoices;          // 已攒满、排队待弹的三选一次数

        private static PrototypeGrappleLoadout loadoutRef;
        private static PrototypeBoatMotor motorRef;
        private static PrototypeGrowthModelRunner runner;

        // 模型② 可在 Runner 的 Inspector 里改的调参 [PLACEHOLDER]
        private static float vampireShockCooldown = PrototypeGrowthModelCatalog.VampireShockCooldown;
        private static float vampireStrikeCooldown = PrototypeGrowthModelCatalog.VampireStrikeCooldown;
        private static float vampireSplitCooldown = PrototypeGrowthModelCatalog.VampireSplitCooldown;
        private static float vampireRange = PrototypeGrowthModelCatalog.VampireRange;
        private static float autoReelStepSeconds = PrototypeGrowthModelCatalog.VampireAutoReelStepSeconds;
        private static float autoReelTimer;

        /// <summary>测试用：为 true 时三选一只计数、不弹面板。</summary>
        public static bool SuppressUiForTests { get; set; }

        public static bool RunActive => runActive;
        public static int TriggersDone => triggersDone;
        public static bool HasLockedStream => hasLockedStream;
        public static GrappleType LockedStream => lockedStream;

        /// <summary>讨海等级（本趟经验等级；回岛清零，每趟从 1 起）。</summary>
        public static int TaoHaiLevel => taoHaiLevel;

        /// <summary>当前档已累计的垃圾数值（单位）。</summary>
        public static long GarbageProgress => garbageProgress;

        /// <summary>当前讨海等级升下一级需要的垃圾数值 = floor(100 × 1.5^(L-1))。</summary>
        public static long NextGarbageRequirement => GetGarbageRequirement(taoHaiLevel);

        /// <summary>当前档进度 0~1（HUD 条用）。</summary>
        public static float GarbageProgress01
        {
            get
            {
                long requirement = GetGarbageRequirement(taoHaiLevel);
                return requirement > 0 ? Mathf.Clamp01((float)garbageProgress / requirement) : 0f;
            }
        }

        /// <summary>已攒满、排队待弹的选择次数。</summary>
        public static int PendingChoices => pendingChoices;

        // ---------------- 开场 / 收尾 ----------------

        /// <summary>读场景里的 PrototypeGrowthModel 决定模型；没有该组件 → Off。</summary>
        public static PrototypeGrowthModel.Model ResolveSceneModel()
        {
            PrototypeGrowthModel component = UnityEngine.Object.FindFirstObjectByType<PrototypeGrowthModel>(
                FindObjectsInactive.Include);

            // 2026-12-22：箭箭剑式（ArrowRow）已定为当前采用的局内成长 —— 没有开关物体时默认就是它；
            // 要回退到旧流程，在场景里放一个 currentModel = Off 的 PrototypeGrowthModel
            // （编辑器菜单「屿见/出海成长/回退：关闭局内成长」一键生成）。
            return component != null ? component.CurrentModel : PrototypeGrowthModel.Model.ArrowRow;
        }

        /// <summary>出海开始（由 PrototypeGrowthFlow.OnRunStarted 在模型非 Off 时调用）。</summary>
        public static void BeginRun(PrototypeBoatCombat combat, PrototypeGrowthModel.Model model)
        {
            ClearStatics();

            if (model == PrototypeGrowthModel.Model.Off || combat == null)
            {
                return;
            }

            PrototypeGrowthModel.SetActive(model);
            runActive = true;
            loadoutRef = combat.GetComponent<PrototypeGrappleLoadout>();
            motorRef = combat.GetComponent<PrototypeBoatMotor>();

            if (Application.isPlaying)
            {
                PrototypeGrowthModelRunner existing = combat.GetComponent<PrototypeGrowthModelRunner>();

                if (existing == null)
                {
                    existing = combat.gameObject.AddComponent<PrototypeGrowthModelRunner>();
                }

                runner = existing;
                runner.Initialize(combat, model);
            }
        }

        /// <summary>测试用：不开 Runner、不弹面板，只建局内状态。</summary>
        public static void BeginRunForTests(PrototypeGrowthModel.Model model,
            PrototypeGrappleLoadout loadout = null)
        {
            ClearStatics();

            if (model == PrototypeGrowthModel.Model.Off)
            {
                return;
            }

            PrototypeGrowthModel.SetActive(model);
            runActive = true;
            loadoutRef = loadout;
        }

        /// <summary>回岛（由 PrototypeGrowthFlow.OnRunEnded 在模型非 Off 时调用）：单局重开，清空本趟全部成长。</summary>
        public static void OnRunEnded()
        {
            ResetRuntimeState();
        }

        /// <summary>战斗物体中途被销毁：清状态、销毁 Runner。</summary>
        public static void HandleCombatDestroyed()
        {
            ResetRuntimeState();
        }

        /// <summary>完整复位：清静态状态 + 销毁 Runner。</summary>
        public static void ResetRuntimeState()
        {
            PrototypeGrowthModelRunner stale = runner;
            ClearStatics();

            if (stale != null)
            {
                stale.Shutdown();
            }
        }

        /// <summary>只清静态状态（场景卸载 / 域重载 / 测试收尾用，不碰组件）。</summary>
        public static void ClearStatics()
        {
            PrototypeGrowthModel.SetActive(PrototypeGrowthModel.Model.Off);
            runActive = false;
            triggersDone = 0;
            hasLockedStream = false;
            lockedStream = GrappleType.Shock;
            taoHaiLevel = 1;
            garbageProgress = 0;
            pendingChoices = 0;

            for (int i = 0; i < arrowStacks.Length; i++)
            {
                arrowStacks[i] = 0;
            }

            for (int i = 0; i < vampireStacks.Length; i++)
            {
                vampireStacks[i] = 0;
            }

            for (int i = 0; i < commonStacks.Length; i++)
            {
                commonStacks[i] = 0;
            }

            for (int i = 0; i < weaponCooldownTimers.Length; i++)
            {
                weaponCooldownTimers[i] = 0f;
            }

            autoReelTimer = 0f;

            // 2026-12-21：清掉本趟临时解锁的流派（回岛 / 新一趟 / 场景卸载）
            if (loadoutRef != null)
            {
                loadoutRef.ClearRunTemporary();
            }

            loadoutRef = null;
            motorRef = null;
            runner = null;
            ResetVampireTuning();
        }

        /// <summary>测试收尾：清状态并恢复默认开关。</summary>
        public static void ResetForTests()
        {
            SuppressUiForTests = false;
            ResetRuntimeState();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnSubsystemRegistration()
        {
            ClearStatics();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RegisterSceneUnloadHook()
        {
            SceneManager.sceneUnloaded -= HandleSceneUnloaded;
            SceneManager.sceneUnloaded += HandleSceneUnloaded;
        }

        private static void HandleSceneUnloaded(Scene scene)
        {
            ClearStatics();
        }

        /// <summary>Runner 把 Inspector 里的模型② 调参注入进来（[PLACEHOLDER]）。</summary>
        public static void SetVampireTuning(float shockCooldown, float strikeCooldown, float splitCooldown,
            float range, float autoReelStep)
        {
            vampireShockCooldown = Mathf.Max(0.05f, shockCooldown);
            vampireStrikeCooldown = Mathf.Max(0.05f, strikeCooldown);
            vampireSplitCooldown = Mathf.Max(0.05f, splitCooldown);
            vampireRange = Mathf.Max(1f, range);
            autoReelStepSeconds = Mathf.Max(0.01f, autoReelStep);
        }

        /// <summary>测试用：把模型② 调参恢复成目录默认值。</summary>
        public static void ResetVampireTuningForTests()
        {
            ResetVampireTuning();
        }

        private static void ResetVampireTuning()
        {
            vampireShockCooldown = PrototypeGrowthModelCatalog.VampireShockCooldown;
            vampireStrikeCooldown = PrototypeGrowthModelCatalog.VampireStrikeCooldown;
            vampireSplitCooldown = PrototypeGrowthModelCatalog.VampireSplitCooldown;
            vampireRange = PrototypeGrowthModelCatalog.VampireRange;
            autoReelStepSeconds = PrototypeGrowthModelCatalog.VampireAutoReelStepSeconds;
        }

        // ---------------- 触发：垃圾累积条（讨海等级） ----------------

        /// <summary>讨海等级 L 升级所需垃圾数值：floor(100 × 1.5^(L-1))（向下取整）。</summary>
        public static long GetGarbageRequirement(int level)
        {
            int lv = Mathf.Max(1, level);
            return (long)Math.Floor(PrototypeGrowthModelCatalog.GarbageLevelBase
                                    * Math.Pow(PrototypeGrowthModelCatalog.GarbageLevelGrowth, lv - 1));
        }

        /// <summary>
        /// 拾取垃圾（数值，HUD 上的「垃圾数」单位，每块 40~60）。由 PrototypeBoatLoot.AddCollected 调用。
        ///
        /// 规则（2026-12-21 用户确认）：
        ///   · 累计满 → 讨海等级 +1、获得一次强化选择（队列）；
        ///   · 溢出结转下一级、逐级循环结算（一次拾取可连升多级）；
        ///   · 面板打开时暂停累计；面板打开期间游戏由 Combat/Enemy 的 Update 暂停；
        ///   · 不设每趟次数上限：本趟能升几次只由「船体载重」（PrototypeBoatCapacity）和选项池是否耗尽决定，
        ///     载重满了以后拾取被拒（PrototypeBoatLoot），条自然停住；
        ///   · 回岛（每趟结束）清零：讨海等级回到 1、进度 0。
        /// </summary>
        public static void NotifyGarbageCollected(long units)
        {
            if (!runActive || units <= 0)
            {
                return;
            }

            if (PrototypeGrowthModel.ActiveModel == PrototypeGrowthModel.Model.Off)
            {
                return;
            }

            // 暂停累计：面板开着时拾取不计数
            if (!SuppressUiForTests && (RunBuffPanel.IsOpen || BoatWorkbenchUI.IsOpen))
            {
                return;
            }

            long remaining = units;

            while (remaining > 0 && CanEarnChoice())
            {
                long requirement = GetGarbageRequirement(taoHaiLevel);
                long need = requirement - garbageProgress;

                if (need <= 0)
                {
                    need = 0;
                }

                if (remaining < need)
                {
                    garbageProgress += remaining;
                    remaining = 0;
                    break;
                }

                remaining -= need;
                garbageProgress = 0;
                taoHaiLevel++;
                pendingChoices++;
            }

            // 没有可用选项（选项池已满层）：只把当前档涨到满格，不再升级
            if (remaining > 0)
            {
                long requirement = GetGarbageRequirement(taoHaiLevel);
                garbageProgress = Math.Min(requirement, garbageProgress + remaining);
            }

            RefreshHint();
            FlushPendingChoices();
        }

        /// <summary>
        /// 本趟还能不能再赚一次强化：没有次数上限，只要还在局内且选项池还有可用项
        /// （上限来自船体载重：装满后拾取被拒，垃圾条不再涨）。
        /// </summary>
        public static bool CanEarnChoice()
        {
            PrototypeGrowthModel.Model model = PrototypeGrowthModel.ActiveModel;

            if (!runActive || model == PrototypeGrowthModel.Model.Off)
            {
                return false;
            }

            return HasAvailableChoiceOption();
        }

        /// <summary>当前模型还有没有可选项（模型①未锁流派看已拥有；锁定后看本流派未满层；②看池子）。</summary>
        private static bool HasAvailableChoiceOption()
        {
            PrototypeGrowthModel.Model model = PrototypeGrowthModel.ActiveModel;

            if (model == PrototypeGrowthModel.Model.ArrowRow)
            {
                if (!hasLockedStream)
                {
                    // 2026-12-21：流派选择不再要求工作间已购买 —— 满条就一定弹面板（三个流派都可选，
                    // 没买过的选中后本趟临时 Lv.1，回岛清空）。
                    return loadoutRef != null;
                }

                List<GrowthModelOption> upgrades = DrawArrowRowUpgrades();
                return upgrades.Count > 0;
            }

            if (model == PrototypeGrowthModel.Model.Vampire)
            {
                for (int i = 0; i < PrototypeGrowthModelCatalog.VampireOptions.Length; i++)
                {
                    if (vampireStacks[i] < PrototypeGrowthModelCatalog.VampireOptions[i].maxStacks)
                    {
                        return true;
                    }
                }

                // 船体通用强化也属于模型② 的池子
                if (HasAvailableCommonOption())
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>通用强化里还有没有没叠满、且未被当前流派剔除的（两模型共用）。</summary>
        private static bool HasAvailableCommonOption()
        {
            for (int i = 0; i < commonStacks.Length; i++)
            {
                if (commonStacks[i] < PrototypeGrowthModelCatalog.CommonOptions[i].maxStacks
                    && !IsCommonExcludedForLockedStream(i))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>把还没叠满的通用选项追加进候选池（模型① 锁定流派时剔除与专属重复的项）。</summary>
        private static void AppendAvailableCommonOptions(List<GrowthModelOption> pool)
        {
            for (int i = 0; i < PrototypeGrowthModelCatalog.CommonOptions.Length; i++)
            {
                GrowthModelOption option = PrototypeGrowthModelCatalog.CommonOptions[i];

                if (commonStacks[i] < option.maxStacks && !IsCommonExcludedForLockedStream(i))
                {
                    pool.Add(option);
                }
            }
        }

        /// <summary>
        /// 模型① 锁定流派时，与流派专属撞属性的通用项要剔除，避免三选一里出现两条同义选项：
        ///   · 攻击流：剔除「每圈伤害 +15%」（专属「每圈伤害 +20%」已覆盖）；
        ///   · 震动流：剔除「钩住时间 +20%」（专属「缠紧：耐力衰减 ×0.85」已覆盖）。
        /// 模型② / 未锁流派返回 false。
        /// </summary>
        private static bool IsCommonExcludedForLockedStream(int commonIndex)
        {
            if (!runActive
                || PrototypeGrowthModel.ActiveModel != PrototypeGrowthModel.Model.ArrowRow
                || !hasLockedStream)
            {
                return false;
            }

            if (lockedStream == GrappleType.Strike
                && commonIndex == PrototypeGrowthModelCatalog.CommonHookRevDamage)
            {
                return true;
            }

            if (lockedStream == GrappleType.Shock
                && commonIndex == PrototypeGrowthModelCatalog.CommonHookHold)
            {
                return true;
            }

            return false;
        }

        /// <summary>把排队中的强化选择依次弹出：一次只弹一个，面板关闭后由 onClosed 继续。</summary>
        private static void FlushPendingChoices()
        {
            while (pendingChoices > 0)
            {
                PrototypeGrowthModel.Model model = PrototypeGrowthModel.ActiveModel;

                if (!runActive || model == PrototypeGrowthModel.Model.Off)
                {
                    pendingChoices = 0;
                    return;
                }

                if (!HasAvailableChoiceOption())
                {
                    pendingChoices = 0;
                    RefreshHint();
                    return;
                }

                if (SuppressUiForTests)
                {
                    pendingChoices--;
                    triggersDone++;
                    continue;
                }

                if (RunBuffPanel.IsOpen || BoatWorkbenchUI.IsOpen)
                {
                    return;   // 面板还开着：队列保留，等 onClosed 再清
                }

                pendingChoices--;
                triggersDone++;
                RefreshHint();

                if (model == PrototypeGrowthModel.Model.ArrowRow)
                {
                    if (!hasLockedStream)
                    {
                        ShowStreamChoice();
                    }
                    else
                    {
                        List<GrowthModelOption> upgrades = DrawArrowRowUpgrades();

                        if (upgrades.Count == 0)
                        {
                            continue;
                        }

                        ShowOptionChoice("三选一 · 本趟流派强化", upgrades);
                    }
                }
                else
                {
                    List<GrowthModelOption> options = DrawVampireOptions();

                    if (options.Count == 0)
                    {
                        continue;
                    }

                    ShowOptionChoice("三选一 · 武器强化", options);
                }

                return;   // 一次只弹一个，关掉后 onClosed 继续清队列
            }
        }

        /// <summary>
        /// 流派三选一按钮文案（测试可读）：
        ///   <b>【流派】震动流 · Lv.X</b> / <b>【流派】震动流</b>（未购买 · 本趟临时 Lv.1）
        ///   第二行写清选中后立刻生效的效果（与 DescribeStreamEffect 一致）。
        /// </summary>
        public static string[] BuildStreamChoiceLabels()
        {
            GrappleType[] picks = StreamChoices();
            string[] labels = new string[picks.Length];

            for (int i = 0; i < picks.Length; i++)
            {
                int lv = PreviewStreamLevel(picks[i]);
                bool ownedNow = loadoutRef != null && loadoutRef.IsOwned(picks[i]);
                string title = ownedNow
                    ? $"<b>【流派】{PrototypeGrowthModelCatalog.StreamLabel(picks[i])} · Lv.{lv}</b>"
                    : $"<b>【流派】{PrototypeGrowthModelCatalog.StreamLabel(picks[i])}</b>（未购买 · 本趟临时 Lv.1）";

                labels[i] = title + "\n" + DescribeStreamEffect(picks[i], lv);
            }

            return labels;
        }

        /// <summary>流派描述用的等级：已拥有取当前等级，未购买按本趟临时 Lv.1。</summary>
        public static int PreviewStreamLevel(GrappleType type)
        {
            int level = loadoutRef != null ? loadoutRef.GetLevel(type) : 0;
            return level > 0 ? level : 1;
        }

        /// <summary>
        /// 选中该流派后「立刻生效」的基础效果说明（具体数值按传入等级换算）。
        ///   · 震动流：钩住并维持在累计槽内时按间隔造成持续伤害；
        ///   · 攻击流：钩住瞬间伤害 +50%（重击基础伤害同步提高）；
        ///   · 分裂流：每次发射分裂为多钩头；槽满重击按最大生命百分比结算。
        /// 后续可叠的强化也一并写明（震伤/震频/缠紧、每圈/涨槽/重击倍率、钩头/单头/分叉衰减）。
        /// </summary>
        public static string DescribeStreamEffect(GrappleType type, int level)
        {
            int lv = Mathf.Max(1, level);

            switch (type)
            {
                case GrappleType.Shock:
                {
                    float baseBonusPercent = PrototypeGrowthModelCatalog.ArrowShockBaseTickBonus * 100f;
                    float tick = PrototypeGrappleLoadout.ShockTickDamageAt(lv)
                                 * (1f + PrototypeGrowthModelCatalog.ArrowShockBaseTickBonus);
                    float interval = PrototypeGrappleLoadout.ShockTickIntervalAt(lv);
                    return $"钩住并维持在累计槽内时，每 {interval:0.00} 秒造成 {tick:0.#} 点持续伤害" +
                           $"（选中流派额外 +{baseBonusPercent:0}%，不消耗累计槽，脱钩即停）；" +
                           "后续可强化 震伤 / 震频 / 缠紧，也可强化通用（船体 / 渔网 / 钩爪）。";
                }

                case GrappleType.Strike:
                {
                    float bonusPercent = PrototypeGrowthModelCatalog.ArrowStrikeBaseDamageBonus * 100f;
                    return $"选中即生效：所有伤害 +{bonusPercent:0}%（钩住命中 / 每圈伤害 / 重击 / 持续伤害均提高）；" +
                           "后续可强化 每圈伤害 / 每次回收涨槽 / 重击倍率，以及船体（移动速度 / 转向速度 / 拾取垃圾量）。";
                }

                case GrappleType.Split:
                {
                    int extraHeads = PrototypeGrowthModelCatalog.ArrowSplitBaseHeadsBonus;
                    int heads = PrototypeGrappleLoadout.SplitHeadCountAt(lv) + extraHeads;
                    float percent = PrototypeGrappleLoadout.SplitTotalPercentAt(lv, extraHeads) * 100f;
                    return $"每次发射分裂为 {heads} 个钩头（选中流派额外 +{extraHeads} 个头）；" +
                           $"槽满重击按目标最大生命的 {percent:0.##}% 结算（多钩头逐个递减）；" +
                           "后续可强化 钩头数 / 单头伤害 / 分叉衰减，以及船体（移动速度 / 转向速度 / 拾取垃圾量）。";
                }

                default:
                    return "未知流派。";
            }
        }

        private static void ShowStreamChoice()
        {
            // 2026-12-21：固定给 3 个流派（三选一）；没买过的标注「本趟临时 Lv.1」，选中即临时解锁
            // 2026-12-21：每个流派选项带两行说明（第一行标题+等级，第二行选中后立刻生效的效果）
            GrappleType[] picks = StreamChoices();
            string[] labels = BuildStreamChoiceLabels();

            PrototypeBoatMotor motor = motorRef;
            bool previousLock = motor != null && motor.CursorLocked;

            if (motor != null && previousLock)
            {
                motor.SetCursorLocked(false);
            }

            RunBuffPanel.ShowChoice(
                "三选一 · 选择本趟流派（之后出该流派强化 + 通用强化）",
                labels,
                index =>
                {
                    if (index >= 0 && index < picks.Length)
                    {
                        SelectStream(picks[index]);
                    }
                },
                () =>
                {
                    RestoreCursorLock(motor, previousLock);
                    FlushPendingChoices();
                });
        }

        private static void ShowOptionChoice(string title, List<GrowthModelOption> options)
        {
            GrowthModelOption[] picks = options.ToArray();
            string[] labels = new string[picks.Length];

            for (int i = 0; i < picks.Length; i++)
            {
                labels[i] = PrototypeGrowthModelCatalog.FormatOptionLabel(picks[i], GetStacks(picks[i].id));
            }

            PrototypeBoatMotor motor = motorRef;
            bool previousLock = motor != null && motor.CursorLocked;

            if (motor != null && previousLock)
            {
                motor.SetCursorLocked(false);
            }

            RunBuffPanel.ShowChoice(
                title,
                labels,
                index =>
                {
                    if (index >= 0 && index < picks.Length)
                    {
                        ApplyOption(picks[index].id);
                    }
                },
                () =>
                {
                    RestoreCursorLock(motor, previousLock);
                    FlushPendingChoices();
                });
        }

        private static void RestoreCursorLock(PrototypeBoatMotor motor, bool previousLock)
        {
            // 已回岛 / 已切换时不再还原（由退出流程负责解锁）
            if (PrototypeGrowthModel.ActiveModel == PrototypeGrowthModel.Model.Off)
            {
                return;
            }

            if (motor != null && motor.CursorLocked != previousLock)
            {
                motor.SetCursorLocked(previousLock);
            }
        }

        // ---------------- 选择 / 选项 ----------------

        /// <summary>模型①：本趟锁定一个流派。需已拥有该类型；未装在任意槽时自动装备到第 1 槽。</summary>
        public static bool SelectStream(GrappleType type)
        {
            if (!runActive || PrototypeGrowthModel.ActiveModel != PrototypeGrowthModel.Model.ArrowRow)
            {
                return false;
            }

            if (type != GrappleType.Shock && type != GrappleType.Strike && type != GrappleType.Split)
            {
                return false;
            }

            if (loadoutRef != null)
            {
                if (!loadoutRef.IsOwned(type))
                {
                    // 2026-12-21：未购买也能选流派（本趟临时 Lv.1，回岛清空；不写存档）
                    loadoutRef.GrantRunTemporary(type);
                }

                if (!loadoutRef.IsEquipped(type))
                {
                    loadoutRef.TryEquip(0, type);
                }
            }

            hasLockedStream = true;
            lockedStream = type;
            RefreshHint();
            return true;
        }

        /// <summary>模型① 流派选项：始终三个流派（震动/攻击/分裂）；未购买的在本趟临时 Lv.1。</summary>
        private static GrappleType[] StreamChoices()
        {
            return new[] { GrappleType.Shock, GrappleType.Strike, GrappleType.Split };
        }

        /// <summary>
        /// 模型①：锁定流派后的三选一候选（2026-12-22 扩充通用池后）：
        ///   · 本流派专属强化还没叠满时：**保底 1 条专属**，其余 2 条从 剩余专属 + 通用项 里随机；
        ///   · 本流派专属全满：只出通用项（最多 3 条）；
        ///   · 通用项按 IsCommonExcludedForLockedStream 剔除与专属重复的项。
        /// </summary>
        public static List<GrowthModelOption> DrawArrowRowUpgrades()
        {
            List<GrowthModelOption> available = new List<GrowthModelOption>(
                PrototypeGrowthModelCatalog.ArrowRowMaxStacks + PrototypeGrowthModelCatalog.CommonOptionCount);

            if (!hasLockedStream)
            {
                return available;
            }

            List<GrowthModelOption> streamUpgrades = new List<GrowthModelOption>(PrototypeGrowthModelCatalog.ArrowRowMaxStacks);

            for (int i = 0; i < PrototypeGrowthModelCatalog.ArrowRowOptions.Length; i++)
            {
                GrowthModelOption option = PrototypeGrowthModelCatalog.ArrowRowOptions[i];

                if (option.type == lockedStream && arrowStacks[i] < option.maxStacks)
                {
                    streamUpgrades.Add(option);
                }
            }

            if (streamUpgrades.Count == 0)
            {
                // 本流派专属已叠满：只从通用项里抽
                AppendAvailableCommonOptions(available);
                Shuffle(available);

                if (available.Count > 3)
                {
                    available.RemoveRange(3, available.Count - 3);
                }

                return available;
            }

            // 保底 1 条本流派专属（通用项多了以后不能把流派强化的出现率稀释掉）
            int guaranteedIndex = UnityEngine.Random.Range(0, streamUpgrades.Count);
            GrowthModelOption guaranteed = streamUpgrades[guaranteedIndex];
            available.Add(guaranteed);

            List<GrowthModelOption> rest = new List<GrowthModelOption>(
                streamUpgrades.Count - 1 + PrototypeGrowthModelCatalog.CommonOptionCount);

            for (int i = 0; i < streamUpgrades.Count; i++)
            {
                if (i != guaranteedIndex)
                {
                    rest.Add(streamUpgrades[i]);
                }
            }

            AppendAvailableCommonOptions(rest);
            Shuffle(rest);

            int need = 3 - available.Count;

            for (int i = 0; i < rest.Count && i < need; i++)
            {
                available.Add(rest[i]);
            }

            Shuffle(available);
            return available;
        }

        /// <summary>模型②：从可用项（未满的武器升级 / 通用强化）里随机抽 3 条不重复。</summary>
        public static List<GrowthModelOption> DrawVampireOptions()
        {
            List<GrowthModelOption> pool = new List<GrowthModelOption>(
                PrototypeGrowthModelCatalog.VampireOptionCount + PrototypeGrowthModelCatalog.CommonOptionCount);

            for (int i = 0; i < PrototypeGrowthModelCatalog.VampireOptions.Length; i++)
            {
                GrowthModelOption option = PrototypeGrowthModelCatalog.VampireOptions[i];

                if (vampireStacks[i] < option.maxStacks)
                {
                    pool.Add(option);
                }
            }

            AppendAvailableCommonOptions(pool);
            Shuffle(pool);

            if (pool.Count > 3)
            {
                pool.RemoveRange(3, pool.Count - 3);
            }

            return pool;
        }

        /// <summary>
        /// 选择某个选项生效。两模型都接受「船体通用强化」（模型① 需先锁定流派）；
        /// 模型① 流派专属强化只接受已锁定流派、模型② 接受武器/通用强化；满层/未知/跨流派一律 false。
        /// </summary>
        public static bool ApplyOption(string id)
        {
            if (!runActive)
            {
                return false;
            }

            PrototypeGrowthModel.Model model = PrototypeGrowthModel.ActiveModel;

            if (model != PrototypeGrowthModel.Model.ArrowRow && model != PrototypeGrowthModel.Model.Vampire)
            {
                return false;
            }

            // 2026-12-22：船体通用强化（船速 / 转向 / 拾取垃圾量），两模型共用
            int commonIndex = PrototypeGrowthModelCatalog.CommonIndexOf(id);

            if (commonIndex >= 0)
            {
                if (model == PrototypeGrowthModel.Model.ArrowRow && !hasLockedStream)
                {
                    return false;
                }

                // 与已锁流派专属撞属性的通用项不接受（如攻击流下的「每圈伤害 +15%」）
                if (IsCommonExcludedForLockedStream(commonIndex))
                {
                    return false;
                }

                GrowthModelOption commonOption = PrototypeGrowthModelCatalog.CommonOptions[commonIndex];

                if (commonStacks[commonIndex] >= commonOption.maxStacks)
                {
                    return false;
                }

                commonStacks[commonIndex]++;
                RefreshHint();
                return true;
            }

            if (model == PrototypeGrowthModel.Model.ArrowRow)
            {
                if (!hasLockedStream)
                {
                    return false;
                }

                int index = PrototypeGrowthModelCatalog.ArrowRowIndexOf(id);

                if (index < 0)
                {
                    return false;
                }

                GrowthModelOption option = PrototypeGrowthModelCatalog.ArrowRowOptions[index];

                if (option.type != lockedStream || arrowStacks[index] >= option.maxStacks)
                {
                    return false;
                }

                arrowStacks[index]++;
                RefreshHint();
                return true;
            }

            if (model == PrototypeGrowthModel.Model.Vampire)
            {
                int index = PrototypeGrowthModelCatalog.VampireIndexOf(id);

                if (index < 0)
                {
                    return false;
                }

                GrowthModelOption option = PrototypeGrowthModelCatalog.VampireOptions[index];

                if (vampireStacks[index] >= option.maxStacks)
                {
                    return false;
                }

                vampireStacks[index]++;
                RefreshHint();
                return true;
            }

            return false;
        }

        /// <summary>按模型查某个选项当前层数（流派 / 船体通用 / 模型② 目录的 id 都认；未知返回 0）。</summary>
        public static int GetStacks(string id)
        {
            int commonIndex = PrototypeGrowthModelCatalog.CommonIndexOf(id);

            if (commonIndex >= 0)
            {
                return commonStacks[commonIndex];
            }

            int arrowIndex = PrototypeGrowthModelCatalog.ArrowRowIndexOf(id);

            if (arrowIndex >= 0)
            {
                return arrowStacks[arrowIndex];
            }

            int vampIndex = PrototypeGrowthModelCatalog.VampireIndexOf(id);

            return vampIndex >= 0 ? vampireStacks[vampIndex] : 0;
        }

        public static int GetArrowRowStacks(int optionIndex)
        {
            return optionIndex >= 0 && optionIndex < arrowStacks.Length ? arrowStacks[optionIndex] : 0;
        }

        public static int GetVampireStacks(int optionIndex)
        {
            return optionIndex >= 0 && optionIndex < vampireStacks.Length ? vampireStacks[optionIndex] : 0;
        }

        public static int GetCommonStacks(int optionIndex)
        {
            return optionIndex >= 0 && optionIndex < commonStacks.Length ? commonStacks[optionIndex] : 0;
        }

        // ---------------- 出海通用强化加成（2026-12-22；两模型共用，回岛清零） ----------------
        // 恢复自旧出海成长（A/B）的 6 条：航速 / 转向 / 圆网半径 / 收网速度 / 钩住时间 / 每圈伤害
        // 新补的 6 条：拾取垃圾量 / 拾取范围 / 抛网力度 / 钩爪伤害 / 回收速度 / 抛钩力度

        /// <summary>船体 · 航速加成：+15%/层（加法；PrototypeBoatMotor 航速 × (1+该值)）。</summary>
        public static float BoatSpeedBonus =>
            commonStacks[PrototypeGrowthModelCatalog.CommonBoatSpeed] * PrototypeGrowthModelCatalog.BoatSpeedPerStack;

        /// <summary>船体 · 转向加成：+20%/层（加法；PrototypeBoatMotor 转向 × (1+该值)）。</summary>
        public static float BoatTurnBonus =>
            commonStacks[PrototypeGrowthModelCatalog.CommonBoatTurn] * PrototypeGrowthModelCatalog.BoatTurnPerStack;

        /// <summary>船体 · 拾取垃圾量加成：+5%/层（加法；每块垃圾折算数值 × (1+该值)）。</summary>
        public static float GarbagePickupBonus =>
            commonStacks[PrototypeGrowthModelCatalog.CommonPickupAmount] * PrototypeGrowthModelCatalog.GarbagePickupPerStack;

        /// <summary>船体 · 拾取范围加成：+0.5m/层（PrototypeBoatLoot 自动收走半径 += 该值）。</summary>
        public static float PickupRangeBonus =>
            commonStacks[PrototypeGrowthModelCatalog.CommonPickupRange] * PrototypeGrowthModelCatalog.PickupRangePerStack;

        /// <summary>渔网 · 圆网半径加成：+1m/层。</summary>
        public static float NetRadiusBonus =>
            commonStacks[PrototypeGrowthModelCatalog.CommonNetRadius] * PrototypeGrowthModelCatalog.NetRadiusPerStack;

        /// <summary>渔网 · 收网速度加成：+50%/层（倍率 = 1 + 该值）。</summary>
        public static float NetRetractSpeedBonus =>
            commonStacks[PrototypeGrowthModelCatalog.CommonNetRetract] * PrototypeGrowthModelCatalog.NetRetractSpeedPerStack;

        /// <summary>渔网 · 抛网力度加成：+10%/层（倍率 = 1 + 该值，作用在 throwSpeed 上）。</summary>
        public static float NetThrowSpeedBonus =>
            commonStacks[PrototypeGrowthModelCatalog.CommonNetThrow] * PrototypeGrowthModelCatalog.NetThrowSpeedPerStack;

        /// <summary>钩爪 · 钩住时间加成：+20%/层（耐力衰减倍率 = 1/(1+该值)，见 HookHoldDecayScale）。</summary>
        public static float HookHoldTimeBonus =>
            commonStacks[PrototypeGrowthModelCatalog.CommonHookHold] * PrototypeGrowthModelCatalog.HookHoldTimePerStack;

        /// <summary>钩住时间对应的耐力衰减倍率：1/(1+加成)（与震动流专属「缠紧」相乘）。</summary>
        public static float HookHoldDecayScale => 1f / (1f + HookHoldTimeBonus);

        /// <summary>钩爪 · 每圈伤害加成：+15%/层（加法进每圈伤害括号）。</summary>
        public static float HookRevDamageBonus =>
            commonStacks[PrototypeGrowthModelCatalog.CommonHookRevDamage] * PrototypeGrowthModelCatalog.HookRevDamagePerStack;

        /// <summary>钩爪 · 钩爪伤害加成：+10%/层（钩住命中 / 重击基础 × (1+该值)）。</summary>
        public static float HookDamageBonus =>
            commonStacks[PrototypeGrowthModelCatalog.CommonHookDamage] * PrototypeGrowthModelCatalog.HookDamagePerStack;

        /// <summary>钩爪 · 回收速度加成：+15%/层（收绳 / 附加钩爪回收速度 × (1+该值)）。</summary>
        public static float HookRetractSpeedBonus =>
            commonStacks[PrototypeGrowthModelCatalog.CommonHookRetract] * PrototypeGrowthModelCatalog.HookRetractSpeedPerStack;

        /// <summary>钩爪 · 抛钩力度加成：+10%/层（EffectiveHookSpeed × (1+该值)）。</summary>
        public static float HookThrowSpeedBonus =>
            commonStacks[PrototypeGrowthModelCatalog.CommonHookThrow] * PrototypeGrowthModelCatalog.HookThrowSpeedPerStack;

        // ---------------- 模型① 加成查询（作用于 PrototypeBoatGrapple） ----------------

        private static bool IsArrowLocked(GrappleType type)
        {
            return runActive
                   && PrototypeGrowthModel.ActiveModel == PrototypeGrowthModel.Model.ArrowRow
                   && hasLockedStream
                   && lockedStream == type;
        }

        /// <summary>
        /// 震动流 · 持续伤害倍率：选流派基础 +25%，「震伤」再 +25%/层（全部加法）。
        /// 未锁震动流为 1。
        /// </summary>
        public static float ShockTickDamageScale =>
            IsArrowLocked(GrappleType.Shock)
                ? 1f + PrototypeGrowthModelCatalog.ArrowShockBaseTickBonus
                     + PrototypeGrowthModelCatalog.ArrowShockDamagePerStack * arrowStacks[PrototypeGrowthModelCatalog.ArrowShockDamage]
                : 1f;

        /// <summary>震动流 · 震频：tick 间隔倍率（×0.85/层，乘法）。</summary>
        public static float ShockTickIntervalScale =>
            IsArrowLocked(GrappleType.Shock)
                ? Mathf.Pow(PrototypeGrowthModelCatalog.ArrowShockFreqPerStack, arrowStacks[PrototypeGrowthModelCatalog.ArrowShockFreq])
                : 1f;

        /// <summary>震动流 · 缠紧：耐力衰减倍率（×0.85/层，乘法）。</summary>
        public static float GripDecayScale =>
            IsArrowLocked(GrappleType.Shock)
                ? Mathf.Pow(PrototypeGrowthModelCatalog.ArrowShockGripPerStack, arrowStacks[PrototypeGrowthModelCatalog.ArrowShockGrip])
                : 1f;

        /// <summary>攻击流 · 每圈伤害加成（+20%/层，加法进括号）。</summary>
        public static float StrikeRevolutionBonus =>
            IsArrowLocked(GrappleType.Strike)
                ? PrototypeGrowthModelCatalog.ArrowStrikeDamagePerStack * arrowStacks[PrototypeGrowthModelCatalog.ArrowStrikeDamage]
                : 0f;

        /// <summary>攻击流 · 每次回收额外涨槽步数（+1 步/层）。</summary>
        public static int StrikeGaugeStepsBonus =>
            IsArrowLocked(GrappleType.Strike)
                ? PrototypeGrowthModelCatalog.ArrowStrikeGaugeStepsPerStack * arrowStacks[PrototypeGrowthModelCatalog.ArrowStrikeGauge]
                : 0;

        /// <summary>攻击流 · 重击倍率加成（+0.5/层，加到 critMultiplier 上）。</summary>
        public static float StrikeCritBonus =>
            IsArrowLocked(GrappleType.Strike)
                ? PrototypeGrowthModelCatalog.ArrowStrikeCritPerStack * arrowStacks[PrototypeGrowthModelCatalog.ArrowStrikeCrit]
                : 0f;

        /// <summary>
        /// 2026-12-21 攻击流基础效果（选流派即生效）：**所有伤害 +50%**（倍率 = 1 + 该值）。
        /// 钩住命中 / 附加钩爪命中（EffectiveHookDamage）、每圈伤害、重击、持续伤害都乘 (1 + 此值)。
        /// 非攻击流 / 非模型① 为 0。
        /// </summary>
        public static float StrikeDamageBonus =>
            IsArrowLocked(GrappleType.Strike)
                ? PrototypeGrowthModelCatalog.ArrowStrikeBaseDamageBonus
                : 0f;

        /// <summary>分裂流 · 额外钩头数：选流派基础 +1，再 +1/层（钩头数与重击百分比都吃这一项）。</summary>
        public static int SplitHeadsBonus =>
            IsArrowLocked(GrappleType.Split)
                ? PrototypeGrowthModelCatalog.ArrowSplitBaseHeadsBonus
                  + PrototypeGrowthModelCatalog.ArrowSplitHeadsPerStack * arrowStacks[PrototypeGrowthModelCatalog.ArrowSplitHeads]
                : 0;

        /// <summary>分裂流 · 单头伤害加成（+2%/层，加到单头百分比上）。</summary>
        public static float SplitPerHeadBonus =>
            IsArrowLocked(GrappleType.Split)
                ? PrototypeGrowthModelCatalog.ArrowSplitPerHeadPerStack * arrowStacks[PrototypeGrowthModelCatalog.ArrowSplitPerHead]
                : 0f;

        /// <summary>分裂流 · 分叉衰减系数增量（+0.07/层，基数 0.75）。</summary>
        public static float SplitDecayBonus =>
            IsArrowLocked(GrappleType.Split)
                ? PrototypeGrowthModelCatalog.ArrowSplitDecayPerStack * arrowStacks[PrototypeGrowthModelCatalog.ArrowSplitDecay]
                : 0f;

        // ---------------- 模型② 加成查询（自动武器 + 战利品） ----------------

        /// <summary>某把武器当前等级（Lv.1 起；非模型②时返回 1）。</summary>
        public static int GetVampireWeaponLevel(GrappleType type)
        {
            if (PrototypeGrowthModel.ActiveModel != PrototypeGrowthModel.Model.Vampire)
            {
                return 1;
            }

            int index = PrototypeGrowthModelCatalog.VampireWeaponOptionIndex(type);

            return index >= 0 ? 1 + vampireStacks[index] : 1;
        }

        /// <summary>该武器的伤害倍率：每级 +15%（加法）+ 全伤害通用 +10%/层（加法）。</summary>
        public static float GetVampireWeaponDamageMultiplier(GrappleType type)
        {
            if (PrototypeGrowthModel.ActiveModel != PrototypeGrowthModel.Model.Vampire)
            {
                return 1f;
            }

            int level = GetVampireWeaponLevel(type);

            return 1f
                   + (level - 1) * PrototypeGrowthModelCatalog.VampireWeaponDamagePerLevel
                   + vampireStacks[PrototypeGrowthModelCatalog.VampGlobalDamage] * PrototypeGrowthModelCatalog.VampireGlobalDamagePerStack;
        }

        /// <summary>该武器的冷却（秒）= 基准 × (1 − 10%×冷却层数)，最低 30%。</summary>
        public static float GetVampireCooldown(GrappleType type)
        {
            float baseCooldown;

            switch (type)
            {
                case GrappleType.Shock: baseCooldown = vampireShockCooldown; break;
                case GrappleType.Strike: baseCooldown = vampireStrikeCooldown; break;
                case GrappleType.Split: baseCooldown = vampireSplitCooldown; break;
                default: baseCooldown = vampireStrikeCooldown; break;
            }

            int reduceStacks = PrototypeGrowthModel.ActiveModel == PrototypeGrowthModel.Model.Vampire
                ? vampireStacks[PrototypeGrowthModelCatalog.VampCooldownDown]
                : 0;

            return baseCooldown * Mathf.Max(0.3f, 1f - reduceStacks * PrototypeGrowthModelCatalog.VampireCooldownReducePerStack);
        }

        /// <summary>自动武器射程（米）= 30 + 3×层数。</summary>
        public static float GetVampireRange()
        {
            int stacks = PrototypeGrowthModel.ActiveModel == PrototypeGrowthModel.Model.Vampire
                ? vampireStacks[PrototypeGrowthModelCatalog.VampRangeUp]
                : 0;

            return vampireRange + stacks * PrototypeGrowthModelCatalog.VampireRangePerStack;
        }

        /// <summary>模型② 通用「击碎多掉垃圾」：每只聚合体额外掉几块（供 PrototypeBoatLoot 读）。</summary>
        public static int GetExtraLootPerKill()
        {
            return PrototypeGrowthModel.ActiveModel == PrototypeGrowthModel.Model.Vampire
                ? vampireStacks[PrototypeGrowthModelCatalog.VampLootUp] * PrototypeGrowthModelCatalog.VampireLootPerStack
                : 0;
        }

        // ---------------- 模型② 每帧推进（Runner 与测试共用） ----------------

        /// <summary>
        /// 推进模型②：三把武器各自冷却到点 → 找射程内最近目标 → 自动出手；
        /// 有自动钩爪咬住且主钩爪空闲时，每 autoReelStepSeconds 模拟一次「滚轮向下滚一格」。
        /// </summary>
        public static void TickVampire(float deltaTime, Vector3 origin, IReadOnlyList<PrototypeBoatEnemy> enemies,
            PrototypeBoatGrapple grapple)
        {
            if (deltaTime <= 0f || grapple == null)
            {
                return;
            }

            if (!runActive || PrototypeGrowthModel.ActiveModel != PrototypeGrowthModel.Model.Vampire)
            {
                return;
            }

            for (int i = 0; i < weaponCooldownTimers.Length; i++)
            {
                if (weaponCooldownTimers[i] > 0f)
                {
                    weaponCooldownTimers[i] = Mathf.Max(0f, weaponCooldownTimers[i] - deltaTime);
                }
            }

            float range = GetVampireRange();

            for (int i = 0; i < 3; i++)
            {
                if (weaponCooldownTimers[i] > 0f)
                {
                    continue;
                }

                GrappleType type = (GrappleType)i;
                PrototypeBoatEnemy target = FindNearestEnemy(origin, range * range, enemies);

                if (target == null)
                {
                    // 没有目标：不发射，冷却视为就绪（下次有目标立刻出手）
                    continue;
                }

                if (grapple.TryAutoWeapon(type, target))
                {
                    weaponCooldownTimers[i] = GetVampireCooldown(type);
                }
            }

            // 自动回收：只在主钩爪空闲时补，避免干扰玩家手动抛/滚轮；短短补一帧的滚轮等价输入
            if (grapple.IsIdle && grapple.HasEngagedExtras())
            {
                autoReelTimer += deltaTime;
                int guard = 0;

                while (autoReelTimer >= autoReelStepSeconds && guard++ < AutoReelMaxStepsPerTick)
                {
                    autoReelTimer -= autoReelStepSeconds;
                    grapple.ApplyWheelScroll(new Vector2(0f, AutoReelScrollPerNotch));
                }
            }
            else
            {
                autoReelTimer = 0f;
            }
        }

        private static PrototypeBoatEnemy FindNearestEnemy(Vector3 origin, float rangeSqr, IReadOnlyList<PrototypeBoatEnemy> enemies)
        {
            if (enemies == null)
            {
                return null;
            }

            PrototypeBoatEnemy best = null;
            float bestSqr = rangeSqr;

            for (int i = 0; i < enemies.Count; i++)
            {
                PrototypeBoatEnemy enemy = enemies[i];

                if (enemy == null || !enemy.IsAlive)
                {
                    continue;
                }

                float sqr = (enemy.transform.position - origin).sqrMagnitude;

                if (sqr <= bestSqr)
                {
                    bestSqr = sqr;
                    best = enemy;
                }
            }

            return best;
        }

        // ---------------- 提示文本 ----------------

        internal static void RefreshHint(string overrideText = null)
        {
            PrototypeGrowthModelRunner active = runner;

            if (active != null)
            {
                active.SetHint(overrideText ?? BuildHintText());
            }
        }

        /// <summary>HUD 顶部成长提示（模型当前状态一眼可见：讨海等级 / 垃圾进度 / 流派或武器）。</summary>
        public static string BuildHintText()
        {
            PrototypeGrowthModel.Model model = PrototypeGrowthModel.ActiveModel;

            if (!runActive || model == PrototypeGrowthModel.Model.Off)
            {
                return string.Empty;
            }

            // 2026-12-21：不设每趟次数上限（上限由船体载重决定），只显示已强化次数
            string head = $"讨海等级 Lv.{taoHaiLevel}（{garbageProgress}/{GetGarbageRequirement(taoHaiLevel)}）";

            if (model == PrototypeGrowthModel.Model.ArrowRow)
            {
                if (!hasLockedStream)
                {
                    return $"{head} · 攒满选择流派（已强化 {triggersDone} 次）";
                }

                int spent = 0;

                for (int i = 0; i < arrowStacks.Length; i++)
                {
                    spent += arrowStacks[i];
                }

                // 船体通用强化也算进「已选强化」次数
                for (int i = 0; i < commonStacks.Length; i++)
                {
                    spent += commonStacks[i];
                }

                return $"{head} · 流派：{PrototypeGrowthModelCatalog.StreamLabel(lockedStream)}" +
                       $"（已选强化 {spent} · 已强化 {triggersDone} 次）";
            }

            return $"{head} · 武器 震动{GetVampireWeaponLevel(GrappleType.Shock)}" +
                   $"/攻击{GetVampireWeaponLevel(GrappleType.Strike)}" +
                   $"/分裂{GetVampireWeaponLevel(GrappleType.Split)}（已强化 {triggersDone} 次）";
        }

        // ---------------- 工具 ----------------

        private static void Shuffle(List<GrowthModelOption> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                GrowthModelOption temp = list[i];
                list[i] = list[j];
                list[j] = temp;
            }
        }
    }

    /// <summary>
    /// 模型②（以及模型①提示）的运行时执行器：挂在 PrototypeBoatCombat 物体上，由
    /// PrototypeGrowthModelFlow.BeginRun 自动添加。负责每帧推进武器冷却/自动出手/自动回收，并把提示写到 HUD。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PrototypeGrowthModelRunner : MonoBehaviour
    {
        [Header("模型② 武器参数 [PLACEHOLDER]，可在 Inspector 调")]
        [Tooltip("震动型 自动出手冷却（秒）")]
        [SerializeField, Min(0.1f)] private float shockCooldown = PrototypeGrowthModelCatalog.VampireShockCooldown;

        [Tooltip("攻击型 自动出手冷却（秒）")]
        [SerializeField, Min(0.1f)] private float strikeCooldown = PrototypeGrowthModelCatalog.VampireStrikeCooldown;

        [Tooltip("分裂型 自动出手冷却（秒）")]
        [SerializeField, Min(0.1f)] private float splitCooldown = PrototypeGrowthModelCatalog.VampireSplitCooldown;

        [Tooltip("自动武器射程（米）")]
        [SerializeField, Min(1f)] private float weaponRange = PrototypeGrowthModelCatalog.VampireRange;

        [Tooltip("自动回收：每多少秒模拟滚轮向下滚一格。现有耐力每步 +5、每秒 −35，0.2s/格会净掉槽永远打不出重击；0.08s/格左右才能涨满并打出重击")]
        [SerializeField, Min(0.01f)] private float autoReelStepSeconds = PrototypeGrowthModelCatalog.VampireAutoReelStepSeconds;

        private PrototypeBoatCombat combat;
        private PrototypeBoatMotor motor;
        private PrototypeBoatHud hud;
        private PrototypeBoatGrapple grapple;
        private PrototypeGrowthModel.Model model;

        public PrototypeBoatMotor Motor => motor;

        public void Initialize(PrototypeBoatCombat combatRef, PrototypeGrowthModel.Model modelRef)
        {
            combat = combatRef;
            model = modelRef;
            motor = combat != null ? combat.GetComponent<PrototypeBoatMotor>() : null;
            hud = combat != null ? combat.GetComponent<PrototypeBoatHud>() : null;
            grapple = combat != null ? combat.GetComponent<PrototypeBoatGrapple>() : null;

            PrototypeGrowthModelFlow.SetVampireTuning(
                shockCooldown, strikeCooldown, splitCooldown, weaponRange, autoReelStepSeconds);

            SetHint(PrototypeGrowthModelFlow.BuildHintText());
        }

        public void SetHint(string text)
        {
            if (hud != null)
            {
                bool visible = !string.IsNullOrEmpty(text);
                hud.SetGrowthHint(visible ? text : string.Empty);
                hud.SetSeaProgress(visible ? PrototypeGrowthModelFlow.GarbageProgress01 : 0f, visible);
            }
        }

        private void Update()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            if (model == PrototypeGrowthModel.Model.Off
                || PrototypeGrowthModel.ActiveModel != model
                || combat == null
                || grapple == null)
            {
                return;
            }

            if (model != PrototypeGrowthModel.Model.Vampire)
            {
                return;
            }

            if (RunBuffPanel.IsOpen || BoatWorkbenchUI.IsOpen)
            {
                return;
            }

            Transform boat = combat.BoatTransform;
            Vector3 origin = boat != null ? boat.position : combat.transform.position;

            PrototypeGrowthModelFlow.TickVampire(Time.deltaTime, origin, combat.Enemies, grapple);
        }

        public void Shutdown()
        {
            SetHint(string.Empty);
            hud = null;

            if (Application.isPlaying)
            {
                Destroy(this);
            }
            else
            {
                DestroyImmediate(this);
            }
        }
    }
}
