using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Yujian.Prototype;
using Yujian.Save;

namespace Yujian.Tests
{
    /// <summary>
    /// 出海成长（2026-12-17）：目录抽选、局内状态、永久强化、加成倍率与两套流程的纯逻辑测试。
    /// 全程打开 SuppressUiForTests，不创建任何 UI；静态状态在每个用例前后由 ResetForTests 复位。
    /// </summary>
    public class PrototypeGrowthTests : WhiteBoxTestBase
    {
        [SetUp]
        public void ResetGrowthState()
        {
            PrototypeGrowthFlow.ResetForTests();
            PrototypeGrowthFlow.SuppressUiForTests = true;
        }

        [TearDown]
        public void CleanUpGrowthState()
        {
            PrototypeGrowthFlow.ResetForTests();
        }

        // ---------- 目录 ----------

        [Test]
        public void Catalog_HasSixOptions_TwoPerCategory_WithUniqueKnownIds()
        {
            IReadOnlyList<GrowthOption> all = PrototypeGrowthCatalog.All;

            Assert.That(all, Is.Not.Null);
            Assert.That(all.Count, Is.EqualTo(6));

            int hook = 0;
            int net = 0;
            int boat = 0;
            HashSet<string> ids = new HashSet<string>();

            for (int i = 0; i < all.Count; i++)
            {
                GrowthOption option = all[i];

                Assert.That(option, Is.Not.Null, $"第 {i} 项为空");
                Assert.That(option.id, Is.Not.Null);
                Assert.That(option.id, Is.Not.Empty);
                Assert.That(ids.Add(option.id), Is.True, $"ID 重复：{option.id}");
                Assert.That(option.label, Is.Not.Null);
                Assert.That(option.label, Is.Not.Empty);
                Assert.That(option.maxStacks, Is.EqualTo(PrototypeGrowthCatalog.DefaultMaxStacks));

                switch (option.category)
                {
                    case GrowthCategory.Hook: hook++; break;
                    case GrowthCategory.Net: net++; break;
                    case GrowthCategory.Boat: boat++; break;
                    default: Assert.Fail($"未知类别：{option.category}"); break;
                }

                Assert.That(PrototypeGrowthCatalog.TryGet(option.id, out GrowthOption found), Is.True);
                Assert.That(found, Is.SameAs(option));
            }

            Assert.That(hook, Is.EqualTo(2));
            Assert.That(net, Is.EqualTo(2));
            Assert.That(boat, Is.EqualTo(2));
            Assert.That(ids, Is.EquivalentTo(new[]
            {
                PrototypeGrowthCatalog.HookHoldTimeId,
                PrototypeGrowthCatalog.RevolutionDamageId,
                PrototypeGrowthCatalog.NetRadiusId,
                PrototypeGrowthCatalog.NetRetractSpeedId,
                PrototypeGrowthCatalog.BoatSpeedId,
                PrototypeGrowthCatalog.BoatTurnId,
            }));

            Assert.That(PrototypeGrowthCatalog.TryGet("not_an_option", out GrowthOption missing), Is.False);
            Assert.That(missing, Is.Null);
        }

        [Test]
        public void DrawCrossCategory_NullFilter_ReturnsThreeDistinctCategories()
        {
            for (int run = 0; run < 10; run++)
            {
                List<GrowthOption> drawn = PrototypeGrowthCatalog.DrawCrossCategory(null);

                Assert.That(drawn, Is.Not.Null);
                Assert.That(drawn.Count, Is.EqualTo(3), $"第 {run} 次抽取数量不对");

                HashSet<GrowthCategory> categories = new HashSet<GrowthCategory>();

                for (int i = 0; i < drawn.Count; i++)
                {
                    Assert.That(drawn[i], Is.Not.Null);
                    Assert.That(categories.Add(drawn[i].category), Is.True,
                        $"第 {run} 次抽到重复类别 {drawn[i].category}");
                }

                Assert.That(categories, Is.EquivalentTo(new[]
                {
                    GrowthCategory.Hook,
                    GrowthCategory.Net,
                    GrowthCategory.Boat,
                }));
            }
        }

