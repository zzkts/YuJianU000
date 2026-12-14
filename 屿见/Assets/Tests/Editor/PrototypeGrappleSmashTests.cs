using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Yujian.Player;
using Yujian.Prototype;

namespace Yujian.Tests
{
    /// <summary>
    /// 「槽满 → 重击 → 收尾特效」这条链（2026-12-10）。
    ///
    /// 用户报的现象是「槽满没反馈，下次发射才出现」。这条链上一共有三个可能断点：
    ///   1. 满槽判定永远为 false（数值差一点，耐力又在衰减）；
    ///   2. 判定为真但没调 Smash；
    ///   3. Smash 没抛 Released。
    /// 这里把 1 和 3 钉死。
    /// </summary>
    public class PrototypeGrappleSmashTests
    {
        private GameObject root;
        private GameObject enemyRoot;
        private PrototypeBoatGrapple grapple;
        private PrototypeBoatEnemy enemy;

        [SetUp]
        public void SetUp()
        {
            LogAssert.ignoreFailingMessages = true;

            root = new GameObject("SmashRoot");

            GameObject cameraObject = new GameObject("Cam");
            cameraObject.transform.SetParent(root.transform, false);
            cameraObject.AddComponent<Camera>();

            GameObject boat = new GameObject("Boat");
            boat.transform.SetParent(root.transform, false);

            grapple = root.AddComponent<PrototypeBoatGrapple>();
            grapple.Configure(cameraObject.GetComponent<Camera>(), boat.transform, null, -1.4f);

            enemyRoot = new GameObject("Enemy");
            enemy = enemyRoot.AddComponent<PrototypeBoatEnemy>();
            enemy.ConfigureStamina(100f, 0f, 5f, 8f, 0f);

            // EditMode 里 AddComponent **不会**触发 Awake（普通 MonoBehaviour 只在播放模式走生命周期），
            // 所以血量还停在 0 —— 那样任何伤害都算「致死」，lethal 恒为 true。
            // 这里显式跑一次战斗重置，把血量拉满。
            enemy.ResetForBattle(enemyRoot.transform.position);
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
        public void IsGaugeFull_AcceptsNearlyFullValue()
        {
            enemy.BeginStamina();
            enemy.AddStamina(99.6f);

            Assert.Less(enemy.Stamina01, 1f, "前置：数值还没到 100%");
            Assert.IsTrue(PrototypeBoatGrapple.IsGaugeFull(enemy),
                "差 0.4% 也应该算满——HUD 早就画满了，玩家看不出来");
        }

        [Test]
        public void IsGaugeFull_RejectsEmptyOrDead()
        {
            enemy.BeginStamina();

            Assert.IsFalse(PrototypeBoatGrapple.IsGaugeFull(enemy), "刚咬住时不该算满");
            Assert.IsFalse(PrototypeBoatGrapple.IsGaugeFull(null), "null 不该算满");
        }

        [Test]
        public void Smash_ReportsLethal_WhenDamageDropsHealthToZero()
        {
            bool lethal = false;
            grapple.Released += (_, flag) => lethal = flag;

            // 留 1 点血：重击必然打死
            enemy.TakeDamage(enemy.MaxHealth - 1f);

            grapple.AttachForTest(enemy);
            grapple.SmashForTest();

            Assert.IsTrue(lethal, "把血打空时应该走击杀反馈");
        }

        [Test]
        public void Smash_ReportsNormal_WhenTargetSurvives()
        {
            bool lethal = true;
            grapple.Released += (_, flag) => lethal = flag;

            grapple.AttachForTest(enemy);
            grapple.SmashForTest();

            Assert.IsFalse(lethal, "还有血时应走普通反馈");
        }

        [Test]
        public void Smash_EntersBulletTime_ThenRetracts()
        {
            grapple.Released += (_, __) => { };

            grapple.AttachForTest(enemy);
            grapple.SmashForTest();

            Assert.IsTrue(grapple.IsInBulletTime, "槽满后应先进入子弹时间，钩爪仍咬着");

            // 推进超过子弹时间时长 → 应转入收绳
            grapple.Tick(2f, Vector3.zero, Vector3.zero);

            Assert.IsFalse(grapple.IsInBulletTime, "时长到了应退出子弹时间");
        }

        [Test]
        public void Smash_WithoutSubscriber_DoesNotWait()
        {
            grapple.AttachForTest(enemy);
            grapple.SmashForTest();

            // 没人接演出时不空等：直接收绳
            Assert.IsFalse(grapple.IsInBulletTime, "没有订阅者时应立刻走收绳");
        }

        [Test]
        public void Smash_RaisesReleasedOnce()
        {
            int fired = 0;
            bool lastLethal = false;
            Vector3 point = Vector3.zero;

            grapple.Released += (p, lethal) =>
            {
                fired++;
                point = p;
                lastLethal = lethal;
            };

            grapple.AttachForTest(enemy);
            grapple.SmashForTest();

            Assert.AreEqual(1, fired, "重击应该刚好抛一次 Released");
            Assert.AreEqual(enemy.transform.position.x, point.x, 1f, "参数应是咬住的位置");
        }
    }
}
