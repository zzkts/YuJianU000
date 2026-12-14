using System;
using System.Collections.Generic;
using UnityEngine;

namespace Yujian.BuildingRepair
{
    /// <summary>
    /// 一个可修复的建筑（2026-12-12）。一张资产 = 一栋楼。
    /// 部位清单就是"这栋楼需要哪些部件"：确认时用集合相等判定，不单独建槽位表。
    /// </summary>
    [CreateAssetMenu(menuName = "屿见/建筑修复/建筑定义", fileName = "BuildingRepairDefinition")]
    public class BuildingRepairDefinition : ScriptableObject
    {
        [Header("标识")]
        [Tooltip("建筑唯一 ID。存档里记这个")]
        public string buildingId = "organ_museum";

        [Tooltip("UI 上显示的名字")]
        public string displayName = "风琴博物馆";

        [TextArea(2, 4)]
        public string description = "鼓浪屿八卦楼的风琴博物馆，红色屋顶与红砖墙。";

        [Header("占位外观（无美术资源时用色块）")]
        public Color silhouetteColor = new Color(0.32f, 0.34f, 0.38f, 1f);

        [Tooltip("修复完成后的建筑颜色（场景里的占位方块）")]
        public Color repairedColor = new Color(0.72f, 0.42f, 0.36f, 1f);

        [Header("美术（2026-12-13 接入八卦楼四张图）")]
        [Tooltip("未修复时显示在 2D 目标区域的蓝图")]
        public Sprite blueprint;

        [Tooltip("修复完成后，遗址位置显示的建筑图（占位：用完整线稿做公告板）")]
        public Sprite repaired;

        [Header("部位清单")]
        public List<BuildingPartEntry> parts = new List<BuildingPartEntry>();

        public bool IsValid()
        {
            if (string.IsNullOrWhiteSpace(buildingId) || parts == null || parts.Count == 0)
            {
                return false;
            }

            HashSet<string> seen = new HashSet<string>();

            for (int i = 0; i < parts.Count; i++)
            {
                BuildingPartEntry part = parts[i];

                if (part == null || string.IsNullOrWhiteSpace(part.id))
                {
                    return false;
                }

                // 同一栋楼里 ID 必须唯一：判定用的是 ID 集合，重复 ID 会让"漏装"被吞掉
                if (!seen.Add(part.id))
                {
                    Debug.LogError($"[建筑修复] {buildingId} 的部位 ID 重复：{part.id}", this);
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>一个建筑部件。anchor 只是"放在 2D 图的哪个位置"，不参与判定。</summary>
    [Serializable]
    public class BuildingPartEntry
    {
        public string id = "red_roof";
        public string displayName = "红屋顶";
        public string tag = "roof";
        public Color color = new Color(0.74f, 0.32f, 0.30f, 1f);

        [Tooltip("部位栏里的图标（特写线稿，便于辨认）")]
        public Sprite sprite;

        [Tooltip("放上去之后覆盖在蓝图上的图。必须是从**同一张完整线稿**上切下来的，" +
                 "否则和蓝图对不上（2026-12-13 的教训）")]
        public Sprite overlay;

        [Tooltip("层级：数字越大越上面。文件名里的数字即层级（线稿2 盖住 线稿1）")]
        public int layer = 1;

        [Tooltip("整幅覆盖：图片与蓝图同尺寸同构图，摆放时直接铺满目标区域")]
        public bool fullFrame = false;

        [Tooltip("放置位置：在 2D 目标图上的归一化中心点（0~1，左下为原点）")]
        public Vector2 anchor = new Vector2(0.5f, 0.8f);

        [Tooltip("该部件在 2D 图上的归一化尺寸")]
        public Vector2 size = new Vector2(0.5f, 0.22f);
    }
}
