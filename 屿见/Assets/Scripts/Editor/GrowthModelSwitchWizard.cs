using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Yujian.Prototype;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 出海战斗「局内成长（箭箭剑式）」的编辑器开关（2026-12-22 起箭箭剑式为当前采用模式）。
    ///
    /// 菜单 屿见/出海成长/：
    ///   ① 回退：关闭局内成长（恢复旧流程）  —— 回退按钮：在场景里放一个 currentModel = Off 的开关物体
    ///   ② 恢复：启用箭箭剑式（默认）        —— 切回 ArrowRow（也是没有开关物体时的默认行为）
    ///   ③ 对照：吸血鬼幸存者式（原型）      —— 切到 Vampire，仅供对比
    ///   ④ 查看当前状态
    ///
    /// 做法与项目里其它验证性原型一致（工作准则第 1 条）：
    /// 只往场景里加/改一个独立空物体 "PrototypeGrowthModel"（挂 PrototypeGrowthModel 组件）。
    /// 「回退」把它设成 Off；「恢复」设回 ArrowRow。不碰旧的 PrototypeGrowthMode（A/B）配置。
    /// 模型非 Off 时旧 A/B 流程自动暂停（见 PrototypeGrowthFlow.OnRunStarted）。
    /// 数值与规则：Docs/屿见-出海成长两方案.md + 讨论记录（PrototypeGrowthModelCatalog 全部 [PLACEHOLDER]）。
    /// </summary>
    public static class GrowthModelSwitchWizard
    {
        private const string MenuRoot = "屿见/出海成长/";
        private const string RootName = "PrototypeGrowthModel";

        /// <summary>回退按钮：关闭局内成长（设为 Off），恢复旧 A/B 流程。</summary>
        [MenuItem(MenuRoot + "回退：关闭局内成长（恢复旧流程）", false, 0)]
        private static void Revert()
        {
            SetModel(PrototypeGrowthModel.Model.Off,
                "已回退：局内成长（箭箭剑式）已关闭，恢复旧流程。");
        }

        /// <summary>恢复：启用箭箭剑式（当前采用的默认模式）。</summary>
        [MenuItem(MenuRoot + "恢复：启用箭箭剑式（默认）", false, 1)]
        private static void RestoreArrowRow()
        {
            SetModel(PrototypeGrowthModel.Model.ArrowRow,
                "已恢复：启用箭箭剑式（本趟锁定流派 + 通用强化）。");
        }

        /// <summary>对照：吸血鬼幸存者式（原型，不为主模式）。</summary>
        [MenuItem(MenuRoot + "对照：吸血鬼幸存者式（原型）", false, 2)]
        private static void SwitchToVampire()
        {
            SetModel(PrototypeGrowthModel.Model.Vampire,
                "已切到吸血鬼幸存者式（对照原型，多武器自动出手）。");
        }

        [MenuItem(MenuRoot + "查看当前状态", false, 3)]
        private static void Report()
        {
            PrototypeGrowthModel existing = FindModel();

            if (existing == null)
            {
                Debug.Log("[GrowthModel] 场景里没有开关物体：默认采用箭箭剑式（ArrowRow）。" +
                          "用「回退：关闭局内成长」可恢复旧流程。");
                return;
            }

            Debug.Log($"[GrowthModel] 当前场景：{existing.CurrentModel}（{Label(existing.CurrentModel)}）。");
        }

        private static string Label(PrototypeGrowthModel.Model model)
        {
            switch (model)
            {
                case PrototypeGrowthModel.Model.ArrowRow: return "箭箭剑式·本趟锁定流派（当前采用）";
                case PrototypeGrowthModel.Model.Vampire: return "吸血鬼幸存者式·多武器自动出手（对照）";
                default: return "关闭（回退：旧流程）";
            }
        }

        private static PrototypeGrowthModel FindModel()
        {
            return Object.FindFirstObjectByType<PrototypeGrowthModel>(FindObjectsInactive.Include);
        }

        private static void SetModel(PrototypeGrowthModel.Model model, string message)
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("出海成长", "请先退出 Play 模式再切换。", "好");
                return;
            }

            PrototypeGrowthModel existing = FindModel();

            if (existing == null)
            {
                GameObject host = new GameObject(RootName);
                Undo.RegisterCreatedObjectUndo(host, "创建出海成长开关");
                existing = Undo.AddComponent<PrototypeGrowthModel>(host);
            }

            Undo.RecordObject(existing, "切换出海成长模型");
            existing.SetModel(model);
            EditorUtility.SetDirty(existing);
            EditorSceneManager.MarkSceneDirty(existing.gameObject.scene);

            Debug.Log($"[GrowthModel] {message} 请 Ctrl+S 保存场景。");
        }
    }
}
