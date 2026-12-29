using UnityEngine;
using UnityEngine.UI;

namespace Yujian.UI
{
    /// <summary>
    /// 图鉴的运行时接线：进入 Play Mode 后自动创建图鉴界面宿主；底部导航栏的「图鉴」按钮
    /// 优先用场景里的实体按钮，场景里没有时才在运行时补一个。
    ///
    /// 2026-12-26：用户要求把「图鉴按钮」这个隐性 UI 做成硬编码实体。
    /// 现在 Test.unity 的 BottomNav/Button_图鉴 是真实的场景对象（Image / Button / Text 在编辑期可见可拖），
    /// 点击由按钮上的 <see cref="CodexNavButton"/> 在 Awake 绑到 CodexUI.Toggle；
    /// 本类走到这里检测到已有按钮就跳过创建（缺组件时兜底补挂）。
    /// 场景里没有按钮（比如 GameScene 还没摆实体）时仍走下面的运行时生成，行为不变。
    /// </summary>
    public static class CodexBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Setup()
        {
            if (CodexUI.EnsureInstance() == null)
            {
                Debug.LogError("[CodexBootstrap] 图鉴界面创建失败（多半是没有 Canvas），" +
                               "图鉴系统不可用。");
                return;
            }

            CreateNavButton();
        }

        private static void CreateNavButton()
        {
            Canvas canvas = FindMainCanvas();

            if (canvas == null)
            {
                Debug.LogWarning("[CodexBootstrap] 场景里找不到 Canvas，跳过「图鉴」按钮创建。");
                return;
            }

            Transform nav = FindDeep(canvas.transform, "BottomNav");

            if (nav != null)
            {
                Transform existing = nav.Find("Button_图鉴");

                if (existing != null)
                {
                    // 2026-12-26：场景里已有实体按钮（Test.unity 的 BottomNav/Button_图鉴）。
                    // 正常它自带 CodexNavButton 完成点击绑定；这里只兜底「组件被删 / 同名空按钮」。
                    if (existing.GetComponent<CodexNavButton>() == null)
                    {
                        existing.gameObject.AddComponent<CodexNavButton>();

                        Debug.LogWarning("[CodexBootstrap] 场景里的 Button_图鉴 没有 CodexNavButton，" +
                                         "已自动补挂（否则点击没反应）。", existing);
                    }

                    return;
                }
            }

            Button reference = null;

            if (nav != null)
            {
                reference = FindButton(nav, "Button_清洁");

                if (reference == null)
                {
                    reference = FindButton(nav, "Button_建筑");
                }
            }

            GameObject buttonObject = new GameObject("Button_图鉴",
                typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.layer = 5;
            buttonObject.transform.SetParent(nav != null ? nav : canvas.transform, false);

            Image image = buttonObject.GetComponent<Image>();
            Image referenceImage = reference != null ? reference.GetComponent<Image>() : null;

            if (referenceImage != null)
            {
                // 复制现有导航按钮的底图，保证视觉一致
                image.sprite = referenceImage.sprite;
                image.type = referenceImage.type;
                image.pixelsPerUnitMultiplier = referenceImage.pixelsPerUnitMultiplier;
            }

            image.color = Color.white;

            Button button = buttonObject.GetComponent<Button>();
            button.targetGraphic = image;

            // 点击绑定走与场景实体按钮同一个组件（CodexNavButton.Awake → onClick += CodexUI.Toggle）
            buttonObject.AddComponent<CodexNavButton>();

            Text referenceText = reference != null ? reference.GetComponentInChildren<Text>(true) : null;
            Text label = CreateText(buttonObject.transform,
                                    referenceText != null ? referenceText.fontSize : 20,
                                    referenceText != null ? referenceText.color : Color.white);
            label.font = referenceText != null ? referenceText.font : BuiltinFont();
            Stretch((RectTransform)label.transform);

            RectTransform rect = (RectTransform)buttonObject.transform;

            if (reference != null)
            {
                RectTransform referenceRect = (RectTransform)reference.transform;
                rect.anchorMin = referenceRect.anchorMin;
                rect.anchorMax = referenceRect.anchorMax;
                rect.pivot = referenceRect.pivot;
                rect.sizeDelta = referenceRect.sizeDelta;

                // 贴在参考按钮旁边（清洁在左、建筑在右，自动判断方向）
                bool leftSide = referenceRect.anchorMin.x < 0.5f;
                float x = leftSide
                    ? referenceRect.anchoredPosition.x + referenceRect.rect.width + 14f
                    : referenceRect.anchoredPosition.x - referenceRect.rect.width - 14f;

                rect.anchoredPosition = new Vector2(x, referenceRect.anchoredPosition.y);
            }
            else
            {
                // 没有参考按钮时的兜底：右上角浮一个
                rect.anchorMin = new Vector2(1f, 1f);
                rect.anchorMax = new Vector2(1f, 1f);
                rect.pivot = new Vector2(1f, 1f);
                rect.sizeDelta = new Vector2(140f, 56f);
                rect.anchoredPosition = new Vector2(-30f, -100f);
            }
        }

        private static Text CreateText(Transform parent, int fontSize, Color color)
        {
            GameObject go = new GameObject("Text", typeof(RectTransform));
            go.layer = 5;
            go.transform.SetParent(parent, false);

            Text text = go.AddComponent<Text>();
            text.text = "图鉴";
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;

            return text;
        }

        private static Canvas FindMainCanvas()
        {
            GameObject canvasObject = GameObject.Find("Canvas");

            if (canvasObject != null && canvasObject.TryGetComponent(out Canvas namedCanvas))
            {
                return namedCanvas;
            }

            Canvas[] canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            return canvases.Length > 0 ? canvases[0] : null;
        }

        private static Button FindButton(Transform root, string name)
        {
            Transform found = FindDeep(root, name);
            return found != null ? found.GetComponent<Button>() : null;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(true);

            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == name)
                {
                    return all[i];
                }
            }

            return null;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static Font BuiltinFont()
        {
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
    }
}
