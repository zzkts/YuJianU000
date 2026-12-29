using UnityEngine;
using Yujian.Building;
using Yujian.Shop;

namespace Yujian.Core.Events
{
    /// <summary>
    /// 跨模块事件的载荷定义。
    ///
    /// 全部是 readonly struct：订阅者只能读，不能改发布者的状态。
    /// 新增事件时**追加新类型**，不要改已有字段的顺序/含义（事件也会进日志与后续存档回放）。
    /// </summary>
    public static class GameEvents
    {
    }

    /// <summary>金币变化。Delta 为本次增量，可用于区分获得 / 消耗。</summary>
    public readonly struct MoneyChanged
    {
        public readonly int Amount;
        public readonly int Delta;

        public MoneyChanged(int amount, int delta)
        {
            Amount = amount;
            Delta = delta;
        }
    }

    /// <summary>玩家持有的垃圾变化。Delta 为本次增量（投入回收站时为负）。</summary>
    public readonly struct GarbageChanged
    {
        public readonly int Amount;
        public readonly int Delta;

        public GarbageChanged(int amount, int delta)
        {
            Amount = amount;
            Delta = delta;
        }
    }

    /// <summary>库存变化。Delta 为本次增减数量。</summary>
    public readonly struct InventoryChanged
    {
        public readonly MaterialData Material;
        public readonly int Delta;

        public InventoryChanged(MaterialData material, int delta)
        {
            Material = material;
            Delta = delta;
        }
    }

    /// <summary>玩家等级变化。</summary>
    public readonly struct LevelChanged
    {
        public readonly int Level;

        public LevelChanged(int level)
        {
            Level = level;
        }
    }

    /// <summary>区域切换。</summary>
    public readonly struct AreaChanged
    {
        public readonly GameArea Area;

        public AreaChanged(GameArea area)
        {
            Area = area;
        }
    }

    /// <summary>选中建筑、蓝图出现。</summary>
    public readonly struct BlueprintOpened
    {
        public readonly BuildingData Data;

        public BlueprintOpened(BuildingData data)
        {
            Data = data;
        }
    }

    /// <summary>蓝图落位（冻结到格点，尚未建成）。</summary>
    public readonly struct BlueprintAnchored
    {
        public readonly Vector3 Position;
        public readonly RectInt Rect;

        public BlueprintAnchored(Vector3 position, RectInt rect)
        {
            Position = position;
            Rect = rect;
        }
    }

    /// <summary>蓝图关闭。Built=true 表示已建成，false 表示取消 / 撤回。</summary>
    public readonly struct BlueprintClosed
    {
        public readonly bool Built;

        public BlueprintClosed(bool built)
        {
            Built = built;
        }
    }

    /// <summary>一座建筑建成。</summary>
    public readonly struct BuildingPlaced
    {
        public readonly BuildingData Data;
        public readonly Vector3 Position;
        public readonly RectInt Rect;

        public BuildingPlaced(BuildingData data, Vector3 position, RectInt rect)
        {
            Data = data;
            Position = position;
            Rect = rect;
        }
    }

    /// <summary>一座建筑被移除。读档清场不会发布。</summary>
    public readonly struct BuildingRemoved
    {
        public readonly BuildingData Data;
        public readonly Vector3 Position;

        public BuildingRemoved(BuildingData data, Vector3 position)
        {
            Data = data;
            Position = position;
        }
    }

    /// <summary>一座已建成的建筑被迁移到新位置（占格已改登记）。</summary>
    public readonly struct BuildingMoved
    {
        public readonly BuildingData Data;
        public readonly RectInt FromRect;
        public readonly RectInt ToRect;
        public readonly Vector3 Position;

        public BuildingMoved(BuildingData data, RectInt fromRect, RectInt toRect, Vector3 position)
        {
            Data = data;
            FromRect = fromRect;
            ToRect = toRect;
            Position = position;
        }
    }

    /// <summary>一座建筑的等级发生变化（升级成功）。</summary>
    public readonly struct BuildingUpgraded
    {
        public readonly BuildingData Data;
        public readonly int PreviousLevel;
        public readonly int NewLevel;

        public BuildingUpgraded(BuildingData data, int previousLevel, int newLevel)
        {
            Data = data;
            PreviousLevel = previousLevel;
            NewLevel = newLevel;
        }
    }

    /// <summary>玩家为一座建筑选择了强化选项（策划案 3.4）。</summary>
    public readonly struct BuildingEnhancementSelected
    {
        public readonly BuildingData Data;
        public readonly string NodeId;
        public readonly string OptionId;

        public BuildingEnhancementSelected(BuildingData data, string nodeId, string optionId)
        {
            Data = data;
            NodeId = nodeId;
            OptionId = optionId;
        }
    }

    /// <summary>一块材料放入蓝图。</summary>
    public readonly struct MaterialPlaced
    {
        public readonly MaterialData Material;

        public MaterialPlaced(MaterialData material)
        {
            Material = material;
        }
    }

    /// <summary>一块材料从蓝图撤回。</summary>
    public readonly struct MaterialUndone
    {
        public readonly MaterialData Material;

        public MaterialUndone(MaterialData material)
        {
            Material = material;
        }
    }

    /// <summary>蓝图内材料 / 进度变化，UI 收到后重新读状态。</summary>
    public readonly struct ConstructionChanged
    {
    }

    /// <summary>给玩家看的提示行。</summary>
    public readonly struct MessageShown
    {
        public readonly string Message;
        public readonly bool Success;

        public MessageShown(string message, bool success)
        {
            Message = message;
            Success = success;
        }
    }

    /// <summary>购买成功。</summary>
    public readonly struct PurchaseSucceeded
    {
        public readonly MaterialData Material;
        public readonly int Amount;
        public readonly int TotalCost;

        public PurchaseSucceeded(MaterialData material, int amount, int totalCost)
        {
            Material = material;
            Amount = amount;
            TotalCost = totalCost;
        }
    }

    /// <summary>购买失败。Reason 可以直接显示给玩家。</summary>
    public readonly struct PurchaseFailed
    {
        public readonly MaterialData Material;
        public readonly int Amount;
        public readonly string Reason;

        public PurchaseFailed(MaterialData material, int amount, string reason)
        {
            Material = material;
            Amount = amount;
            Reason = reason;
        }
    }

    /// <summary>矿石受击。Destroyed=true 表示这一击把矿石打碎。</summary>
    public readonly struct OreHit
    {
        public readonly Vector3 Position;
        public readonly bool Destroyed;

        public OreHit(Vector3 position, bool destroyed)
        {
            Position = position;
            Destroyed = destroyed;
        }
    }

    /// <summary>存档写入成功。</summary>
    public readonly struct SaveCompleted
    {
    }

    /// <summary>读档成功。</summary>
    public readonly struct LoadCompleted
    {
    }

    /// <summary>建筑遗址修复完成（含读档恢复）。BuildingId 对应 BuildingRepairDefinition.buildingId。</summary>
    public readonly struct BuildingRepairCompleted
    {
        public readonly string BuildingId;
        public readonly string DisplayName;

        public BuildingRepairCompleted(string buildingId, string displayName)
        {
            BuildingId = buildingId;
            DisplayName = displayName;
        }
    }
}
