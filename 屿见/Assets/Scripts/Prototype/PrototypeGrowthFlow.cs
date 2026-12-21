using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using Yujian.Save;

namespace Yujian.Prototype
{
    /// <summary>三选一的触发来源（方案 A 的触发规则，见设计稿 A5）。</summary>
    public enum GrowthChoiceSource
    {
        /// <summary>击碎 1 只聚合体。</summary>
        EnemySmashed = 0,

        /// <summary>一次网住 ≥N 块垃圾（N = PrototypeGrowthCatalog.NetCatchTriggerMin）。</summary>
        NetCatch = 1,
    }

    /// <summary>
    /// 出海成长两方案的流程编排（设计稿 Docs/屿见-出海成长两方案.md）。
    ///
    /// 方案开关来自场景里的 PrototypeGrowthMode 组件（旧编辑器菜单「屿见/原型/出海成长/」已于 2026-12-21 删除，
    /// A/B 固定为「局内清零」；双模型原型 PrototypeGrowthModel 非 Off 时本流程整体暂停）：
    ///   · 场景里没有 PrototypeGrowthMode → Off：一切关闭，所有加成倍率为 1，不影响原有玩法；
    ///   · 方案 A：局内三选一，本趟有效，结算确认后清空（不存盘）；
    ///   · 方案 B：强化永久保留，随存档（BoatGrowth + BoatGrowthSaveParticipant），
    ///            击碎/网住得「零件」，停靠工作台三选一。
    ///
    /// 调用点（由 PrototypeBoatCombat 负责接）：
    ///   EnterBattle 末尾 → OnRunStarted(combat)
    ///   ExitBattle 里 DepositLoot 之前 → OnRunEnding(loot.Collected)
    ///   ExitBattle 清场之后 → OnRunEnded()
    /// 敌人 Died（SpawnLootForEnemy）→ NotifyEnemySmashed()
    /// 渔网每次收网结算（LastCollected 确定后）→ NotifyNetCatch(count)
    /// </summary>
    public static class PrototypeGrowthFlow
    {
        /// <summary>测试用：为 true 时不创建任何 UI 面板（纯逻辑断言）。</summary>
        public static bool SuppressUiForTests { get; set; }

        /// <summary>方案 A 的结算面板是否在等待点「确认」。</summary>
        public static bool SettlementPending { get; private set; }

        /// <summary>方案 B：当前船上积累的零件数（每趟重置 [PLACEHOLDER]）。</summary>
        public static int Parts { get; private set; }

        /// <summary>当前生效的方案（Off / A / B）。</summary>
        public static PrototypeGrowthModifiers.Mode ActiveMode => PrototypeGrowthModifiers.ActiveMode;

        /// <summary>当前出海期间的运行时执行器（没有则为 null）。</summary>
        public static PrototypeGrowthRunner Runner { get; private set; }

        private static int settledCollectedUnits;
        private static int settledSmashedCount;
        private static readonly List<RunBuff> settledBuffs = new List<RunBuff>();

        /// <summary>读场景里的 PrototypeGrowthMode 决定方案；没有该组件 → Off。</summary>
        public static PrototypeGrowthModifiers.Mode ResolveSceneMode()
        {
            PrototypeGrowthMode mode = UnityEngine.Object.FindFirstObjectByType<PrototypeGrowthMode>(
                FindObjectsInactive.Include);

            if (mode == null)
            {
                return PrototypeGrowthModifiers.Mode.Off;
            }

            return mode.CurrentMode == PrototypeGrowthMode.Mode.B
                ? PrototypeGrowthModifiers.Mode.B
                : PrototypeGrowthModifiers.Mode.A;
        }

