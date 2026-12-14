using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Yujian.Mining;

namespace Yujian.Prototype
{
    /// <summary>
    /// 临时接管场景，并保证能原样还回去（2026-12-04 从战斗主类拆出）。
    ///
    /// 为什么需要它：第一人称原型要盖住原 HUD、要独占左键、要只有一个 AudioListener。
    /// 这三件事都得在运行时去关别人的组件——关得容易，还回去才难。
    /// 所以每一处改动都记在列表里，<see cref="Restore"/> 逐个还原；
    /// 而且**只在 Play 期间生效**，退出 Play 后场景文件本来就没被动过。
    ///
    /// 之所以做成普通类而不是 MonoBehaviour：它没有需要 Inspector 调的参数，
    /// 也没有生命周期——纯粹是「记下我关了谁」的账本。
    /// </summary>
    public class PrototypeSceneTakeover
    {
        private readonly List<Canvas> canvases = new List<Canvas>();

        /// <summary>
        /// 每个 Canvas 在接管**之前**的 enabled 状态。
        ///
        /// 为什么要存：扫描时会把「当前本来就关着」的 Canvas 也记进来（例如
        /// SetArea 已经先调 ApplyPanels 把建筑面板关掉了）。还原时必须回到原样，
        /// 而不是一律设 true —— 否则会把本该隐藏的面板一起打开。
        /// </summary>
        private readonly List<bool> canvasEnabledBefore = new List<bool>();
        private readonly List<AudioListener> listeners = new List<AudioListener>();
        private readonly List<Behaviour> behaviours = new List<Behaviour>();

        /// <summary>已经接管了多少个组件。给日志和调试用。</summary>
        public int SuppressedCount => canvases.Count + listeners.Count + behaviours.Count;

        /// <summary>
        /// 接管。**必须在自建 HUD 之前调用**——否则会把自己刚建的 Canvas 也关掉。
        /// </summary>
        public void Suppress(Object context, bool log, Canvas exclude = null)
        {
            // **包含失活对象**：SetArea 会先调 ApplyPanels 把建筑/商店面板关掉，
            // 如果这里只找激活的 Canvas，那些面板就漏出接管范围，
            // 之后任何逻辑把它们重新打开都会直接显示在海战里。
            Canvas[] allCanvases = Object.FindObjectsByType<Canvas>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            for (int i = 0; i < allCanvases.Length; i++)
            {
                Canvas canvas = allCanvases[i];

                // 战斗自己的 HUD 必须豁免：它是「开船阶段要用的 UI」
                // （准星、耐力条、伤害跳字、操作提示全在里面）。
                // 不排除的话，第二次进战斗时它会被当成岛屿 UI 压掉。
                if (canvas == exclude)
                {
                    continue;
                }

                // 只关 enabled，不 SetActive(false)：UI 脚本继续跑，避免空引用刷屏
                canvases.Add(canvas);
                canvasEnabledBefore.Add(canvas.enabled);

                if (canvas.enabled)
                {
                    canvas.enabled = false;
                }
            }

            AudioListener[] allListeners = Object.FindObjectsByType<AudioListener>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            for (int i = 0; i < allListeners.Length; i++)
            {
                if (allListeners[i].enabled)
                {
                    allListeners[i].enabled = false;
                    listeners.Add(allListeners[i]);
                }
            }

            // 左键是钩爪的，不能再触发「点入口进关卡」
            DisableAll<MiningEntranceRouter>(context);

            // 进关卡时 MiningInput 会用同一次左键挖矿，一并停掉
            DisableAll<MiningInput>(context);

            if (log)
            {
                Debug.Log($"[Boat] 已接管场景：隐藏 {canvases.Count} 个 Canvas、" +
                          $"停用 {listeners.Count} 个 AudioListener、" +
                          $"{behaviours.Count} 个抢左键的组件。退出 Play 自动还原。", context);
            }
        }

        private void DisableAll<T>(Object context) where T : Behaviour
        {
            T[] found = Object.FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            for (int i = 0; i < found.Length; i++)
            {
                if (found[i].enabled)
                {
                    found[i].enabled = false;
                    behaviours.Add(found[i]);
                }
            }
        }

        /// <summary>还原所有被关掉的组件。已销毁的（场景卸载中）自动跳过。</summary>
        /// <summary>
        /// 战斗期间每帧调用：把被压制的 Canvas 重新关掉。
        ///
        /// <see cref="Suppress"/> 是一次性的。如果某个 UI 有自己的 Update，
        /// 跟着区域状态把 Canvas.enabled 又设回 true，界面就会漏出来——
        /// 表现为「进了海战，岛屿面板还在」。
        ///
        /// 只遍历已记录的列表（通常个位数），不重新扫描场景，开销可以忽略。
        /// </summary>
        public void EnforceSuppressed()
        {
            for (int i = 0; i < canvases.Count; i++)
            {
                Canvas canvas = canvases[i];

                if (canvas != null && canvas.enabled)
                {
                    canvas.enabled = false;
                }
            }
        }

        public void Restore()
        {
            for (int i = 0; i < canvases.Count; i++)
            {
                if (canvases[i] == null)
                {
                    continue;
                }

                // 回到接管**之前**的状态，而不是一律打开：
                // 接管时本来就关着的面板（比如建筑区的手册）不该被顺手拉起来。
                bool wasEnabled = i < canvasEnabledBefore.Count && canvasEnabledBefore[i];
                canvases[i].enabled = wasEnabled;
            }

            for (int i = 0; i < listeners.Count; i++)
            {
                if (listeners[i] != null)
                {
                    listeners[i].enabled = true;
                }
            }

            for (int i = 0; i < behaviours.Count; i++)
            {
                if (behaviours[i] != null)
                {
                    behaviours[i].enabled = true;
                }
            }

            canvases.Clear();
            canvasEnabledBefore.Clear();
            listeners.Clear();
            behaviours.Clear();
        }
    }
}
