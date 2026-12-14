using System.Collections.Generic;
using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 漂流瓶内容库（2026-12-08）。
    ///
    /// 把若干 <see cref="BottleContentData"/> 收在一起，按瓶子种类随机挑一份。
    /// 没有库也能跑——<see cref="PrototypeBottleIntroUI"/> 会退回内置文案，
    /// 这样策划还没配内容时不会出现「点了瓶子什么都没有」。
    /// </summary>
    [CreateAssetMenu(fileName = "BottleContentLibrary", menuName = "屿见/漂流瓶/内容库", order = 11)]
    public class BottleContentLibrary : ScriptableObject
    {
        [Tooltip("全部可用的介绍内容。按 kind 分组随机")]
        [SerializeField] private List<BottleContentData> entries = new List<BottleContentData>();

        [Tooltip("同一个瓶子重复抽到同一条的概率会被这个排除；开着更不容易腻")]
        [SerializeField] private bool avoidRepeat = true;

        private string lastPickedName;

        /// <summary>
        /// 取一份内容。三层兜底：
        ///   1. 标签 + 种类都匹配；
        ///   2. 指定了标签但没有匹配 → 退回只按种类；
        ///   3. 该种类一条都没有 → 返回 null（调用方退内置文案）。
        /// 这样「新加一个标签但还没配内容」不会让玩家点到空界面。
        /// </summary>
        public BottleContentData Pick(BottleKind kind, string tag = null)
        {
            List<BottleContentData> matches = new List<BottleContentData>();

            for (int i = 0; i < entries.Count; i++)
            {
                BottleContentData entry = entries[i];

                if (entry == null || entry.Kind != kind)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(tag) && !entry.HasTag(tag))
                {
                    continue;
                }

                matches.Add(entry);
            }

            if (matches.Count == 0 && !string.IsNullOrEmpty(tag))
            {
                return Pick(kind);
            }

            if (matches.Count == 0)
            {
                return null;
            }

            if (avoidRepeat && matches.Count > 1)
            {
                List<BottleContentData> all = new List<BottleContentData>(matches);
                matches.RemoveAll(entry => entry.name == lastPickedName);

                // 全被剔掉（这类内容只有一条、或上一条刚好是它）→ 退回全集，
                // 否则下面 Random.Range(0,0) 之后取 [0] 会抛越界
                if (matches.Count == 0)
                {
                    matches = all;
                }
            }

            BottleContentData picked = matches[Random.Range(0, matches.Count)];
            lastPickedName = picked != null ? picked.name : null;

            return picked;
        }

        /// <summary>工具/测试用：往库里加一条。</summary>
        public void Add(BottleContentData entry)
        {
            if (entry != null)
            {
                entries.Add(entry);
            }
        }

        public int CountOf(BottleKind kind)
        {
            int count = 0;

            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] != null && entries[i].Kind == kind)
                {
                    count++;
                }
            }

            return count;
        }
    }
}
