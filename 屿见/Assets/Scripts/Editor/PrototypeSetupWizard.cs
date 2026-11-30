using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Yujian.Mining;
using Yujian.Prototype;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 原型开关 / 还原工具（2026-11-30）。
    ///
    /// 为什么需要它：原型会往场景里加东西，还可能改相机和刷怪器。
    /// 手改回来的成本很高，而且容易漏——所以做成「一键开、一键还原」，
    /// 并在开启时**先存一份现场快照**（相机位姿、刷怪器开关），还原时照单退回。
    ///
    /// 快照存在 EditorPrefs 里，按场景路径分键：
    ///   · 重复点「开启」不会覆盖快照（保留的是最早那份“原版现场”）；
    ///   · 点「还原」会把快照读回来并删除键，避免下次误用旧现场。
    ///
    /// 当前原型只加了准星组件，没有真动相机/刷怪器；快照是为下一步（相机跟随、多目标）预留的，
    /// 现在就建好，省得以后改完忘了怎么退。
    /// </summary>
    public static class PrototypeSetupWizard
    {
        private const string MenuRoot = "屿见/原型/";
        private const string SnapshotPrefix = "Yujian.Prototype.Snapshot.";
        private const string PrototypeRootName = "PrototypeAim";

        [Serializable]
        private class SceneSnapshot
        {
            public bool hasCamera;
            public Vector3 cameraPosition;
            public Quaternion cameraRotation;

            public bool hasSpawner;
            public bool spawnerEnabled;
        }

        [MenuItem(MenuRoot + "① 开启 WASD 瞄准原型", false, 0)]
        private static void EnablePrototype()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("原型", "请先退出 Play 模式再改场景。", "好");
                return;
            }

            MiningInput miningInput = UnityEngine.Object.FindFirstObjectByType<MiningInput>(
                FindObjectsInactive.Include);

            if (miningInput == null)
            {
                EditorUtility.DisplayDialog("原型",
                    "场景里找不到 MiningInput，原型无法接管点击。\n请先打开 GameScene。", "好");
                return;
            }

            SaveSnapshotOnce();

            PrototypeAim aim = UnityEngine.Object.FindFirstObjectByType<PrototypeAim>(
                FindObjectsInactive.Include);

            if (aim == null)
            {
                GameObject host = new GameObject(PrototypeRootName);
                Undo.RegisterCreatedObjectUndo(host, "开启 WASD 原型");
                aim = Undo.AddComponent<PrototypeAim>(host);
                Debug.Log("[原型] 已创建「PrototypeAim」：WASD 瞄准。");
            }
            else
            {
                Debug.Log("[原型] 场景里已经有 PrototypeAim，跳过创建。");
            }

            EditorUtility.SetDirty(aim);
            EditorSceneManager.MarkSceneDirty(aim.gameObject.scene);

            Debug.Log("[原型] 开启完成：WASD 移动准星、左键攻击。\n" +
                      "请 Ctrl+S 保存场景。要退回原版，用菜单「屿见/原型/还原为原版」。");
        }

        [MenuItem(MenuRoot + "② 还原为原版", false, 1)]
        private static void RevertPrototype()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("原型", "请先退出 Play 模式再还原场景。", "好");
                return;
            }

            int removed = 0;
            HashSet<GameObject> toRemove = new HashSet<GameObject>();

            PrototypeAim[] aims = UnityEngine.Object.FindObjectsByType<PrototypeAim>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            for (int i = 0; i < aims.Length; i++)
            {
                if (aims[i] != null)
                {
                    toRemove.Add(aims[i].gameObject);
                }
            }

            foreach (GameObject go in toRemove)
            {
                Undo.DestroyObjectImmediate(go);
                removed++;
            }

            // 运行时开关复位：编辑器里改了静态字段，进 Play 时会沿用旧值
            MiningInput.SuppressPointerClick = false;

            RestoreSnapshot();

            if (removed > 0)
            {
                Debug.Log($"[原型] 已移除 {removed} 个 PrototypeAim 对象，并复位点击开关。请 Ctrl+S 保存场景。");
            }
            else
            {
                Debug.Log("[原型] 场景里没有 PrototypeAim，只做了一次状态复位。");
            }
        }

        [MenuItem(MenuRoot + "③ 查看原型状态", false, 20)]
        private static void ReportStatus()
        {
            PrototypeAim aim = UnityEngine.Object.FindFirstObjectByType<PrototypeAim>(
                FindObjectsInactive.Include);

            string snapshot = EditorPrefs.GetString(SnapshotKey, string.Empty);
            Debug.Log($"[原型] 组件：{(aim != null ? "已开启" : "未开启")}；" +
                      $"现场快照：{(string.IsNullOrEmpty(snapshot) ? "无" : "有")}。");
        }

        private static string SnapshotKey =>
            SnapshotPrefix + EditorSceneManager.GetActiveScene().path;

        private static void SaveSnapshotOnce()
        {
            if (!string.IsNullOrEmpty(EditorPrefs.GetString(SnapshotKey, string.Empty)))
            {
                // 已经存过：这里保存的永远是“第一次开启前”的现场
                return;
            }

            Camera camera = Camera.main;
            OreSpawner spawner = UnityEngine.Object.FindFirstObjectByType<OreSpawner>(
                FindObjectsInactive.Include);

            SceneSnapshot snapshot = new SceneSnapshot
            {
                hasCamera = camera != null,
                cameraPosition = camera != null ? camera.transform.position : Vector3.zero,
                cameraRotation = camera != null ? camera.transform.rotation : Quaternion.identity,
                hasSpawner = spawner != null,
                spawnerEnabled = spawner != null && spawner.enabled,
            };

            EditorPrefs.SetString(SnapshotKey, JsonUtility.ToJson(snapshot));
        }

        private static void RestoreSnapshot()
        {
            string json = EditorPrefs.GetString(SnapshotKey, string.Empty);

            if (string.IsNullOrEmpty(json))
            {
                return;
            }

            SceneSnapshot snapshot = JsonUtility.FromJson<SceneSnapshot>(json);

            if (snapshot != null && snapshot.hasCamera)
            {
                Camera camera = Camera.main;

                if (camera != null)
                {
                    Undo.RecordObject(camera.transform, "还原原型相机");
                    camera.transform.position = snapshot.cameraPosition;
                    camera.transform.rotation = snapshot.cameraRotation;
                    EditorUtility.SetDirty(camera.transform);
                    Debug.Log("[原型] 相机位姿已还原。");
                }
            }

            if (snapshot != null && snapshot.hasSpawner)
            {
                OreSpawner spawner = UnityEngine.Object.FindFirstObjectByType<OreSpawner>(
                    FindObjectsInactive.Include);

                if (spawner != null && spawner.enabled != snapshot.spawnerEnabled)
                {
                    Undo.RecordObject(spawner, "还原原型刷怪器");
                    spawner.enabled = snapshot.spawnerEnabled;
                    EditorUtility.SetDirty(spawner);
                    Debug.Log("[原型] 刷怪器开关已还原。");
                }
            }

            EditorPrefs.DeleteKey(SnapshotKey);
        }
    }
}
