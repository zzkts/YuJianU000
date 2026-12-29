using System.Collections.Generic;
using UnityEngine;

namespace Yujian.Codex
{
    /// <summary>
    /// 图鉴配置表（ScriptableObject 资产）。
    ///
    /// 策划案 2026-12-13：图鉴物品先做占位，重点是先有配置表，
    /// 以后直接往表里加行就能扩展，不用改代码。
    ///
    /// 资产放在 Resources/CodexCatalog 时运行时会自动加载；
    /// 没有资产时退回 <see cref="CreatePlaceholderCatalog"/> 里的内置占位表，
    /// 保证「打开就有一个能看的图鉴」，不会因为没建资产而空白。
    /// </summary>
    [CreateAssetMenu(menuName = "屿见/图鉴/图鉴配置表", fileName = "CodexCatalog", order = 700)]
    public class CodexCatalog : ScriptableObject
    {
        [Tooltip("图鉴物品。顺序就是图鉴里的显示顺序")]
        [SerializeField] private List<CodexEntry> entries = new List<CodexEntry>();

        private static CodexCatalog placeholder;

        /// <summary>表里的全部物品（只读）。</summary>
        public IReadOnlyList<CodexEntry> Entries => entries;

        /// <summary>按 id 查找。找不到返回 null。</summary>
        public CodexEntry Find(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                CodexEntry entry = entries[i];

                if (entry != null && entry.id == id)
                {
                    return entry;
                }
            }

            return null;
        }

        /// <summary>替换整张表。编辑器菜单创建默认配置表时使用。</summary>
        public void SetEntries(List<CodexEntry> items)
        {
            entries = items ?? new List<CodexEntry>();
        }

        /// <summary>
        /// 运行时取表：优先 Resources/CodexCatalog 资产，没有就用内置占位表。
        /// 占位表是运行时对象，不会写进项目。
        /// </summary>
        public static CodexCatalog LoadOrPlaceholder()
        {
            CodexCatalog asset = Resources.Load<CodexCatalog>("CodexCatalog");

            if (asset != null)
            {
                return asset;
            }

            if (placeholder == null)
            {
                placeholder = CreatePlaceholderCatalog();
            }

            return placeholder;
        }

        /// <summary>内置占位表：三类各两条，图标在运行时按类型生成。</summary>
        public static CodexCatalog CreatePlaceholderCatalog()
        {
            CodexCatalog catalog = CreateInstance<CodexCatalog>();
            catalog.name = "CodexCatalog(Placeholder)";

            catalog.entries = new List<CodexEntry>
            {
                new CodexEntry
                {
                    id = "relic_old_compass",
                    displayName = "旧罗盘",
                    category = CodexCategory.Relic,
                    description = "漂流瓶里捞到的旧罗盘，指针总指着海心。",
                    effectText = "占位：后续提供探索类增益。",
                    iconColor = new Color(0.72f, 0.60f, 0.38f, 1f),
                },
                new CodexEntry
                {
                    id = "relic_brass_bell",
                    displayName = "铜铃",
                    category = CodexCategory.Relic,
                    description = "渔村旧物，摇起来有很轻的潮声。",
                    effectText = "占位：后续提供收益类增益。",
                    iconColor = new Color(0.80f, 0.68f, 0.40f, 1f),
                },
                new CodexEntry
                {
                    id = "recipe_sea_salt",
                    displayName = "海盐结晶",
                    category = CodexCategory.Recipe,
                    description = "把海水晒成盐的土办法。",
                    effectText = "占位：后续解锁建筑配方。",
                    iconColor = new Color(0.62f, 0.82f, 0.90f, 1f),
                },
                new CodexEntry
                {
                    id = "recipe_gongfu_tea",
                    displayName = "工夫茶方",
                    category = CodexCategory.Recipe,
                    description = "闽南人家的待客茶序。",
                    effectText = "占位：后续解锁建筑配方。",
                    iconColor = new Color(0.55f, 0.78f, 0.62f, 1f),
                },
                new CodexEntry
                {
                    id = "blueprint_wood_pier",
                    displayName = "木栈台",
                    category = CodexCategory.Blueprint,
                    description = "往浅滩上架一段木栈台。",
                    effectText = "占位：后续解锁可建造建筑。",
                    iconColor = new Color(0.60f, 0.72f, 0.92f, 1f),
                },
                new CodexEntry
                {
                    id = "blueprint_lighthouse",
                    displayName = "灯塔图纸",
                    category = CodexCategory.Blueprint,
                    description = "一座小灯塔的草图。",
                    effectText = "占位：后续解锁可建造建筑。",
                    iconColor = new Color(0.62f, 0.80f, 0.95f, 1f),
                },
                new CodexEntry
                {
                    // 2026-12-24：出海战斗「聚合体随机掉落」第一件特殊道具（id 与 PrototypeBoatRelicCatalog.StillTideId 一致）
                    id = "relic_still_tide",
                    displayName = "定潮木牌",
                    category = CodexCategory.Relic,
                    description = "从聚合体碎块里掉出来的一块旧木牌，刻着镇潮的纹路。船停稳不摇时，钩爪沉得像锚。",
                    effectText = "停船（不按方向键）时，造成的伤害 +100%（本趟出海有效）。",
                    iconColor = new Color(0.35f, 0.86f, 0.82f, 1f),
                },
            };

            return catalog;
        }
    }
}
