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
        private readonly List<AudioListener> listeners = new List<AudioListener>();
        private readonly List<Behaviour> behaviours = new List<Behaviour>();

        /// <summary>已经接管了多少个组件。给日志和调试用。</summary>
        public int SuppressedCount => canvases.Count + listeners.Count + behaviours.Count;

        /// <summary>
        /// 接管。**必须在自建 HUD 之前调用**——否则会把自己刚建的 Canvas 也关掉。
        /// </summary>
        public void Suppress(Object context, bool log)
        {
            Canvas[] allCanvases = Object.FindObjectsByType<Canvas>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            for (int i = 0; i < allCanvases.Length; i++)
            {
                // 只关 enabled，不 SetActive(false)：UI 脚本继续跑，避免空引用刷屏
                if (allCanvases[i].enabled)
                {
                    allCanvases[i].enabled = false;
                    canvases.Add(allCanvases[i]);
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
        public void Restore()
        {
            for (int i = 0; i < canvases.Count; i++)
            {
                if (canvases[i] != null)
                {
                    canvases[i].enabled = true;
                }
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
            listeners.Clear();
            behaviours.Clear();
        }
    }
}
