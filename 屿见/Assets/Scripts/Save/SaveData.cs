using System;
using System.Collections.Generic;

namespace Yujian.Save
{
    /// <summary>
    /// 存档根数据。只放“真相”，不放派生值与场景引用。
    ///
    /// 约定：
    ///   · 所有字段都是 public + 可序列化，JsonUtility 才能写进来；
    ///   · 存的是稳定 ID（字符串）与普通数值，不存 MaterialData / BuildingData 这类资产引用；
    ///   · 当前玩家等级由建筑数重算，但「历史最高等级」单独保存（策划案 4.2：拆楼不掉级）；
    ///   · 伤害倍率这类派生值不存，读档后按规则重算；
    ///   · 新增字段一律给默认值，旧存档缺字段时保持默认，不报空引用。
    /// </summary>
    [Serializable]
    public class SaveData
    {
        /// <summary>
        /// 当前存档结构版本。字段含义变化或新增迁移步骤时 +1。
        /// v2 起文件带 <see cref="checksum"/>，读取时校验完整性。
        /// v3 移除了原料颜色：库存按原料合并，建筑楼层改存材料 ID。
        /// v4 拆分垃圾 / 金币：新增 <see cref="garbage"/> 与回收站队列 <see cref="recycling"/>。
        /// v5 新增出海永久强化 <see cref="boatGrowth"/>（方案 B，2026-12-17）。
        /// v6 新增船只等级 <see cref="boatCapacityLevel"/>（工作间升级，2026-12-21）。
        /// </summary>
        public const int CurrentVersion = 6;

        /// <summary>
        /// 存档结构版本。**默认 0 表示未知**，不能默认成 CurrentVersion——
        /// JsonUtility 对 JSON 里不存在的字段会保留字段初始值，
        /// 若这里默认当前版本，旧文件缺失 version 时会被误判成最新版并跳过迁移。
        /// </summary>
        public int version = 0;

        /// <summary>
        /// 存档内容校验和（FNV-1a 64 位，十六进制）。v2 起必填。
        /// 计算时先把本字段清空，再对整个 JSON 求值，见 SaveIntegrity。
        /// </summary>
        public string checksum = string.Empty;

        /// <summary>保存时间（UTC ticks）。只用于日志与“最后游玩时间”，不参与玩法。</summary>
        public long savedAtUtc;

        /// <summary>玩家金币。v4 起金币只由回收站产出。</summary>
        public int currency;

        /// <summary>玩家持有的垃圾。v4 新增；旧存档没有该字段时为 0。</summary>
        public int garbage;

        /// <summary>
        /// 垃圾背包（策划案 2.1.6，2026-11-25 新增）。
        /// 旧存档没有该字段时按「1 级空包」处理，不会报空引用。
        /// </summary>
        public GarbageBagSave bag = new GarbageBagSave();

        /// <summary>
        /// 关卡内暂存的垃圾（2026-11-26 新增）：背包满时掉在关卡里的那一堆。
        /// 键是 <see cref="Yujian.Levels.LevelEntrance.LevelNumber"/>，值是数量。
        /// 旧存档没有该字段时为空列表。
        /// </summary>
        public List<LevelOverflowSave> levelOverflow = new List<LevelOverflowSave>();

        /// <summary>回收站共享队列。v4 新增；旧存档没有该字段时为空队列。</summary>
        public RecyclingSave recycling = new RecyclingSave();

        /// <summary>材料库存：每条是 (原料 ID, 数量)。旧存档里的颜色字段会被忽略并合并。</summary>
        public List<MaterialSave> materials = new List<MaterialSave>();

        /// <summary>已放置建筑。由 BuildingSaveParticipant 写入 / 恢复。</summary>
        public List<BuildingSave> buildings = new List<BuildingSave>();

        /// <summary>
        /// 历史最高玩家等级（策划案 4.2：等级只升不降）。
        /// 0 表示旧存档没有记录，读档后按建筑数重新计算。
        /// </summary>
        public int playerHighestLevel;

        /// <summary>矿石生成进度。第 1 步只定义结构，第 3 步开始写入。</summary>
        public MiningSave mining = new MiningSave();

        /// <summary>文化碎片进度。第 1 步只定义结构，第 3 步开始写入。</summary>
        public FragmentSave fragments = new FragmentSave();

        /// <summary>
        /// 保存瞬间蓝图里已经放入的材料。读档时退回库存，避免退出游戏吞材料。
        /// 由 BlueprintSaveParticipant 写入 / 退款。
        /// </summary>
        public List<MaterialSave> blueprintRefund = new List<MaterialSave>();

        /// <summary>
        /// 出海永久强化（方案 B，v5 新增）。旧存档没有该字段时为空列表，
        /// 按「没有任何永久强化」处理，不报错。
        /// </summary>
        public BoatGrowthSave boatGrowth = new BoatGrowthSave();

        /// <summary>
        /// 船只等级（v6 新增，2026-12-21；工作间升级，局外永久）。旧存档没有该字段时为 1 级。
        /// 载重由等级派生，不落盘。
        /// </summary>
        public int boatCapacityLevel = 1;