        [Test]
        public void DrawCrossCategory_RespectsCanOfferFilter()
        {
            List<GrowthOption> withoutNet = PrototypeGrowthCatalog.DrawCrossCategory(
                option => option.category != GrowthCategory.Net);

            Assert.That(withoutNet.Count, Is.EqualTo(2), "渔网类全部被过滤时应只剩两条");
            HashSet<GrowthCategory> categories = new HashSet<GrowthCategory>();

            for (int i = 0; i < withoutNet.Count; i++)
            {
                Assert.That(withoutNet[i].category, Is.Not.EqualTo(GrowthCategory.Net));
                categories.Add(withoutNet[i].category);
            }

            Assert.That(categories, Is.EquivalentTo(new[] { GrowthCategory.Hook, GrowthCategory.Boat }));

            for (int run = 0; run < 10; run++)
            {
                List<GrowthOption> noHookHold = PrototypeGrowthCatalog.DrawCrossCategory(
                    option => option.id != PrototypeGrowthCatalog.HookHoldTimeId);

                Assert.That(noHookHold.Count, Is.EqualTo(3));

                for (int i = 0; i < noHookHold.Count; i++)
                {
                    Assert.That(noHookHold[i].id, Is.Not.EqualTo(PrototypeGrowthCatalog.HookHoldTimeId));
                }

                GrowthOption hookOption = noHookHold.Find(o => o.category == GrowthCategory.Hook);
                Assert.That(hookOption, Is.Not.Null);
                Assert.That(hookOption.id, Is.EqualTo(PrototypeGrowthCatalog.RevolutionDamageId));
            }

            Assert.That(PrototypeGrowthCatalog.DrawCrossCategory(_ => false), Is.Empty);
        }

        [Test]
        public void Labels_FormatOptionIncludesCategoryAndLabel()
        {
            Assert.That(PrototypeGrowthCatalog.TryGet(
                PrototypeGrowthCatalog.HookHoldTimeId, out GrowthOption hook), Is.True);

            string label = PrototypeGrowthCatalog.FormatOptionLabel(hook);

            Assert.That(label, Does.Contain("钩爪"));
            Assert.That(label, Does.Contain(hook.label));
            Assert.That(label, Is.EqualTo($"【钩爪】{hook.label}"));

            Assert.That(PrototypeGrowthCatalog.CategoryLabel(GrowthCategory.Hook), Is.EqualTo("钩爪"));
            Assert.That(PrototypeGrowthCatalog.CategoryLabel(GrowthCategory.Net), Is.EqualTo("渔网"));
            Assert.That(PrototypeGrowthCatalog.CategoryLabel(GrowthCategory.Boat), Is.EqualTo("船"));
            Assert.That(PrototypeGrowthCatalog.CategoryLabel((GrowthCategory)99), Is.Empty);
            Assert.That(PrototypeGrowthCatalog.FormatOptionLabel(null), Is.Empty);
        }

        // ---------- 局内状态 ----------

        [Test]
        public void RunState_BeginRun_ActivatesAndClearsPreviousRun()
        {
            PrototypeRunState.Current.active = false;
            PrototypeRunState.Current.triggersDone = 2;
            PrototypeRunState.Current.smashedCount = 4;
            PrototypeRunState.Current.collectedUnits = 9;
            Assert.That(PrototypeRunState.AddOrStack(
                "hook_hold_time", "钩住时间 +20%", 0.2f, 3), Is.True);

            PrototypeRunState.BeginRun();

            Assert.That(PrototypeRunState.Current.active, Is.True);
            Assert.That(PrototypeRunState.Current.buffs, Is.Empty);
            Assert.That(PrototypeRunState.Current.triggersDone, Is.EqualTo(0));
            Assert.That(PrototypeRunState.Current.smashedCount, Is.EqualTo(0));
            Assert.That(PrototypeRunState.Current.collectedUnits, Is.EqualTo(0));
        }

        [Test]
        public void RunState_AddOrStack_StacksToMaxThenRejects()
        {
            Assert.That(PrototypeRunState.GetStacks("unknown"), Is.EqualTo(0));
            Assert.That(PrototypeRunState.GetStacks(null), Is.EqualTo(0));
            Assert.That(PrototypeRunState.GetStacks(string.Empty), Is.EqualTo(0));
            Assert.That(PrototypeRunState.AddOrStack(string.Empty, "x", 1f, 3), Is.False);

            Assert.That(PrototypeRunState.AddOrStack(
                "hook_hold_time", "钩住时间 +20%", 0.2f, 3), Is.True);
            Assert.That(PrototypeRunState.GetStacks("hook_hold_time"), Is.EqualTo(1));
            Assert.That(PrototypeRunState.Current.buffs.Count, Is.EqualTo(1));
            Assert.That(PrototypeRunState.Current.buffs[0].label, Is.EqualTo("钩住时间 +20%"));
            Assert.That(PrototypeRunState.Current.buffs[0].value, Is.EqualTo(0.2f).Within(1e-6f));

            Assert.That(PrototypeRunState.AddOrStack(
                "hook_hold_time", "钩住时间 +20%", 0.2f, 3), Is.True);
            Assert.That(PrototypeRunState.AddOrStack(
                "hook_hold_time", "钩住时间 +20%", 0.2f, 3), Is.True);
            Assert.That(PrototypeRunState.GetStacks("hook_hold_time"), Is.EqualTo(3));
            Assert.That(PrototypeRunState.Current.buffs.Count, Is.EqualTo(1));

            Assert.That(PrototypeRunState.AddOrStack(
                "hook_hold_time", "钩住时间 +20%", 0.2f, 3), Is.False);
            Assert.That(PrototypeRunState.GetStacks("hook_hold_time"), Is.EqualTo(3),
                "超过上限后层数不应继续增加");
            Assert.That(PrototypeRunState.Current.buffs.Count, Is.EqualTo(1));

            PrototypeRunState.Current.active = true;
            PrototypeRunState.ClearAfterSettlement();

            Assert.That(PrototypeRunState.Current.active, Is.False);
            Assert.That(PrototypeRunState.Current.buffs, Is.Empty);
        }

