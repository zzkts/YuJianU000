using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Yujian.Player;
using Yujian.Prototype;
using Yujian.Save;

namespace Yujian.Tests
{
    /// <summary>
    /// 船只等级 / 垃圾载重 / 满载拒收（2026-12-21）：
    ///   · 三档 × 10 级、Lv.10→11 与 Lv.20→21 跃迁的大额费用；
    ///   · 载重由等级派生（1000 / 10000 / 100000 三档起，档内 ×1.15）；
    ///   · 工作间花金币升级、局外永久（存档适配器）；
    ///   · 满载后拾取被拒并提示，垃圾留在海面。
    /// </summary>
    public class PrototypeBoatCapacityTests : WhiteBoxTestBase
    {
        [SetUp]
        public void SetUpCapacity()
        {
            PrototypeBoatCapacity.Reset();
        }

        [TearDown]
        public void TearDownCapacity()
        {
            PrototypeBoatCapacity.Reset();
        }

        // ---------------- 公式 ----------------

        [Test]
        public void Capacity_Formula_ThreeTiersTimesTenLevels()
        {
            Assert.AreEqual(1000, PrototypeBoatCapacity.GetCapacity(1), "Lv.1 舢板 1000");
            Assert.AreEqual(1150, PrototypeBoatCapacity.GetCapacity(2), "档内每级 ×1.15 向下取整");
            Assert.AreEqual(3517, PrototypeBoatCapacity.GetCapacity(10), "Lv.10 = floor(1000×1.15^9)");
            Assert.AreEqual(10000, PrototypeBoatCapacity.GetCapacity(11), "Lv.11 跃迁到渔船 10000");
            Assert.AreEqual(35178, PrototypeBoatCapacity.GetCapacity(20), "Lv.20 = floor(10000×1.15^9)");
            Assert.AreEqual(100000, PrototypeBoatCapacity.GetCapacity(21), "Lv.21 跃迁到大船 100000");
            Assert.AreEqual(351787, PrototypeBoatCapacity.GetCapacity(30), "Lv.30 = floor(100000×1.15^9)");
        }

        [Test]
        public void Cost_Formula_TierLeapsAreLarge()
        {
            Assert.AreEqual(150, PrototypeBoatCapacity.GetUpgradeCost(1), "Lv.1→2");
            Assert.AreEqual(180, PrototypeBoatCapacity.GetUpgradeCost(2), "Lv.2→3");
            Assert.AreEqual(640, PrototypeBoatCapacity.GetUpgradeCost(9), "档内最后一级");
            Assert.AreEqual(3000, PrototypeBoatCapacity.GetUpgradeCost(10), "Lv.10→11 跃迁：1500×2");
            Assert.AreEqual(1500, PrototypeBoatCapacity.GetUpgradeCost(11), "Lv.11→12 新档第一级");
            Assert.AreEqual(30000, PrototypeBoatCapacity.GetUpgradeCost(20), "Lv.20→21 跃迁：15000×2");
            Assert.AreEqual(15000, PrototypeBoatCapacity.GetUpgradeCost(21), "Lv.21→22 新档第一级");
            Assert.AreEqual(0, PrototypeBoatCapacity.GetUpgradeCost(30), "满级无下一级");
        }

        [Test]
        public void TierFlags_AtLeapBoundaries()
        {
            PrototypeBoatCapacity.SetLevelFromSave(10);
            Assert.AreEqual("舢板", PrototypeBoatCapacity.TierName);
            Assert.IsTrue(PrototypeBoatCapacity.NextIsTierLeap, "Lv.10→11 是跃迁");
            Assert.AreEqual("渔船", PrototypeBoatCapacity.NextTierName);
            Assert.AreEqual(10000, PrototypeBoatCapacity.NextCapacity);

            PrototypeBoatCapacity.SetLevelFromSave(11);
            Assert.AreEqual("渔船", PrototypeBoatCapacity.TierName);
            Assert.IsFalse(PrototypeBoatCapacity.NextIsTierLeap, "Lv.11→12 不是跃迁");

            PrototypeBoatCapacity.SetLevelFromSave(30);
            Assert.IsTrue(PrototypeBoatCapacity.IsMaxLevel);
            Assert.IsFalse(PrototypeBoatCapacity.NextIsTierLeap);
        }

