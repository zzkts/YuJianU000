using System.Collections.Generic;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Yujian.Core;
using Yujian.UI;

namespace Yujian.Tests
{
    /// <summary>
    /// 「建筑按钮点不动」的现场取证（2026-12-14）。
    ///
    /// 用户报的现象是「观察模式下点建筑按钮，进不去系统」。前面几轮我都在改代码，
    /// 但一直没确认「点击到底有没有打到按钮」。这条用例直接在**真实场景**里取三样证据：
    ///   1. 按钮自身状态（激活 / 可交互 / 是否接收射线）；
    ///   2. 按钮在屏幕上的位置是否真的在屏幕内；
    ///   3. 这个位置上有哪些别的 UI（按 Canvas 排序 + 层级顺序），谁压在它上面。
    ///
    /// 只要第 3 项列出了别的东西，那就是「点了个寂寞」的真因。
    /// </summary>
    public class BuildingButtonHitTest
    {
        private const string ScenePath = "Assets/Scenes/GameScene.unity";

        [Test]
        public void BuildingButton_IsReachable_OnScreen_AndNotCovered()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            BottomNavUI nav = FindInScene<BottomNavUI>(scene);
            Assert.IsNotNull(nav, "场景里没有 BottomNavUI");

            Button button = GetPrivate<Button>(nav, "buildingButton");
            Assert.IsNotNull(button, "BottomNavUI.buildingButton 没配");

            GameObject go = button.gameObject;
            Image image = go.GetComponent<Image>();

            Debug.Log($"[按钮取证] 名称={go.name} 激活={go.activeInHierarchy} " +
                      $"可交互={button.interactable} Image={(image != null)} " +
                      $"接收射线={(image != null && image.raycastTarget)}");

            Canvas ownerCanvas = go.GetComponentInParent<Canvas>();
            Assert.IsNotNull(ownerCanvas, "按钮不在任何 Canvas 下");

            Debug.Log($"[按钮取证] Canvas={ownerCanvas.name} 排序={ownerCanvas.sortingOrder} " +
                      $"覆盖排序={ownerCanvas.overrideSorting} 渲染模式={ownerCanvas.renderMode}");

            RectTransform rect = go.transform as RectTransform;
            Vector3 worldCenter = rect.TransformPoint(rect.rect.center);
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(
                ownerCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : ownerCanvas.worldCamera,
                worldCenter);

            Debug.Log($"[按钮取证] 屏幕位置=({screen.x:0},{screen.y:0}) 画面={Screen.width}x{Screen.height} " +
                      $"尺寸={rect.rect.width:0}x{rect.rect.height:0}");

            Assert.IsTrue(screen.x >= 0f && screen.x <= Screen.width &&
                          screen.y >= 0f && screen.y <= Screen.height,
                $"按钮中心 ({screen.x:0},{screen.y:0}) 不在画面 {Screen.width}x{Screen.height} 内 —— 玩家根本点不到");

            // 找出这个位置上所有接收射线的 UI，按「后渲染的在上」排序
            List<Graphic> hits = new List<Graphic>();
            Graphic[] graphics = Object.FindObjectsByType<Graphic>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            for (int i = 0; i < graphics.Length; i++)
            {
                Graphic graphic = graphics[i];

                if (graphic == null || !graphic.raycastTarget || !graphic.isActiveAndEnabled)
                {
                    continue;
                }

                RectTransform other = graphic.rectTransform;
                Canvas otherCanvas = graphic.canvas;

                if (otherCanvas == null)
                {
                    continue;
                }

                if (RectTransformUtility.RectangleContainsScreenPoint(other, screen,
                        otherCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : otherCanvas.worldCamera))
                {
                    hits.Add(graphic);
                }
            }

            hits.Sort((a, b) =>
            {
                int orderA = a.canvas != null ? a.canvas.sortingOrder : 0;
                int orderB = b.canvas != null ? b.canvas.sortingOrder : 0;

                if (orderA != orderB)
                {
                    return orderA.CompareTo(orderB);
                }

                return CompareDepth(a.transform, b.transform);
            });

            StringBuilder report = new StringBuilder("[按钮取证] 该位置上的 UI（从下到上）：\n");
            int lastButtonIndex = -1;

            for (int i = 0; i < hits.Count; i++)
            {
                // 按钮自己的 Image / 子文字也算「按钮的一部分」，不能当成遮挡物
                bool belongs = hits[i].gameObject == go ||
                               hits[i].transform.IsChildOf(go.transform);

                if (belongs)
                {
                    lastButtonIndex = i;
                }

                report.Append($"  {i}. {HierarchyPath(hits[i].transform)}" +
                              $"（canvas={hits[i].canvas.name} order={hits[i].canvas.sortingOrder}）" +
                              (belongs ? "   ← 按钮自身" : string.Empty) + "\n");
            }

            Debug.Log(report.ToString());

            Assert.GreaterOrEqual(lastButtonIndex, 0, "这个位置上没有按钮本身 —— 位置算错了");

            // 按钮之上还有别的 UI 才算被挡
            if (lastButtonIndex < hits.Count - 1)
            {
                Graphic blocker = hits[hits.Count - 1];

                Assert.Fail($"按钮被 {HierarchyPath(blocker.transform)} 盖住" +
                            $"（canvas={blocker.canvas.name} order={blocker.canvas.sortingOrder}，" +
                            $"raycastTarget={blocker.raycastTarget}）—— 点击先打到它身上，按钮收不到。");
            }
        }

        private static int CompareDepth(Transform a, Transform b)
        {
            // 简单比层级：深度大的在上；同深度比 siblingIndex
            int depthA = Depth(a);
            int depthB = Depth(b);

            if (depthA != depthB)
            {
                return depthA.CompareTo(depthB);
            }

            return a.GetSiblingIndex().CompareTo(b.GetSiblingIndex());
        }

        private static int Depth(Transform t)
        {
            int depth = 0;

            while (t.parent != null)
            {
                depth++;
                t = t.parent;
            }

            return depth;
        }

        private static string HierarchyPath(Transform t)
        {
            StringBuilder path = new StringBuilder(t.name);

            while (t.parent != null)
            {
                t = t.parent;
                path.Insert(0, t.name + "/");
            }

            return path.ToString();
        }

        private static T FindInScene<T>(Scene scene) where T : Component
        {
            GameObject[] roots = scene.GetRootGameObjects();

            for (int i = 0; i < roots.Length; i++)
            {
                T found = roots[i].GetComponentInChildren<T>(true);

                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private static T GetPrivate<T>(object subject, string fieldName) where T : class
        {
            FieldInfo field = subject.GetType().GetField(fieldName,
                BindingFlags.NonPublic | BindingFlags.Instance);

            Assert.IsNotNull(field, "字段不存在：" + fieldName);
            return field.GetValue(subject) as T;
        }
    }
}
