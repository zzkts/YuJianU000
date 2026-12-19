using System.Collections.Generic;
using UnityEngine;
using Yujian.Prototype;

namespace Yujian.Save
{
    /// <summary>
    /// 出海永久强化存档（方案 B，2026-12-17）。
    /// 照 CulturalFragmentSaveParticipant 的写法：不挂场景引用，直接读写 BoatGrowth 的静态状态。
    /// 旧存档没有 boatGrowth 字段 / entries 为 null 时按「没有任何永久强化」处理，不报错。
    /// </summary>
    public class BoatGrowthSaveParticipant : SaveParticipant
    {
        public override void Capture(SaveData data)
        {
            if (data == null)
            {
                return;
            }

            if (data.boatGrowth == null)
            {
                data.boatGrowth = new BoatGrowthSave();
            }

            data.boatGrowth.entries = BoatGrowth.Snapshot();
        }

        public override void Restore(SaveData data)
        {
            if (data == null)
            {
                return;
            }

            IReadOnlyList<BoatGrowthEntry> entries = data.boatGrowth != null
                ? data.boatGrowth.entries
                : null;

            BoatGrowth.RestoreFromSave(entries);
        }
    }
}
