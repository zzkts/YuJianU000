namespace Yujian.Prototype
{
    /// <summary>
    /// 出海战斗里从垃圾聚合体掉落的特殊道具目录（2026-12-24）。
    ///
    /// 目前只做了一件：<see cref="StillTideId"/>「定潮木牌」。
    /// 后续要加「家书 / 特殊建筑图纸 / 其他特殊道具」时，在这里补 id、名字、效果文案即可
    /// （图鉴那边同名 id 加一行 CodexEntry，掉落时调 CodexCollection.Unlock）。
    /// 数值全部 [PLACEHOLDER]。
    /// </summary>
    public static class PrototypeBoatRelicCatalog
    {
        /// <summary>稳定 ID（图鉴、存档、拾取都认它，不要改名）。</summary>
        public const string StillTideId = "relic_still_tide";

        /// <summary>显示名。</summary>
        public const string StillTideName = "定潮木牌";

        /// <summary>定潮木牌：停船（方向键未输入）时的伤害加成 [PLACEHOLDER]：1.0 = +100%。</summary>
        public const float StillTideDamageBonus = 1.0f;

        /// <summary>道具显示名；未知 id 原样返回。</summary>
        public static string DisplayNameOf(string id)
        {
            return id == StillTideId ? StillTideName : (id ?? string.Empty);
        }

        /// <summary>道具效果说明（拾取提示用）；未知 id 返回空串。</summary>
        public static string EffectTextOf(string id)
        {
            if (id == StillTideId)
            {
                return $"停船（不按方向键）时，造成的伤害 +{StillTideDamageBonus * 100f:0}%";
            }

            return string.Empty;
        }
    }
}
