using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Yujian.Prototype;
using Yujian.UI;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 生成「可以直接上手编辑」的漂流瓶介绍界面（2026-12-08）。
    ///
    /// 生成的是一份**场景实体层级**，不是运行时拼出来的：在 Hierarchy 里选中
    /// `BottleIntroCanvas`，就能像普通 UI 一样拖 RectTransform、改字号、换颜色。
    /// 删掉这个根物体即完全还原（系统会自动退回运行时自建的兜底界面）。
    ///
    /// 层级：
    ///   BottleIntroCanvas        Canvas(420) + CanvasScaler + GraphicRaycaster + PrototypeBottleIntroUI
    ///   └ Panel                  640×480 圆角底
    ///      ├ Title
    ///      ├ Image1 / Image2 / Image3   最多三张，用不到的运行时自动隐藏
    ///      ├ Body
    ///      └ ConfirmButton
    ///         └ Label
    /// </summary>
    public static class BottleIntroTemplateBuilder
    {
        private const string RootName = "BottleIntroCanvas";

        /// <summary>三个图槽的占位色：红 / 橙 / 黄。Image 不挂 Sprite 时就是一块纯色，保存场景不会丢引用。</summary>
        private static readonly Color[] SlotColors =
        {
            new Color(1f, 0.30f, 0.30f, 0.45f),
            new Color(1f, 0.58f, 0.20f, 0.45f),
            new Color(1f, 0.86f, 0.28f, 0.45f),
        };

        [MenuItem("屿见/原型/漂流瓶/⑩ 生成可编辑的介绍界面", false, 571)]
        public static void CreateTemplate()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("漂流瓶介绍界面", "请先退出 Play Mode。", "知道了");
                return;
            }

            PrototypeBottleIntroUI existing = Object.FindFirstObjectByType<PrototypeBottleIntroUI>(
                FindObjectsInactive.Include);

            if (existing != null)
            {
                // 已经有模板：**什么都不改**，只选中。
                // 之前这里会顺手刷图槽颜色，等于把人家排好的 UI 又改了一遍——
                // 场景里的排版归使用者所有，脚本只许读、不许写。
                Selection.activeGameObject = existing.gameObject;
                EditorGUIUtility.PingObject(existing.gameObject);
                Debug.Log("[BottleIntro] 场景里已有介绍界面，已选中（未做任何修改）。\n" +
                          "要改版式请在 Scene 里直接调；删掉它即可回到运行时自建版本。", existing);
                return;
            }

            Scene scene = SceneManager.GetActiveScene();

            if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
            {
                EditorUtility.DisplayDialog("漂流瓶介绍界面", "请先保存当前场景。", "知道了");
                return;
            }

            // Canvas
            GameObject canvasObject = new GameObject(RootName,
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 420;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            PrototypeBottleIntroUI intro = canvasObject.AddComponent<PrototypeBottleIntroUI>();

            // Panel
            GameObject panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(canvasObject.transform, false);

            RectTransform panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.sizeDelta = new Vector2(640f, 480f);

            Image panelImage = panel.GetComponent<Image>();
            panelImage.sprite = RuntimeUISprite.RoundedPanel;
            panelImage.type = Image.Type.Sliced;
            panelImage.color = new Color(0.07f, 0.08f, 0.11f, 0.96f);
            panelImage.raycastTarget = false;

            // Title
            Text title = CreateText(panel.transform, "Title",
                new Vector2(32f, -80f), new Vector2(-32f, -26f), 28, TextAnchor.MiddleLeft);
            title.color = new Color(1f, 0.86f, 0.55f);

            // Image1..3
            Image[] images = new Image[3];

            for (int i = 0; i < images.Length; i++)
            {
                GameObject imageObject = new GameObject($"Image{i + 1}", typeof(RectTransform), typeof(Image));
                imageObject.transform.SetParent(panel.transform, false);

                RectTransform imageRect = imageObject.GetComponent<RectTransform>();
                imageRect.anchorMin = new Vector2(0.5f, 1f);
                imageRect.anchorMax = new Vector2(0.5f, 1f);
                imageRect.pivot = new Vector2(0.5f, 1f);
                imageRect.anchoredPosition = new Vector2(0f, -96f);
                imageRect.sizeDelta = new Vector2(320f, 180f);

                images[i] = imageObject.GetComponent<Image>();

                // 不挂 Sprite：uGUI 会直接画一块纯色，正是我们要的占位框。
                // 用 Sprite 的话，运行时 Sprite.Create 出来的对象存不进场景，重开会丢引用。
                images[i].sprite = null;
                images[i].color = SlotColors[i];
                images[i].preserveAspect = true;
                images[i].raycastTarget = false;
                images[i].enabled = true;
            }

            // Body
            Text body = CreateText(panel.transform, "Body",
                new Vector2(32f, -390f), new Vector2(-32f, -300f), 19, TextAnchor.UpperLeft);
            body.color = new Color(0.86f, 0.88f, 0.92f);

            // ConfirmButton
            GameObject button = new GameObject("ConfirmButton", typeof(RectTransform), typeof(Image));
            button.transform.SetParent(panel.transform, false);

            RectTransform buttonRect = button.GetComponent<RectTransform>();
            buttonRect.anchorMin = new Vector2(0.5f, 0f);
            buttonRect.anchorMax = new Vector2(0.5f, 0f);
            buttonRect.pivot = new Vector2(0.5f, 0f);
            buttonRect.anchoredPosition = new Vector2(0f, 24f);
            buttonRect.sizeDelta = new Vector2(200f, 52f);

            Image buttonImage = button.GetComponent<Image>();
            buttonImage.sprite = RuntimeUISprite.RoundedPanel;
            buttonImage.type = Image.Type.Sliced;
            buttonImage.color = new Color(1f, 0.86f, 0.55f, 0.22f);
            buttonImage.raycastTarget = false;

            Text label = CreateText(button.transform, "Label", Vector2.zero, Vector2.zero, 20, TextAnchor.MiddleCenter);
            label.text = "确认";
            label.color = new Color(1f, 0.86f, 0.55f);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = Vector2.zero;
            label.rectTransform.offsetMax = Vector2.zero;

            intro.BindTemplate(panelRect, title, body, buttonRect, images);
            EditorUtility.SetDirty(intro);

            Undo.RegisterCreatedObjectUndo(canvasObject, "Create Bottle Intro Template");
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = canvasObject;

            Debug.Log("[BottleIntro] 已生成可编辑的介绍界面。\n" +
                      "· 改版式：在 Scene 视图里直接拖 Title / Image1~3 / Body / ConfirmButton；\n" +
                      "· 换颜色字号：选中对应节点，在 Inspector 里改 Text / Image 组件；\n" +
                      "· 内容仍来自 BottleContentData（标题/正文/最多 3 图）；\n" +
                      "· 删掉 BottleIntroCanvas 即回到运行时自建版本。", canvasObject);
        }

        /// <summary>
        /// 把模板里的 Image1~3 刷成占位色并启用（不动位置、大小、旋转）。
        /// **不自动调用**：场景排版归使用者所有，只有明确要求重置占位色时才用。
        /// </summary>
        private static void TintSlots(PrototypeBottleIntroUI intro)
        {
            Transform root = intro.transform;
            string[] names = { "Image1", "Image2", "Image3" };

            for (int i = 0; i < names.Length; i++)
            {
                Transform child = root.Find("Panel/" + names[i]);

                if (child == null)
                {
                    child = FindDeep(root, names[i]);
                }

                if (child == null)
                {
                    continue;
                }

                Image image = child.GetComponent<Image>();

                if (image == null)
                {
                    continue;
                }

                image.sprite = null;
                image.color = SlotColors[i];
                image.enabled = true;
                EditorUtility.SetDirty(image);
            }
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

        private static Text CreateText(Transform parent, string name, Vector2 offsetMin, Vector2 offsetMax,
            int size, TextAnchor alignment)
        {
            GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(Text));
            textObject.transform.SetParent(parent, false);

            RectTransform rect = textObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;

            Text text = textObject.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.alignment = alignment;
            text.color = Color.white;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;

            return text;
        }
    }
}
