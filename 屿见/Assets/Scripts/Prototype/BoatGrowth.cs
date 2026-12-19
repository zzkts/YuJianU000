using System;
using System.Collections.Generic;
using Yujian.Save;

namespace Yujian.Prototype
{
    /// <summary>
    /// 方案 B：出海获得的永久强化（回岛不清空，随存档）。
    /// 按稳定字符串 ID（如 hook_hold_time）记层数，不用枚举下标——以后加选项不会错位。
    /// 存档对接见 Save/BoatGrowthSaveParticipant.cs。
    /// </summary>
    public static class BoatGrowth
    {
        private static readonly Dictionary<string, int> levels = new Dictionary<string, int>();

        /// <summary>某选项当前永久层数；没有则 0。</summary>
        public static int GetLevel(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return 0;
            }

            return levels.TryGetValue(id, out int level) ? level : 0;
        }

        /// <summary>永久加一层；已到上限返回 false。</summary>
        public static bool AddLevel(string id, int maxStacks)
        {
            if (string.IsNullOrEmpty(id))
            {
                return false;
            }

            int current = GetLevel(id);

            if (maxStacks > 0 && current >= maxStacks)
            {
                return false;
            }

            levels[id] = current + 1;
            return true;
        }

        /// <summary>导出给存档用（按 id 排序，保证写盘结果稳定）。</summary>
        public static List<BoatGrowthEntry> Snapshot()
        {
            List<BoatGrowthEntry> list = new List<BoatGrowthEntry>(levels.Count);

            foreach (KeyValuePair<string, int> pair in levels)
            {
                if (pair.Value <= 0)
                {
                    continue;
                }

                list.Add(new BoatGrowthEntry
                {
                    id = pair.Key,
                    level = pair.Value,
                });
            }

            list.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            return list;
        }

        /// <summary>
        /// 从存档恢复。空/非法条目跳过，同一个 ID 有多条时取最大值；旧存档没有该字段时传 null 等价于空。
        /// 已知 ID 的层数夹到目录上限（防手改/损坏存档写出超过 maxStacks 的层数）；
        /// 目录里不认识的 ID 原样保留，兼容以后新增选项的存档。
        /// </summary>
        public static void RestoreFromSave(IReadOnlyList<BoatGrowthEntry> entries)
        {
            levels.Clear();

            if (entries == null)
            {
                return;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                BoatGrowthEntry entry = entries[i];

                if (entry == null || string.IsNullOrEmpty(entry.id) || entry.level <= 0)
                {
                    continue;
                }

                int level = entry.level;

                if (PrototypeGrowthCatalog.TryGet(entry.id, out GrowthOption option) && option.maxStacks > 0)
                {
                    level = Math.Min(level, option.maxStacks);
                }

                int existing = GetLevel(entry.id);

                if (level > existing)
                {
                    levels[entry.id] = level;
                }
            }
        }

        /// <summary>清空所有永久强化（测试 / 重置接口；洗点先不做）。</summary>
        public static void Clear()
        {
            levels.Clear();
        }
    }
}