        /// <summary>出海开始（由 PrototypeBoatCombat.EnterBattle 在末尾调用）。</summary>
        public static void OnRunStarted(PrototypeBoatCombat combat)
        {
            // 开新一趟前先关掉残留弹窗（上一趟的结算 / 三选一 / 工作台），再拆旧执行器。
            // 先把方案切 Off：面板关闭回调里的鼠标锁还原只在方案仍进行中才生效，这里不能误锁。
            PrototypeGrowthModifiers.SetMode(PrototypeGrowthModifiers.Mode.Off);

            if (RunBuffPanel.IsOpen)
            {
                RunBuffPanel.Close();
            }

            // 无条件 Close 以清掉可能残留的 showing 状态（Close 只在确实显示工作台时才关底层面板）
            BoatWorkbenchUI.Close();

            if (Runner != null)
            {
                Runner.Shutdown();
                Runner = null;
            }

            PrototypeGrowthModifiers.Mode mode = ResolveSceneMode();

            // 2026-12-19：局内成长双模型原型（PrototypeGrowthModel）启用时，旧的 A/B 方案整体暂停：
            // 不进 A/B 流程（ActiveMode 恒为 Off）、不触发旧三选一、不弹旧面板、不加旧 buff。
            // 两套流程互斥，绝不会同屏弹两个面板。
            PrototypeGrowthModel.Model model = PrototypeGrowthModelFlow.ResolveSceneModel();

            if (model != PrototypeGrowthModel.Model.Off)
            {
                BeginRun(PrototypeGrowthModifiers.Mode.Off);
                PrototypeGrowthModelFlow.BeginRun(combat, model);
                return;
            }

            PrototypeGrowthModelFlow.ResetRuntimeState();
            BeginRun(mode);

            if (mode == PrototypeGrowthModifiers.Mode.Off || combat == null)
            {
                return;
            }

            PrototypeGrowthRunner runner = combat.GetComponent<PrototypeGrowthRunner>();

            if (runner == null)
            {
                runner = combat.gameObject.AddComponent<PrototypeGrowthRunner>();
            }

            Runner = runner;
            runner.Initialize(combat, mode);
        }

        /// <summary>
        /// 纯逻辑的出海开始（OnRunStarted 与测试共用）。
        /// A：清空并进入本趟 RunState；B：零件清零，永久强化不动；Off：清空全部。
        /// </summary>
        public static void BeginRun(PrototypeGrowthModifiers.Mode mode)
        {
            // 开新一趟前先关掉残留弹窗（上一趟的面板还开着会挡住新的三选一 / 工作台）。
            // 先把方案切成 Off 再关：面板 onClosed 的鼠标锁还原只在方案仍进行中才生效，
            // 避免关闭旧面板时把光标错误锁回去。
            PrototypeGrowthModifiers.SetMode(PrototypeGrowthModifiers.Mode.Off);

            if (RunBuffPanel.IsOpen)
            {
                RunBuffPanel.Close();
            }

            // 无条件 Close 以清掉可能残留的 showing 状态（Close 只在确实显示工作台时才关底层面板）
            BoatWorkbenchUI.Close();

            SettlementPending = false;
            settledBuffs.Clear();
            settledCollectedUnits = 0;
            settledSmashedCount = 0;

            PrototypeGrowthModifiers.SetMode(mode);

            if (mode == PrototypeGrowthModifiers.Mode.A)
            {
                PrototypeRunState.BeginRun();
            }
            else if (mode == PrototypeGrowthModifiers.Mode.B)
            {
                Parts = 0;
            }
            else
            {
                Parts = 0;
                PrototypeRunState.ResetAll();
            }
        }

        /// <summary>
        /// 出海即将结束（DepositLoot 之前调用）：先抓走本趟带回的垃圾数，
        /// 因为 DepositLoot 会把 Collected 清掉，而结算面板要显示它。
        /// </summary>
        public static void OnRunEnding(int collectedUnits)
        {
            if (PrototypeGrowthModel.ActiveModel != PrototypeGrowthModel.Model.Off)
            {
                return;
            }

            settledCollectedUnits = Mathf.Max(0, collectedUnits);

            if (PrototypeGrowthModifiers.ActiveMode == PrototypeGrowthModifiers.Mode.A)
            {
                PrototypeRunState.Current.collectedUnits = settledCollectedUnits;
            }
        }

