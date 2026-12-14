using System;
using UnityEngine;

namespace Yujian.Codex
{
    /// <summary>
    /// 图鉴物品类型。与策划案配置表的「物品类型」一一对应：配方 / 蓝图 / 文物。
    ///
    /// 数值显式写死：以后新增类型只能追加，不能改已有值——
    /// 配置表资产里已经序列化的枚举值会静默指向别的类型。
    /// </summary>
    public enum CodexCategory
    {
        /// <summary>配方。</summary>
        Recipe = 0,

        /// <summary>蓝图。</summary>
        Blueprint = 1,

        /// <summary>文物（漂流瓶里的信物）。</summary>
        Relic = 2,
    }

    /// <summary>图鉴分类的中文名与遍历顺序。</summary>
    public static class CodexCategoryUtility
    {
        /// <summary>UI 页签使用的固定顺序：配方 → 蓝图 → 文物。</summary>
        public static readonly CodexCategory[] All =
        {
            CodexCategory.Recipe,
            CodexCategory.Blueprint,
            CodexCategory.Relic,
        };

        public static string ToChineseName(this CodexCategory category)
        {
            switch (category)
            {
                case CodexCategory.Recipe:
                    return "配方";
                case CodexCategory.Blueprint:
                    return "蓝图";
                case CodexCategory.Relic:
                    return "文物";
                default:
                    return category.ToString();
            }
        }
    }

    /// <summary>
    /// 图鉴里的一件物品（配置表的一行）。
    ///
    /// 纯数据：不知道玩家收没收集、不知道 UI 长什么样。
    /// id 是跨存档 / 跨事件的稳定标识，漂瓶以后发信物时传的就是它。
    /// </summary>
    [Serializable]
    public class CodexEntry
    {
        [Tooltip("稳定 ID，例如 relic_old_compass。收集事件、存档都靠它，不要随便改")]
        public string id = string.Empty;

        [Tooltip("显示名称")]
        public string displayName = string.Empty;

        [Tooltip("物品类型：配方 / 蓝图 / 文物")]
        public CodexCategory category = CodexCategory.Relic;

        [Tooltip("图鉴里的一句话描述")]
        [TextArea(2, 4)]
        public string description = string.Empty;

        [Tooltip("功能效果文案。本期只显示文字，实际增益后续再做")]
        [TextArea(2, 4)]
        public string effectText = string.Empty;

        [Tooltip("解锁后显示的图标。留空时按类型生成占位图形")]
        public Sprite icon;

        [Tooltip("占位图标的染色。接了真实 icon 后这个颜色不再生效")]
        public Color iconColor = new Color(0.55f, 0.78f, 0.95f, 1f);

        /// <summary>配置是否有效：id 与名称都填了才算。</summary>
        public bool IsValid => !string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(displayName);
    }
}
