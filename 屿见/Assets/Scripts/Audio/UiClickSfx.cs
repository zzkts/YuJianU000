using UnityEngine;

namespace Yujian.Audio
{
    /// <summary>
    /// 全局按钮点击音。
    ///
    /// 三个音高变体（A5 / C#6 / E6，A 大三和弦）里随机取一个播放——
    /// 取的是**音级**不是音色：任意顺序叠起来都协和，连点几十次也不会像卡带。
    ///
    /// 用洗牌袋而不是纯随机：纯随机有 1/3 概率连着两次同一个音，
    /// 玩家会听成"按钮没反应/音效坏了"。洗牌袋保证三个音在一轮里各出现一次，
    /// 且新一轮的第一个不会与上一轮的最后一个重复。
    ///
    /// 用法：什么都不用配，进入 Play 模式后 <see cref="UiClickSfxBinder"/> 会自建；
    /// 代码里手动播就 <c>UiClickSfx.Play()</c>。
    /// </summary>
    public static class UiClickSfx
    {
        /// <summary>三个变体，顺序即洗牌袋的下标，也与 Resources 里的文件名一一对应。</summary>
        public static readonly AudioId[] Variants =
        {
            AudioId.UiClick,
            AudioId.UiClickB,
            AudioId.UiClickC,
        };

        /// <summary>
        /// 两次点击的最小间隔（秒）。一次点击可能同时触发多个事件（按钮 + 面板 + 音效转发），
        /// 30ms 内的重复请求只放行第一个，避免听成"双击"。
        /// </summary>
        public const float MinInterval = 0.03f;

        private static readonly int[] bag = new int[3];
        private static int bagCursor = bag.Length;   // 等于长度表示袋子空，下次先洗牌
        private static int lastPicked = -1;
        private static float lastPlayTime = -999f;

        /// <summary>
        /// 播放一声按钮点击音。
        /// 优先走全局播放器（配置表配了就走配置表，没配就用 Resources 里的素材），
        /// 播放器不存在时退回 AudioManager。
        /// </summary>
        public static void Play()
        {
            float now = Time.unscaledTime;

            if (now - lastPlayTime < MinInterval)
            {
                return;
            }

            lastPlayTime = now;
            int variant = NextVariant();

            UiClickSfxBinder binder = UiClickSfxBinder.Instance;

            if (binder != null)
            {
                binder.PlayVariant(variant);
                return;
            }

            // 极端情况：播放器没建起来（例如被手动销毁），至少别静默失败
            AudioManager.Play(Variants[variant]);
        }

        private static int NextVariant()
        {
            if (bagCursor >= bag.Length)
            {
                for (int i = 0; i < bag.Length; i++)
                {
                    bag[i] = i;
                }

                // Fisher-Yates
                for (int i = bag.Length - 1; i > 0; i--)
                {
                    int j = Random.Range(0, i + 1);
                    int swap = bag[i];
                    bag[i] = bag[j];
                    bag[j] = swap;
                }

                // 新一轮的第一个不能和上一轮的最后一个同音，否则听感上仍是"连续重复"
                if (bag.Length > 1 && bag[0] == lastPicked)
                {
                    int j = Random.Range(1, bag.Length);
                    int swap = bag[0];
                    bag[0] = bag[j];
                    bag[j] = swap;
                }

                bagCursor = 0;
            }

            lastPicked = bag[bagCursor];
            return bag[bagCursor++];
        }

        /// <summary>进入 Play 模式时清空静态状态（关闭 Domain Reload 时也能从干净状态开始）。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            bagCursor = bag.Length;
            lastPicked = -1;
            lastPlayTime = -999f;
        }
    }
}
