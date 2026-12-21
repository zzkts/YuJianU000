using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Yujian.Player;
using Yujian.Prototype;

namespace Yujian.Tests
{
    /// <summary>
    /// 出海战斗「局内成长双模型」原型（2026-12-19）：
    ///   ① 箭箭剑式（本趟锁定流派，只出该流派强化）；
    ///   ② 吸血鬼幸存者式（三把钩爪武器各自冷却、自动出手）。
    ///
    /// 纯逻辑 + 组件白盒：不弹任何面板（SuppressUiForTests）、不开 Runner；
    /// 静态状态每个用例由 ResetForTests 复位，不依赖场景里有没有 PrototypeGrowthModel 物体。
    /// </summary>
    public class PrototypeGrowthModelTests : WhiteBoxTestBase
    {
        private const int StartMoney = 100000;

        [SetUp]
        public void SetUpModelState()
        {
            PrototypeGrowthModelFlow.ResetForTests();
            PrototypeGrowthModelFlow.SuppressUiForTests = true;

            PrototypeGrowthFlow.ResetForTests();
            PrototypeGrowthFlow.SuppressUiForTests = true;
        }

        [TearDown]
        public void TearDownModelState()
        {
            PrototypeGrowthModelFlow.ResetForTests();
            PrototypeGrowthFlow.ResetForTests();
        }

        private GameObject BuildLoadout(bool ownShock, bool ownStrike, bool ownSplit)
        {
            GameObject root = NewGameObject("GrowthModelTestRoot");
            PlayerCurrency currency = root.AddComponent<PlayerCurrency>();
            currency.AddMoney(StartMoney);

            PrototypeGrappleLoadout loadout = root.AddComponent<PrototypeGrappleLoadout>();
            loadout.Initialize(currency, null);

            if (ownShock)
            {
                Assert.IsTrue(loadout.TryPurchase(GrappleType.Shock), "测试前提：买震动型应成功");
            }

            if (ownStrike)
            {
                Assert.IsTrue(loadout.TryPurchase(GrappleType.Strike), "测试前提：买攻击型应成功");
            }

            if (ownSplit)
            {
                Assert.IsTrue(loadout.TryPurchase(GrappleType.Split), "测试前提：买分裂型应成功");
            }

            return root;
        }

        // ---------------- 开关 / 场景解析 ----------------

        [Test]
        public void ResolveSceneModel_NoComponent_ReturnsOff_AndOldFlowStillWorks()
        {
            Assert.That(PrototypeGrowthModelFlow.ResolveSceneModel(),
                Is.EqualTo(PrototypeGrowthModel.Model.Off),
                "场景里没有 PrototypeGrowthModel 组件 → Off");

            // Off 时旧 A/B 方案原样：A 下击碎一个聚合体 → 旧流程计数
            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.A);
            PrototypeGrowthFlow.NotifyEnemySmashed();

            Assert.That(PrototypeRunState.Current.triggersDone, Is.EqualTo(1),
                "模型 Off 时旧 A/B 触发不能被拦");
            Assert.That(PrototypeGrowthModelFlow.TriggersDone, Is.EqualTo(0),
                "模型 Off 时模型流程不应计数");
        }

        [Test]
        public void ResolveSceneModel_ComponentPresent_ReturnsConfiguredModel()
        {
            GameObject host = NewGameObject("PrototypeGrowthModel");
            PrototypeGrowthModel component = host.AddComponent<PrototypeGrowthModel>();
            component.SetModel(PrototypeGrowthModel.Model.Vampire);

            Assert.That(PrototypeGrowthModelFlow.ResolveSceneModel(),
                Is.EqualTo(PrototypeGrowthModel.Model.Vampire));

            component.SetModel(PrototypeGrowthModel.Model.ArrowRow);

            Assert.That(PrototypeGrowthModelFlow.ResolveSceneModel(),
                Is.EqualTo(PrototypeGrowthModel.Model.ArrowRow));
        }

        [Test]
        public void OffModel_IsInert_AndAllModifiersAreNeutral()
        {
            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.Off);

            Assert.IsFalse(PrototypeGrowthModelFlow.RunActive);
            Assert.IsFalse(PrototypeGrowthModelFlow.CanEarnChoice());
            PrototypeGrowthModelFlow.NotifyGarbageCollected(5000);
            Assert.AreEqual(1, PrototypeGrowthModelFlow.TaoHaiLevel, "模型 Off 时垃圾不涨讨海等级");
            Assert.AreEqual(0L, PrototypeGrowthModelFlow.GarbageProgress);
            Assert.AreEqual(0, PrototypeGrowthModelFlow.TriggersDone);
            Assert.IsFalse(PrototypeGrowthModelFlow.ApplyOption("arrow_shock_damage"));

