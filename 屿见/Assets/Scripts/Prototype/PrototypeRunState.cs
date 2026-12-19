using System.Collections.Generic;

namespace Yujian.Prototype
{
    /// <summary>临时强化条目（本趟有效）。字段与设计稿 Docs/屿见-出海成长两方案.md A4 对齐。</summary>
    public struct RunBuff
    {
        public string id;
        public string label;
        public float value;
        public int stacks;
    }

    /// <summary>一趟出海（方案 A）的局内状态。不存盘：退出重进 = 这一趟作废。</summary>
    public class RunState
    {
        /// <summary>是否在局内。</summary>
        public bool active;

        /// <summary>本趟已获得的强化（叠加在 stacks 上）。</summary>
        public List<RunBuff> buffs = new List<RunBuff>();

        /// <summary>本趟已触发几次三选一。</summary>
        public int triggersDone;

        /// <summary>本趟击碎的聚合体数量（结算面板用）。</summary>
        public int smashedCount;

        /// <summary>本趟带回岛上的垃圾数（结算面板用，取 DepositLoot 之前的 Collected）。</summary>
        public int collectedUnits;
    }

    /// <summary>
    /// 方案 A 的局内状态承载（静态，与存档无关）。
    /// 进入出海时 BeginRun；结算面板点「确认」后 ClearAfterSettlement。
    /// </summary>
    public static class PrototypeRunState
    {
        public static RunState Current { get; } = new RunState();

        /// <summary>一趟出海开始：清空上一趟残留，进入局内。</summary>
        public static void BeginRun()
        {
            Current.active = true;
            Current.buffs.Clear();
            Current.triggersDone = 0;
            Current.smashedCount = 0;
            Current.collectedUnits = 0;
        }

        /// <summary>结算面板确认后清空本趟所有临时强化。时机必须在确认之后，不能在出海结束当帧。</summary>
        public static void ClearAfterSettlement()
        {
            Current.active = false;
            Current.buffs.Clear();
            Current.triggersDone = 0;
        }

        /// <summary>某选项当前叠了几层；没有则 0。</summary>
        public static int GetStacks(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return 0;
            }

            for (int i = 0; i < Current.buffs.Count; i++)
            {
                if (Current.buffs[i].id == id)
                {
                    return Current.buffs[i].stacks;
                }
            }

            return 0;
        }

        /// <summary>叠一层强化；已到上限返回 false。</summary>
        public static bool AddOrStack(string id, string label, float value, int maxStacks)
        {
            if (string.IsNullOrEmpty(id))
            {
                return false;
            }

            for (int i = 0; i < Current.buffs.Count; i++)
            {
                RunBuff buff = Current.buffs[i];

                if (buff.id != id)
                {
                    continue;
                }

                if (maxStacks > 0 && buff.stacks >= maxStacks)
                {
                    return false;
                }

                buff.stacks++;
                Current.buffs[i] = buff;
                return true;
            }

            Current.buffs.Add(new RunBuff
            {
                id = id,
                label = label,
                value = value,
                stacks = 1,
            });
            return true;
        }

        /// <summary>清空全部状态并回到局外（测试与关闭方案时用）。</summary>
        public static void ResetAll()
        {
            Current.active = false;
            Current.buffs.Clear();
            Current.triggersDone = 0;
            Current.smashedCount = 0;
            Current.collectedUnits = 0;
        }
    }
}