        // ---------- 永久强化 ----------

        [Test]
        public void BoatGrowth_AddLevel_ReachesMaxThenRejects()
        {
            Assert.That(BoatGrowth.GetLevel("unknown"), Is.EqualTo(0));
            Assert.That(BoatGrowth.GetLevel(null), Is.EqualTo(0));
            Assert.That(BoatGrowth.GetLevel(string.Empty), Is.EqualTo(0));
            Assert.That(BoatGrowth.AddLevel(string.Empty, 3), Is.False);
            Assert.That(BoatGrowth.AddLevel(null, 3), Is.False);

            Assert.That(BoatGrowth.AddLevel("boat_speed", 3), Is.True);
            Assert.That(BoatGrowth.AddLevel("boat_speed", 3), Is.True);
            Assert.That(BoatGrowth.AddLevel("boat_speed", 3), Is.True);
            Assert.That(BoatGrowth.GetLevel("boat_speed"), Is.EqualTo(3));

            Assert.That(BoatGrowth.AddLevel("boat_speed", 3), Is.False, "到达上限后应返回 false");
            Assert.That(BoatGrowth.GetLevel("boat_speed"), Is.EqualTo(3));

            BoatGrowth.Clear();

            Assert.That(BoatGrowth.GetLevel("boat_speed"), Is.EqualTo(0));
            Assert.That(BoatGrowth.Snapshot(), Is.Empty);
        }