        /// <summary>回岛清场完成（由 PrototypeBoatCombat.ExitBattle 末尾调用）。</summary>
        public static void OnRunEnded()
        {
            // 双模型原型：单局重开，本趟成长直接清空（没有结算面板）
            if (PrototypeGrowthModel.ActiveModel != PrototypeGrowthModel.Model.Off)
            {
                PrototypeGrowthModelFlow.OnRunEnded();
            }

            PrototypeGrowthModifiers.Mode mode = PrototypeGrowthModifiers.ActiveMode;
            PrototypeGrowthModifiers.SetMode(PrototypeGrowthModifiers.Mode.Off);

            // 局内还开着三选一面板时（比如中途回岛）先关掉，避免残留
            if (RunBuffPanel.IsOpen)
            {
                RunBuffPanel.Close();
            }

            // 无条件 Close 以清掉可能残留的 showing 状态（Close 只在确实显示工作台时才关底层面板）
            BoatWorkbenchUI.Close();

            PrototypeGrowthRunner runner = Runner;
            Runner = null;

            if (runner != null)
            {
                runner.Shutdown();
            }

            if (mode == PrototypeGrowthModifiers.Mode.A)
            {
                SnapshotSettlement();
                SettlementPending = true;

                if (SuppressUiForTests)
                {
                    // 测试里手动调 ConfirmSettlement() 验证「确认之后才清空」
                    return;
                }

                RunBuffPanel.ShowMessage("本趟结算", BuildSettlementBody(), "确认", ConfirmSettlement);
                return;
            }

            // 方案 B：永久强化不清理；未用完的零件按每趟清掉 [PLACEHOLDER]
            Parts = 0;
        }

        /// <summary>
        /// 战斗物体在出海途中被销毁（场景重载 / 切场景 / 退出播放）时由 PrototypeBoatCombat.OnDestroy 调用：
        /// 只清理运行时状态，不弹任何结算面板，也不清永久强化（BoatGrowth）。
        /// </summary>
        public static void HandleCombatDestroyed()
        {
            PrototypeGrowthModelFlow.HandleCombatDestroyed();

            // 先切 Off：关闭面板时的光标还原逻辑看到方案已结束就不会再锁光标
            PrototypeGrowthModifiers.SetMode(PrototypeGrowthModifiers.Mode.Off);

            SettlementPending = false;
            Parts = 0;

            if (RunBuffPanel.IsOpen)
            {
                RunBuffPanel.Close();
            }

            // 无条件 Close 以清掉可能残留的 showing 状态（Close 只在确实显示工作台时才关底层面板）
            BoatWorkbenchUI.Close();

            PrototypeGrowthRunner runner = Runner;
            Runner = null;

            if (runner != null)
            {
                runner.Shutdown();
            }

            PrototypeRunState.ResetAll();
            settledBuffs.Clear();
            settledCollectedUnits = 0;
            settledSmashedCount = 0;

            // 注意：这里不清 BoatGrowth —— 永久强化随存档保留，
            // 只在存档恢复 / 场景卸载重置（ResetRuntimeState）时清。
        }

        /// <summary>击碎一只聚合体（由 PrototypeBoatCombat.SpawnLootForEnemy 调用）。</summary>
        public static void NotifyEnemySmashed(Vector3 position = default)
        {
            if (PrototypeGrowthModel.ActiveModel != PrototypeGrowthModel.Model.Off)
            {
                // 2026-12-21：模型启用时强化只由「垃圾累积条（讨海等级）」触发，击碎聚合体不再直接弹三选一
                return;
            }

            switch (PrototypeGrowthModifiers.ActiveMode)
            {
                case PrototypeGrowthModifiers.Mode.A:
                    PrototypeRunState.Current.smashedCount++;
                    TryTriggerChoice(GrowthChoiceSource.EnemySmashed);
                    break;

                case PrototypeGrowthModifiers.Mode.B:
                    Parts += PrototypeGrowthCatalog.PartsPerSmash;

                    if (Runner != null)
                    {
                        Runner.RefreshHint();
                    }

                    break;
            }
        }

