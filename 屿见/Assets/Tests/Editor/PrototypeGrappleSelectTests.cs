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
            StringAssert.Contains("抽取", body, "未抽选时应提示抽取");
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

        // ---------------- 强化选择（抽 3 选 1） ----------------

        [Test]
        public void Roll_SpendsMoneyAndGivesDistinctOptions()
        {
            PrototypeGrappleSelectWindow window = CreateWindow();
            window.Toggle();

            int before = currency.CurrentMoney;

            Assert.IsTrue(window.RollUpgrade(), "有钱时应能抽取");
            Assert.Less(currency.CurrentMoney, before, "抽取应扣金币");
            Assert.AreEqual(3, window.PendingOptions.Count, "一次给 3 个选项");

            // 不重复
            Assert.AreEqual(3, new HashSet<GrappleUpgradeOption>(window.PendingOptions).Count);
        }

        [Test]
        public void Roll_WhenOptionsPending_IsRejected()
        {
            PrototypeGrappleSelectWindow window = CreateWindow();
            window.Toggle();

            Assert.IsTrue(window.RollUpgrade());
            Assert.IsFalse(window.RollUpgrade(), "上一组没选完不该再抽，避免误费金币");
        }

        [Test]
        public void Roll_CostGrows()
        {
            int first = loadout.GetRollCost();

            Assert.IsTrue(loadout.TryRoll(new List<GrappleUpgradeOption>()));

            Assert.Greater(loadout.GetRollCost(), first, "抽过之后价格应上涨");
        }

        [Test]
        public void PickOption_AppliesThenClears()
        {
            PrototypeGrappleSelectWindow window = CreateWindow();
            window.Toggle();
            window.RollUpgrade();

            int hooksBefore = loadout.SlotCount;
            int typeLevelSum = loadout.GetLevel(GrappleType.Shock)
                               + loadout.GetLevel(GrappleType.Strike)
                               + loadout.GetLevel(GrappleType.Split);
            int enhanceSum = loadout.GetEnhancementLevel(GrappleEnhancement.BaseDamage)
                             + loadout.GetEnhancementLevel(GrappleEnhancement.ThrowPower)
                             + loadout.GetEnhancementLevel(GrappleEnhancement.CritChance)
                             + loadout.GetEnhancementLevel(GrappleEnhancement.LootGain);

            Assert.IsTrue(window.PickOption(0), "选第一个应生效");

            int typeLevelSumAfter = loadout.GetLevel(GrappleType.Shock)
                                    + loadout.GetLevel(GrappleType.Strike)
                                    + loadout.GetLevel(GrappleType.Split);
            int enhanceSumAfter = loadout.GetEnhancementLevel(GrappleEnhancement.BaseDamage)
                                  + loadout.GetEnhancementLevel(GrappleEnhancement.ThrowPower)
                                  + loadout.GetEnhancementLevel(GrappleEnhancement.CritChance)
                                  + loadout.GetEnhancementLevel(GrappleEnhancement.LootGain);

            bool changed = loadout.SlotCount > hooksBefore
                           || typeLevelSumAfter > typeLevelSum
                           || enhanceSumAfter > enhanceSum;

            Assert.IsTrue(changed, "选中后应该有一项数值真的变了");
            Assert.AreEqual(0, window.PendingOptions.Count, "选完应清空选项");
        }

        [Test]
        public void PickOption_InvalidIndex_Fails()
        {
            PrototypeGrappleSelectWindow window = CreateWindow();
            window.Toggle();
            window.RollUpgrade();

            Assert.IsFalse(window.PickOption(5), "越界选项不该生效");
            Assert.AreEqual(3, window.PendingOptions.Count, "失败的点击不该清空选项");
        }

        [Test]
        public void Window_TextRects_AreRenderable()
        {
            PrototypeGrappleSelectWindow window = CreateWindow();
            window.Toggle();

            Text[] texts = window.GetComponentsInChildren<Text>(true);

            Assert.GreaterOrEqual(texts.Length, 4, "应该建出 4 块文本");

            for (int i = 0; i < texts.Length; i++)
            {
                Rect rect = texts[i].rectTransform.rect;

                Assert.Greater(rect.width, 50f, $"{texts[i].name} 宽度无效：{rect.width}");
                Assert.Greater(rect.height, 10f, $"{texts[i].name} 高度无效：{rect.height}");
            }
        }

        [Test]
        public void Window_Roll_ShowsThreeOptionButtons_AndHidesRollButton()
        {
            PrototypeGrappleSelectWindow window = CreateWindow();
            window.Toggle();

            Transform options = window.transform.Find("GrappleSelectCanvas/Panel/Options");
            Assert.IsNotNull(options, "右栏应有按钮容器 Options");

            Button roll = options.Find("Roll").GetComponent<Button>();
            Assert.IsNotNull(roll, "没选项时应显示「抽取」按钮");
            Assert.IsTrue(roll.gameObject.activeSelf, "未抽选时抽取按钮应可见");
            StringAssert.Contains("抽取", roll.GetComponentInChildren<Text>(true).text, "抽取按钮应写清操作");

            Assert.IsTrue(window.RollUpgrade());

            for (int i = 1; i <= 3; i++)
            {
                Transform row = options.Find("Option" + i);
                Assert.IsNotNull(row, "抽完应出现第 " + i + " 个选项按钮");
                Assert.IsTrue(row.gameObject.activeSelf, "第 " + i + " 个选项按钮应可见");

                Text label = row.GetComponentInChildren<Text>(true);
                Assert.IsNotNull(label);
                Assert.IsNotEmpty(label.text, "第 " + i + " 个选项按钮应有描述文字");

                Image image = row.GetComponent<Image>();
                Assert.IsNotNull(image);
                Assert.IsTrue(image.raycastTarget, "选项按钮的底图必须接收射线，否则鼠标点不到");
            }

            Assert.IsFalse(roll.gameObject.activeSelf, "抽完不该还显示抽取按钮（避免重复扣钱）");
        }

        [Test]
        public void Window_OptionButton_Click_AppliesUpgrade()
        {
            PrototypeGrappleSelectWindow window = CreateWindow();
            window.Toggle();
            Assert.IsTrue(window.RollUpgrade());

            GrappleUpgradeOption first = window.PendingOptions[0];

            Button optionButton = window.transform
                .Find("GrappleSelectCanvas/Panel/Options/Option1")
                .GetComponent<Button>();

            Assert.AreEqual(0, optionButton.onClick.GetPersistentEventCount(),
                "这里是运行时 AddListener，持久化调用应为 0");

            optionButton.onClick.Invoke();

            Assert.AreEqual(0, window.PendingOptions.Count, "点选项按钮后应清空选项（已生效）");
            Assert.IsFalse(optionButton.gameObject.activeSelf, "选完后选项按钮应收起");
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