        [Test]
        public void BoatGrowth_Snapshot_FiltersNonPositiveAndSortsOrdinal()
        {
            Assert.That(BoatGrowth.Snapshot(), Is.Empty);

            Assert.That(BoatGrowth.AddLevel("b", 3), Is.True);
            Assert.That(BoatGrowth.AddLevel("A", 3), Is.True);
            Assert.That(BoatGrowth.AddLevel("B", 3), Is.True);
            Assert.That(BoatGrowth.AddLevel("B", 3), Is.True);
            Assert.That(BoatGrowth.AddLevel("a", 3), Is.True);

            // 直接塞入非正层数，验证 Snapshot 会把它们过滤掉
            FieldInfo levelsField = typeof(BoatGrowth).GetField(
                "levels", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(levelsField, Is.Not.Null, "BoatGrowth.levels 字段不存在");
            Dictionary<string, int> levels = (Dictionary<string, int>)levelsField.GetValue(null);
            levels["zero"] = 0;
            levels["negative"] = -2;

            List<BoatGrowthEntry> snapshot = BoatGrowth.Snapshot();

            Assert.That(snapshot.Count, Is.EqualTo(4));
            Assert.That(snapshot[0].id, Is.EqualTo("A"), "应按 ordinal 排序（大写在小写前）");
            Assert.That(snapshot[0].level, Is.EqualTo(1));
            Assert.That(snapshot[1].id, Is.EqualTo("B"));
            Assert.That(snapshot[1].level, Is.EqualTo(2));
            Assert.That(snapshot[2].id, Is.EqualTo("a"));
            Assert.That(snapshot[2].level, Is.EqualTo(1));
            Assert.That(snapshot[3].id, Is.EqualTo("b"));
            Assert.That(snapshot[3].level, Is.EqualTo(1));
        }

        [Test]
        public void BoatGrowth_RestoreFromSave_FiltersInvalidAndKeepsMaxDuplicate()
        {
            Assert.That(BoatGrowth.AddLevel("boat_turn", 3), Is.True);

            List<BoatGrowthEntry> entries = new List<BoatGrowthEntry>
            {
                null,
                new BoatGrowthEntry { id = null, level = 2 },
                new BoatGrowthEntry { id = string.Empty, level = 2 },
                new BoatGrowthEntry { id = "hook_hold_time", level = 0 },
                new BoatGrowthEntry { id = "net_radius", level = -3 },
                new BoatGrowthEntry { id = "boat_speed", level = 2 },
                new BoatGrowthEntry { id = "boat_speed", level = 5 },
                new BoatGrowthEntry { id = "boat_speed", level = 1 },
                new BoatGrowthEntry { id = "net_radius", level = 3 },
            };

            BoatGrowth.RestoreFromSave(entries);

            Assert.That(BoatGrowth.GetLevel("boat_turn"), Is.EqualTo(0), "恢复前应清空旧数据");
            Assert.That(BoatGrowth.GetLevel("hook_hold_time"), Is.EqualTo(0), "level <= 0 应跳过");
            Assert.That(BoatGrowth.GetLevel("boat_speed"),
                Is.EqualTo(PrototypeGrowthCatalog.DefaultMaxStacks),
                "重复 ID 取最大值后应夹到目录上限（level 5 → 3）");
            Assert.That(BoatGrowth.GetLevel("net_radius"), Is.EqualTo(3));
            Assert.That(BoatGrowth.GetLevel(string.Empty), Is.EqualTo(0));
            Assert.That(BoatGrowth.Snapshot().Count, Is.EqualTo(2),
                "空 ID / 非正层数的条目不应进入快照");

            BoatGrowth.RestoreFromSave(null);

            Assert.That(BoatGrowth.GetLevel("boat_speed"), Is.EqualTo(0));
            Assert.That(BoatGrowth.GetLevel("net_radius"), Is.EqualTo(0));
            Assert.That(BoatGrowth.Snapshot(), Is.Empty);
        }

        [Test]
        public void BoatGrowth_RestoreFromSave_ClampsKnownIdsAndKeepsUnknownIds()
        {
            List<BoatGrowthEntry> entries = new List<BoatGrowthEntry>
            {
                new BoatGrowthEntry { id = PrototypeGrowthCatalog.HookHoldTimeId, level = 99 },
                new BoatGrowthEntry { id = PrototypeGrowthCatalog.BoatSpeedId, level = 2 },
                new BoatGrowthEntry { id = "future_option_from_newer_version", level = 7 },
            };

            BoatGrowth.RestoreFromSave(entries);

            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.HookHoldTimeId),
                Is.EqualTo(PrototypeGrowthCatalog.DefaultMaxStacks), "超过上限的已知 ID 应夹到 maxStacks");
            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.BoatSpeedId), Is.EqualTo(2),
                "未超上限的已知 ID 保持原值");
            Assert.That(BoatGrowth.GetLevel("future_option_from_newer_version"), Is.EqualTo(7),
                "目录里不认识的 ID 应原样保留（前向兼容）");
            Assert.That(BoatGrowth.Snapshot().Count, Is.EqualTo(3));
        }

        // ---------- 加成倍率 ----------

        [Test]
        public void Modifiers_Off_IgnoresRunAndPermanentStacks()
        {
            AddRunStacks(PrototypeGrowthCatalog.HookHoldTimeId, 3);
            AddRunStacks(PrototypeGrowthCatalog.RevolutionDamageId, 3);
            AddRunStacks(PrototypeGrowthCatalog.NetRadiusId, 3);
            AddRunStacks(PrototypeGrowthCatalog.NetRetractSpeedId, 3);
            AddRunStacks(PrototypeGrowthCatalog.BoatSpeedId, 3);
            AddRunStacks(PrototypeGrowthCatalog.BoatTurnId, 3);

            Assert.That(BoatGrowth.AddLevel(PrototypeGrowthCatalog.HookHoldTimeId, 3), Is.True);
            Assert.That(BoatGrowth.AddLevel(PrototypeGrowthCatalog.BoatSpeedId, 3), Is.True);

            PrototypeGrowthModifiers.SetMode(PrototypeGrowthModifiers.Mode.Off);

            Assert.That(PrototypeGrowthModifiers.GetStacks(PrototypeGrowthCatalog.HookHoldTimeId),
                Is.EqualTo(0));
            Assert.That(PrototypeGrowthModifiers.HookHoldTimeScale, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(PrototypeGrowthModifiers.StaminaDecayScale, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(PrototypeGrowthModifiers.RevolutionDamageScale, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(PrototypeGrowthModifiers.NetRadiusBonus, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(PrototypeGrowthModifiers.NetRetractSpeedScale, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(PrototypeGrowthModifiers.BoatSpeedScale, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(PrototypeGrowthModifiers.BoatTurnScale, Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void Modifiers_ModeA_ReadsRunStacksWithPerStackConstants()
        {
            AddRunStacks(PrototypeGrowthCatalog.HookHoldTimeId, 2);
            AddRunStacks(PrototypeGrowthCatalog.RevolutionDamageId, 3);
            AddRunStacks(PrototypeGrowthCatalog.NetRadiusId, 2);
            AddRunStacks(PrototypeGrowthCatalog.NetRetractSpeedId, 3);
            AddRunStacks(PrototypeGrowthCatalog.BoatSpeedId, 1);
            AddRunStacks(PrototypeGrowthCatalog.BoatTurnId, 2);

            PrototypeGrowthModifiers.SetMode(PrototypeGrowthModifiers.Mode.A);

            Assert.That(PrototypeGrowthModifiers.GetStacks(PrototypeGrowthCatalog.HookHoldTimeId),
                Is.EqualTo(2));
            Assert.That(PrototypeGrowthModifiers.HookHoldTimeScale,
                Is.EqualTo(1f + 2 * PrototypeGrowthCatalog.HookHoldTimePerStack).Within(1e-5f));
            Assert.That(PrototypeGrowthModifiers.HookHoldTimeScale, Is.EqualTo(1.4f).Within(1e-5f));
            Assert.That(PrototypeGrowthModifiers.StaminaDecayScale,
                Is.EqualTo(1f / 1.4f).Within(1e-5f));
            Assert.That(PrototypeGrowthModifiers.RevolutionDamageScale,
                Is.EqualTo(1f + 3 * PrototypeGrowthCatalog.RevolutionDamagePerStack).Within(1e-5f));
            Assert.That(PrototypeGrowthModifiers.NetRadiusBonus,
                Is.EqualTo(2 * PrototypeGrowthCatalog.NetRadiusPerStack).Within(1e-5f));
            Assert.That(PrototypeGrowthModifiers.NetRetractSpeedScale,
                Is.EqualTo(1f + 3 * PrototypeGrowthCatalog.NetRetractSpeedPerStack).Within(1e-5f));
            Assert.That(PrototypeGrowthModifiers.BoatSpeedScale,
                Is.EqualTo(1f + 1 * PrototypeGrowthCatalog.BoatSpeedPerStack).Within(1e-5f));
            Assert.That(PrototypeGrowthModifiers.BoatSpeedScale, Is.EqualTo(1.15f).Within(1e-5f));
            Assert.That(PrototypeGrowthModifiers.BoatTurnScale,
                Is.EqualTo(1f + 2 * PrototypeGrowthCatalog.BoatTurnPerStack).Within(1e-5f));
        }

        [Test]
        public void Modifiers_ModeB_ReadsBoatGrowthNotRunState()
        {
            AddRunStacks(PrototypeGrowthCatalog.HookHoldTimeId, 3);

            PrototypeGrowthModifiers.SetMode(PrototypeGrowthModifiers.Mode.B);

            Assert.That(PrototypeGrowthModifiers.GetStacks(PrototypeGrowthCatalog.HookHoldTimeId),
                Is.EqualTo(0), "方案 B 不读 RunState");
            Assert.That(PrototypeGrowthModifiers.HookHoldTimeScale, Is.EqualTo(1f).Within(1e-5f));

            Assert.That(BoatGrowth.AddLevel(PrototypeGrowthCatalog.HookHoldTimeId, 3), Is.True);
            Assert.That(BoatGrowth.AddLevel(PrototypeGrowthCatalog.NetRadiusId, 3), Is.True);
            Assert.That(BoatGrowth.AddLevel(PrototypeGrowthCatalog.NetRadiusId, 3), Is.True);

            Assert.That(PrototypeGrowthModifiers.GetStacks(PrototypeGrowthCatalog.HookHoldTimeId),
                Is.EqualTo(1));
            Assert.That(PrototypeGrowthModifiers.HookHoldTimeScale,
                Is.EqualTo(1f + PrototypeGrowthCatalog.HookHoldTimePerStack).Within(1e-5f));
            Assert.That(PrototypeGrowthModifiers.NetRadiusBonus,
                Is.EqualTo(2 * PrototypeGrowthCatalog.NetRadiusPerStack).Within(1e-5f));
        }

        // ---------- 流程 A ----------

        [Test]
        public void FlowA_BeginRun_SetsModeAndActivatesRunState()
        {
            Assert.That(PrototypeGrowthModifiers.ActiveMode,
                Is.EqualTo(PrototypeGrowthModifiers.Mode.Off));
            Assert.That(PrototypeRunState.Current.active, Is.False);

            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.A);

            Assert.That(PrototypeGrowthFlow.ActiveMode,
                Is.EqualTo(PrototypeGrowthModifiers.Mode.A));
            Assert.That(PrototypeGrowthModifiers.ActiveMode,
                Is.EqualTo(PrototypeGrowthModifiers.Mode.A));
            Assert.That(PrototypeRunState.Current.active, Is.True);
        }

        [Test]
        public void FlowA_SmashTriggersChoiceAndCapsAtMaxTriggersPerRun()
        {
            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.A);

            for (int i = 0; i < 5; i++)
            {
                PrototypeGrowthFlow.NotifyEnemySmashed();
            }

            Assert.That(PrototypeRunState.Current.smashedCount, Is.EqualTo(5));
            Assert.That(PrototypeRunState.Current.triggersDone,
                Is.EqualTo(PrototypeGrowthCatalog.MaxTriggersPerRun));
            Assert.That(PrototypeGrowthFlow.TryTriggerChoice(GrowthChoiceSource.EnemySmashed), Is.False,
                "达到每趟上限后第 4 次触发应失败");
            Assert.That(PrototypeRunState.Current.triggersDone,
                Is.EqualTo(PrototypeGrowthCatalog.MaxTriggersPerRun));
        }

        [Test]
        public void FlowA_NetCatchTriggersOnlyAtThreshold()
        {
            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.A);

            PrototypeGrowthFlow.NotifyNetCatch(PrototypeGrowthCatalog.NetCatchTriggerMin - 1);
            Assert.That(PrototypeRunState.Current.triggersDone, Is.EqualTo(0), "未达到阈值不应触发");

            PrototypeGrowthFlow.NotifyNetCatch(PrototypeGrowthCatalog.NetCatchTriggerMin);
            Assert.That(PrototypeRunState.Current.triggersDone, Is.EqualTo(1));
        }

        [Test]
        public void FlowA_ApplyOption_StacksRunStateAndRejectsUnknownId()
        {
            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.A);

            Assert.That(PrototypeGrowthFlow.ApplyOption(PrototypeGrowthCatalog.HookHoldTimeId), Is.True);
            Assert.That(PrototypeRunState.GetStacks(PrototypeGrowthCatalog.HookHoldTimeId),
                Is.EqualTo(1));
            Assert.That(PrototypeGrowthModifiers.HookHoldTimeScale, Is.GreaterThan(1f));
            Assert.That(PrototypeGrowthModifiers.HookHoldTimeScale, Is.EqualTo(1.2f).Within(1e-5f));

            Assert.That(PrototypeGrowthFlow.ApplyOption("does_not_exist"), Is.False);
            Assert.That(PrototypeRunState.Current.buffs.Count, Is.EqualTo(1));
            Assert.That(PrototypeRunState.GetStacks("does_not_exist"), Is.EqualTo(0));
        }

        [Test]
        public void FlowA_Settlement_WaitsForConfirmBeforeClearingBuffs()
        {
            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.A);
            PrototypeGrowthFlow.OnRunEnding(120);
            PrototypeGrowthFlow.NotifyEnemySmashed();
            Assert.That(PrototypeGrowthFlow.ApplyOption(PrototypeGrowthCatalog.HookHoldTimeId), Is.True);

            PrototypeGrowthFlow.OnRunEnded();

            Assert.That(PrototypeGrowthFlow.SettlementPending, Is.True);
            Assert.That(PrototypeGrowthFlow.ActiveMode,
                Is.EqualTo(PrototypeGrowthModifiers.Mode.Off));
            Assert.That(PrototypeRunState.Current.buffs, Is.Not.Empty, "确认之前本趟强化必须保留");
            Assert.That(PrototypeRunState.Current.active, Is.True, "确认之前局内状态还未清空");

            string body = PrototypeGrowthFlow.BuildSettlementBody();
            Assert.That(body, Does.Contain("垃圾带回：120"));
            Assert.That(body, Does.Contain("击碎聚合体：1"));
            Assert.That(body, Does.Contain("钩住时间 +20% ×1"));

            PrototypeGrowthFlow.ConfirmSettlement();

            Assert.That(PrototypeGrowthFlow.SettlementPending, Is.False);
            Assert.That(PrototypeRunState.Current.active, Is.False);
            Assert.That(PrototypeRunState.Current.buffs, Is.Empty);

            Assert.DoesNotThrow(() => PrototypeGrowthFlow.ConfirmSettlement());
            Assert.That(PrototypeGrowthFlow.SettlementPending, Is.False);
            Assert.That(PrototypeRunState.Current.buffs, Is.Empty);
        }

        [Test]
        public void FlowA_NewRunAfterSettlement_StartsClean()
        {
            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.A);
            PrototypeGrowthFlow.NotifyEnemySmashed();
            PrototypeGrowthFlow.NotifyEnemySmashed();
            Assert.That(PrototypeGrowthFlow.ApplyOption(PrototypeGrowthCatalog.BoatSpeedId), Is.True);
            PrototypeGrowthFlow.OnRunEnded();
            PrototypeGrowthFlow.ConfirmSettlement();

            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.A);

            Assert.That(PrototypeRunState.Current.triggersDone, Is.EqualTo(0));
            Assert.That(PrototypeRunState.Current.buffs, Is.Empty);
            Assert.That(PrototypeRunState.Current.active, Is.True);
            Assert.That(PrototypeGrowthFlow.SettlementPending, Is.False);
        }

        [Test]
        public void FlowA_BeginRunDuringActiveRun_ResetsDirtyState()
        {
            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.A);
            PrototypeGrowthFlow.OnRunEnding(45);
            PrototypeGrowthFlow.NotifyEnemySmashed();
            PrototypeGrowthFlow.NotifyEnemySmashed();
            Assert.That(PrototypeGrowthFlow.ApplyOption(PrototypeGrowthCatalog.HookHoldTimeId), Is.True);
            Assert.That(PrototypeRunState.Current.buffs, Is.Not.Empty);
            Assert.That(PrototypeRunState.Current.triggersDone, Is.GreaterThan(0));

            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.A);

            Assert.That(PrototypeGrowthFlow.ActiveMode,
                Is.EqualTo(PrototypeGrowthModifiers.Mode.A));
            Assert.That(PrototypeGrowthFlow.SettlementPending, Is.False);
            Assert.That(PrototypeRunState.Current.active, Is.True);
            Assert.That(PrototypeRunState.Current.buffs, Is.Empty);
            Assert.That(PrototypeRunState.Current.triggersDone, Is.EqualTo(0));
            Assert.That(PrototypeRunState.Current.smashedCount, Is.EqualTo(0));
            Assert.That(PrototypeRunState.Current.collectedUnits, Is.EqualTo(0));
        }

        [Test]
        public void FlowA_HandleCombatDestroyed_ResetsRuntimeWithoutSettlement()
        {
            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.A);
            PrototypeGrowthFlow.NotifyEnemySmashed();
            Assert.That(PrototypeGrowthFlow.ApplyOption(PrototypeGrowthCatalog.HookHoldTimeId), Is.True);
            Assert.That(PrototypeGrowthFlow.ActiveMode,
                Is.EqualTo(PrototypeGrowthModifiers.Mode.A));

            Assert.DoesNotThrow(() => PrototypeGrowthFlow.HandleCombatDestroyed());

            Assert.That(PrototypeGrowthFlow.ActiveMode,
                Is.EqualTo(PrototypeGrowthModifiers.Mode.Off));
            Assert.That(PrototypeGrowthModifiers.ActiveMode,
                Is.EqualTo(PrototypeGrowthModifiers.Mode.Off));
            Assert.That(PrototypeGrowthFlow.SettlementPending, Is.False);
            Assert.That(PrototypeRunState.Current.buffs.Count, Is.EqualTo(0));
        }

        [Test]
        public void FlowA_ApplyOption_StopsAtMaxStacks()
        {
            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.A);

            for (int i = 0; i < PrototypeGrowthCatalog.DefaultMaxStacks; i++)
            {
                Assert.That(PrototypeGrowthFlow.ApplyOption(PrototypeGrowthCatalog.HookHoldTimeId),
                    Is.True, $"第 {i + 1} 层应成功");
            }

            Assert.That(PrototypeRunState.GetStacks(PrototypeGrowthCatalog.HookHoldTimeId),
                Is.EqualTo(PrototypeGrowthCatalog.DefaultMaxStacks));

            Assert.That(PrototypeGrowthFlow.ApplyOption(PrototypeGrowthCatalog.HookHoldTimeId),
                Is.False);
            Assert.That(PrototypeRunState.GetStacks(PrototypeGrowthCatalog.HookHoldTimeId),
                Is.EqualTo(PrototypeGrowthCatalog.DefaultMaxStacks));
        }

        // ---------- 流程 B ----------

        [Test]
        public void FlowB_PartsAccumulateFromSmashAndNetCatch()
        {
            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.B);
            Assert.That(PrototypeGrowthFlow.Parts, Is.EqualTo(0));

            PrototypeGrowthFlow.NotifyEnemySmashed();
            Assert.That(PrototypeGrowthFlow.Parts, Is.EqualTo(PrototypeGrowthCatalog.PartsPerSmash));

            PrototypeGrowthFlow.NotifyNetCatch(PrototypeGrowthCatalog.NetCatchTriggerMin);
            Assert.That(PrototypeGrowthFlow.Parts,
                Is.EqualTo(PrototypeGrowthCatalog.PartsPerSmash + PrototypeGrowthCatalog.NetCatchParts));

            int beforeSmallCatch = PrototypeGrowthFlow.Parts;
            PrototypeGrowthFlow.NotifyNetCatch(1);
            Assert.That(PrototypeGrowthFlow.Parts, Is.EqualTo(beforeSmallCatch),
                "未达到阈值的网不应给零件");
        }

        [Test]
        public void FlowB_ApplyOption_ConsumesPartAndStopsAtMaxWithoutConsuming()
        {
            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.B);
            PrototypeGrowthFlow.NotifyEnemySmashed();
            Assert.That(PrototypeGrowthFlow.Parts, Is.GreaterThan(0));

            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.B);
            Assert.That(PrototypeGrowthFlow.Parts, Is.EqualTo(0), "新一趟开始应清空零件");

            PrototypeGrowthFlow.NotifyEnemySmashed();
            int partsAfterFirstSmash = PrototypeGrowthFlow.Parts;

            Assert.That(PrototypeGrowthFlow.ApplyOption(PrototypeGrowthCatalog.BoatSpeedId), Is.True);
            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.BoatSpeedId), Is.EqualTo(1));
            Assert.That(PrototypeGrowthFlow.Parts, Is.EqualTo(partsAfterFirstSmash - 1));
            Assert.That(PrototypeGrowthFlow.ActiveMode,
                Is.EqualTo(PrototypeGrowthModifiers.Mode.B));

            // 继续攒零件升到满层
            for (int i = 0; i < 3; i++)
            {
                PrototypeGrowthFlow.NotifyEnemySmashed();
            }

            Assert.That(PrototypeGrowthFlow.ApplyOption(PrototypeGrowthCatalog.BoatSpeedId), Is.True);
            Assert.That(PrototypeGrowthFlow.ApplyOption(PrototypeGrowthCatalog.BoatSpeedId), Is.True);
            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.BoatSpeedId),
                Is.EqualTo(PrototypeGrowthCatalog.DefaultMaxStacks));

            int partsBeforeRejected = PrototypeGrowthFlow.Parts;
            Assert.That(partsBeforeRejected, Is.GreaterThan(0), "测试前提：应还有剩余零件");

            Assert.That(PrototypeGrowthFlow.ApplyOption(PrototypeGrowthCatalog.BoatSpeedId), Is.False,
                "超过上限应失败");
            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.BoatSpeedId),
                Is.EqualTo(PrototypeGrowthCatalog.DefaultMaxStacks));
            Assert.That(PrototypeGrowthFlow.Parts, Is.EqualTo(partsBeforeRejected),
                "失败不应消耗零件");
        }

        [Test]
        public void FlowB_HandleCombatDestroyed_ClearsPartsButKeepsPermanentGrowth()
        {
            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.B);
            PrototypeGrowthFlow.NotifyEnemySmashed();
            PrototypeGrowthFlow.NotifyEnemySmashed();
            Assert.That(PrototypeGrowthFlow.ApplyOption(PrototypeGrowthCatalog.BoatSpeedId), Is.True);
            Assert.That(BoatGrowth.AddLevel(PrototypeGrowthCatalog.BoatTurnId, 3), Is.True);
            Assert.That(PrototypeGrowthFlow.Parts, Is.GreaterThan(0), "前提：应还有未花掉的零件");
            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.BoatSpeedId), Is.EqualTo(1));

            Assert.DoesNotThrow(() => PrototypeGrowthFlow.HandleCombatDestroyed());

            Assert.That(PrototypeGrowthFlow.ActiveMode,
                Is.EqualTo(PrototypeGrowthModifiers.Mode.Off));
            Assert.That(PrototypeGrowthFlow.SettlementPending, Is.False);
            Assert.That(PrototypeGrowthFlow.Parts, Is.EqualTo(0));
            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.BoatSpeedId), Is.EqualTo(1),
                "战斗销毁不应清掉方案 B 的永久强化");
            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.BoatTurnId), Is.EqualTo(1),
                "战斗销毁不应清掉方案 B 的永久强化");
        }

        [Test]
        public void FlowB_PermanentGrowthSurvivesRunEndAndNextRun()
        {
            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.B);
            PrototypeGrowthFlow.NotifyEnemySmashed();
            Assert.That(PrototypeGrowthFlow.ApplyOption(PrototypeGrowthCatalog.BoatSpeedId), Is.True);

            PrototypeGrowthFlow.OnRunEnded();

            Assert.That(PrototypeGrowthFlow.ActiveMode,
                Is.EqualTo(PrototypeGrowthModifiers.Mode.Off));
            Assert.That(PrototypeGrowthFlow.Parts, Is.EqualTo(0));
            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.BoatSpeedId), Is.EqualTo(1),
                "方案 B 的永久强化回岛后必须保留");

            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.B);

            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.BoatSpeedId), Is.EqualTo(1));
            Assert.That(PrototypeGrowthModifiers.BoatSpeedScale, Is.EqualTo(1.15f).Within(1e-5f));

            PrototypeGrowthFlow.OnRunEnded();

            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.BoatSpeedId), Is.EqualTo(1),
                "再次结束出海也不应清掉永久强化");
            Assert.That(PrototypeGrowthFlow.ActiveMode,
                Is.EqualTo(PrototypeGrowthModifiers.Mode.Off));
        }

        private static void AddRunStacks(string id, int stacks)
        {
            Assert.That(PrototypeGrowthCatalog.TryGet(id, out GrowthOption option), Is.True,
                $"目录里找不到 {id}");

            for (int i = 0; i < stacks; i++)
            {
                Assert.That(PrototypeRunState.AddOrStack(
                    option.id, option.label, option.value, option.maxStacks), Is.True,
                    $"{id} 第 {i + 1} 层应能叠上");
            }
        }
    }
}
