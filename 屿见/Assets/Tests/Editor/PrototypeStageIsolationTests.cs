using NUnit.Framework;
using UnityEngine;
using Yujian.Prototype;

namespace Yujian.Tests
{
    /// <summary>
    /// 阶段隔离：进海战时岛屿 UI 要被压掉，但**战斗自己的 HUD 必须留着**。
    ///
    /// 这条测试是为了锁住 2026-12-07 的回归：
    /// Suppress 改成扫描全部 Canvas（含失活）之后，第二次进战斗时上一次建的 HUD
    /// 也在场景里，会被当成岛屿 UI 一起压掉 —— 玩家看不到准星、耐力条、伤害跳字。
    ///
    /// 三个断言点对应三个真实失效场景：
    ///   1. 岛屿 UI 没被压 → 海战里还能看到建筑面板
    ///   2. HUD 被压 → 开船时没有准星和伤害反馈
    ///   3. EnforceSuppressed 每帧跑，把 HUD 又压回去 → 只有第一帧能看见
    /// </summary>
    public class PrototypeStageIsolationTests
    {
        [Test]
        public void Suppress_KeepsBattleHud_AndHidesIslandUi()
        {
            GameObject islandObject = new GameObject("IslandCanvas", typeof(Canvas));
            GameObject hudObject = new GameObject("BoatHudCanvas", typeof(Canvas));

            Canvas islandCanvas = islandObject.GetComponent<Canvas>();
            Canvas hudCanvas = hudObject.GetComponent<Canvas>();

            PrototypeSceneTakeover takeover = new PrototypeSceneTakeover();

            takeover.Suppress(null, false, hudCanvas);

            Assert.IsFalse(islandCanvas.enabled, "岛屿 UI 必须被压掉，否则海战里会看到建筑面板");
            Assert.IsTrue(hudCanvas.enabled, "战斗 HUD 必须保留（准星 / 耐力条 / 伤害跳字 / 操作提示）");

            // 战斗期间每帧都会跑一次，不能把 HUD 也压掉
            takeover.EnforceSuppressed();

            Assert.IsFalse(islandCanvas.enabled, "Enforce 之后岛屿 UI 应该仍然是关的");
            Assert.IsTrue(hudCanvas.enabled, "Enforce 之后 HUD 必须仍然可见");

            takeover.Restore();

            Assert.IsTrue(islandCanvas.enabled, "退出战斗后岛屿 UI 要回来");
            Assert.IsTrue(hudCanvas.enabled, "HUD 不受还原影响");

            Object.DestroyImmediate(islandObject);
            Object.DestroyImmediate(hudObject);
        }

        [Test]
        public void Suppress_RestoresOnlyWhatWasVisible()
        {
            // 接管时本来就关着的面板，还原后不该被顺手打开
            GameObject hiddenIsland = new GameObject("HiddenPanelCanvas", typeof(Canvas));
            Canvas hiddenCanvas = hiddenIsland.GetComponent<Canvas>();
            hiddenCanvas.enabled = false;

            PrototypeSceneTakeover takeover = new PrototypeSceneTakeover();
            takeover.Suppress(null, false, null);
            takeover.Restore();

            Assert.IsFalse(hiddenCanvas.enabled,
                "接管前就是关的 Canvas，还原后应该还是关的，不能一律设 true");

            Object.DestroyImmediate(hiddenIsland);
        }
    }
}