        /// <summary>
        /// 把可能为 null 的集合补成空集合。JsonUtility 对缺失字段的处理不够直观，
        /// 读档后统一走一次，后续参与者就不必每个人再判空。
        /// </summary>
        public void Normalize()
        {
            if (materials == null)
            {
                materials = new List<MaterialSave>();
            }

            if (buildings == null)
            {
                buildings = new List<BuildingSave>();
            }

            if (mining == null)
            {
                mining = new MiningSave();
            }

            if (mining.tiers == null)
            {
                mining.tiers = new List<MiningTierSave>();
            }

            for (int i = 0; i < mining.tiers.Count; i++)
            {
                MiningTierSave tier = mining.tiers[i];

                if (tier != null && tier.entryIds == null)
                {
                    tier.entryIds = new List<string>();
                }
            }

            if (fragments == null)
            {
                fragments = new FragmentSave();
            }

            if (fragments.unlockedIndices == null)
            {
                fragments.unlockedIndices = new List<int>();
            }

            if (recycling == null)
            {
                recycling = new RecyclingSave();
            }

            if (bag == null)
            {
                bag = new GarbageBagSave();
            }

            if (bag.level <= 0)
            {
                bag.level = 1;
            }

            if (bag.garbage < 0)
            {
                bag.garbage = 0;
            }

            if (levelOverflow == null)
            {
                levelOverflow = new List<LevelOverflowSave>();
            }

            if (blueprintRefund == null)
            {
                blueprintRefund = new List<MaterialSave>();
            }

            if (boatGrowth == null)
            {
                boatGrowth = new BoatGrowthSave();
            }

            if (boatGrowth.entries == null)
            {
                boatGrowth.entries = new List<BoatGrowthEntry>();
            }

            if (boatCapacityLevel <= 0)
            {
                boatCapacityLevel = 1;
            }

            for (int i = 0; i < buildings.Count; i++)
            {
                BuildingSave building = buildings[i];

                if (building == null)
                {
                    continue;
                }

                if (building.layerMaterialIds == null)
                {
                    building.layerMaterialIds = new List<string>();
                }

                if (building.enhancementOptionIds == null)
                {
                    building.enhancementOptionIds = new List<string>();
                }
            }

        }
    }

    /// <summary>一格材料库存。materialId 由 SaveCatalog 解析回 MaterialData。</summary>
    [Serializable]
    public class MaterialSave
    {
        public string materialId;
        public int count;
    }

    /// <summary>一座已放置建筑。格子坐标与 BuildingGrid 的约定一致：x → 世界 X，y → 世界 Z。</summary>
    [Serializable]
    public class BuildingSave
    {
        public string buildingId;
        public int x;
        public int y;
        public int width;
        public int height;

        /// <summary>自下而上的楼层材料 ID。旧存档没有该字段时按建筑配方顺序补全。</summary>
        public List<string> layerMaterialIds = new List<string>();

        /// <summary>
        /// 建筑等级（策划案 3.4）。旧存档没有该字段时为 0，读档按 1 级处理。
        /// </summary>
        public int level;

        /// <summary>
        /// 该建筑选过的强化选项 ID（策划案 3.4 的升级节点）。
        /// 旧存档没有该字段时为空列表，升级到节点等级后会重新要求选择。
        /// </summary>
        public List<string> enhancementOptionIds = new List<string>();

        /// <summary>
        /// 建筑朝向：旋转了几个 90°（0~3，策划案 3.3 第 4 条）。
        /// 旧存档没有该字段时为 0，等价于不旋转；宽高已按朝向写入 width / height。
        /// </summary>
        public int rotation;
    }

    /// <summary>
    /// 回收站共享队列。所有回收站共用一条队列，所以存档只需要一份。
    /// queuedGarbage 是还没转换的垃圾；coinProgress 是当前批次已经攒到的金币小数（0 ～ 1）。
    /// </summary>
    [Serializable]
    public class RecyclingSave
    {
        public int queuedGarbage;

        /// <summary>当前批次金币进度（0 ～ 1，小数累计到下一批）。</summary>
        public float coinProgress;
    }

    /// <summary>
    /// 垃圾背包的存档：等级 + 当前存量（策划案 2.1.6）。
    /// 只存这两个数：容量由等级表算出来，属派生值，不落盘。
    /// </summary>
    [Serializable]
    public class GarbageBagSave
    {
        public int level = 1;
        public int garbage = 0;
    }

    /// <summary>关卡内暂存垃圾的一条记录（背包满时掉在关卡里的）。</summary>
    [Serializable]
    public class LevelOverflowSave
    {
        public int levelNumber;
        public int garbage;
    }

    /// <summary>矿石生成进度：当前档位 + 每个档位已经抽过的条目。</summary>
    [Serializable]
    public class MiningSave
    {
        public int tier;
        public List<MiningTierSave> tiers = new List<MiningTierSave>();

        /// <summary>
        /// 照明工具等级（D17=A）：0 未拥有、1 火把、2 手电。
        /// 旧存档没有该字段时保持 0，等价于未购买。
        /// </summary>
        public int lightToolLevel;

        /// <summary>
        /// 挖矿工具等级（D7=A）。最低 1 级。
        /// 旧存档没有该字段时保持 0，读档时按 1 级处理。
        /// </summary>
        public int toolLevel;
    }

    /// <summary>单个矿石档位的抽取记录。entryIds 对应 OreEntry 的稳定 ID。</summary>
    [Serializable]
    public class MiningTierSave
    {
        public int tier;
        public List<string> entryIds = new List<string>();
    }

    /// <summary>文化碎片进度。unlockedIndices 是碎片表下标，totalCollected 是累计获得次数。</summary>
    [Serializable]
    public class FragmentSave
    {
        public int totalCollected;
        public List<int> unlockedIndices = new List<int>();
    }

    /// <summary>出海永久强化存档（方案 B，v5 新增）。entries 为空 = 没有任何永久强化。</summary>
    [Serializable]
    public class BoatGrowthSave
    {
        public List<BoatGrowthEntry> entries = new List<BoatGrowthEntry>();
    }

    /// <summary>一条永久强化：稳定字符串 ID（如 hook_hold_time）+ 层数。不要用枚举下标。</summary>
    [Serializable]
    public class BoatGrowthEntry
    {
        public string id;
        public int level;
    }
}
