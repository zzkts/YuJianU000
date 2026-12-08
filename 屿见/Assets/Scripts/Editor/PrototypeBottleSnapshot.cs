using System.IO;
using UnityEditor;
using UnityEngine;
using Yujian.Prototype;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 漂流瓶介绍界面的离屏截图（2026-12-08，仅供验收，不参与游戏）。
    ///
    /// 和 <see cref="PrototypeWorkbenchSnapshot"/> 同一套做法：把运行时搭出来的 ScreenSpace 画布
    /// 换成 WorldSpace，正交相机渲到 RenderTexture 再存 PNG。
    /// 用途是「确认 UI 真的画出来了」，而不是靠读代码猜。
    /// </summary>
    public static class PrototypeBottleSnapshot
    {
        private const string OutputPath = "C:/temp/bottle-intro.png";

        [MenuItem("屿见/原型/漂流瓶/⑨ 导出介绍界面截图", false, 570)]
        public static void CaptureFromMenu()
        {
            string path = Capture();
            Debug.Log(path != null ? $"[BottleSnapshot] 已导出：{path}" : "[BottleSnapshot] 导出失败。");
        }

        public static string Capture()
        {
            GameObject root = null;
            RenderTexture rt = null;
            Camera camera = null;

            try
            {
                root = new GameObject("BottleIntroSnapshot");

                PrototypeBottleIntroUI intro = root.AddComponent<PrototypeBottleIntroUI>();

                BottleContentData data = ScriptableObject.CreateInstance<BottleContentData>();
                data.Initialize(BottleKind.Special, null, "一把钥匙", "瓶底压着一枚冰凉的钥匙，齿口很新。\n纸条上只有一句：去最北边那扇门。");

                intro.Show(data);

                Canvas canvas = root.GetComponentInChildren<Canvas>(true);

                if (canvas == null)
                {
                    Debug.LogError("[BottleSnapshot] 没找到 Canvas，Build 可能没跑。");
                    return null;
                }

                canvas.renderMode = RenderMode.WorldSpace;

                RectTransform canvasRect = canvas.GetComponent<RectTransform>();
                canvasRect.position = Vector3.zero;
                canvasRect.sizeDelta = new Vector2(1920f, 1080f);
                canvasRect.localScale = Vector3.one;

                GameObject cameraObject = new GameObject("SnapshotCamera");
                camera = cameraObject.AddComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 300f;
                camera.transform.position = new Vector3(0f, 0f, -10f);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.11f, 0.12f, 0.15f, 1f);
                camera.cullingMask = ~0;

                rt = new RenderTexture(900, 640, 24, RenderTextureFormat.ARGB32);
                camera.targetTexture = rt;

                Canvas.ForceUpdateCanvases();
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
                Object.DestroyImmediate(data);

                Debug.Log($"[BottleSnapshot] 介绍界面已渲染到 {OutputPath}");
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
