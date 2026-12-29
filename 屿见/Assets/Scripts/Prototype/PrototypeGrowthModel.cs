using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 出海战斗「局内成长」的两套对照模型总开关（2026-12-19，原型，独立于旧的 A/B 方案）。
    ///
    ///   · ArrowRow（箭箭剑式）：本趟三选一第一次锁定一个流派，之后只出该流派强化；
    ///   · Vampire（吸血鬼幸存者式）：三把钩爪武器各自冷却、自动出手。
    ///
    /// 2026-12-22 起：**箭箭剑式（ArrowRow）是当前采用的局内成长**——场景里没有这个组件时默认按 ArrowRow 跑；
    /// 要回退（关闭局内成长、恢复旧 A/B 流程），放一个 currentModel = Off 的开关物体即可：
    /// 编辑器菜单「屿见/出海成长/回退：关闭局内成长」一键生成。
    /// 模型非 Off 时，旧的 A/B 流程暂停（不再触发、不弹旧面板、不加旧 buff）——由
    /// PrototypeGrowthFlow 的入口检查完成，见 PrototypeGrowthModelFlow。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeGrowthModel : MonoBehaviour
    {
        /// <summary>局内成长模型。Off = 两套模型都不启用。</summary>
        public enum Model
        {
            Off = 0,

            /// <summary>模型①：箭箭剑式——本趟锁定一类流派，之后只出该流派强化。</summary>
            ArrowRow = 1,

            /// <summary>模型②：吸血鬼幸存者式——三把钩爪武器各自冷却、自动出手。</summary>
            Vampire = 2,
        }

        [Tooltip("当前配置的局内成长模型。切模型用菜单「屿见/原型/出海成长模型/」，改这里也可以")]
        [SerializeField] private Model currentModel = Model.ArrowRow;

        public Model CurrentModel => currentModel;

        public void SetModel(Model model)
        {
            currentModel = model;
        }

        /// <summary>当前运行时生效的模型。只在出海期间非 Off；回岛 / 销毁 / 场景卸载后复位。</summary>
        public static Model ActiveModel { get; private set; } = Model.Off;

        public static void SetActive(Model model)
        {
            ActiveModel = model;
        }

        private void Awake()
        {
            string label;

            switch (currentModel)
            {
                case Model.ArrowRow: label = "模型① 箭箭剑式·本趟锁定流派"; break;
                case Model.Vampire: label = "模型② 吸血鬼幸存者式·多武器自动出手"; break;
                default: label = "关闭"; break;
            }

            Debug.Log($"[GrowthModel] 场景里的出海成长模型：{currentModel}（{label}）", this);
        }
    }
}
