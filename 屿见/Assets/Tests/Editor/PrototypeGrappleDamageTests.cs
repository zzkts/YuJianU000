using NUnit.Framework;
using UnityEngine;
using Yujian.Player;
using Yujian.Prototype;

namespace Yujian.Tests
{
    /// <summary>
    /// 钩爪伤害算式（2026-12-07）。
    ///
    /// 这些是纯函数，不碰 Transform、不播声音、不掷骰子，所以能逐个算式钉死。
    /// 之前这套算法散在四个私有方法里，其中两处是复制粘贴——测试根本碰不到。
    /// </summary>
    public class PrototypeGrappleDamageTests
    {
        private GameObject root;
        private PlayerCurrency currency;
        private PrototypeGrappleLoadout loadout;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("DamageMathRoot");

            currency = root.AddComponent<PlayerCurrency>();
            currency.AddMoney(5000000);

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

        [Test]
        public void BaseDamage_WithoutLoadout_IsRawDamage()
        {
            Assert.AreEqual(80f, PrototypeGrappleDamage.BaseDamage(80f, null), 0.0001f);
        }

        [Test]
        public void BaseDamage_WithEnhancement_ScalesByPercent()
        {
            // 一级基础伤害 = +8%
            loadout.TryPurchaseEnhancement(GrappleEnhancement.BaseDamage);

            Assert.AreEqual(86.4f, PrototypeGrappleDamage.BaseDamage(80f, loadout), 0.0001f);
        }

        [Test]
        public void WithCrit_MultipliesOnlyWhenCrit()
        {
            Assert.AreEqual(80f, PrototypeGrappleDamage.WithCrit(80f, false, 2f), 0.0001f);
            Assert.AreEqual(160f, PrototypeGrappleDamage.WithCrit(80f, true, 2f), 0.0001f);
        }

        [Test]
        public void CritChance_WithoutLoadout_IsZero()
        {
            Assert.AreEqual(0f, PrototypeGrappleDamage.CritChance(null), 0.0001f);
        }

        [Test]
        public void SmashDamage_WithoutSplit_UsesCritMultiplier()
        {
            // 没装备分裂型：800 血也只是 80 × 2
            float damage = PrototypeGrappleDamage.SmashDamage(80f, 2f, loadout, 800f);

            Assert.AreEqual(160f, damage, 0.0001f);
        }

        [Test]
        public void SmashDamage_WithSplit_UsesPercentOfMaxHealth()
        {
            // 买一只分裂型 → 自动装进空槽 → Lv.1 = 5% 起
            loadout.TryPurchase(GrappleType.Split);

            float expectedPercent = loadout.GetSplitTotalPercent();
            Assert.Greater(expectedPercent, 0f, "前置条件：分裂型应已装备");

            float damage = PrototypeGrappleDamage.SmashDamage(80f, 2f, loadout, 1000f);

            Assert.AreEqual(1000f * expectedPercent, damage, 0.0001f);

            // 注意：Lv.1 分裂型是 2 个头、5% + 3.75% = 8.75% → 1000 血只有 87.5，
            // 反而**低于**普攻暴击的 160。要升到 3 级（3 个头、约 16.2%）才反超。
            // 这是平衡数据，不是算法错误，所以这里只钉算式，不假设强弱。
            Assert.Less(damage, 160f, "Lv.1 分裂型的满槽伤害应低于 160（平衡现状）");
        }

        [Test]
        public void SmashDamage_WithZeroHealthTarget_FallsBackToFlat()
        {
            loadout.TryPurchase(GrappleType.Split);

            float damage = PrototypeGrappleDamage.SmashDamage(80f, 2f, loadout, 0f);

            Assert.AreEqual(160f, damage, 0.0001f);
        }
    }
}
