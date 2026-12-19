using System;
using System.Collections.Generic;

namespace Yujian.Prototype
{
    /// <summary>
    /// 方案 B「船上工作台」三选一的薄封装：面板本身复用 <see cref="RunBuffPanel"/>，
    /// 这里只负责标题文案与「当前打开的是不是工作台面板」的追踪。
    ///
    /// PrototypeGrowthFlow 用 <c>RunBuffPanel.IsOpen || BoatWorkbenchUI.IsOpen</c> 判断是否有面板挡着，
    /// 所以工作台显示期间本类的 <see cref="IsOpen"/> 必须为 true，确认或外部 Close 之后必须为 false。
    /// </summary>
    public static class BoatWorkbenchUI
    {
        private const string Title = "船上工作台 · 选择一项永久强化";

        private static bool showing;

        /// <summary>会话序号：防止旧面板的包装回调误清新面板的 showing 状态。</summary>
        private static int sessionId;

        /// <summary>工作台面板当前是否打开。以底层 RunBuffPanel 根物体仍存活为准，避免场景重载后留下过期的 showing。</summary>
        public static bool IsOpen => showing && RunBuffPanel.IsOpen;

        /// <summary>船上工作台三选一：标题「船上工作台 · 选择一项永久强化」+ summaryText（零件数 + 当前永久强化列表）+ 三个选项 + 确认。</summary>
        public static void Show(string summaryText, IReadOnlyList<string> optionLabels, Action<int> onPicked, Action onClosed = null)
        {
            int session = ++sessionId;
            showing = true;

            RunBuffPanel.ShowChoiceWithSummary(
                Title,
                summaryText,
                optionLabels,
                index =>
                {
                    // 确认路径：RunBuffPanel 先调 onPicked 再调 onClosed，两处都清掉 showing
                    if (sessionId == session)
                    {
                        showing = false;
                    }

                    if (onPicked != null)
                    {
                        onPicked(index);
                    }
                },
                () =>
                {
                    // 只有仍是当前会话的关闭才清 showing 并转发用户回调；
                    // 旧面板被替换/已被新会话顶掉时的迟到回调直接丢弃
                    if (sessionId != session)
                    {
                        return;
                    }

                    showing = false;

                    if (onClosed != null)
                    {
                        onClosed();
                    }
                });

            // 若开面板过程中旧面板的 onClosed 没有重入改状态，确保 showing 与已打开的新面板一致
            if (sessionId == session)
            {
                showing = true;
            }
        }

        /// <summary>
        /// 关闭工作台面板。只在确实显示着工作台面板时才关底层 RunBuffPanel，
        /// 避免把无关的面板（例如方案 A 的结算面板）一起关掉。
        /// </summary>
        public static void Close()
        {
            bool wasShowing = showing;
            showing = false;
            sessionId++;

            if (wasShowing)
            {
                RunBuffPanel.Close();
            }
        }
    }
}
