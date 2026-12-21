using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Yujian.Player;
using Yujian.Prototype;

namespace Yujian.Tests
{
    /// <summary>
    /// 钩爪选择窗口与装备逻辑（2026-12-07）。
    ///
    /// 这些用例走的是**真实流程**：给钱 → 买 → 解锁槽位 → 装进槽 → 断言设备状态，
    /// 不 mock 养成内部。窗口那部分直接调公开方法（Toggle / MoveSelection / EquipSelected），
    /// 因为键盘输入在这里没法模拟，而这三个方法就是 Update 里按键对应的动作本身。
    ///
    /// 也就意味着：**这一组过了 ≠ 画面好看、按键接对了**。按键映射与排版还得 Play 验。
    /// </summary>
    public class PrototypeGrappleSelectTests
    {
        private const int StartMoney = 500000;

        private GameObject root;
        private PlayerCurrency currency;
        private PrototypeGrappleLoadout loadout;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("GrappleSelectTestRoot");

            currency = root.AddComponent<PlayerCurrency>();
            currency.AddMoney(StartMoney);

            loadout = root.AddComponent<PrototypeGrappleLoadout>();
            loadout.Initialize(currency, null);
        }

        [TearDown]
        public void TearDown()
        {
            if (root != null)
            {
                Object.DestroyImmediate(root);
            }
        }

        // ---------------- 养成：装备基础 ----------------

        [Test]
        public void Purchase_AutoEquipsIntoFirstFreeSlot()
        {
            Assert.IsTrue(loadout.TryPurchase(GrappleType.Shock), "买第一只钩爪应该成功");

            Assert.AreEqual(1, loadout.GetLevel(GrappleType.Shock));
            Assert.IsTrue(loadout.IsEquipped(GrappleType.Shock), "首次购买后应自动装进空槽");
            Assert.AreEqual(GrappleType.Shock, loadout.GetEquipped(0));
        }

        [Test]
        public void Purchase_SecondTypeWithFullSlots_AutoInstallsIntoSlotZero()
        {
            Assert.IsTrue(loadout.TryPurchase(GrappleType.Shock));
            Assert.AreEqual(GrappleType.Shock, loadout.GetEquipped(0), "买第一只 → 自动装进空槽");

            // 只有一个槽：再买第二种，新买的这只直接替换第 1 槽（没有换槽 UI，买到的必须上船）
            Assert.IsTrue(loadout.TryPurchase(GrappleType.Strike));

            Assert.AreEqual(GrappleType.Strike, loadout.GetEquipped(0), "买第二只 → 自动装成当前钩爪");
            Assert.IsTrue(loadout.IsOwned(GrappleType.Shock), "被替换的仍然拥有");
            Assert.IsFalse(loadout.IsEquipped(GrappleType.Shock));
            Assert.IsTrue(loadout.IsEquipped(GrappleType.Strike));
        }

        [Test]
        public void UnlockSlot_AutoInstallsOwnedButUnequippedType()
        {
            loadout.TryPurchase(GrappleType.Shock);
            loadout.TryPurchase(GrappleType.Strike);

            Assert.AreEqual(GrappleType.Strike, loadout.GetEquipped(0));
            Assert.IsFalse(loadout.IsEquipped(GrappleType.Shock), "前提：震动型被挤出槽位");

            Assert.IsTrue(loadout.TryUnlockNextSlot());

            Assert.AreEqual(2, loadout.SlotCount);
            Assert.IsTrue(loadout.IsEquipped(GrappleType.Shock), "解锁新槽应自动把震动型补装回来");
            Assert.IsTrue(loadout.IsEquipped(GrappleType.Strike));
            Assert.AreEqual(2, loadout.GetEquippedTypes().Count, "两只钩爪应同时发射");
        }

        [Test]
        public void Equip_UnownedType_IsRejected()
        {
            Assert.IsFalse(loadout.TryEquip(0, GrappleType.Split), "没买过的钩爪不该能装");
        }

        [Test]
        public void Equip_OutOfRangeSlot_IsRejected()
        {
            loadout.TryPurchase(GrappleType.Shock);

            Assert.IsFalse(loadout.TryEquip(1, GrappleType.Shock), "只解锁了 1 个槽，槽 2 不该能装");
            Assert.IsFalse(loadout.TryEquip(-1, GrappleType.Shock));
        }