        /// <summary>一次撒网结算完成（由 PrototypeBoatNet 在 LastCollected 确定后调用）。</summary>
        public static void NotifyNetCatch(int count)
        {
            if (PrototypeGrowthModel.ActiveModel != PrototypeGrowthModel.Model.Off)
            {
                // 2026-12-21：模型启用时强化只由「垃圾累积条（讨海等级）」触发，网住不再直接弹三选一
                // （渔网收走的垃圾照样走 PrototypeBoatLoot.AddCollected → 计入垃圾累积条）
                return;
            }

            if (count < PrototypeGrowthCatalog.NetCatchTriggerMin)
            {
                return;
            }

            switch (PrototypeGrowthModifiers.ActiveMode)
            {
                case PrototypeGrowthModifiers.Mode.A:
                    TryTriggerChoice(GrowthChoiceSource.NetCatch);
                    break;

                case PrototypeGrowthModifiers.Mode.B:
                    Parts += PrototypeGrowthCatalog.NetCatchParts;

                    if (Runner != null)
                    {
                        Runner.RefreshHint();
                    }

                    break;
            }
        }

        /// <summary>当前可选项的跨类别抽选（每类 1 条，过滤已叠满的）。</summary>
        public static List<GrowthOption> DrawAvailableOptions()
        {
            return PrototypeGrowthCatalog.DrawCrossCategory(
                option => PrototypeGrowthModifiers.GetStacks(option.id) < option.maxStacks);
        }

        /// <summary>方案 A：尝试触发一次三选一。受每趟上限 MaxTriggersPerRun 限制；返回是否触发成功。</summary>
        public static bool TryTriggerChoice(GrowthChoiceSource source)
        {
            if (PrototypeGrowthModifiers.ActiveMode != PrototypeGrowthModifiers.Mode.A)
            {
                return false;
            }

            if (SettlementPending)
            {
                return false;
            }

            if (PrototypeRunState.Current.triggersDone >= PrototypeGrowthCatalog.MaxTriggersPerRun)
            {
                return false;
            }

            if (RunBuffPanel.IsOpen || BoatWorkbenchUI.IsOpen)
            {
                return false;
            }

            List<GrowthOption> options = DrawAvailableOptions();

            if (options.Count == 0)
            {
                return false;
            }

            PrototypeRunState.Current.triggersDone++;

            if (SuppressUiForTests)
            {
                return true;
            }

            if (Runner == null)
            {
                Debug.LogWarning("[Growth] 无法显示三选一：缺少 PrototypeGrowthRunner。");
                return true;
            }

            Runner.ShowRunChoice(source, options);
            return true;
        }

        /// <summary>
        /// 应用一个已选中的选项（三选一确认 / 工作台确认）。
        /// A：叠到本趟 RunState；B：永久 +1 层、消耗 1 个零件并尝试存档。
        /// </summary>
        public static bool ApplyOption(string id)
        {
            if (!PrototypeGrowthCatalog.TryGet(id, out GrowthOption option))
            {
                return false;
            }

            bool applied = false;

            switch (PrototypeGrowthModifiers.ActiveMode)
            {
                case PrototypeGrowthModifiers.Mode.A:
                    applied = PrototypeRunState.AddOrStack(option.id, option.label, option.value, option.maxStacks);
                    break;

                case PrototypeGrowthModifiers.Mode.B:
                    applied = BoatGrowth.AddLevel(option.id, option.maxStacks);

                    if (applied)
                    {
                        if (Parts > 0)
                        {
                            Parts--;
                        }

                        TrySave();
                    }

                    break;

                default:
                    return false;
            }

            if (applied && Runner != null)
            {
                Runner.RefreshHint();
            }

            return applied;
        }

        /// <summary>方案 A：结算面板点「确认」→ 清空本趟临时强化。</summary>
        public static void ConfirmSettlement()
        {
            if (!SettlementPending)
            {
                return;
            }

            SettlementPending = false;
            PrototypeRunState.ClearAfterSettlement();
        }

        /// <summary>方案 A 结算面板的正文：这一趟收获（垃圾数 / 击碎数 / 用了哪些强化）。</summary>
        public static string BuildSettlementBody()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("垃圾带回：").Append(settledCollectedUnits);
            sb.Append("\n击碎聚合体：").Append(settledSmashedCount);
            sb.Append("\n强化：");

            if (settledBuffs.Count == 0)
            {
                sb.Append("无");
            }
            else
            {
                for (int i = 0; i < settledBuffs.Count; i++)
                {
                    if (i > 0)
                    {
                        sb.Append("、");
                    }

                    RunBuff buff = settledBuffs[i];
                    sb.Append(buff.label).Append(" ×").Append(buff.stacks);
                }
            }

