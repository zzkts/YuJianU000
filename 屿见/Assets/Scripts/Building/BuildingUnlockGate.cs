using System;
using UnityEngine;

namespace Yujian.Building
{
    /// <summary>
    /// 建筑解锁闸门（2026-12-01 为漂流瓶原型新增）。
    ///
    /// 为什么做成「默认为空」的静态谓词，而不是给 <see cref="BuildingData"/> 加一个字段：
    ///   · 加字段要改 7 个资产、要动存档结构，还要回答「旧存档里没解锁的建筑怎么办」；
    ///   · 原型只验证「解锁这件事值不值得做」，不值得为它动数据模型；
    ///   · 默认 <see cref="LockReason"/> 为 null → 所有建筑照旧可建，正式玩法零影响。
    ///
    /// 生命周期：原型在 OnEnable 里挂上谓词、OnDisable 里摘掉。
    /// 删掉原型物体 = 恢复「全部可建」，不需要任何现场快照。
    ///
    /// 注意：本类不持有任何具体的解锁规则——「哪几座要锁、锁到什么时候」全在调用方（原型）手里。
    /// 这样以后真要做正式解锁系统时，换个谓词实现就行，建筑栏一行都不用改。
    /// </summary>
    public static class BuildingUnlockGate
    {
        /// <summary>
        /// 返回「未解锁的原因」；返回 null 或空串表示已解锁。
        /// 默认为 null = 没有任何建筑被锁。
        /// </summary>
        public static Func<BuildingData, string> LockReason;

        /// <summary>该建筑是否被锁住；锁住时通过 <paramref name="reason"/> 给出给玩家看的理由。</summary>
        public static bool IsLocked(BuildingData data, out string reason)
        {
            reason = null;

            if (data == null || LockReason == null)
            {
                return false;
            }

            reason = LockReason(data);
            return !string.IsNullOrEmpty(reason);
        }
    }
}