        [Test]
        public void Equip_SameTypeIntoOtherSlot_SwapsInsteadOfDuplicating()
        {
            // 槽位无上限：花钱就加一个，不再需要等级门槛
            Assert.IsTrue(loadout.TryUnlockNextSlot(), "买第二个槽位应成功");
            Assert.AreEqual(2, loadout.SlotCount);

            // 先买震动型占住槽 1，再买攻击型（会落到槽 2），这样才有「两只不同钩爪」可交换
            Assert.IsTrue(loadout.TryPurchase(GrappleType.Shock), "买震动型应成功");
            Assert.IsTrue(loadout.TryPurchase(GrappleType.Strike), "买攻击型应成功");

            Assert.AreEqual(GrappleType.Shock, loadout.GetEquipped(0), "前置条件：槽 1 应是震动型");
            Assert.AreEqual(GrappleType.Strike, loadout.GetEquipped(1), "前置条件：槽 2 应是攻击型");

            // 把攻击型装到槽 1：槽 2 里原来那只应该被换到槽 2 的位置，而不是出现两只攻击型
            Assert.IsTrue(loadout.TryEquip(0, GrappleType.Strike));

            Assert.AreEqual(GrappleType.Strike, loadout.GetEquipped(0));
            Assert.AreEqual(GrappleType.Shock, loadout.GetEquipped(1), "原来的震动型应被交换到槽 2");
        }

        // ---------------- 窗口 ----------------

        [Test]
        public void Window_Toggle_BuildsAndShowsPanel()
        {
            PrototypeGrappleSelectWindow window = CreateWindow();

            Assert.IsFalse(window.IsVisible);

            window.Toggle();
            Assert.IsTrue(window.IsVisible, "按一下应打开");

            window.Toggle();
            Assert.IsFalse(window.IsVisible, "再按一下应关闭");
        }

        [Test]
        public void Window_Text_ReflectsEquippedState()
        {
            loadout.TryPurchase(GrappleType.Shock);

            PrototypeGrappleSelectWindow window = CreateWindow();
            window.Toggle();

            // 布局拆成了 头部 / 左栏配置 / 右栏强化 三块，这里合并起来断言内容
            string body = AllText(window.gameObject);

            Assert.IsNotEmpty(body, "窗口应该建出文本");
            StringAssert.Contains("工作间", body);
            StringAssert.Contains("震动型", body);
            StringAssert.Contains("基础伤害", body, "逐项直购应列出通用强化");
            StringAssert.Contains("金币", body, "每项应写明价格");
        }

        [Test]
        public void Slot_Cost_GrowsGeometrically()
        {
            // 1 个槽时买第二个 = 10 × 1.5^1 = 15
            Assert.AreEqual(15, loadout.GetUnlockSlotCost());

            Assert.IsTrue(loadout.TryUnlockNextSlot());

            // 2 个槽时买第三个 = 10 × 1.5^2 = 22.5。
            // Unity 的 RoundToInt 是「银行家舍入」，22.5 会取 22，所以这里允许 22 或 23
            Assert.That(loadout.GetUnlockSlotCost(), Is.InRange(22, 23), "价格应按 10 × 1.5^n 增长");
        }

        [Test]
        public void Slot_HasNoUpperLimit()
        {
            for (int i = 0; i < 12; i++)
            {
                Assert.IsTrue(loadout.TryUnlockNextSlot(), $"第 {i + 2} 个槽位应能买");
            }

            Assert.AreEqual(13, loadout.SlotCount, "槽位不应有上限");
        }

        // ---------------- 工作间：强化 ----------------

        [Test]
        public void Enhancement_Purchase_RaisesLevelAndSpendsMoney()
        {
            int before = currency.CurrentMoney;
            int cost = loadout.GetNextEnhancementCost(GrappleEnhancement.BaseDamage);

            Assert.IsTrue(loadout.TryPurchaseEnhancement(GrappleEnhancement.BaseDamage), "有钱时应该买得成");

            Assert.AreEqual(1, loadout.GetEnhancementLevel(GrappleEnhancement.BaseDamage));
            Assert.AreEqual(before - cost, currency.CurrentMoney, "应扣掉该级的价钱");
            Assert.AreEqual(1.08f, loadout.GetDamageMultiplier(), 0.0001f, "一级应 +8% 伤害");
        }

        [Test]
        public void Enhancement_Cost_GrowsWithLevelAndIsStable()
        {
            int low = PrototypeGrappleLoadout.GetEnhancementCost(GrappleEnhancement.CritChance, 1);
            int high = PrototypeGrappleLoadout.GetEnhancementCost(GrappleEnhancement.CritChance, 6);

            Assert.Greater(high, low, "等级越高越贵");

            // 同参数必须同价，否则每帧刷新 UI 价格都在跳
            Assert.AreEqual(low, PrototypeGrappleLoadout.GetEnhancementCost(GrappleEnhancement.CritChance, 1));
            Assert.GreaterOrEqual(low, 10, "起点不应低于 10 金币");
        }

