using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Yujian.Prototype;

namespace Yujian.Tests
{
    /// <summary>
    /// 船体生命（2026-12-24）：
    ///   · 默认 3 点；撞上聚合体扣 1 点；
    ///   · 无敌帧（防止贴着聚合体每帧扣血）；
    ///   · 归零后延迟给「可返航」信号；
    ///   · 每趟重置；
    ///   · 撞上判定来自 PrototypeBoatCollision.Resolve 的 hitEnemy（船不是物理刚体）。
    /// </summary>
    public class PrototypeBoatHealthTests : WhiteBoxTestBase
    {
        private PrototypeBoatEnemy MakeEnemy(Vector3 position)
        {
            GameObject enemyObject = NewGameObject("BoatHealthTestEnemy");
            PrototypeBoatEnemy enemy = enemyObject.AddComponent<PrototypeBoatEnemy>();

            // EditMode 下 AddComponent 不跑 Awake：显式 ResetForBattle 让 IsAlive 成立
            enemy.ResetForBattle(position);
            enemyObject.transform.localScale = new Vector3(4f, 3f, 4f);
            return enemy;
        }

        // ---------------- 碰撞判定 ----------------

        [Test]
        public void Resolve_NotOverlapping_ReturnsNoHit()
        {
            PrototypeBoatEnemy enemy = MakeEnemy(new Vector3(0f, 0f, 20f));
            List<PrototypeBoatEnemy> enemies = new List<PrototypeBoatEnemy> { enemy };

            Vector3 resolved = PrototypeBoatCollision.Resolve(Vector3.zero, Vector3.forward,
                2.8f, 1.3f, enemies, out PrototypeBoatEnemy hit);

            Assert.IsNull(hit, "离得远不算撞击");
            Assert.AreEqual(Vector3.zero, resolved, "没撞到位置不变");
        }

        [Test]
        public void Resolve_Overlapping_ReportsEnemyAndPushesBoatOut()
        {
            PrototypeBoatEnemy enemy = MakeEnemy(new Vector3(0f, 0f, 4f));
            List<PrototypeBoatEnemy> enemies = new List<PrototypeBoatEnemy> { enemy };

            Vector3 resolved = PrototypeBoatCollision.Resolve(Vector3.zero, Vector3.forward,
                2.8f, 1.3f, enemies, out PrototypeBoatEnemy hit);

            Assert.AreSame(enemy, hit, "重叠时应报出撞上的聚合体");
            Assert.Less(resolved.z, -1f, "船应被沿反方向推离聚合体（z 轴上被顶回）");
        }

        // ---------------- 生命值 / 无敌帧 / 归零 ----------------

        [Test]
        public void Defaults_ThreeHealth_EachHitCostsOne()
        {
            GameObject root = NewGameObject("BoatHealthDefaultRoot");
            PrototypeBoatHealth health = root.AddComponent<PrototypeBoatHealth>();
            health.Initialize(null);

            Assert.AreEqual(3, health.MaxHealth, "默认 3 点生命");
            Assert.AreEqual(3, health.CurrentHealth);
            Assert.IsFalse(health.IsSunk);

            PrototypeBoatEnemy enemy = MakeEnemy(new Vector3(0f, 0f, 4f));

            Assert.IsTrue(health.OnHullCollision(enemy), "第一次撞应扣血");
            Assert.AreEqual(2, health.CurrentHealth, "每次扣 1 点");
            Assert.IsTrue(health.IsInvulnerable, "受击后进入无敌帧");

            Assert.IsFalse(health.OnHullCollision(enemy), "无敌帧内不重复扣血");
            Assert.AreEqual(2, health.CurrentHealth);
        }

