using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Yujian.Player;
using Yujian.Prototype;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 工作间面板的离屏截图（2026-12-07，仅用于验证，不参与游戏）。
    ///
    /// 为什么需要它：uGUI 的 Text 在矩形为负时会**静默不渲染**，编译和逻辑测试都发现不了，
    /// 只有真的把画布渲染出来才看得见。这个工具把运行时那套 Build 出来的面板摆到
    /// WorldSpace 画布上，用一台正交相机渲到 RenderTexture，再存成 PNG。
    ///
    /// 用法（编辑器开着时）：
    ///   菜单「屿见/原型/开船战斗/⓪ 导出工作间截图」
    /// 或批处理：
    ///   Unity.exe -batchmode -executeMethod Yujian.EditorTools.PrototypeWorkbenchSnapshot.Capture
    /// </summary>
    public static class PrototypeWorkbenchSnapshot
    {
        private const string OutputPath = "C:/temp/workbench.png";

        [MenuItem("屿见/原型/开船战斗/⓪ 导出工作间截图", false, 560)]
        public static void CaptureFromMenu()
        {
            string path = Capture();
            Debug.Log(path != null ? $"[Snapshot] 已导出：{path}" : "[Snapshot] 导出失败。");
        }

        /// <summary>返回 PNG 路径；失败返回 null。批处理入口。</summary>
        public static string Capture()
        {
            GameObject root = null;
            RenderTexture rt = null;
            Camera camera = null;

            try
            {
                root = new GameObject("WorkbenchSnapshot");

                // 造一份有数据的养成组件：等级非 0，面板才有内容可看
                PlayerCurrency currency = root.AddComponent<PlayerCurrency>();
                currency.AddMoney(30000);

                PrototypeGrappleLoadout loadout = root.AddComponent<PrototypeGrappleLoadout>();
                loadout.Initialize(currency, null);
                loadout.TryPurchase(GrappleType.Shock);
                loadout.TryUnlockNextSlot();
                loadout.TryPurchase(GrappleType.Strike);

                PrototypeGrappleSelectWindow window = root.AddComponent<PrototypeGrappleSelectWindow>();
                window.Initialize(loadout, null);
                window.Toggle();

                // 2026-12-21：改为逐项直购后，买几项让面板显示等级变化与价格
                window.BuyEnhancement(GrappleEnhancement.BaseDamage);
                window.BuyEnhancement(GrappleEnhancement.ThrowPower);
                window.UpgradeBoat();

                Canvas canvas = root.GetComponentInChildren<Canvas>(true);

                if (canvas == null)
                {
                    Debug.LogError("[Snapshot] 没找到 Canvas，Build 可能没跑。");
                    return null;
                }

                // 屏幕空间画布没法被相机渲染，换成 WorldSpace 再拍
                canvas.renderMode = RenderMode.WorldSpace;

                RectTransform canvasRect = canvas.GetComponent<RectTransform>();
                canvasRect.position = Vector3.zero;
                canvasRect.sizeDelta = new Vector2(1100f, 620f);
                canvasRect.localScale = Vector3.one;

                GameObject cameraObject = new GameObject("SnapshotCamera");
                camera = cameraObject.AddComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 340f;
                camera.transform.position = new Vector3(0f, 0f, -10f);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.11f, 0.12f, 0.15f, 1f);
                camera.cullingMask = ~0;

                rt = new RenderTexture(1200, 720, 24, RenderTextureFormat.ARGB32);
                camera.targetTexture = rt;

                Canvas.ForceUpdateCanvases();

                // 世界空间画布需要相机在可见范围内
                canvasRect.position = new Vector3(0f, 0f, 0f);

                camera.Render();

                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = rt;

                Texture2D texture = new Texture2D(rt.width, rt.height, TextureFormat.ARGB32, false);
                texture.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                texture.Apply();

                RenderTexture.active = previous;

                Directory.CreateDirectory(Path.GetDirectoryName(OutputPath) ?? ".");

                File.WriteAllBytes(OutputPath, texture.EncodeToPNG());

                Object.DestroyImmediate(texture);

                Debug.Log($"[Snapshot] 工作间面板已渲染到 {OutputPath}");
                return OutputPath;
            }
            finally
            {
                if (camera != null)
                {
                    camera.targetTexture = null;
                    Object.DestroyImmediate(camera.gameObject);
                }

                if (rt != null)
                {
                    rt.Release();
                    Object.DestroyImmediate(rt);
                }

                if (root != null)
                {
                    Object.DestroyImmediate(root);
                }
            }
        }
    }
}