            Assert.AreEqual(1f, PrototypeGrowthModelFlow.ShockTickDamageScale, 1e-5f);
            Assert.AreEqual(1f, PrototypeGrowthModelFlow.ShockTickIntervalScale, 1e-5f);
            Assert.AreEqual(1f, PrototypeGrowthModelFlow.GripDecayScale, 1e-5f);
            Assert.AreEqual(0f, PrototypeGrowthModelFlow.StrikeRevolutionBonus, 1e-5f);
            Assert.AreEqual(0, PrototypeGrowthModelFlow.StrikeGaugeStepsBonus);
            Assert.AreEqual(0f, PrototypeGrowthModelFlow.StrikeCritBonus, 1e-5f);
            Assert.AreEqual(0, PrototypeGrowthModelFlow.SplitHeadsBonus);
            Assert.AreEqual(1, PrototypeGrowthModelFlow.GetVampireWeaponLevel(GrappleType.Shock));
            Assert.AreEqual(1f, PrototypeGrowthModelFlow.GetVampireWeaponDamageMultiplier(GrappleType.Shock), 1e-5f);
            Assert.AreEqual(0, PrototypeGrowthModelFlow.GetExtraLootPerKill());
        }

        // ---------------- 目录 ----------------

        [Test]
        public void Catalog_ArrowRowHasNineOptions_ThreePerStream_UniqueIds()
        {
            GrowthModelOption[] all = PrototypeGrowthModelCatalog.ArrowRowOptions;

            Assert.AreEqual(9, all.Length);

            HashSet<string> ids = new HashSet<string>();

            for (int i = 0; i < all.Length; i++)
            {
                Assert.IsNotNull(all[i]);
                Assert.IsFalse(string.IsNullOrEmpty(all[i].id));
                Assert.IsFalse(string.IsNullOrEmpty(all[i].label));
                Assert.IsTrue(ids.Add(all[i].id), $"ID 重复：{all[i].id}");
                Assert.AreEqual(GrowthModelOptionKind.ArrowRowUpgrade, all[i].kind);
                Assert.AreEqual(PrototypeGrowthModelCatalog.ArrowRowMaxStacks, all[i].maxStacks);
                Assert.AreEqual(i, PrototypeGrowthModelCatalog.ArrowRowIndexOf(all[i].id));
            }

            foreach (GrappleType type in new[] { GrappleType.Shock, GrappleType.Strike, GrappleType.Split })
            {
                List<GrowthModelOption> options = PrototypeGrowthModelCatalog.GetArrowRowOptions(type);
                Assert.AreEqual(3, options.Count, $"{type} 应有 3 条专属强化");

                for (int i = 0; i < options.Count; i++)
                {
                    Assert.AreEqual(type, options[i].type);
                }
            }

            Assert.AreEqual(-1, PrototypeGrowthModelCatalog.ArrowRowIndexOf("not_an_option"));
            Assert.AreEqual(-1, PrototypeGrowthModelCatalog.ArrowRowIndexOf(null));
        }

        [Test]
        public void Catalog_VampireHasSevenOptions_ThreeWeaponsWithSevenStacks_CommonWithThree()
        {
            GrowthModelOption[] all = PrototypeGrowthModelCatalog.VampireOptions;

            Assert.AreEqual(7, all.Length);

            HashSet<string> ids = new HashSet<string>();
            int weaponCount = 0;
            int commonCount = 0;

            for (int i = 0; i < all.Length; i++)
            {
                Assert.IsFalse(string.IsNullOrEmpty(all[i].id));
                Assert.IsTrue(ids.Add(all[i].id), $"ID 重复：{all[i].id}");
                Assert.AreEqual(i, PrototypeGrowthModelCatalog.VampireIndexOf(all[i].id));

                if (all[i].kind == GrowthModelOptionKind.VampireWeapon)
                {
                    weaponCount++;
                    Assert.AreEqual(PrototypeGrowthModelCatalog.VampireMaxWeaponLevel - 1, all[i].maxStacks,
                        "武器 Lv.1–8 → 最多叠 7 层");
                }
                else
                {
                    commonCount++;
                    Assert.AreEqual(GrowthModelOptionKind.VampireCommon, all[i].kind);
                    Assert.AreEqual(PrototypeGrowthModelCatalog.VampireCommonMaxStacks, all[i].maxStacks);
                }
            }

            Assert.AreEqual(3, weaponCount);
            Assert.AreEqual(4, commonCount);
            Assert.AreEqual(PrototypeGrowthModelCatalog.VampWeaponShock, PrototypeGrowthModelCatalog.VampireWeaponOptionIndex(GrappleType.Shock));
            Assert.AreEqual(-1, PrototypeGrowthModelCatalog.VampireWeaponOptionIndex(GrappleType.None));
            Assert.AreEqual("【武器】震动型 升到 Lv.2",
                PrototypeGrowthModelCatalog.FormatOptionLabel(all[PrototypeGrowthModelCatalog.VampWeaponShock], 0));
            Assert.AreEqual("【通用】冷却 -10%",
                PrototypeGrowthModelCatalog.FormatOptionLabel(all[PrototypeGrowthModelCatalog.VampCooldownDown], 0));
        }

        // ---------------- 模型① 箭箭剑式 ----------------

        [Test]
        public void ArrowRow_SelectStream_TempUnlocksUnowned_AndAutoEquipsIntoSlotZero()
        {
            GameObject root = BuildLoadout(ownShock: true, ownStrike: true, ownSplit: false);
            PrototypeGrappleLoadout loadout = root.GetComponent<PrototypeGrappleLoadout>();

            // 2026-12-21：购买即自动安装（无换槽 UI）——最后一次购买的是攻击型，槽 1 应是它
            Assert.AreEqual(GrappleType.Strike, loadout.GetEquipped(0), "前提：最后购买的攻击型已自动装进槽 1");

            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.ArrowRow, loadout);

            Assert.IsFalse(PrototypeGrowthModelFlow.SelectStream(GrappleType.None), "空类型不能选");
            Assert.IsFalse(PrototypeGrowthModelFlow.HasLockedStream, "选失败不应锁定");

            // 2026-12-21：没买过的流派也能选 —— 本趟临时 Lv.1（回岛清空，不写存档）
            Assert.IsTrue(PrototypeGrowthModelFlow.SelectStream(GrappleType.Split),
                "未购买的流派也应可选（本趟临时 Lv.1）");
            Assert.IsTrue(PrototypeGrowthModelFlow.HasLockedStream);
            Assert.AreEqual(GrappleType.Split, PrototypeGrowthModelFlow.LockedStream);
            Assert.AreEqual(GrappleType.Split, loadout.GetEquipped(0), "选中后应自动装备到第 1 槽");
            Assert.IsTrue(loadout.IsOwned(GrappleType.Split), "本趟视为拥有");
            Assert.IsTrue(loadout.IsRunTemporary(GrappleType.Split), "标记为临时解锁");
            Assert.AreEqual(1, loadout.GetLevel(GrappleType.Split), "临时解锁按 Lv.1 生效");

            // 回岛清空临时解锁，永久购买的不受影响
            PrototypeGrowthModelFlow.HandleCombatDestroyed();

            Assert.IsFalse(loadout.IsRunTemporary(GrappleType.Split), "回岛后临时解锁应清掉");
            Assert.IsFalse(loadout.IsOwned(GrappleType.Split), "没买过的回岛后仍不拥有");
            Assert.AreEqual(0, loadout.GetLevel(GrappleType.Split));
            Assert.IsTrue(loadout.IsOwned(GrappleType.Shock), "原本拥有的不受影响");
            Assert.IsTrue(loadout.IsOwned(GrappleType.Strike), "原本拥有的不受影响");
        }

        [Test]
        public void ArrowRow_LockedStream_OnlyOffersItsOwnUpgrades_AndCapsAtThreeStacks()
        {
            GameObject root = BuildLoadout(true, true, true);
            PrototypeGrappleLoadout loadout = root.GetComponent<PrototypeGrappleLoadout>();

            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.ArrowRow, loadout);
            Assert.IsTrue(PrototypeGrowthModelFlow.SelectStream(GrappleType.Strike));

            List<GrowthModelOption> options = PrototypeGrowthModelFlow.DrawArrowRowUpgrades();
            Assert.AreEqual(3, options.Count, "攻击流应有 3 条专属强化");

            for (int i = 0; i < options.Count; i++)
            {
                Assert.AreEqual(GrappleType.Strike, options[i].type, "锁定后只应出该流派的强化");
            }

            Assert.IsFalse(PrototypeGrowthModelFlow.ApplyOption("arrow_shock_damage"), "跨流派选项应被拒绝");
            Assert.IsFalse(PrototypeGrowthModelFlow.ApplyOption("not_an_option"));
            Assert.IsFalse(PrototypeGrowthModelFlow.ApplyOption("vamp_cd_down"), "模型② 的选项应被拒绝");

            for (int i = 0; i < 3; i++)
            {
                Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("arrow_strike_damage"),
                    $"第 {i + 1} 层应能叠上");
            }

            Assert.AreEqual(3, PrototypeGrowthModelFlow.GetStacks("arrow_strike_damage"));
            Assert.IsFalse(PrototypeGrowthModelFlow.ApplyOption("arrow_strike_damage"), "到 3 层上限应失败");
            Assert.AreEqual(3, PrototypeGrowthModelFlow.GetStacks("arrow_strike_damage"));

            List<GrowthModelOption> afterMax = PrototypeGrowthModelFlow.DrawArrowRowUpgrades();
            Assert.AreEqual(2, afterMax.Count, "满层的选项不再出现在选项池里");

            for (int i = 0; i < afterMax.Count; i++)
            {
                Assert.AreNotEqual("arrow_strike_damage", afterMax[i].id);
            }
        }

        [Test]
        public void ArrowRow_Modifiers_ShockStream_ScalesTickIntervalAndGrip()
        {
            GameObject root = BuildLoadout(true, false, false);
            PrototypeGrappleLoadout loadout = root.GetComponent<PrototypeGrappleLoadout>();

            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.ArrowRow, loadout);
            Assert.IsTrue(PrototypeGrowthModelFlow.SelectStream(GrappleType.Shock));

            Assert.AreEqual(1.25f, PrototypeGrowthModelFlow.ShockTickDamageScale, 1e-4f, "选震动流基础 +25% tick");
            Assert.AreEqual(0f, PrototypeGrowthModelFlow.StrikeRevolutionBonus, 1e-5f, "锁了震动，攻击流加成应为 0");

            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("arrow_shock_damage"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("arrow_shock_damage"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("arrow_shock_freq"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("arrow_shock_grip"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("arrow_shock_grip"));

            Assert.AreEqual(1.75f, PrototypeGrowthModelFlow.ShockTickDamageScale, 1e-4f, "基础 +25% + 2 层 ×25% = +75%");
            Assert.AreEqual(0.85f, PrototypeGrowthModelFlow.ShockTickIntervalScale, 1e-4f, "×0.85/层 ×1");
            Assert.AreEqual(0.85f * 0.85f, PrototypeGrowthModelFlow.GripDecayScale, 1e-4f, "×0.85/层 ×2");
            Assert.AreEqual(0f, PrototypeGrowthModelFlow.StrikeRevolutionBonus, 1e-5f);
            Assert.AreEqual(0, PrototypeGrowthModelFlow.SplitHeadsBonus);
        }

        [Test]
        public void ArrowRow_Modifiers_StrikeStream_AddsRevolutionBonusGaugeStepsAndCrit()
        {
            GameObject root = BuildLoadout(true, true, true);
            PrototypeGrappleLoadout loadout = root.GetComponent<PrototypeGrappleLoadout>();

            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.ArrowRow, loadout);
            Assert.IsTrue(PrototypeGrowthModelFlow.SelectStream(GrappleType.Strike));

            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("arrow_strike_damage"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("arrow_strike_damage"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("arrow_strike_gauge"));

            for (int i = 0; i < 3; i++)
            {
                Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("arrow_strike_crit"));
            }

            Assert.AreEqual(0.40f, PrototypeGrowthModelFlow.StrikeRevolutionBonus, 1e-4f, "+20%/层 ×2");
            Assert.AreEqual(1, PrototypeGrowthModelFlow.StrikeGaugeStepsBonus, "+1 步/层 ×1");
            Assert.AreEqual(1.5f, PrototypeGrowthModelFlow.StrikeCritBonus, 1e-4f, "+0.5/层 ×3");
            Assert.AreEqual(1f, PrototypeGrowthModelFlow.ShockTickDamageScale, 1e-5f);
        }

        [Test]
        public void ArrowRow_Modifiers_SplitStream_HeadsPerHeadAndDecay()
        {
            GameObject root = BuildLoadout(true, true, true);
            PrototypeGrappleLoadout loadout = root.GetComponent<PrototypeGrappleLoadout>();

            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.ArrowRow, loadout);
            Assert.IsTrue(PrototypeGrowthModelFlow.SelectStream(GrappleType.Split));

            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("arrow_split_heads"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("arrow_split_heads"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("arrow_split_perhead"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("arrow_split_perhead"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("arrow_split_decay"));

            Assert.AreEqual(3, PrototypeGrowthModelFlow.SplitHeadsBonus, "基础 +1 钩头 + 1/层 ×2 = 3");
            Assert.AreEqual(0.04f, PrototypeGrowthModelFlow.SplitPerHeadBonus, 1e-4f, "+2%/层 ×2");
            Assert.AreEqual(0.07f, PrototypeGrowthModelFlow.SplitDecayBonus, 1e-4f, "+0.07/层 ×1");
        }

        [Test]
        public void ArrowRow_GarbageBar_NoTriggerCap_AndCombatDestroyedClearsRunState()
        {
            GameObject root = BuildLoadout(true, false, false);
            PrototypeGrappleLoadout loadout = root.GetComponent<PrototypeGrappleLoadout>();

            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.ArrowRow, loadout);
            Assert.AreEqual(1, PrototypeGrowthModelFlow.TaoHaiLevel, "新趟讨海等级从 1 起");

            // 2026-12-21：每趟三选一不再有次数上限（上限只由船体载重决定）。
            // 5000 垃圾累计可升 8 次（累计门槛 4924），剩余 76 计入下一档。
            PrototypeGrowthModelFlow.NotifyGarbageCollected(5000);

            Assert.AreEqual(8, PrototypeGrowthModelFlow.TriggersDone, "无次数上限：5000 垃圾应触发 8 次强化");
            Assert.AreEqual(9, PrototypeGrowthModelFlow.TaoHaiLevel, "8 次强化 = 讨海等级 Lv.9");
            Assert.AreEqual(76L, PrototypeGrowthModelFlow.GarbageProgress, "溢出 5000-4924=76 结转下一档");
            Assert.AreEqual(0, PrototypeGrowthModelFlow.PendingChoices, "Suppress 下队列应立即消费完");
            Assert.IsTrue(PrototypeGrowthModelFlow.CanEarnChoice(), "选项池没满就仍可继续赚强化");

            // 回岛/销毁清零
            PrototypeGrowthModelFlow.HandleCombatDestroyed();

            Assert.AreEqual(PrototypeGrowthModel.Model.Off, PrototypeGrowthModel.ActiveModel);
            Assert.IsFalse(PrototypeGrowthModelFlow.RunActive);
            Assert.AreEqual(0, PrototypeGrowthModelFlow.TriggersDone);
            Assert.AreEqual(1, PrototypeGrowthModelFlow.TaoHaiLevel, "回岛后讨海等级回到 1");
            Assert.AreEqual(0L, PrototypeGrowthModelFlow.GarbageProgress, "回岛后垃圾进度清零");
            Assert.AreEqual(0, PrototypeGrowthModelFlow.PendingChoices);
        }

        [Test]
        public void ArrowRow_NewRun_StartsClean()
        {
            GameObject root = BuildLoadout(true, false, false);
            PrototypeGrappleLoadout loadout = root.GetComponent<PrototypeGrappleLoadout>();

            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.ArrowRow, loadout);
            PrototypeGrowthModelFlow.NotifyGarbageCollected(50);
            Assert.Greater(PrototypeGrowthModelFlow.GarbageProgress, 0L);
            PrototypeGrowthModelFlow.SelectStream(GrappleType.Shock);
            PrototypeGrowthModelFlow.ApplyOption("arrow_shock_damage");

            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.ArrowRow, loadout);

            Assert.IsFalse(PrototypeGrowthModelFlow.HasLockedStream, "单局重开：流派重新选");
            Assert.AreEqual(0, PrototypeGrowthModelFlow.GetStacks("arrow_shock_damage"));
            Assert.AreEqual(0, PrototypeGrowthModelFlow.TriggersDone);
            Assert.AreEqual(1, PrototypeGrowthModelFlow.TaoHaiLevel, "单局重开：讨海等级回到 1");
            Assert.AreEqual(0L, PrototypeGrowthModelFlow.GarbageProgress, "单局重开：垃圾进度清零");
        }

        // ---------------- 流派选择即生效（2026-12-21） ----------------

        [Test]
        public void StreamChoiceLabels_DescribeEffects_AndMarkUnownedTemporary()
        {
            GameObject root = NewGameObject("StreamLabelRoot");
            PlayerCurrency currency = root.AddComponent<PlayerCurrency>();
            PrototypeGrappleLoadout loadout = root.AddComponent<PrototypeGrappleLoadout>();
            loadout.Initialize(currency, null);

            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.ArrowRow, loadout);
            string[] labels = PrototypeGrowthModelFlow.BuildStreamChoiceLabels();

            Assert.AreEqual(3, labels.Length, "流派三选一固定 3 个");
            StringAssert.Contains("震动流", labels[0]);
            StringAssert.Contains("攻击流", labels[1]);
            StringAssert.Contains("分裂流", labels[2]);

            for (int i = 0; i < labels.Length; i++)
            {
                StringAssert.Contains("未购买", labels[i], "没买过的流派应标注");
                StringAssert.Contains("临时 Lv.1", labels[i]);
                StringAssert.Contains("\n", labels[i], "标题与效果描述应分行");
            }

            StringAssert.Contains("持续伤害", labels[0]);
            StringAssert.Contains("累计槽", labels[0]);
            StringAssert.Contains("每 0.50 秒造成 62.5 点", labels[0], "震动流：Lv.1 每 0.5s 50×1.25=62.5 伤害");
            StringAssert.Contains("额外 +25%", labels[0], "震动流：选流派基础 +25% tick");
            StringAssert.Contains("震伤", labels[0], "应写清后续可强化项");

            StringAssert.Contains("所有伤害 +50%", labels[1], "攻击流：所有伤害 +50%");
            StringAssert.Contains("重击", labels[1]);
            StringAssert.Contains("每圈伤害", labels[1]);

            StringAssert.Contains("3 个钩头", labels[2], "分裂流：Lv.1 两个基础钩头 + 选中流派 +1 = 3 个");
            StringAssert.Contains("11.56%", labels[2], "分裂流：3 个头 5% 递减 = 11.56% 最大生命");

            // 买过的流派显示等级而不是「未购买」
            PrototypeGrappleLoadout owned = BuildLoadout(true, false, false).GetComponent<PrototypeGrappleLoadout>();
            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.ArrowRow, owned);
            string[] ownedLabels = PrototypeGrowthModelFlow.BuildStreamChoiceLabels();

            StringAssert.Contains("震动流 · Lv.1", ownedLabels[0]);
            Assert.IsFalse(ownedLabels[0].Contains("未购买"), "已购买的流派不应标未购买");
        }

        [Test]
        public void SelectStream_Shock_ImmediatelyEnablesTickDamage_AndClearsOnReturn()
        {
            GameObject root = NewGameObject("ShockStreamRoot");
            PlayerCurrency currency = root.AddComponent<PlayerCurrency>();
            PrototypeGrappleLoadout loadout = root.AddComponent<PrototypeGrappleLoadout>();
            loadout.Initialize(currency, null);

            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.ArrowRow, loadout);

            Assert.AreEqual(0f, loadout.GetShockTickDamage(), 1e-4f, "选流派前没装震动型，无 tick");
            Assert.IsTrue(PrototypeGrowthModelFlow.SelectStream(GrappleType.Shock));

            Assert.IsTrue(loadout.IsEquipped(GrappleType.Shock), "选震动流后应立刻装上");
            Assert.AreEqual(50f, loadout.GetShockTickDamage(), 1e-4f, "Lv.1 震动 tick = 50");
            Assert.AreEqual(0.5f, loadout.GetShockTickInterval(), 1e-4f, "Lv.1 tick 间隔 = 0.5s");

            // 回岛：临时解锁清掉，槽里的临时类型也清空
            PrototypeGrowthModelFlow.HandleCombatDestroyed();

            Assert.IsFalse(loadout.IsEquipped(GrappleType.Shock), "回岛后临时解锁的震动型不应还装在槽里");
            Assert.AreEqual(0f, loadout.GetShockTickDamage(), 1e-4f);
        }

        [Test]
        public void SelectStream_Strike_ImmediatelyGivesFiftyPercentHookDamageBonus()
        {
            GameObject root = BuildLoadout(true, true, true);
            PrototypeGrappleLoadout loadout = root.GetComponent<PrototypeGrappleLoadout>();

            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.ArrowRow, loadout);

            Assert.AreEqual(0f, PrototypeGrowthModelFlow.StrikeDamageBonus, 1e-5f, "没锁流派前无加成");

            Assert.IsTrue(PrototypeGrowthModelFlow.SelectStream(GrappleType.Shock));
            Assert.AreEqual(0f, PrototypeGrowthModelFlow.StrikeDamageBonus, 1e-5f, "锁震动流不给攻击流加成");

            PrototypeGrowthModelFlow.HandleCombatDestroyed();
            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.ArrowRow, loadout);
            Assert.IsTrue(PrototypeGrowthModelFlow.SelectStream(GrappleType.Strike));

            Assert.AreEqual(0.5f, PrototypeGrowthModelFlow.StrikeDamageBonus, 1e-5f,
                "锁攻击流立刻所有伤害 +50%");
            Assert.IsTrue(loadout.IsEquipped(GrappleType.Strike));

            PrototypeGrowthModelFlow.HandleCombatDestroyed();
            Assert.AreEqual(0f, PrototypeGrowthModelFlow.StrikeDamageBonus, 1e-5f, "回岛清零");

            // 模型② 不享受模型① 的流派基础加成
            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.Vampire);
            Assert.AreEqual(0f, PrototypeGrowthModelFlow.StrikeDamageBonus, 1e-5f);
        }

        [Test]
        public void SelectStream_Split_ImmediatelyGivesExtraHeadsAndPercentSmash()
        {
            GameObject root = NewGameObject("SplitStreamRoot");
            PlayerCurrency currency = root.AddComponent<PlayerCurrency>();
            PrototypeGrappleLoadout loadout = root.AddComponent<PrototypeGrappleLoadout>();
            loadout.Initialize(currency, null);

            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.ArrowRow, loadout);
            Assert.AreEqual(0, loadout.GetSplitHeadCount(), "选流派前没装分裂型");

            Assert.IsTrue(PrototypeGrowthModelFlow.SelectStream(GrappleType.Split));

            Assert.IsTrue(loadout.IsEquipped(GrappleType.Split));
            Assert.AreEqual(2, loadout.GetSplitHeadCount(), "Lv.1 分裂流立刻分 2 个钩头");
            Assert.AreEqual(0.0875f, loadout.GetSplitTotalPercent(), 1e-4f, "Lv.1 满槽重击基础 8.75%");
            Assert.AreEqual(1, PrototypeGrowthModelFlow.SplitHeadsBonus, "选中分裂流额外 +1 钩头");
            Assert.AreEqual(0.115625f, PrototypeGrappleLoadout.SplitTotalPercentAt(1, 1), 1e-5f,
                "带流派 +1 头后：3 个头 5% 递减 = 11.5625%");

            PrototypeGrowthModelFlow.HandleCombatDestroyed();

            Assert.IsFalse(loadout.IsEquipped(GrappleType.Split), "回岛后临时分裂型应清出槽位");
            Assert.AreEqual(0, loadout.GetSplitHeadCount());
        }

        // ---------------- 模型② 吸血鬼幸存者式 ----------------

        [Test]
        public void Vampire_Modifiers_WeaponLevelCooldownRangeDamageLoot()
        {
            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.Vampire);

            Assert.AreEqual(1, PrototypeGrowthModelFlow.GetVampireWeaponLevel(GrappleType.Shock));
            Assert.AreEqual(1f, PrototypeGrowthModelFlow.GetVampireWeaponDamageMultiplier(GrappleType.Shock), 1e-5f);
            Assert.AreEqual(PrototypeGrowthModelCatalog.VampireShockCooldown,
                PrototypeGrowthModelFlow.GetVampireCooldown(GrappleType.Shock), 1e-4f);
            Assert.AreEqual(PrototypeGrowthModelCatalog.VampireRange,
                PrototypeGrowthModelFlow.GetVampireRange(), 1e-4f);
            Assert.AreEqual(0, PrototypeGrowthModelFlow.GetExtraLootPerKill());

            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("vamp_weapon_shock"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("vamp_weapon_shock"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("vamp_weapon_shock"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("vamp_cd_down"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("vamp_range_up"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("vamp_range_up"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("vamp_global_damage"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("vamp_loot_up"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("vamp_loot_up"));

            Assert.AreEqual(4, PrototypeGrowthModelFlow.GetVampireWeaponLevel(GrappleType.Shock),
                "Lv.1 + 3 层 = Lv.4");
            Assert.AreEqual(1f + 0.15f * 3 + 0.10f,
                PrototypeGrowthModelFlow.GetVampireWeaponDamageMultiplier(GrappleType.Shock), 1e-4f,
                "每级 +15%（加法） + 全伤害 +10%/层（加法）");
            Assert.AreEqual(1.8f * 0.9f, PrototypeGrowthModelFlow.GetVampireCooldown(GrappleType.Shock), 1e-4f,
                "冷却 -10%/层（加法）");
            Assert.AreEqual(30f + 6f, PrototypeGrowthModelFlow.GetVampireRange(), 1e-4f);
            Assert.AreEqual(2, PrototypeGrowthModelFlow.GetExtraLootPerKill());

            // 武器升到 Lv.8 后不能再叠
            for (int i = 0; i < 4; i++)
            {
                Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("vamp_weapon_shock"), $"升到 Lv.{5 + i} 应成功");
            }

            Assert.AreEqual(PrototypeGrowthModelCatalog.VampireMaxWeaponLevel,
                PrototypeGrowthModelFlow.GetVampireWeaponLevel(GrappleType.Shock));
            Assert.IsFalse(PrototypeGrowthModelFlow.ApplyOption("vamp_weapon_shock"), "Lv.8 封顶");

            // 通用 3 层封顶
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("vamp_cd_down"));
            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("vamp_cd_down"));
            Assert.IsFalse(PrototypeGrowthModelFlow.ApplyOption("vamp_cd_down"), "冷却减到 3 层封顶");
        }

        [Test]
        public void Vampire_GarbageBar_NoTriggerCap_AndThresholdBehavior()
        {
            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.Vampire);

            // 2026-12-21：不再有 6 次上限。20000 垃圾累计可升 11 次（累计门槛 17096），剩余 2904 结转下一档。
            PrototypeGrowthModelFlow.NotifyGarbageCollected(20000);

            Assert.AreEqual(11, PrototypeGrowthModelFlow.TriggersDone, "无次数上限：20000 垃圾应触发 11 次强化");
            Assert.AreEqual(12, PrototypeGrowthModelFlow.TaoHaiLevel, "11 次强化 = 讨海等级 Lv.12");
            Assert.AreEqual(2904L, PrototypeGrowthModelFlow.GarbageProgress, "溢出 20000-17096=2904 结转");

            // 未满门槛不触发：99 不触发、补 1 触发（Lv.1→Lv.2 需 100）
            PrototypeGrowthModelFlow.ResetRuntimeState();
            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.Vampire);
            PrototypeGrowthModelFlow.NotifyGarbageCollected(99);
            Assert.AreEqual(0, PrototypeGrowthModelFlow.TriggersDone, "未满 100 不触发");
            Assert.AreEqual(1, PrototypeGrowthModelFlow.TaoHaiLevel);
            Assert.AreEqual(99L, PrototypeGrowthModelFlow.GarbageProgress);

            PrototypeGrowthModelFlow.NotifyGarbageCollected(1);
            Assert.AreEqual(1, PrototypeGrowthModelFlow.TriggersDone, "刚好满 100 触发一次");
            Assert.AreEqual(2, PrototypeGrowthModelFlow.TaoHaiLevel);
            Assert.AreEqual(0L, PrototypeGrowthModelFlow.GarbageProgress);
            Assert.AreEqual(150L, PrototypeGrowthModelFlow.NextGarbageRequirement, "Lv.2 门槛 = floor(100×1.5)=150");

            Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption("vamp_weapon_split"));
            PrototypeGrowthModelFlow.HandleCombatDestroyed();

            Assert.AreEqual(PrototypeGrowthModel.Model.Off, PrototypeGrowthModel.ActiveModel);
            Assert.AreEqual(0, PrototypeGrowthModelFlow.GetStacks("vamp_weapon_split"), "清空后层数归零");
            Assert.AreEqual(1, PrototypeGrowthModelFlow.GetVampireWeaponLevel(GrappleType.Split),
                "模型结束时武器等级回到默认 Lv.1");
            Assert.AreEqual(0, PrototypeGrowthModelFlow.TriggersDone);
        }

        [Test]
        public void Vampire_DrawOptions_ReturnsUpToThreeDistinctAvailable()
        {
            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.Vampire);

            List<GrowthModelOption> drawn = PrototypeGrowthModelFlow.DrawVampireOptions();
            Assert.AreEqual(3, drawn.Count);

            HashSet<string> ids = new HashSet<string>();

            for (int i = 0; i < drawn.Count; i++)
            {
                Assert.IsTrue(ids.Add(drawn[i].id), "三选一不能重复");
                Assert.IsTrue(PrototypeGrowthModelCatalog.VampireIndexOf(drawn[i].id) >= 0);
            }
        }

        [Test]
        public void Vampire_Tick_NoTarget_StaysReady_ThenFiresOnCooldownAtNearestTarget()
        {
            GameObject root = NewGameObject("VampireTickRoot");

            GameObject cameraObject = new GameObject("Cam");
            Track(cameraObject);
            cameraObject.transform.SetParent(root.transform, false);
            cameraObject.transform.position = new Vector3(0f, 1.75f, 0f);
            cameraObject.transform.rotation = Quaternion.identity;
            Camera camera = cameraObject.AddComponent<Camera>();

            GameObject boat = new GameObject("Boat");
            Track(boat);
            boat.transform.SetParent(root.transform, false);
            boat.transform.position = Vector3.zero;

            PrototypeBoatGrapple grapple = root.AddComponent<PrototypeBoatGrapple>();
            grapple.Configure(camera, boat.transform, null, -1.4f);

            GameObject enemyObject = new GameObject("Enemy");
            Track(enemyObject);
            enemyObject.transform.position = new Vector3(0f, 1.5f, 20f);
            PrototypeBoatEnemy enemy = enemyObject.AddComponent<PrototypeBoatEnemy>();
            enemy.ConfigureStamina(100f, 0f, 5f, 8f, 0.25f);
            enemy.ResetForBattle(enemyObject.transform.position);

            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.Vampire);
            PrototypeGrowthModelFlow.ResetVampireTuningForTests();

            List<PrototypeBoatEnemy> noEnemies = new List<PrototypeBoatEnemy>();
            List<PrototypeBoatEnemy> enemies = new List<PrototypeBoatEnemy> { enemy };

            // 没有目标：不发射，冷却视为就绪
            PrototypeGrowthModelFlow.TickVampire(0.01f, Vector3.zero, noEnemies, grapple);
            Assert.AreEqual(0, grapple.ExtraHookCount, "没有目标不应发射");

            // 有目标：冷却就绪的那一帧立刻自动出手
            PrototypeGrowthModelFlow.TickVampire(0.01f, Vector3.zero, enemies, grapple);
            int afterFirstFire = grapple.ExtraHookCount;
            Assert.Greater(afterFirstFire, 0, "有目标后应立刻自动出手");

            // 冷却没走完：不再出手
            PrototypeGrowthModelFlow.TickVampire(0.1f, Vector3.zero, enemies, grapple);
            Assert.AreEqual(afterFirstFire, grapple.ExtraHookCount, "冷却未到不应再次出手");

            // 冷却走完（最大 3.0s）：再出一发
            PrototypeGrowthModelFlow.TickVampire(2.5f, Vector3.zero, enemies, grapple);
            Assert.Greater(grapple.ExtraHookCount, afterFirstFire, "冷却到点应再次自动出手");
        }

        [Test]
        public void Vampire_RangeLimitsTargeting_OutOfRangeDoesNotFire()
        {
            GameObject root = NewGameObject("VampireRangeRoot");

            GameObject cameraObject = new GameObject("Cam");
            Track(cameraObject);
            cameraObject.transform.position = new Vector3(0f, 1.75f, 0f);
            cameraObject.transform.rotation = Quaternion.identity;
            Camera camera = cameraObject.AddComponent<Camera>();

            GameObject boat = new GameObject("Boat");
            Track(boat);
            boat.transform.position = Vector3.zero;

            PrototypeBoatGrapple grapple = root.AddComponent<PrototypeBoatGrapple>();
            grapple.Configure(camera, boat.transform, null, -1.4f);

            GameObject enemyObject = new GameObject("FarEnemy");
            Track(enemyObject);
            enemyObject.transform.position = new Vector3(0f, 1.5f, 200f);   // 远超 30m 默认射程
            PrototypeBoatEnemy enemy = enemyObject.AddComponent<PrototypeBoatEnemy>();
            enemy.ConfigureStamina(100f, 0f, 5f, 8f, 0.25f);
            enemy.ResetForBattle(enemyObject.transform.position);

            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.Vampire);
            PrototypeGrowthModelFlow.ResetVampireTuningForTests();

            PrototypeGrowthModelFlow.TickVampire(0.01f, Vector3.zero, new List<PrototypeBoatEnemy> { enemy }, grapple);

            Assert.AreEqual(0, grapple.ExtraHookCount, "射程外的目标不应被自动武器攻击");
        }

        // ---------------- 与旧 A/B 流程的互斥 ----------------

        [Test]
        public void OldFlow_IsPausedWhileModelActive_AndResumesAfterModelClears()
        {
            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.Vampire);

            // 模型非 Off：击碎 / 网住都不再直接触发强化（旧触发已撤）
            PrototypeGrowthFlow.NotifyEnemySmashed();
            PrototypeGrowthFlow.NotifyNetCatch(PrototypeGrowthCatalog.NetCatchTriggerMin);

            Assert.AreEqual(0, PrototypeRunState.Current.triggersDone, "模型启用时旧 A/B 不应触发");
            Assert.AreEqual(0, PrototypeGrowthModelFlow.TriggersDone, "击碎 / 网住不再触发强化");

            // 只有垃圾累积条满了才触发
            PrototypeGrowthModelFlow.NotifyGarbageCollected(100);
            Assert.AreEqual(1, PrototypeGrowthModelFlow.TriggersDone, "垃圾累积满 100 才触发");

            PrototypeGrowthModelFlow.HandleCombatDestroyed();
            Assert.AreEqual(PrototypeGrowthModel.Model.Off, PrototypeGrowthModel.ActiveModel);

            // 模型复位后旧 A/B（兜底流程）恢复原样
            PrototypeGrowthFlow.BeginRun(PrototypeGrowthModifiers.Mode.A);
            PrototypeGrowthFlow.NotifyEnemySmashed();

            Assert.AreEqual(1, PrototypeRunState.Current.triggersDone, "模型清掉后旧 A/B 应恢复原样");
            Assert.AreEqual(0, PrototypeGrowthModelFlow.TriggersDone);
        }

        // ---------------- 垃圾累积条 / 讨海等级 ----------------

        [Test]
        public void GarbageRequirement_UsesFloorOf100Times1Point5Power()
        {
            // floor(100 × 1.5^(L-1))
            long[] expected = { 100, 150, 225, 337, 506, 759, 1139, 1708 };

            for (int i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i], PrototypeGrowthModelFlow.GetGarbageRequirement(i + 1),
                    $"讨海等级 Lv.{i + 1} 门槛应为 {expected[i]}（向下取整）");
            }

            Assert.AreEqual(100L, PrototypeGrowthModelFlow.GetGarbageRequirement(0), "等级下限按 1 处理");
            Assert.AreEqual(100L, PrototypeGrowthModelFlow.GetGarbageRequirement(-3));
        }

        [Test]
        public void Garbage_OverflowCarriesToNextLevel()
        {
            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.Vampire);

            PrototypeGrowthModelFlow.NotifyGarbageCollected(99);
            Assert.AreEqual(0, PrototypeGrowthModelFlow.TriggersDone);

            // 99 + 101：先补 1 升到 Lv.2（剩 100 结转进 Lv.2 的 150 门槛）
            PrototypeGrowthModelFlow.NotifyGarbageCollected(101);

            Assert.AreEqual(2, PrototypeGrowthModelFlow.TaoHaiLevel);
            Assert.AreEqual(100L, PrototypeGrowthModelFlow.GarbageProgress, "多出的 100 应结转到下一档");
            Assert.AreEqual(1, PrototypeGrowthModelFlow.TriggersDone);

            // 再补 50 → 正好满 150 → Lv.3
            PrototypeGrowthModelFlow.NotifyGarbageCollected(50);

            Assert.AreEqual(3, PrototypeGrowthModelFlow.TaoHaiLevel);
            Assert.AreEqual(0L, PrototypeGrowthModelFlow.GarbageProgress);
            Assert.AreEqual(2, PrototypeGrowthModelFlow.TriggersDone);
            Assert.AreEqual(225L, PrototypeGrowthModelFlow.NextGarbageRequirement);
        }

        [Test]
        public void Garbage_OnePickupCanCrossMultipleLevelsInOneLoop()
        {
            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.Vampire);

            // 100 + 150 + 30 = 280 → Lv.1→2→3，Lv.3 门槛 225，进度 30
            PrototypeGrowthModelFlow.NotifyGarbageCollected(280);

            Assert.AreEqual(3, PrototypeGrowthModelFlow.TaoHaiLevel, "一次拾取应逐级循环结算两级");
            Assert.AreEqual(30L, PrototypeGrowthModelFlow.GarbageProgress);
            Assert.AreEqual(2, PrototypeGrowthModelFlow.TriggersDone, "升两级 → 两次强化选择");
        }

        [Test]
        public void Garbage_InvalidInputs_DoNothing()
        {
            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.Vampire);

            PrototypeGrowthModelFlow.NotifyGarbageCollected(0);
            PrototypeGrowthModelFlow.NotifyGarbageCollected(-50);

            Assert.AreEqual(1, PrototypeGrowthModelFlow.TaoHaiLevel);
            Assert.AreEqual(0L, PrototypeGrowthModelFlow.GarbageProgress);
            Assert.AreEqual(0, PrototypeGrowthModelFlow.TriggersDone);
            Assert.AreEqual(0, PrototypeGrowthModelFlow.PendingChoices);
        }

        [Test]
        public void Garbage_FullBar_TriggersEvenWithoutOwnedGrapple()
        {
            // 新开局一只钩爪都没买：满 100 也应直接触发一次选择（流派三选一，未购买的按临时 Lv.1）
            GameObject root = NewGameObject("NoOwnedLoadoutRoot");
            PlayerCurrency currency = root.AddComponent<PlayerCurrency>();
            PrototypeGrappleLoadout loadout = root.AddComponent<PrototypeGrappleLoadout>();
            loadout.Initialize(currency, null);

            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.ArrowRow, loadout);
            PrototypeGrowthModelFlow.NotifyGarbageCollected(100);

            Assert.AreEqual(2, PrototypeGrowthModelFlow.TaoHaiLevel, "满 100 应升到 Lv.2");
            Assert.AreEqual(1, PrototypeGrowthModelFlow.TriggersDone, "满条即触发一次选择");
            Assert.AreEqual(0L, PrototypeGrowthModelFlow.GarbageProgress, "消耗后清零");
            Assert.IsTrue(PrototypeGrowthModelFlow.CanEarnChoice(), "锁定流派前都应可选");
        }

        [Test]
        public void Garbage_FullBar_OpensChoicePanelImmediately()
        {
            GameObject root = NewGameObject("PanelOpenRoot");
            PlayerCurrency currency = root.AddComponent<PlayerCurrency>();
            currency.AddMoney(StartMoney);
            PrototypeGrappleLoadout loadout = root.AddComponent<PrototypeGrappleLoadout>();
            loadout.Initialize(currency, null);

            PrototypeGrowthModelFlow.SuppressUiForTests = false;
            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.ArrowRow, loadout);

            try
            {
                PrototypeGrowthModelFlow.NotifyGarbageCollected(99);
                Assert.IsFalse(RunBuffPanel.IsOpen, "没满条不应弹面板");

                PrototypeGrowthModelFlow.NotifyGarbageCollected(1);
                Assert.IsTrue(RunBuffPanel.IsOpen, "满条之后应直接弹出强化选择面板（不需要再按键/确认）");
                Assert.AreEqual(1, PrototypeGrowthModelFlow.TriggersDone, "弹面板即消耗本次强化");
                Assert.AreEqual(0, PrototypeGrowthModelFlow.PendingChoices, "队列已消费");
            }
            finally
            {
                RunBuffPanel.Close();
                PrototypeGrowthModelFlow.ResetForTests();
            }
        }

        [Test]
        public void Garbage_PoolExhausted_StopsAtFullBar()
        {
            GameObject root = BuildLoadout(true, false, false);
            PrototypeGrappleLoadout loadout = root.GetComponent<PrototypeGrappleLoadout>();

            PrototypeGrowthModelFlow.BeginRunForTests(PrototypeGrowthModel.Model.ArrowRow, loadout);
            Assert.IsTrue(PrototypeGrowthModelFlow.SelectStream(GrappleType.Shock));

            string[] shockOptions = { "arrow_shock_damage", "arrow_shock_freq", "arrow_shock_grip" };

            for (int i = 0; i < shockOptions.Length; i++)
            {
                for (int layer = 0; layer < 3; layer++)
                {
                    Assert.IsTrue(PrototypeGrowthModelFlow.ApplyOption(shockOptions[i]),
                        $"测试前提：{shockOptions[i]} 应能叠到 3 层");
                }
            }

            Assert.IsFalse(PrototypeGrowthModelFlow.CanEarnChoice(), "本流派 9 层叠满后没有可选项");

            PrototypeGrowthModelFlow.NotifyGarbageCollected(500);

            Assert.AreEqual(1, PrototypeGrowthModelFlow.TaoHaiLevel, "没有可选项不应升级");
            Assert.AreEqual(100L, PrototypeGrowthModelFlow.GarbageProgress, "条停在满格（100）");
            Assert.AreEqual(0, PrototypeGrowthModelFlow.TriggersDone);
        }
    }
}