            return sb.ToString();
        }

        /// <summary>方案 B 工作台的正文：零件数 + 当前已获得的永久强化列表。</summary>
        public static string BuildWorkbenchSummary()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("零件 ×").Append(Parts);
            sb.Append("\n当前永久强化：");

            bool any = false;
            IReadOnlyList<GrowthOption> all = PrototypeGrowthCatalog.All;

            for (int i = 0; i < all.Count; i++)
            {
                int level = BoatGrowth.GetLevel(all[i].id);

                if (level <= 0)
                {
                    continue;
                }

                if (any)
                {
                    sb.Append("、");
                }

                sb.Append(all[i].label).Append(" ×").Append(level);
                any = true;
            }

            if (!any)
            {
                sb.Append("无");
            }

            return sb.ToString();
        }

        /// <summary>测试收尾：把静态状态全部复位。</summary>
        public static void ResetForTests()
        {
            ResetRuntimeState();
            SuppressUiForTests = false;
        }

        /// <summary>
        /// 域重载 / 进入播放模式时的静态状态复位（SubsystemRegistration 时机），
        /// 以及场景卸载时的复位。纯静态操作，UI 尚不存在时 Close 均为安全无操作。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnSubsystemRegistration()
        {
            ResetRuntimeState();
        }

        /// <summary>场景加载完成后挂上卸载监听（先 -= 再 +=，避免重复注册）。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RegisterSceneUnloadHook()
        {
            SceneManager.sceneUnloaded -= HandleSceneUnloaded;
            SceneManager.sceneUnloaded += HandleSceneUnloaded;
        }

        private static void HandleSceneUnloaded(Scene scene)
        {
            ResetRuntimeState();
        }

        /// <summary>
        /// 清理全部运行时静态状态（含永久强化 BoatGrowth）。
        /// 注意：场景卸载时清 BoatGrowth 是有意的 —— 有存档时新场景会由 SaveSystem 恢复；
        /// 没存档 / 重置存档时则不保留上一次运行的残留永久强化。
        /// </summary>
        private static void ResetRuntimeState()
        {
            // 先切 Off：面板关闭回调里的鼠标锁还原因此不会误锁
            PrototypeGrowthModifiers.SetMode(PrototypeGrowthModifiers.Mode.Off);

            // 2026-12-19：局内成长双模型原型的静态状态一并清掉（不销毁组件，只清字段）
            PrototypeGrowthModelFlow.ClearStatics();

            // 先关工作台（只关自己显示的面板），再无条件 Close RunBuffPanel 清掉残留回调
            BoatWorkbenchUI.Close();
            RunBuffPanel.Close();

            SettlementPending = false;
            Parts = 0;
            Runner = null;
            settledBuffs.Clear();
            settledCollectedUnits = 0;
            settledSmashedCount = 0;
            PrototypeRunState.ResetAll();
            BoatGrowth.Clear();
        }

        private static void SnapshotSettlement()
        {
            settledSmashedCount = PrototypeRunState.Current.smashedCount;
            settledBuffs.Clear();

            for (int i = 0; i < PrototypeRunState.Current.buffs.Count; i++)
            {
                settledBuffs.Add(PrototypeRunState.Current.buffs[i]);
            }
        }

        private static void TrySave()
        {
            SaveSystem saveSystem = SaveSystem.Instance;

            if (saveSystem == null || !saveSystem.isActiveAndEnabled)
            {
                return;
            }

            saveSystem.Save();
        }
    }

    /// <summary>
    /// 出海期间挂在 PrototypeBoatCombat 物体上的运行时执行器：
    /// 负责显示三选一 / 结算面板、管理方案 B 的船上工作台与 HUD 提示、面板打开时的鼠标锁还原。
    /// 由 PrototypeGrowthFlow 自动 AddComponent，不需要手动挂场景。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PrototypeGrowthRunner : MonoBehaviour
    {
        /// <summary>工作台交互半径（米）[PLACEHOLDER]。</summary>
        private const float WorkbenchInteractRadius = 5f;

        /// <summary>
        /// 工作台相对出口锚点向船起始方向偏移的距离（米）[PLACEHOLDER]。
        /// 必须大于「出口半径 3m + 交互半径 5m」的最近距离要求：9 - 5 = 4m &gt; 3m，
        /// 保证船在出口圈内时不会同时进入工作台交互半径。
        /// </summary>
        private const float WorkbenchOffsetFromGate = 9f;

        /// <summary>工作台标记物尺寸（米）[PLACEHOLDER]。</summary>
        private const float WorkbenchMarkerSize = 1.5f;

        private PrototypeBoatCombat combat;
        private PrototypeBoatMotor motor;
        private PrototypeBoatHud hud;
        private PrototypeGrowthModifiers.Mode mode;

        private GameObject workbenchMarker;
        private Material workbenchMaterial;
        private Vector3 workbenchPosition;
        private bool hasWorkbenchPosition;
        private bool workbenchOpenedThisVisit;

        private int lastHintParts = -1;
        private int lastHintState = -1;

        public void Initialize(PrototypeBoatCombat combatRef, PrototypeGrowthModifiers.Mode growthMode)
        {
            combat = combatRef;
            mode = growthMode;
            motor = combat != null ? combat.GetComponent<PrototypeBoatMotor>() : null;
            hud = combat != null ? combat.GetComponent<PrototypeBoatHud>() : null;
            workbenchOpenedThisVisit = false;
            lastHintParts = -1;
            lastHintState = -1;

            if (mode == PrototypeGrowthModifiers.Mode.B)
            {
                ResolveWorkbenchPosition();

                if (Application.isPlaying)
                {
                    BuildWorkbenchMarker();
                }
            }

            RefreshHint();
        }

        /// <summary>显示方案 A 的三选一（三个选项 + 确认）。点确认后应用选项，关闭后还原鼠标锁。</summary>
        public void ShowRunChoice(GrowthChoiceSource source, List<GrowthOption> options)
        {
            if (options == null || options.Count == 0)
            {
                return;
            }

            GrowthOption[] chosen = options.ToArray();
            string[] labels = new string[chosen.Length];

            for (int i = 0; i < chosen.Length; i++)
            {
                labels[i] = PrototypeGrowthCatalog.FormatOptionLabel(chosen[i]);
            }

            string title = source == GrowthChoiceSource.NetCatch
                ? $"三选一 · 单次网住 ≥{PrototypeGrowthCatalog.NetCatchTriggerMin} 块垃圾：选择本趟强化"
                : "三选一 · 击碎聚合体：选择本趟强化";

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
                    if (index >= 0 && index < chosen.Length)
                    {
                        PrototypeGrowthFlow.ApplyOption(chosen[index].id);
                    }
                },
                () => RestoreCursorLock(previousLock, PrototypeGrowthModifiers.Mode.A));
        }

        /// <summary>方案 B：工作台三选一（显示当前永久强化列表）。</summary>
        public void ShowWorkbenchChoice(List<GrowthOption> options)
        {
            if (options == null || options.Count == 0)
            {
                return;
            }

            GrowthOption[] chosen = options.ToArray();
            string[] labels = new string[chosen.Length];

            for (int i = 0; i < chosen.Length; i++)
            {
                labels[i] = PrototypeGrowthCatalog.FormatOptionLabel(chosen[i]);
            }

            bool previousLock = motor != null && motor.CursorLocked;

            if (motor != null && previousLock)
            {
                motor.SetCursorLocked(false);
            }

            BoatWorkbenchUI.Show(
                PrototypeGrowthFlow.BuildWorkbenchSummary(),
                labels,
                index =>
                {
                    if (index >= 0 && index < chosen.Length)
                    {
                        PrototypeGrowthFlow.ApplyOption(chosen[index].id);
                    }
                },
                () =>
                {
                    RestoreCursorLock(previousLock, PrototypeGrowthModifiers.Mode.B);
                    lastHintParts = -1;
                    RefreshHint();
                });
        }

        /// <summary>刷新 HUD 提示行（方案 B：零件数 / 回工作台升级）。只在内容变化时才写 HUD，避免每帧分配。</summary>
        public void RefreshHint()
        {
            RefreshHint(IsBoatNearWorkbench());
        }

        /// <summary>
        /// 带「是否靠近工作台」参数的提示刷新（Update 每帧只算一次 near 后传进来）。
        /// 先算 (零件数, 状态) 键，键没变直接返回，不拼字符串、不写 HUD。
        /// </summary>
        private void RefreshHint(bool near)
        {
            if (hud == null)
            {
                return;
            }

            if (mode != PrototypeGrowthModifiers.Mode.B)
            {
                SetHintCached(string.Empty, 0, 0);
                return;
            }

            bool panelOpen = RunBuffPanel.IsOpen || BoatWorkbenchUI.IsOpen;
            int parts = PrototypeGrowthFlow.Parts;

            int state;

            if (panelOpen)
            {
                state = 3;
            }
            else if (parts <= 0)
            {
                state = 0;
            }
            else if (!near)
            {
                state = 1;
            }
            else
            {
                // 靠近且有零件：还有可强化项 → 2；全部满级 → 4
                state = HasAvailableOption() ? 2 : 4;
            }

            // 键没变就不拼字符串、不写 HUD（每帧 Update 走这里，避免每帧分配）
            if (parts == lastHintParts && state == lastHintState)
            {
                return;
            }

            string hint;

            switch (state)
            {
                case 1:
                    hint = $"零件 ×{parts}　回工作台升级";
                    break;

                case 2:
                    hint = $"零件 ×{parts}　停靠工作台：选择一项永久强化";
                    break;

                case 4:
                    hint = "所有强化已满级";
                    break;

                default:
                    hint = string.Empty;
                    break;
            }

            lastHintParts = parts;
            lastHintState = state;

            if (hud != null)
            {
                hud.SetGrowthHint(hint);
            }
        }

        /// <summary>
        /// 是否还有可强化的选项（不分配列表）。与 PrototypeGrowthFlow.DrawAvailableOptions 的过滤条件一致。
        /// </summary>
        private static bool HasAvailableOption()
        {
            IReadOnlyList<GrowthOption> all = PrototypeGrowthCatalog.All;

            for (int i = 0; i < all.Count; i++)
            {
                GrowthOption option = all[i];

                if (PrototypeGrowthModifiers.GetStacks(option.id) < option.maxStacks)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>收尾：销毁工作台标记与自身组件（由 PrototypeGrowthFlow.OnRunEnded 调用）。</summary>
        public void Shutdown()
        {
            DestroyWorkbenchResources();

            if (hud != null)
            {
                hud.SetGrowthHint(string.Empty);
            }

            if (Application.isPlaying)
            {
                Destroy(this);
            }
            else
            {
                DestroyImmediate(this);
            }
        }

        private void Update()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            if (mode != PrototypeGrowthModifiers.Mode.B)
            {
                return;
            }

            if (combat == null || PrototypeGrowthFlow.ActiveMode != PrototypeGrowthModifiers.Mode.B)
            {
                return;
            }

            // 每帧只算一次距离，同时给下面的工作台触发与提示刷新复用
            bool near = IsBoatNearWorkbench();

            if (RunBuffPanel.IsOpen || BoatWorkbenchUI.IsOpen)
            {
                RefreshHint(near);
                return;
            }

            if (!near)
            {
                workbenchOpenedThisVisit = false;
            }
            else if (!workbenchOpenedThisVisit && PrototypeGrowthFlow.Parts > 0)
            {
                // 本趟停靠只尝试打开一次；离开半径后重置，允许下次再来
                workbenchOpenedThisVisit = true;

                // 先廉价检查是否还有可强化项（不分配列表），全部满级时直接跳过
                if (HasAvailableOption())
                {
                    List<GrowthOption> options = PrototypeGrowthFlow.DrawAvailableOptions();

                    if (options.Count > 0)
                    {
                        ShowWorkbenchChoice(options);
                    }
                }
            }

            RefreshHint(near);
        }

        private void OnDestroy()
        {
            DestroyWorkbenchResources();
        }

        private bool IsBoatNearWorkbench()
        {
            if (combat == null || !hasWorkbenchPosition)
            {
                return false;
            }

            Transform boat = combat.BoatTransform;

            if (boat == null)
            {
                return false;
            }

            float dx = boat.position.x - workbenchPosition.x;
            float dz = boat.position.z - workbenchPosition.z;
            return dx * dx + dz * dz <= WorkbenchInteractRadius * WorkbenchInteractRadius;
        }

        private void ResolveWorkbenchPosition()
        {
            PrototypeBattleExitGate gate = UnityEngine.Object.FindFirstObjectByType<PrototypeBattleExitGate>(
                FindObjectsInactive.Include);

            if (gate != null)
            {
                Vector3 gateAnchor = gate.AnchorPosition;
                Transform boat = combat != null ? combat.BoatTransform : null;

                if (boat != null)
                {
                    // 工作台摆在出口锚点背离船起始位置的一侧 [PLACEHOLDER]：
                    // 船从起点开来会先经过工作台，再进港口出口圈，
                    // 避免「进港口触发工作台面板 + 出口同时倒计时」。
                    Vector3 dir = boat.position - gateAnchor;
                    dir.y = 0f;

                    if (dir.magnitude < 0.01f)
                    {
                        dir = Vector3.right;
                    }
                    else
                    {
                        dir.Normalize();
                    }

                    workbenchPosition = gateAnchor + dir * WorkbenchOffsetFromGate;
                }
                else
                {
                    // 没有船物体时退回出口锚点本身
                    workbenchPosition = gateAnchor;
                }

                hasWorkbenchPosition = true;
                return;
            }

            if (combat != null)
            {
                Transform boat = combat.BoatTransform;
                workbenchPosition = boat != null ? boat.position : combat.transform.position;
                hasWorkbenchPosition = true;
            }
        }

        private void BuildWorkbenchMarker()
        {
            if (workbenchMarker != null || !hasWorkbenchPosition)
            {
                return;
            }

            workbenchMarker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            workbenchMarker.name = "PrototypeBoatWorkbench";
            workbenchMarker.transform.position = workbenchPosition + Vector3.up * (WorkbenchMarkerSize * 0.5f);
            workbenchMarker.transform.localScale =
                new Vector3(WorkbenchMarkerSize * 2f, WorkbenchMarkerSize, WorkbenchMarkerSize);

            // 纯视觉标记：去掉碰撞体，避免影响船的物理 / 射线
            Collider col = workbenchMarker.GetComponent<Collider>();

            if (col != null)
            {
                Destroy(col);
            }

            Renderer markerRenderer = workbenchMarker.GetComponent<Renderer>();

            if (markerRenderer != null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");

                if (shader != null)
                {
                    workbenchMaterial = new Material(shader);
                    workbenchMaterial.color = new Color(0.85f, 0.65f, 0.35f, 1f);
                    markerRenderer.sharedMaterial = workbenchMaterial;
                }
            }
        }

        private void DestroyWorkbenchResources()
        {
            if (workbenchMarker != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(workbenchMarker);
                }
                else
                {
                    DestroyImmediate(workbenchMarker);
                }

                workbenchMarker = null;
            }

            if (workbenchMaterial != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(workbenchMaterial);
                }
                else
                {
                    DestroyImmediate(workbenchMaterial);
                }

                workbenchMaterial = null;
            }
        }

        private void SetHintCached(string hint, int parts, int state)
        {
            if (parts == lastHintParts && state == lastHintState)
            {
                return;
            }

            lastHintParts = parts;
            lastHintState = state;

            if (hud != null)
            {
                hud.SetGrowthHint(hint);
            }
        }

        private void RestoreCursorLock(bool previousLock, PrototypeGrowthModifiers.Mode runMode)
        {
            // 面板是「出海途中关掉」还是「随出海结束被强制关掉」：
            // OnRunEnded 会先把 ActiveMode 置 Off，再由 ExitBattle 自己负责解锁光标；
            // 这里只在对应方案仍在进行中时才还原鼠标锁，避免回岛后把光标又锁回去。
            if (PrototypeGrowthModifiers.ActiveMode != runMode)
            {
                return;
            }

            if (motor != null && motor.CursorLocked != previousLock)
            {
                motor.SetCursorLocked(previousLock);
            }
        }
    }
}
