using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 出海成长的两种方案（2026-12-17，设计讨论产物，原型级）。
    ///
    /// 它只是「模式开关」：记录当前选的是 A 还是 B。
    /// 真正的玩法逻辑（三选一、加成应用、存档）还没实现——这份组件先存在，
    /// 让编辑器菜单能切换模式、并能一键删除还原。
    ///
    /// 挂载位置：场景里一个叫 "PrototypeGrowthMode" 的空物体（不挂在任何业务物体上，
    /// 删除这个物体 = 一键还原，不会影响别的系统）。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeGrowthMode : MonoBehaviour
    {
        /// <summary>出海成长的两种方案。</summary>
        public enum Mode
        {
            /// <summary>方案 A：局内三选一，本趟有效，回岛清空。</summary>
            A = 0,

            /// <summary>方案 B：局内强化永久保留，随存档。</summary>
            B = 1,
        }

        [Tooltip("当前生效的方案。只影响流程走向，不改任何业务脚本")]
        [SerializeField] private Mode currentMode = Mode.A;

        public Mode CurrentMode => currentMode;

        public void SetMode(Mode mode)
        {
            currentMode = mode;
        }

        /// <summary>当前方案是否走「永久保留」（B）那条流程。</summary>
        public bool KeepsGrowthAcrossRuns => currentMode == Mode.B;

        private void Awake()
        {
            // 只打一行，方便在 Console 里确认当前跑的是哪套方案
            Debug.Log($"[GrowthMode] 当前出海成长方案：{currentMode}（{(KeepsGrowthAcrossRuns ? "永久保留" : "局内清零")}）", this);
        }
    }
}
