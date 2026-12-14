using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Yujian.Building;
using Yujian.Core;
using Yujian.UI;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 建筑系统入口诊断 / 修复（2026-12-12）。
    ///
    /// 背景：玩家反馈「点建筑按钮没反应」。静态看链路是通的（按钮 onClick 指向 ShowBuildingArea、
    /// areas 有引用、面板数组有 1 项、相机导演与建造机位都配了），但从场景文件看不出运行时状态。
    /// 所以做一个**不用进 Play** 就能逐环点名的检查器，并支持一键补接。
    ///
    /// 如果连它也判「全就绪」，那问题就在运行时报错（Console 里会有异常），而不是接线。
    /// </summary>
    public static class BuildingEntryDiagnostic
    {
        private const string MenuRoot = "屿见/诊断/";

        [MenuItem(MenuRoot + "① 检查建筑系统入口", false, 0)]
        private static void Check()
        {
            Report report = Inspect();
            report.Print();
        }

        [MenuItem(MenuRoot + "② 修复建筑系统入口", false, 1)]
        private static void Repair()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("建筑入口", "请先退出 Play 模式。", "好");
                return;
            }

            Report report = Inspect();

            if (report.AllReady)
            {
                Debug.Log("[建筑入口] 六项检查全部就绪，没有需要补的接线。\n" +
                          "如果游戏里点了还是没反应，请把 Console 里点击那一刻的输出发我——" +
                          "多半是运行时异常或 UI 被遮挡。");
                return;
            }

            int fixedCount = report.ApplyFixes();

            if (fixedCount > 0)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
                Debug.Log($"[建筑入口] 已补 {fixedCount} 处接线，请 Ctrl+S 保存场景后进 Play 复测。");
            }
            else
            {
                Debug.LogWarning("[建筑入口] 有缺失项但没能自动补上，请看上面每条后面的「怎么补」。");
            }
        }

        private struct Report
        {
            public bool NavFound;
            public bool AreasOk;
            public bool ButtonOk;
            public bool OnClickOk;
            public bool PanelsOk;
            public bool DirectorOk;

            public BottomNavUI Nav;
            public GameAreaController Areas;
            public Button BuildingButton;
            public AreaCameraDirector Camera;
            public BuildingCameraDirector BuildCamera;
            public BuildingManager Manager;

            public bool AllReady => NavFound && AreasOk && ButtonOk && OnClickOk && PanelsOk && DirectorOk;

            public void Print()
            {
                string v = AllReady ? "✅ 全就绪" : "❌ 有断点";

                Debug.Log($"[建筑入口] 结论：{v}\n" +
                          $"1. BottomNavUI：{(NavFound ? "找到" : "缺失")}\n" +
                          $"2. GameAreaController（areas）：{Line(AreasOk)}\n" +
                          $"3. 建筑按钮引用（buildingButton）：{Line(ButtonOk)}\n" +
                          $"4. 按钮 onClick 是否绑了 ShowBuildingArea：{Line(OnClickOk)}\n" +
                          $"5. 建筑面板数组（buildingAreaPanels）：{Line(PanelsOk)}\n" +
                          $"6. 相机导演（AreaCameraDirector.buildingDirector）：{Line(DirectorOk)}");
            }

            private static string Line(bool ok) => ok ? "OK" : "**缺失**";

            public int ApplyFixes()
            {
                int count = 0;

                if (Nav == null)
                {
                    return 0;
                }

                // 2. areas
                if (!AreasOk)
                {
                    GameAreaController found = Object.FindFirstObjectByType<GameAreaController>(
                        FindObjectsInactive.Include);

                    if (found != null)
                    {
                        SerializedObject so = new SerializedObject(Nav);
                        so.FindProperty("areas").objectReferenceValue = found;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        Areas = found;
                        AreasOk = true;
                        count++;
                        Debug.Log("[建筑入口] 已补：BottomNavUI.areas → " + found.name);
                    }
                }

                // 4. onClick
                if (!OnClickOk && BuildingButton != null)
                {
                    if (AddOnClickListener(BuildingButton, Nav))
                    {
                        OnClickOk = true;
                        count++;
                        Debug.Log("[建筑入口] 已补：建筑按钮 onClick → BottomNavUI.ShowBuildingArea");
                    }
                }

                // 5. panels
                if (!PanelsOk && Areas != null)
                {
                    GameObject panel = GameObject.Find("BuildingPanel");

                    if (panel != null)
                    {
                        SerializedObject so = new SerializedObject(Areas);
                        SerializedProperty arr = so.FindProperty("buildingAreaPanels");
                        arr.arraySize = 1;
                        arr.GetArrayElementAtIndex(0).objectReferenceValue = panel;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        PanelsOk = true;
                        count++;
                        Debug.Log("[建筑入口] 已补：GameAreaController.buildingAreaPanels → BuildingPanel");
                    }
                }

                // 6. director
                if (!DirectorOk && Camera != null && BuildCamera != null)
                {
                    SerializedObject so = new SerializedObject(Camera);
                    so.FindProperty("buildingDirector").objectReferenceValue = BuildCamera;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    DirectorOk = true;
                    count++;
                    Debug.Log("[建筑入口] 已补：AreaCameraDirector.buildingDirector → BuildingCameraDirector");
                }

                return count;
            }
        }

        private static Report Inspect()
        {
            Report report = new Report();

            BottomNavUI[] navs = Object.FindObjectsByType<BottomNavUI>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            if (navs.Length == 0)
            {
                return report;
            }

            report.NavFound = true;
            report.Nav = navs[0];

            SerializedObject navSo = new SerializedObject(report.Nav);
            SerializedProperty areasProp = navSo.FindProperty("areas");
            SerializedProperty buttonProp = navSo.FindProperty("buildingButton");

            report.Areas = areasProp.objectReferenceValue as GameAreaController;
            report.AreasOk = report.Areas != null;

            report.BuildingButton = buttonProp.objectReferenceValue as Button;
            report.ButtonOk = report.BuildingButton != null &&
                              report.BuildingButton.gameObject.activeInHierarchy;

            if (report.BuildingButton != null)
            {
                report.OnClickOk = HasOnClick(report.BuildingButton, report.Nav);
            }

            if (report.Areas != null)
            {
                SerializedObject areaSo = new SerializedObject(report.Areas);
                SerializedProperty panels = areaSo.FindProperty("buildingAreaPanels");

                if (panels != null && panels.arraySize > 0)
                {
                    for (int i = 0; i < panels.arraySize; i++)
                    {
                        if (panels.GetArrayElementAtIndex(i).objectReferenceValue != null)
                        {
                            report.PanelsOk = true;
                            break;
                        }
                    }
                }
            }

            report.Camera = Object.FindFirstObjectByType<AreaCameraDirector>(FindObjectsInactive.Include);
            report.BuildCamera = Object.FindFirstObjectByType<BuildingCameraDirector>(FindObjectsInactive.Include);
            report.Manager = Object.FindFirstObjectByType<BuildingManager>(FindObjectsInactive.Include);

            if (report.Camera != null && report.BuildCamera != null)
            {
                SerializedObject camSo = new SerializedObject(report.Camera);
                SerializedProperty dir = camSo.FindProperty("buildingDirector");
                report.DirectorOk = dir != null &&
                                    dir.objectReferenceValue as BuildingCameraDirector != null;
            }

            return report;
        }

        private static bool HasOnClick(Button button, BottomNavUI nav)
        {
            SerializedObject so = new SerializedObject(button);
            SerializedProperty calls = so.FindProperty("m_OnClick.m_PersistentCalls.m_Calls");

            if (calls == null)
            {
                return false;
            }

            for (int i = 0; i < calls.arraySize; i++)
            {
                SerializedProperty call = calls.GetArrayElementAtIndex(i);
                SerializedProperty target = call.FindPropertyRelative("m_Target");
                SerializedProperty method = call.FindPropertyRelative("m_MethodName");

                if (target != null && method != null &&
                    target.objectReferenceValue == nav &&
                    method.stringValue == "ShowBuildingArea")
                {
                    return true;
                }
            }

            return false;
        }

        private static bool AddOnClickListener(Button button, BottomNavUI nav)
        {
            SerializedObject so = new SerializedObject(button);
            SerializedProperty calls = so.FindProperty("m_OnClick.m_PersistentCalls.m_Calls");

            if (calls == null)
            {
                return false;
            }

            calls.arraySize++;
            SerializedProperty call = calls.GetArrayElementAtIndex(calls.arraySize - 1);

            call.FindPropertyRelative("m_Target").objectReferenceValue = nav;
            call.FindPropertyRelative("m_TargetAssemblyTypeName").stringValue =
                "Yujian.UI.BottomNavUI, Assembly-CSharp";
            call.FindPropertyRelative("m_MethodName").stringValue = "ShowBuildingArea";
            call.FindPropertyRelative("m_Mode").enumValueIndex = 0;        // EventDefined
            call.FindPropertyRelative("m_CallState").enumValueIndex = 2;   // RuntimeOnly

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(button);
            return true;
        }
    }
}
