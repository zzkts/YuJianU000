using NUnit.Framework;
using UnityEngine;
using Yujian.Prototype;

namespace Yujian.Tests
{
    /// <summary>
    /// 聚合体随机掉落特殊道具（2026-12-24）：
    ///   · 第一件道具「定潮木牌」：停船（方向键未输入）时，造成的伤害 +100%；
    ///   · 击碎聚合体按概率掉一个拾取物；船开近自动拾取；本趟已有不再掉；
    ///   · 拾取 → 获得本趟增益 + 解锁图鉴 + HUD 提示；回岛 / 新一趟清零。
    /// </summary>
    public class PrototypeBoatRelicTests : WhiteBoxTestBase
    {
        [SetUp]
        public void SetUpRelic()
        {
            PrototypeBoatRelicBuffs.ResetRun();
        }

        [TearDown]
        public void TearDownRelic()
        {
            PrototypeBoatRelicBuffs.ResetRun();
        }

        // ---------------- 增益倍率 ----------------

        [Test]
        public void StillTide_GrantsOnce_AndDoublesDamageOnlyWhenStill()
        {
            Assert.AreEqual(1f, PrototypeBoatRelicBuffs.DamageMultiplier, 1e-4f, "没有道具时不加成");
            Assert.IsFalse(PrototypeBoatRelicBuffs.HasStillTide);

            Assert.IsTrue(PrototypeBoatRelicBuffs.GrantStillTide(), "第一次拾取获得增益");
            Assert.IsFalse(PrototypeBoatRelicBuffs.GrantStillTide(), "同一趟不重复叠加");

            PrototypeBoatRelicBuffs.SetStill(true);
            Assert.AreEqual(2f, PrototypeBoatRelicBuffs.DamageMultiplier, 1e-4f, "停船时 +100% = 2 倍");

            PrototypeBoatRelicBuffs.SetStill(false);
            Assert.AreEqual(1f, PrototypeBoatRelicBuffs.DamageMultiplier, 1e-4f,
                "有方向输入时回落到 1 倍（不加成）");

            PrototypeBoatRelicBuffs.ResetRun();
            PrototypeBoatRelicBuffs.SetStill(true);
            Assert.AreEqual(1f, PrototypeBoatRelicBuffs.DamageMultiplier, 1e-4f,
                "回岛清零后不再生效");
        }

        // ---------------- 掉落 / 拾取 ----------------

        [Test]
        public void SpawnForEnemy_WithCertainChance_SpawnsPickup_AndNearbyBoatGrantsBuff()
        {
            GameObject root = NewGameObject("RelicDropRoot");
            PrototypeBoatHud hud = root.AddComponent<PrototypeBoatHud>();
            PrototypeBoatLoot loot = root.AddComponent<PrototypeBoatLoot>();
            loot.Initialize(hud, -1.4f);

            // 必掉、且不生成普通垃圾碎块（避免干扰）
            TestReflect.Set(loot, "relicDropChance", 1f);
            TestReflect.Set(loot, "lootPerEnemy", 0);

            loot.SpawnForEnemy(Vector3.zero);

            PrototypeBoatRelicPickup[] pickups =
                root.GetComponentsInChildren<PrototypeBoatRelicPickup>(true);

            Assert.AreEqual(1, pickups.Length, "必掉时击碎一次应掉 1 个特殊道具");
            Assert.AreEqual(PrototypeBoatRelicCatalog.StillTideId, pickups[0].RelicId);

            // 船（在原点附近）靠近即拾取
            loot.CollectNearby(Vector3.zero);

            Assert.IsTrue(PrototypeBoatRelicBuffs.HasStillTide, "拾取后本趟获得定潮木牌增益");
            StringAssert.Contains("定潮木牌", hud.LastWarning, "HUD 应提示拾到的道具名");
            StringAssert.Contains("+100%", hud.LastWarning, "HUD 应说明效果");

            // 本趟已有：再击碎聚合体不再掉同一件
            loot.SpawnForEnemy(Vector3.zero);
            Assert.AreEqual(0, root.GetComponentsInChildren<PrototypeBoatRelicPickup>(true).Length,
                "本趟已拥有后不再掉落");
        }

        [Test]
        public void SpawnForEnemy_WhenChanceZero_SpawnsNoPickup()
        {
            GameObject root = NewGameObject("RelicNoDropRoot");
            PrototypeBoatHud hud = root.AddComponent<PrototypeBoatHud>();
            PrototypeBoatLoot loot = root.AddComponent<PrototypeBoatLoot>();
            loot.Initialize(hud, -1.4f);

            TestReflect.Set(loot, "relicDropChance", 0f);
            TestReflect.Set(loot, "lootPerEnemy", 0);

            loot.SpawnForEnemy(Vector3.zero);

            Assert.AreEqual(0, root.GetComponentsInChildren<PrototypeBoatRelicPickup>(true).Length,
                "概率为 0 时不应掉特殊道具");
            Assert.IsFalse(PrototypeBoatRelicBuffs.HasStillTide);
        }

        [Test]
        public void Pickup_FarFromBoat_IsNotCollected()
        {
            GameObject root = NewGameObject("RelicFarRoot");
            PrototypeBoatHud hud = root.AddComponent<PrototypeBoatHud>();
            PrototypeBoatLoot loot = root.AddComponent<PrototypeBoatLoot>();
            loot.Initialize(hud, -1.4f);

            TestReflect.Set(loot, "relicDropChance", 1f);
            TestReflect.Set(loot, "lootPerEnemy", 0);

            loot.SpawnForEnemy(new Vector3(100f, 0f, 100f));
            loot.CollectNearby(Vector3.zero);

            Assert.IsFalse(PrototypeBoatRelicBuffs.HasStillTide, "船离得远不应拾取到");
        }
    }
}
