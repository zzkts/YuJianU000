using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Yujian.Prototype;
using Yujian.Save;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 出海成长两方案的编辑器切换器（2026-12-17）。
    ///
    /// 只是一枚「模式开关」+「一键还原」：
    ///   ① 切换到方案 A（局内清零）
    ///   ② 切换到方案 B（永久保留）
    ///   ③ 查看当前模式
    ///   ④ 一键还原（删除原型，场景恢复原样）
    ///
    /// 设计稿：Docs/屿见-出海成长两方案.md
    ///
    /// 做法和项目里其它「验证性功能」一致（工作准则第 1 条）：
    /// 场景里只加一个独占的空物体 "PrototypeGrowthMode"，删除它就完全还原。
    /// </summary>
    public static class GrowthModeSwitchWizard
    {
        private const string MenuRoot = "屿见/原型/出海成长/";
        private const string RootName = "PrototypeGrowthMode";

        [MenuItem(MenuRoot + "① 切换到方案 A（局内清零）", false, 0)]
        private static void SwitchToA()
        {
            SwitchTo(PrototypeGrowthMode.Mode.A);
        }

        [MenuItem(MenuRoot + "② 切换到方案 B（永久保留）", false, 1)]
        private static void SwitchToB()
        {
            SwitchTo(PrototypeGrowthMode.Mode.B);
        }

        [MenuItem(MenuRoot + "③ 查看当前模式", false, 2)]
        private static void Report()
        {
            PrototypeGrowthMode existing = FindMode();

            if (existing == null)
            {
                Debug.Log("[GrowthMode] 场景里没有 PrototypeGrowthMode：尚未选择方案（默认不生效）。" +
                          "用菜单 ①/② 切换。");
                return;
            }

            Debug.Log($"[GrowthMode] 当前场景：{existing.CurrentMode}" +
                      $"（{(existing.KeepsGrowthAcrossRuns ? "永久保留" : "局内清零")}）。" +
                      "完整设计见 Docs/屿见-出海成长两方案.md");
        }

        [MenuItem(MenuRoot + "④ 一键还原（删除原型）", false, 3)]
        private static void Revert()
        {
            PrototypeGrowthMode[] found = Object.FindObjectsByType<PrototypeGrowthMode>(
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

            // 方案 B 会往 SaveSystem 挂 BoatGrowthSaveParticipant 并存进 participants：
            // 一并摘掉，否则删了 PrototypeGrowthMode 仍会留下存档接线（不算完全还原）
            int removedParticipants = RemoveGrowthSaveParticipants();

            if (removed > 0 || removedParticipants > 0)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
                Debug.Log($"[GrowthMode] 已还原：删除了 {removed} 个 PrototypeGrowthMode 物体，" +
                          $"移除了 {removedParticipants} 处 BoatGrowthSaveParticipant 接线。" +
                          "场景恢复原样（业务脚本一行未改）。");
            }
            else
            {
                Debug.Log("[GrowthMode] 场景里没有可删除的原型物体，无需还原。");
            }
        }

        /// <summary>
        /// 还原方案 B 的存档接线：从 SaveSystem 的 participants 数组里摘掉指向
        /// BoatGrowthSaveParticipant 的槽位，再销毁 SaveSystem 物体上的这些组件。
        /// 场景没有 SaveSystem 就静默跳过（与菜单 ④ 的「无残留」保证一致）。
        /// </summary>
        private static int RemoveGrowthSaveParticipants()
        {
            SaveSystem saveSystem = Object.FindFirstObjectByType<SaveSystem>(
                FindObjectsInactive.Include);

            if (saveSystem == null)
            {
                return 0;
            }

            int removed = 0;

            SerializedObject serialized = new SerializedObject(saveSystem);
            SerializedProperty list = serialized.FindProperty("participants");

            if (list != null && list.isArray)
            {
                for (int i = list.arraySize - 1; i >= 0; i--)
                {
                    Object slot = list.GetArrayElementAtIndex(i).objectReferenceValue;

                    if (!(slot is BoatGrowthSaveParticipant))
                    {
                        continue;
                    }

                    int sizeBefore = list.arraySize;
                    list.DeleteArrayElementAtIndex(i);

                    // 对象引用数组在部分 Unity 版本里第一次删除只是置空，再删一次才真正移除
                    if (list.arraySize == sizeBefore && i < list.arraySize)
                    {
                        list.DeleteArrayElementAtIndex(i);
                    }

                    removed++;
                }

                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            BoatGrowthSaveParticipant[] components =
                saveSystem.GetComponents<BoatGrowthSaveParticipant>();

            for (int i = 0; i < components.Length; i++)
            {
                Undo.DestroyObjectImmediate(components[i]);
                removed++;
            }

            if (removed > 0)
            {
                EditorUtility.SetDirty(saveSystem);
            }

            return removed;
        }

        private static PrototypeGrowthMode FindMode()
        {
            return Object.FindFirstObjectByType<PrototypeGrowthMode>(FindObjectsInactive.Include);
        }

        private static void SwitchTo(PrototypeGrowthMode.Mode mode)
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("出海成长", "请先退出 Play 模式再切换方案。", "好");
                return;
            }

            PrototypeGrowthMode existing = FindMode();

            if (existing == null)
            {
                GameObject host = new GameObject(RootName);
                Undo.RegisterCreatedObjectUndo(host, "创建出海成长模式开关");
                existing = Undo.AddComponent<PrototypeGrowthMode>(host);
                Debug.Log($"[GrowthMode] 已创建「{RootName}」并切到方案 {mode}。" +
                          "用菜单 ④ 可一键还原。");
            }

            Undo.RecordObject(existing, "切换出海成长方案");
            existing.SetMode(mode);
            EditorUtility.SetDirty(existing);

            // 方案 B 的永久强化靠 BoatGrowthSaveParticipant 随存档读写：
            // A/B 都顺手调用（幂等），避免先选 A 再切 B 时漏接。
            // 场景没有 SaveSystem 时它自己会警告并返回 false；这里不吞异常、不额外兜底。
            bool participantsEnsured = SaveSetupWizard.EnsureEconomyParticipants();
            Debug.Log($"[GrowthMode] 存档接线检查：" +
                      $"{(participantsEnsured ? "已确保 BoatGrowthSaveParticipant 接入 SaveSystem" : "未能确保（场景缺少 SaveSystem 或没有可接的参与者）")}。");

            EditorSceneManager.MarkSceneDirty(existing.gameObject.scene);

            Debug.Log($"[GrowthMode] 已切换到方案 {(mode == PrototypeGrowthMode.Mode.A ? "A（局内清零）" : "B（永久保留）")}。" +
                      "请 Ctrl+S 保存场景。设计稿：Docs/屿见-出海成长两方案.md");
        }
    }
}
