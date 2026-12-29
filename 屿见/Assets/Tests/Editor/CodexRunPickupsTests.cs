using NUnit.Framework;
using Yujian.Codex;
using Yujian.UI;

namespace Yujian.Tests
{
    /// <summary>
    /// 右侧「本趟拾取」图鉴图标栏的数据层（2026-12-26）：
    ///   · CodexRunPickups 一趟内按 id 去重收集、Reset 清空并发事件；
    ///   · 图标排布：每列 iconsPerColumn 个，放不下就向左叠下一列（GetSlot）。
    /// </summary>
    public class CodexRunPickupsTests
    {
        [SetUp]
        [TearDown]
        public void ResetLedger()
        {
            CodexRunPickups.Reset();
        }

        [Test]
        public void Record_AddsUniqueInOrder_AndIgnoresDuplicatesOrEmpty()
        {
            int changed = 0;
            CodexRunPickups.Changed += OnChanged;

            try
            {
                Assert.IsTrue(CodexRunPickups.Record("relic_still_tide"), "首次拾取应记入");
                Assert.IsFalse(CodexRunPickups.Record("relic_still_tide"), "同一趟重复拾取不重复占格");
                Assert.IsTrue(CodexRunPickups.Record("blueprint_lighthouse"), "不同物品继续记入");
                Assert.IsFalse(CodexRunPickups.Record(null), "空 id 忽略");
                Assert.IsFalse(CodexRunPickups.Record(string.Empty), "空串忽略");

                Assert.AreEqual(2, CodexRunPickups.Count, "本趟共 2 种");
                Assert.AreEqual("relic_still_tide", CodexRunPickups.Ids[0], "按拾取顺序");
                Assert.AreEqual("blueprint_lighthouse", CodexRunPickups.Ids[1]);
                Assert.AreEqual(2, changed, "只有成功记入才触发 Changed");
                Assert.IsTrue(CodexRunPickups.Contains("relic_still_tide"));
                Assert.IsFalse(CodexRunPickups.Contains("relic_old_compass"));
            }
            finally
            {
                CodexRunPickups.Changed -= OnChanged;
            }

            void OnChanged()
            {
                changed++;
            }
        }

        [Test]
        public void Reset_ClearsRun_AndFiresChangedOnlyWhenNotEmpty()
        {
            CodexRunPickups.Record("relic_still_tide");
            CodexRunPickups.Record("blueprint_lighthouse");

            int changed = 0;
            CodexRunPickups.Changed += OnChanged;

            try
            {
                CodexRunPickups.Reset();
                Assert.AreEqual(0, CodexRunPickups.Count, "Reset 应清空本趟记录");
                Assert.AreEqual(1, changed, "非空清空发一次 Changed");

                CodexRunPickups.Reset();
                Assert.AreEqual(1, changed, "已经空了再清不重复发事件");
            }
            finally
            {
                CodexRunPickups.Changed -= OnChanged;
            }

            void OnChanged()
            {
                changed++;
            }
        }

        [Test]
        public void GetSlot_FillsRightmostColumnTopToBottom_ThenStacksLeftColumn()
        {
            // 每列 6 个：0..5 在最右列（column 0），第 6 个开始叠第二列（column 1）
            CodexBattleRailUI.GetSlot(0, 6, out int col, out int row);
            Assert.AreEqual(0, col);
            Assert.AreEqual(0, row);

            CodexBattleRailUI.GetSlot(5, 6, out col, out row);
            Assert.AreEqual(0, col);
            Assert.AreEqual(5, row);

            CodexBattleRailUI.GetSlot(6, 6, out col, out row);
            Assert.AreEqual(1, col, "第 7 个图标应叠到左侧第二列");
            Assert.AreEqual(0, row, "第二列从顶部重新排");

            CodexBattleRailUI.GetSlot(12, 6, out col, out row);
            Assert.AreEqual(2, col, "再多则继续向左叠第三列");
            Assert.AreEqual(0, row);

            CodexBattleRailUI.GetSlot(-3, 6, out col, out row);
            Assert.AreEqual(0, col);
            Assert.AreEqual(0, row);
        }
    }
}