        [Test]
        public void Enhancement_Effects_StackAndCap()
        {
            // 价格按 1.35^L 增长，初始资金买不到封顶，这里单独加钱验证上限逻辑
            currency.AddMoney(50000000);

            for (int i = 0; i < 30; i++)
            {
                loadout.TryPurchaseEnhancement(GrappleEnhancement.CritChance);
            }

            Assert.AreEqual(0.6f, loadout.GetCritChance(), 0.0001f, "暴击率应封顶在 60%");

            for (int i = 0; i < 4; i++)
            {
                loadout.TryPurchaseEnhancement(GrappleEnhancement.LootGain);
            }

            Assert.AreEqual(2, loadout.GetLootBonus(), "垃圾量每 2 级 +1 块");
        }

        [Test]
        public void Enhancement_WithoutMoney_Fails()
        {
            PlayerCurrency poor = new GameObject("Poor").AddComponent<PlayerCurrency>();
            PrototypeGrappleLoadout poorLoadout = poor.gameObject.AddComponent<PrototypeGrappleLoadout>();
            poorLoadout.Initialize(poor, null);

            Assert.IsFalse(poorLoadout.TryPurchaseEnhancement(GrappleEnhancement.ThrowPower), "没钱不该买成");
            Assert.AreEqual(0, poorLoadout.GetEnhancementLevel(GrappleEnhancement.ThrowPower));

            Object.DestroyImmediate(poor.gameObject);
        }

        [Test]
        public void Workbench_Open_ShowsConfigWindow()
        {
            PrototypeGrappleSelectWindow window = CreateWindow();

            GameObject benchObject = new GameObject("工作间");
            benchObject.transform.SetParent(root.transform, false);
            benchObject.AddComponent<BoxCollider>();
            PrototypeGrappleWorkbench bench = benchObject.AddComponent<PrototypeGrappleWorkbench>();

            bench.OpenWorkbench();

            Assert.IsTrue(window.IsVisible, "点工作间应打开配置窗口");
        }

        // ---------------- 工作间：逐项直购（2026-12-21，取消抽 3 选 1） ----------------

        [Test]
        public void DirectPurchase_RowsExist_AndAreClickable()
        {
            PrototypeGrappleSelectWindow window = CreateWindow();
            window.Toggle();

            string[] names =
            {
                "TypeShock", "TypeStrike", "TypeSplit", "SlotUnlock",
                "EnhanceBaseDamage", "EnhanceThrowPower", "EnhanceCritChance", "EnhanceLootGain",
                "BoatUpgrade",
            };

            for (int i = 0; i < names.Length; i++)
            {
                Transform row = window.transform.Find("GrappleSelectCanvas/Panel/" + names[i]);
                Assert.IsNotNull(row, "缺少直购按钮：" + names[i]);

                Button button = row.GetComponent<Button>();
                Assert.IsNotNull(button, names[i] + " 应是 Button");
                Assert.IsTrue(button.interactable, names[i] + " 有钱时应可点");

                Image image = row.GetComponent<Image>();
                Assert.IsNotNull(image);
                Assert.IsTrue(image.raycastTarget, names[i] + " 底图必须接收射线");

                Text label = row.GetComponentInChildren<Text>(true);
                Assert.IsNotNull(label);
                Assert.IsNotEmpty(label.text, names[i] + " 应有文案");
                StringAssert.Contains("金币", label.text, names[i] + " 应写明价格");
            }

            // 抽取 UI 应彻底消失
            Assert.IsNull(window.transform.Find("GrappleSelectCanvas/Panel/Options"),
                "直购面板不应再有抽取区 Options");
            Assert.IsNull(window.transform.Find("GrappleSelectCanvas/Panel/Roll"),
                "直购面板不应再有 Roll 按钮");
        }

