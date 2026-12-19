using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Yujian.Prototype;

namespace Yujian.Tests
{
    /// <summary>
    /// 2026-12-17：钩爪回收改由鼠标滚轮驱动（向下滚动 = 回收，向上滚动 = 相反方向）。
    ///
    /// 这条测试锁死三件事：
    ///   1. 向下滚一格（-120）= 涨一次攻击槽（回收方向），转杆角度正向累加；
    ///   2. 向上滚一格（+120）= 扣一次攻击槽（相反方向），转杆角度回退；
    ///   3. 槽被滚满的那一格会触发重击（OnSmash）。
    /// </summary>
    public class PrototypeGrappleWheelTests
    {
        private GameObject root;
        private GameObject enemyRoot;
        private PrototypeBoatGrapple grapple;
        private PrototypeBoatEnemy enemy;

        [SetUp]
        public void SetUp()
        {
            LogAssert.ignoreFailingMessages = true;

            root = new GameObject("WheelRoot");

            GameObject cameraObject = new GameObject("Cam");
            cameraObject.transform.SetParent(root.transform, false);
            cameraObject.AddComponent<Camera>();

            GameObject boat = new GameObject("Boat");
            boat.transform.SetParent(root.transform, false);

            grapple = root.AddComponent<PrototypeBoatGrapple>();
            grapple.Configure(cameraObject.GetComponent<Camera>(), boat.transform, null, -1.4f);

            enemyRoot = new GameObject("Enemy");
            enemy = enemyRoot.AddComponent<PrototypeBoatEnemy>();
            // 每步涨 20：2 步（25% → 65%）还没满，方便观察增减
            enemy.ConfigureStamina(100f, 0f, 20f, 20f, 0.25f);
            enemy.ResetForBattle(enemyRoot.transform.position);
            enemy.BeginStamina();
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            PrototypeBoatGrapple.SuppressMouseTurn = false;

            if (enemyRoot != null)
            {
                Object.DestroyImmediate(enemyRoot);
            }

            if (root != null)
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void WheelDown_ReelsIn_AddsGauge_AndCrankAdvances()
        {
            grapple.AttachForTest(enemy);

            float before = enemy.Stamina01;
            float crankBefore = grapple.CrankAngleDegrees;

            // 向下滚 = 回收：Windows 一格 -120
            grapple.ApplyWheelScroll(new Vector2(0f, -120f));

            Assert.Greater(enemy.Stamina01, before, "向下滚一格应该涨一次攻击槽（回收方向）");
            Assert.Greater(grapple.CrankAngleDegrees, crankBefore, "向下滚时转杆角度应正向累加");
        }

        [Test]
        public void WheelUp_IsOpposite_DrainsGauge_AndCrankRewinds()
        {
            grapple.AttachForTest(enemy);

            // 先滚一下，让槽和转杆离开起点
            grapple.ApplyWheelScroll(new Vector2(0f, -120f));

            float before = enemy.Stamina01;
            float crankBefore = grapple.CrankAngleDegrees;

            // 向上滚 = 相反方向：扣槽，转杆回退
            grapple.ApplyWheelScroll(new Vector2(0f, 120f));

            Assert.Less(enemy.Stamina01, before, "向上滚应该扣槽（和向下滚相反）");
            Assert.Less(grapple.CrankAngleDegrees, crankBefore, "向上滚时转杆角度应回退");
        }

        [Test]
        public void WheelDown_FillingGauge_TriggersSmash()
        {
            enemy.ConfigureStamina(100f, 0f, 100f, 20f, 0.25f);
            enemy.ResetForBattle(enemyRoot.transform.position);
            enemy.BeginStamina();

            bool smashed = false;
            grapple.OnSmash += _ => smashed = true;

            grapple.AttachForTest(enemy);

            // 一格就涨满 → 当格触发重击
            grapple.ApplyWheelScroll(new Vector2(0f, -120f));

            Assert.IsTrue(smashed, "滚满攻击槽的那一格必须触发重击，不能等下一格");
        }

        [Test]
        public void SubNotchScroll_DoesNotTriggerAnything()
        {
            grapple.AttachForTest(enemy);

            float before = enemy.Stamina01;

            // 不足一格的抖动（例如触控板的小数）不结算
            grapple.ApplyWheelScroll(new Vector2(0f, 0.4f));

            Assert.AreEqual(before, enemy.Stamina01, 0.0001f, "不足一格不应改变攻击槽");
        }
    }
}
