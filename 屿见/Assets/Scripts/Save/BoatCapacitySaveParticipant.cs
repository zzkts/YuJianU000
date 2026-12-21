using Yujian.Prototype;

namespace Yujian.Save
{
    /// <summary>
    /// 船只等级 / 载重存档（2026-12-21）。只读写 <see cref="PrototypeBoatCapacity.Level"/> 这一格。
    /// 旧存档没有 boatCapacityLevel 字段时默认 1 级（无升级），不报错。
    /// </summary>
    public class BoatCapacitySaveParticipant : SaveParticipant
    {
        public override void Capture(SaveData data)
        {
            if (data == null)
            {
                return;
            }

            data.boatCapacityLevel = PrototypeBoatCapacity.Level;
        }

        public override void Restore(SaveData data)
        {
            if (data == null)
            {
                return;
            }

            PrototypeBoatCapacity.SetLevelFromSave(data.boatCapacityLevel);
        }
    }
}