        [Test]
        public void AfterInvulnerability_NextHitDamagesAgain_ThenSunkAndReturnReadyAfterDelay()
        {
            GameObject root = NewGameObject("BoatHealthSinkRoot");
            PrototypeBoatHealth health = root.AddComponent<PrototypeBoatHealth>();
            health.Initialize(null);
            PrototypeBoatEnemy enemy = MakeEnemy(new Vector3(0f, 0f, 4f));

            // 第 1 次撞：3 → 2
            Assert.IsTrue(health.OnHullCollision(enemy));
            Assert.AreEqual(2, health.CurrentHealth);

            // 无敌帧只过一半：还不能扣
            health.Tick(0.5f);
            Assert.IsFalse(health.OnHullCollision(enemy));
            Assert.AreEqual(2, health.CurrentHealth);

            // 无敌帧走完：再撞 2 → 1
            health.Tick(0.5f);
            Assert.IsTrue(health.OnHullCollision(enemy));
            Assert.AreEqual(1, health.CurrentHealth);
            Assert.IsFalse(health.IsSunk);

            // 第三次：1 → 0，沉船；返航延迟未到前 ReturnReady 仍为 false
            health.Tick(1f);
            Assert.IsTrue(health.OnHullCollision(enemy));
            Assert.AreEqual(0, health.CurrentHealth);
            Assert.IsTrue(health.IsSunk, "生命归零即沉船");
            Assert.IsFalse(health.ReturnReady, "刚沉船还没到返航时间");

            Assert.IsFalse(health.OnHullCollision(enemy), "沉船后不再扣血");

            health.Tick(0.99f);
            Assert.IsFalse(health.ReturnReady, "延迟 1 秒未到不返航");

            health.Tick(0.02f);
            Assert.IsTrue(health.ReturnReady, "满 1 秒后给出返航信号");
        }

        [Test]
        public void ResetForBattle_RestoresFullHealthAndClearsTimers()
        {
            GameObject root = NewGameObject("BoatHealthResetRoot");
            PrototypeBoatHealth health = root.AddComponent<PrototypeBoatHealth>();
            health.Initialize(null);
            PrototypeBoatEnemy enemy = MakeEnemy(new Vector3(0f, 0f, 4f));

            for (int i = 0; i < 3; i++)
            {
                health.OnHullCollision(enemy);
                health.Tick(1f);
            }

            Assert.IsTrue(health.IsSunk);
            Assert.IsTrue(health.ReturnReady);

            health.ResetForBattle();

            Assert.AreEqual(3, health.CurrentHealth, "新一趟满血");
            Assert.IsFalse(health.IsSunk);
            Assert.IsFalse(health.ReturnReady);
            Assert.IsFalse(health.IsInvulnerable);
        }

        [Test]
        public void NullEnemy_DoesNothing()
        {
            GameObject root = NewGameObject("BoatHealthNullRoot");
            PrototypeBoatHealth health = root.AddComponent<PrototypeBoatHealth>();
            health.Initialize(null);

            Assert.IsFalse(health.OnHullCollision(null));
            Assert.AreEqual(3, health.CurrentHealth);
        }

        // ---------------- HUD ----------------

        [Test]
        public void Hud_ShowsHullHealthAsDotsAndFraction()
        {
            GameObject root = NewGameObject("BoatHullHudRoot");
            PrototypeBoatHud hud = root.AddComponent<PrototypeBoatHud>();
            hud.EnsureBuilt();

            hud.SetHullHealth(2, 3);

            StringAssert.Contains("2/3", hud.HullText, "文案应含 2/3");
            StringAssert.Contains("●●○", hud.HullText, "两实心一空心");

            Transform node = hud.transform.Find("BoatHudCanvas/Hull");
            Assert.IsNotNull(node, "HUD 里应有 Hull 文本节点");
            StringAssert.Contains("2/3", node.GetComponent<Text>().text);
            StringAssert.Contains("2/3", node.GetComponent<Text>().text, "文本组件也要更新");
        }

        [Test]
        public void Hud_LowHealth_UsesLowColor()
        {
            GameObject root = NewGameObject("BoatHullHudLowRoot");
            PrototypeBoatHud hud = root.AddComponent<PrototypeBoatHud>();
            hud.EnsureBuilt();

            Transform node = hud.transform.Find("BoatHudCanvas/Hull");
            Assert.IsNotNull(node);
            Text label = node.GetComponent<Text>();

            hud.SetHullHealth(1, 3);
            Assert.AreEqual(hud.hullLowColor, label.color, "只剩 1 点用警示色");

            hud.SetHullHealth(0, 3);
            Assert.AreEqual(hud.hullEmptyColor, label.color, "归零用灰色");

            hud.SetHullHealth(3, 3);
            Assert.AreEqual(hud.hull.color, label.color, "满血用默认色");
        }
    }
}
