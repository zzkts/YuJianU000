using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Yujian.Prototype;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 出海战斗「局内成长双模型」的编辑器开关（2026-12-19 原型）。
    ///
    ///   ① 切到模型① 箭箭剑式（本趟锁定流派，只出该流派强化）
    ///   ② 切到模型② 吸血鬼幸存者式（三把钩爪武器各自冷却、自动出手）
    ///   ③ 查看当前模型
    ///   ④ 一键还原（删除 PrototypeGrowthModel 物体，场景恢复原样）
    ///
    /// 做法与项目里其它验证性原型一致（工作准则第 1 条）：
    /// 只往场景里加一个独立空物体 "PrototypeGrowthModel"（挂 PrototypeGrowthModel 组件），
    /// 删掉它就完全还原。**不碰旧的 PrototypeGrowthMode（A/B）配置**。
    /// 模型生效期间旧 A/B 流程自动暂停（见 PrototypeGrowthFlow.OnRunStarted）。
    /// 数值与规则：Docs/屿见-出海成长两方案.md + 讨论记录（PrototypeGrowthModelCatalog 全部 [PLACEHOLDER]）。
    /// </summary>
    public static class GrowthModelSwitchWizard
    {
        private const string MenuRoot = "屿见/原型/出海成长模型/";
        private const string RootName = "PrototypeGrowthModel";

        [MenuItem(MenuRoot + "① 切到模型① 箭箭剑式（本趟锁定流派）", false, 0)]
        private static void SwitchToArrowRow()
        {
            SwitchTo(PrototypeGrowthModel.Model.ArrowRow);
        }

        [MenuItem(MenuRoot + "② 切到模型② 吸血鬼幸存者式（多武器自动出手）", false, 1)]
        private static void SwitchToVampire()
        {
            SwitchTo(PrototypeGrowthModel.Model.Vampire);
        }

        [MenuItem(MenuRoot + "③ 查看当前模型", false, 2)]
        private static void Report()
        {
            PrototypeGrowthModel existing = FindModel();

            if (existing == null)
            {
                Debug.Log("[GrowthModel] 场景里没有 PrototypeGrowthModel：模型关闭（Off），走原有流程。用菜单 ①/② 切换。");
                return;
            }

            Debug.Log($"[GrowthModel] 当前场景：{existing.CurrentModel}（{Label(existing.CurrentModel)}）。" +
                      "模型非 Off 时旧 A/B 方案暂停；用菜单 ④ 一键还原。");
        }

        private static string Label(PrototypeGrowthModel.Model model)
        {
            switch (model)
            {
                case PrototypeGrowthModel.Model.ArrowRow: return "模型① 箭箭剑式·本趟锁定流派";
                case PrototypeGrowthModel.Model.Vampire: return "模型② 吸血鬼幸存者式·多武器自动出手";
                default: return "关闭";
            }
        }

        [MenuItem(MenuRoot + "④ 一键还原（删除模型物体）", false, 3)]
        private static void Revert()
        {
            PrototypeGrowthModel[] found = Object.FindObjectsByType<PrototypeGrowthModel>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            int removed = 0;

            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] == null)
                {
                    continue;
                }

                Undo.DestroyObjectImmediate(found[i].gameObject);
                removed++;
            }

            if (removed > 0)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
                Debug.Log($"[GrowthModel] 已还原：删除了 {removed} 个 PrototypeGrowthModel 物体。" +
                          "旧的 PrototypeGrowthMode（A/B）配置未动，场景恢复原样。");
            }
            else
            {
                Debug.Log("[GrowthModel] 场景里没有可删除的模型物体，无需还原。");
            }
        }

        private static PrototypeGrowthModel FindModel()
        {
            return Object.FindFirstObjectByType<PrototypeGrowthModel>(FindObjectsInactive.Include);
        }

        private static void SwitchTo(PrototypeGrowthModel.Model model)
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("出海成长模型", "请先退出 Play 模式再切换模型。", "好");
                return;
            }

            PrototypeGrowthModel existing = FindModel();

            if (existing == null)
            {
                GameObject host = new GameObject(RootName);
                Undo.RegisterCreatedObjectUndo(host, "创建出海成长模型开关");
                existing = Undo.AddComponent<PrototypeGrowthModel>(host);
            }

            Undo.RecordObject(existing, "切换出海成长模型");
            existing.SetModel(model);
            EditorUtility.SetDirty(existing);
            EditorSceneManager.MarkSceneDirty(existing.gameObject.scene);

            Debug.Log($"[GrowthModel] 已切到 {model}（{Label(model)}）。" +
                      "请 Ctrl+S 保存场景；用菜单 ④ 可一键还原。");
        }
    }
}