        [Test]
        public void DirectPurchase_ClickTypeButton_UnlocksThenUpgrades()
        {
            PrototypeGrappleSelectWindow window = CreateWindow();
            window.Toggle();

            Transform row = window.transform.Find("GrappleSelectCanvas/Panel/TypeShock");
            Button button = row.GetComponent<Button>();
            int before = currency.CurrentMoney;
            int unlockCost = loadout.GetNextUpgradeCost(GrappleType.Shock);

            button.onClick.Invoke();

            Assert.AreEqual(1, loadout.GetLevel(GrappleType.Shock), "点一下应解锁到 Lv.1");
            Assert.AreEqual(before - unlockCost, currency.CurrentMoney, "应扣解锁费用");
            StringAssert.Contains("Lv.1 → Lv.2", row.GetComponentInChildren<Text>(true).text,
                "买完文案应刷新到下一级");

            int level1Cost = loadout.GetNextUpgradeCost(GrappleType.Shock);
            before = currency.CurrentMoney;
            button.onClick.Invoke();

            Assert.AreEqual(2, loadout.GetLevel(GrappleType.Shock));
            Assert.AreEqual(before - level1Cost, currency.CurrentMoney);
        }

        [Test]
        public void DirectPurchase_ClickEnhancementButton_UpgradesAndSpendsMoney()
        {
            PrototypeGrappleSelectWindow window = CreateWindow();
            window.Toggle();

            Transform row = window.transform.Find("GrappleSelectCanvas/Panel/EnhanceBaseDamage");
            Button button = row.GetComponent<Button>();
            int before = currency.CurrentMoney;
            int cost = loadout.GetNextEnhancementCost(GrappleEnhancement.BaseDamage);

            button.onClick.Invoke();

            Assert.AreEqual(1, loadout.GetEnhancementLevel(GrappleEnhancement.BaseDamage));
            Assert.AreEqual(before - cost, currency.CurrentMoney);
            Assert.AreEqual(1.08f, loadout.GetDamageMultiplier(), 0.0001f);
            StringAssert.Contains("Lv.1 → Lv.2", row.GetComponentInChildren<Text>(true).text);
        }

        [Test]
        public void DirectPurchase_ClickSlotButton_UnlocksSlot()
        {
            PrototypeGrappleSelectWindow window = CreateWindow();
            window.Toggle();

            Transform row = window.transform.Find("GrappleSelectCanvas/Panel/SlotUnlock");
            Button button = row.GetComponent<Button>();
            int before = currency.CurrentMoney;
            int cost = loadout.GetUnlockSlotCost();

            Assert.AreEqual(1, loadout.SlotCount);

            button.onClick.Invoke();

            Assert.AreEqual(2, loadout.SlotCount, "点槽位行应多一个槽");
            Assert.AreEqual(before - cost, currency.CurrentMoney);
            StringAssert.Contains("2 → 3", row.GetComponentInChildren<Text>(true).text,
                "文案应刷新到下一个槽位");
        }

        [Test]
        public void DirectPurchase_WithoutMoney_ShowsDisabledWithReason()
        {
            GameObject poorRoot = new GameObject("PoorWorkbenchRoot");

            try
            {
                PlayerCurrency poorCurrency = poorRoot.AddComponent<PlayerCurrency>();
                PrototypeGrappleLoadout poorLoadout = poorRoot.AddComponent<PrototypeGrappleLoadout>();
                poorLoadout.Initialize(poorCurrency, null);

                PrototypeGrappleSelectWindow window = poorRoot.AddComponent<PrototypeGrappleSelectWindow>();
                window.Initialize(poorLoadout, null);
                TestReflect.Set(window, "currency", poorCurrency);
                window.Toggle();

                Transform row = window.transform.Find("GrappleSelectCanvas/Panel/TypeShock");
                Button button = row.GetComponent<Button>();

                Assert.IsFalse(button.interactable, "没钱应置灰");
                StringAssert.Contains("金币不足", row.GetComponentInChildren<Text>(true).text);

                Assert.IsFalse(window.BuyType(GrappleType.Shock), "直接调也不能买成");
                Assert.AreEqual(0, poorLoadout.GetLevel(GrappleType.Shock));
            }
            finally
            {
                Object.DestroyImmediate(poorRoot);
            }
        }

        private static string TextOf(GameObject owner, string name)
        {
            Text[] texts = owner.GetComponentsInChildren<Text>(true);

            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i].name == name)
                {
                    return texts[i].text;
                }
            }

            return string.Empty;
        }

        private static string AllText(GameObject owner)
        {
            Text[] texts = owner.GetComponentsInChildren<Text>(true);
            System.Text.StringBuilder builder = new System.Text.StringBuilder();

            for (int i = 0; i < texts.Length; i++)
            {
                builder.Append(texts[i].text).Append('\n');
            }

            return builder.ToString();
        }

        private PrototypeGrappleSelectWindow CreateWindow()
        {
            PrototypeGrappleSelectWindow window = root.AddComponent<PrototypeGrappleSelectWindow>();
            window.Initialize(loadout, null);
            return window;
        }
    }
}