        // ---------------- 升级扣钱 ----------------

        [Test]
        public void TryUpgrade_SpendsMoney_RaisesLevelAndCapacity()
        {
            GameObject root = NewGameObject("BoatCapacityRoot");
            PlayerCurrency currency = root.AddComponent<PlayerCurrency>();
            currency.AddMoney(10000);

            Assert.IsTrue(PrototypeBoatCapacity.TryUpgrade(currency), "金币足够应能升一级");

            Assert.AreEqual(2, PrototypeBoatCapacity.Level);
            Assert.AreEqual(10000 - 150, currency.CurrentMoney, "扣 Lv.1→2 的 150 金币");
            Assert.AreEqual(1150, PrototypeBoatCapacity.Capacity, "升级后载重立即按新等级算");
        }

        [Test]
        public void TryUpgrade_WithoutMoney_IsRejected()
        {
            GameObject root = NewGameObject("BoatCapacityRoot");
            PlayerCurrency currency = root.AddComponent<PlayerCurrency>();

            Assert.IsFalse(PrototypeBoatCapacity.TryUpgrade(currency), "没钱不能升");
            Assert.AreEqual(1, PrototypeBoatCapacity.Level);
            Assert.AreEqual(0, currency.CurrentMoney);
            Assert.IsFalse(PrototypeBoatCapacity.TryUpgrade(null), "货币为空不能升");
        }

        [Test]
        public void TryUpgrade_AtMaxLevel_IsRejectedAndSpendsNothing()
        {
            GameObject root = NewGameObject("BoatCapacityRoot");
            PlayerCurrency currency = root.AddComponent<PlayerCurrency>();
            currency.AddMoney(50000);
            PrototypeBoatCapacity.SetLevelFromSave(30);

            Assert.IsFalse(PrototypeBoatCapacity.TryUpgrade(currency), "满级不能再升");
            Assert.AreEqual(30, PrototypeBoatCapacity.Level);
            Assert.AreEqual(50000, currency.CurrentMoney, "满级升级不应扣钱");
        }

        // ---------------- 满载拒收 ----------------

        [Test]
        public void Loot_AddCollected_StopsAtCapacity_AndWarnsOnceFull()
        {
            GameObject root = NewGameObject("LootCapacityRoot");
            PrototypeBoatHud hud = root.AddComponent<PrototypeBoatHud>();
            PrototypeBoatLoot loot = root.AddComponent<PrototypeBoatLoot>();
            loot.Initialize(hud, -1.4f);

            for (int i = 0; i < 100 && !loot.IsFull; i++)
            {
                loot.AddCollected();
            }

            Assert.IsTrue(loot.IsFull, "持续拾取最终应满载");
            Assert.AreEqual(PrototypeBoatCapacity.Capacity, loot.Collected, "最后一块装不下全部时只装到满载，不超过载重");
            StringAssert.Contains("垃圾背包已满", hud.LastWarning, "满载时应提示玩家");

            int before = loot.Collected;
            loot.AddCollected();
            Assert.AreEqual(before, loot.Collected, "满载后不再增加");
        }

        [Test]
        public void Loot_Full_TryCollectPiece_RejectsAndLeavesTrashOnSea()
        {
            GameObject root = NewGameObject("LootFullPickupRoot");
            PrototypeBoatHud hud = root.AddComponent<PrototypeBoatHud>();
            PrototypeBoatLoot loot = root.AddComponent<PrototypeBoatLoot>();
            loot.Initialize(hud, -1.4f);

            GameObject pieceObject = NewGameObject("TrashPiece");
            pieceObject.transform.SetParent(root.transform, false);
            PrototypeBoatTrash piece = pieceObject.AddComponent<PrototypeBoatTrash>();

            // 手动把累计拉满（避免随机循环），再看靠近时是否拒收
            while (!loot.IsFull)
            {
                loot.AddCollected();
            }

            int collectedAtFull = loot.Collected;
            hud.FlashWarning(string.Empty);

            // 提示带节流：把上次提示时间拨回，模拟隔了一会儿再次靠近垃圾
            TestReflect.Set(loot, "lastFullNoticeTime", -999f);

            Assert.IsFalse(loot.TryCollectPiece(piece), "满载时应拒收");
            Assert.IsFalse(piece.IsCollected, "满载时垃圾应留在海面，不被标记收走");
            Assert.AreEqual(collectedAtFull, loot.Collected, "满载后拾取不增加");
            StringAssert.Contains("垃圾背包已满", hud.LastWarning, "靠近时应提示无法再承载");
            StringAssert.Contains("无法再承载", hud.LastWarning);
        }

        [Test]
        public void Loot_UpgradedBoat_AllowsMoreBeforeFull()
        {
            GameObject root = NewGameObject("LootBiggerBoatRoot");
            PrototypeBoatLoot loot = root.AddComponent<PrototypeBoatLoot>();
            loot.Initialize(null, -1.4f);

            PrototypeBoatCapacity.SetLevelFromSave(11);

            Assert.AreEqual(10000, loot.Capacity, "渔船舢板满级跃迁后载重 10000");
            Assert.IsFalse(loot.IsFull);
            Assert.AreEqual(0, loot.Collected);
        }

        // ---------------- 工作间面板 ----------------

        [Test]
        public void WorkbenchPanel_UpgradeBoatButton_BuysLevel_ThenShowsTierLeap()
        {
            GameObject root = NewGameObject("WorkbenchBoatRoot");
            PlayerCurrency currency = root.AddComponent<PlayerCurrency>();
            currency.AddMoney(20000);

            PrototypeGrappleLoadout loadout = root.AddComponent<PrototypeGrappleLoadout>();
            loadout.Initialize(currency, null);

            PrototypeGrappleSelectWindow window = root.AddComponent<PrototypeGrappleSelectWindow>();
            window.Initialize(loadout, null);
            window.Toggle();

            Transform boat = window.transform.Find("GrappleSelectCanvas/Panel/BoatUpgrade");
            Assert.IsNotNull(boat, "工作间面板内应有船体升级按钮（与钩爪强化同一面板）");

            Button button = boat.GetComponent<Button>();
            Text label = boat.GetComponentInChildren<Text>(true);

            Assert.IsTrue(button.interactable, "金币足够时船体升级按钮应可点");
            StringAssert.Contains("升级船体", label.text);
            StringAssert.Contains("载重", label.text);

            button.onClick.Invoke();

            Assert.AreEqual(2, PrototypeBoatCapacity.Level, "点击按钮应升一级");
            Assert.AreEqual(20000 - 150, currency.CurrentMoney, "点击按钮应扣金币");

            // Lv.10 时下一次是跃迁（大额花费）
            PrototypeBoatCapacity.SetLevelFromSave(10);
            window.Toggle();
            window.Toggle();

            StringAssert.Contains("跃迁", boat.GetComponentInChildren<Text>(true).text, "Lv.10 的升级按钮应写明跃迁");
            StringAssert.Contains("外观大升级", boat.GetComponentInChildren<Text>(true).text);
        }

        // ---------------- 存档 ----------------

        [Test]
        public void SaveParticipant_CapturesAndRestoresLevel()
        {
            GameObject host = NewGameObject("BoatCapacitySaveRoot");
            BoatCapacitySaveParticipant participant = host.AddComponent<BoatCapacitySaveParticipant>();
            SaveData data = NewValidSaveData();
            data.boatCapacityLevel = 1;

            PrototypeBoatCapacity.SetLevelFromSave(17);
            participant.Capture(data);

            Assert.AreEqual(17, data.boatCapacityLevel, "Capture 写入当前船只等级");

            PrototypeBoatCapacity.Reset();
            participant.Restore(data);

            Assert.AreEqual(17, PrototypeBoatCapacity.Level, "Restore 恢复船只等级");
        }

        [Test]
        public void SaveData_Normalize_DefaultsBoatLevelToOne()
        {
            SaveData data = new SaveData();
            data.boatCapacityLevel = 0;
            data.Normalize();

            Assert.AreEqual(1, data.boatCapacityLevel, "非法/缺失等级归一为 1 级");

            PrototypeBoatCapacity.SetLevelFromSave(999);
            Assert.AreEqual(PrototypeBoatCapacity.MaxLevel, PrototypeBoatCapacity.Level, "读档越界夹到 30 级");
        }
    }
}
