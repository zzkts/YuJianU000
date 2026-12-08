using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Yujian.UI;

namespace Yujian.Prototype
{
    /// <summary>
    /// 漂流瓶介绍界面（2026-12-08）。
    ///
    /// 两种工作模式：
    ///  1. **模板模式（推荐）**：场景里有一份搭好的界面层级（菜单「⑩ 生成可编辑的介绍界面」），
    ///     本组件只填内容、切图、开关，不动版式。策划直接在 Scene 视图里拖控件、改字号。
    ///  2. **运行时模式**：场景里没有模板时，本组件自己搭一份（用 <see cref="BottleIntroLayout"/> 的数值）。
    ///     这条路径只是兜底，保证「没摆模板也不会点开一片空白」。
    ///
    /// 内容永远是数据（<see cref="BottleContentData"/>）：标题、正文、最多 3 张图。
    /// 图多图少固定四种排法（0/1/2/3），不做自由布局。
    ///
    /// 为什么不用 uGUI 的 Button：项目里没有常驻 EventSystem，点按钮收不到事件。
    /// 这里自己算矩形命中，鼠标左键落在按钮或面板上即确认，同时保留 Enter / Space / Esc。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBottleIntroUI : MonoBehaviour
    {
        [Header("模板（留空则运行时自建）")]
        [Tooltip("整块界面（Canvas 下的 Panel）。填了就完全按场景里的层级来，代码不碰版式")]
        [SerializeField] private RectTransform panelRoot;

        [SerializeField] private Text titleText;
        [SerializeField] private Text bodyText;
        [SerializeField] private RectTransform buttonRect;

        [Tooltip("最多 3 个图片槽，用不到的会被隐藏")]
        [SerializeField] private Image[] imageViews = new Image[0];

        [Header("放大")]
        [Tooltip("放大后的统一尺寸。不管这张图原本多大，放大都按这个尺寸显示")]
        [SerializeField] private Vector2 zoomTargetSize = new Vector2(720f, 480f);

        [Tooltip("目标尺寸超过面板时自动收进面板内（留 48px 边）")]
        [SerializeField] private bool zoomClampToPanel = true;

        [Tooltip("放大时是否保留图片原本的旋转。默认转正，看起来更像「看大图」")]
        [SerializeField] private bool zoomKeepRotation = false;

        [Header("版式（仅运行时自建时生效）")]
        [SerializeField] private BottleIntroLayout layout;

        [Header("兜底文案（内容库里没有对应项时用）")]
        [SerializeField] private string normalTitle = "一封信";
        [SerializeField, TextArea(3, 6)]
        private string normalBody = "瓶子里塞着一张被海水泡软的纸，字迹化开了，只剩几个能认出的字。";

        [SerializeField] private string specialTitle = "一把钥匙";
        [SerializeField, TextArea(3, 6)]
        private string specialBody = "瓶底压着一枚冰凉的钥匙，齿口很新，像是刚配好不久。";

        private GameObject canvasRoot;
        private bool built;
        private bool visible;

        /// <summary>当前被放大的图序号，-1 = 没有放大。</summary>
        private int zoomedIndex = -1;

        // 放大前的原始布局，复原时逐项还回去
        private Vector2 zoomSavedAnchoredPosition;
        private Vector2 zoomSavedSize;
        private Vector2 zoomSavedAnchorMin;
        private Vector2 zoomSavedAnchorMax;
        private Vector2 zoomSavedPivot;
        private Quaternion zoomSavedRotation;
        private int zoomSavedSiblingIndex;
        private Color zoomSavedColor;

        /// <summary>界面是否开着。</summary>
        public bool IsVisible => visible;

        /// <summary>最近一次显示的内容（测试用）。</summary>
        public BottleContentData Current { get; private set; }

        /// <summary>当前实际显示了几张图（测试用）。</summary>
        public int VisibleImageCount { get; private set; }

        /// <summary>放大后的统一尺寸。改这一个数就影响所有图片。</summary>
        public Vector2 ZoomTargetSize
        {
            get => zoomTargetSize;
            set => zoomTargetSize = new Vector2(Mathf.Max(64f, value.x), Mathf.Max(64f, value.y));
        }

        /// <summary>是否有图片处于放大状态。</summary>
        public bool IsZoomed => zoomedIndex >= 0;

        /// <summary>是否使用场景模板（而不是运行时自建）。</summary>
        public bool UsesTemplate => panelRoot != null;

        private BottleIntroLayout Layout
        {
            get
            {
                if (layout == null)
                {
                    layout = ScriptableObject.CreateInstance<BottleIntroLayout>();
                    layout.hideFlags = HideFlags.DontSave;
                }

                return layout;
            }
        }

        /// <summary>注入版式（运行时自建模式才生效）。</summary>
        public void ApplyLayout(BottleIntroLayout value)
        {
            if (value != null)
            {
                layout = value;
            }
        }

        /// <summary>编辑器生成模板后用它接线，避免反射改私有字段。</summary>
        public void BindTemplate(RectTransform panel, Text title, Text body, RectTransform button, Image[] images)
        {
            panelRoot = panel;
            titleText = title;
            bodyText = body;
            buttonRect = button;
            imageViews = images != null ? images : new Image[0];
            built = false;
        }

        /// <summary>按数据展示。传 null 时使用兜底文案。</summary>
        public void Show(BottleContentData content)
        {
            Show(content, BottleKind.Normal, null);
        }

        /// <summary>
        /// 展示。<paramref name="rewardLine"/> 是「这一瓶给了什么」，追加在正文后——
        /// 开瓶只允许有一个界面，奖励说明写在这里，不再另弹 Toast。
        /// </summary>
        public void Show(BottleContentData content, BottleKind fallbackKind, string rewardLine = null)
        {
            EnsureBuilt();

            Current = content;

            string body;

            if (content != null)
            {
                titleText.text = content.Title;
                body = content.Body;
            }
            else
            {
                bool special = fallbackKind == BottleKind.Special;

                titleText.text = special ? specialTitle : normalTitle;
                body = special ? specialBody : normalBody;
            }

            if (!string.IsNullOrEmpty(rewardLine))
            {
                string accent = ColorUtility.ToHtmlStringRGB(Layout.accentColor);
                body += $"\n\n<color=#{accent}>{rewardLine}</color>";
            }

            bodyText.text = body;

            int imageCount = ApplyImages(content);

            // 运行时自建模式下，正文上边距随「有没有图」调整；模板模式的版式由场景决定，不动
            if (!UsesTemplate && bodyText != null)
            {
                bodyText.rectTransform.offsetMax = new Vector2(
                    -Layout.padding,
                    -(imageCount > 0 ? Layout.bodyTopWithImage : Layout.bodyTopWithoutImage));
            }

            if (canvasRoot != null)
            {
                canvasRoot.SetActive(true);
            }
            else if (panelRoot != null)
            {
                panelRoot.gameObject.SetActive(true);
            }

            visible = true;
        }

        /// <summary>
        /// 立刻隐藏（不做任何构建）。场景里摆着模板时，游戏一开始就该是关着的，
        /// 但编辑期要保持可见才能拖控件——所以由系统在 Awake 里调这一下。
        /// </summary>
        public void HideImmediate()
        {
            Unzoom();
            visible = false;

            if (canvasRoot != null)
            {
                canvasRoot.SetActive(false);
                return;
            }

            if (panelRoot != null)
            {
                Canvas parentCanvas = panelRoot.GetComponentInParent<Canvas>(true);
                GameObject root = parentCanvas != null ? parentCanvas.gameObject : panelRoot.gameObject;
                root.SetActive(false);
            }
        }

        /// <summary>确认：关闭界面。</summary>
        public void Confirm()
        {
            if (!visible)
            {
                return;
            }

            Unzoom();
            visible = false;

            if (canvasRoot != null)
            {
                canvasRoot.SetActive(false);
                return;
            }

            if (panelRoot != null)
            {
                panelRoot.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// 放大第 index 张图。做法是**就地改这一个 Image 的 RectTransform**：
        /// 占满面板 80%、置顶、转正，点外面再逐项还原。
        /// 不新建任何对象——模板是场景资产，往里塞临时子物体等于污染场景。
        /// </summary>
        public bool ZoomImage(int index)
        {
            EnsureBuilt();

            if (index < 0 || index >= imageViews.Length)
            {
                return false;
            }

            Image view = imageViews[index];

            if (view == null || !view.enabled || view.sprite == null)
            {
                return false;
            }

            // 已经放大同一张时也要「先还原再放大」：
            // 否则在 Inspector 里改完 Zoom Scale，再点预览会发现大小没变
            if (IsZoomed)
            {
                Unzoom();
            }

            RectTransform rect = view.rectTransform;

            zoomSavedAnchoredPosition = rect.anchoredPosition;
            zoomSavedSize = rect.sizeDelta;
            zoomSavedAnchorMin = rect.anchorMin;
            zoomSavedAnchorMax = rect.anchorMax;
            zoomSavedPivot = rect.pivot;
            zoomSavedRotation = rect.localRotation;
            zoomSavedSiblingIndex = rect.GetSiblingIndex();
            zoomSavedColor = view.color;

            rect.SetAsLastSibling();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;

            if (!zoomKeepRotation)
            {
                rect.localRotation = Quaternion.identity;
            }

            // 统一尺寸：所有图放大后都是这个大小，和它原本的 scale 无关。
            // 需要收进面板时留 48px 边，避免贴死边线。
            Vector2 target = zoomTargetSize;

            if (zoomClampToPanel && panelRoot != null)
            {
                Vector2 limit = panelRoot.rect.size - new Vector2(48f, 48f);
                target = Vector2.Min(target, limit);
            }

            rect.sizeDelta = target;

            view.color = Color.white;
            zoomedIndex = index;

            return true;
        }

        /// <summary>复原到放大前的布局。</summary>
        public void Unzoom()
        {
            if (!IsZoomed)
            {
                return;
            }

            Image view = imageViews[zoomedIndex];
            zoomedIndex = -1;

            if (view == null)
            {
                return;
            }

            RectTransform rect = view.rectTransform;
            rect.anchorMin = zoomSavedAnchorMin;
            rect.anchorMax = zoomSavedAnchorMax;
            rect.pivot = zoomSavedPivot;
            rect.anchoredPosition = zoomSavedAnchoredPosition;
            rect.sizeDelta = zoomSavedSize;
            rect.localRotation = zoomSavedRotation;
            rect.SetSiblingIndex(zoomSavedSiblingIndex);

            view.color = zoomSavedColor;
        }

        private static bool IsInside(RectTransform rect, Vector2 screenPosition)
        {
            return rect != null && RectTransformUtility.RectangleContainsScreenPoint(rect, screenPosition, null);
        }

        [ContextMenu("预览：放大第 1 张")]
        private void PreviewZoomFirst()
        {
            PreviewZoom(0);
        }

        [ContextMenu("预览：放大第 2 张")]
        private void PreviewZoomSecond()
        {
            PreviewZoom(1);
        }

        [ContextMenu("预览：复原")]
        private void PreviewUnzoom()
        {
            Unzoom();
        }

        /// <summary>
        /// 编辑期预览用：Update 在编辑模式不跑，所以没法点图；
        /// 这里直接调放大，方便边改 Zoom Scale 边看大小。
        /// </summary>
        private void PreviewZoom(int index)
        {
            EnsureBuilt();

            if (panelRoot != null)
            {
                Canvas parentCanvas = panelRoot.GetComponentInParent<Canvas>(true);

                if (parentCanvas != null)
                {
                    parentCanvas.gameObject.SetActive(true);
                }
                else
                {
                    panelRoot.gameObject.SetActive(true);
                }
            }

            if (!ZoomImage(index))
            {
                Debug.LogWarning($"[BottleIntro] 第 {index + 1} 张图没有内容，无法预览放大。" +
                                 "先跑一次菜单「⑫ 预览 11+22 双图」把图填上。", this);
            }
        }

        /// <summary>按内容里的图片数量铺排 0~3 张图，返回实际显示张数。</summary>
        private int ApplyImages(BottleContentData content)
        {
            int count = content != null ? Mathf.Clamp(content.ImageCount, 0, imageViews.Length) : 0;

            if (count > 0)
            {
                count = Mathf.Min(count, 3);
            }

            float[] widths = { 320f, 240f, 172f };
            float[] heights = { 180f, 135f, 97f };
            float[] offsets = { 0f, 0f, 0f };

            if (count == 2)
            {
                offsets[0] = -124f;
                offsets[1] = 124f;
            }
            else if (count == 3)
            {
                offsets[0] = -176f;
                offsets[1] = 0f;
                offsets[2] = 176f;
            }

            int visibleCount = 0;

            for (int i = 0; i < imageViews.Length && i < 3; i++)
            {
                Image view = imageViews[i];

                if (view == null)
                {
                    continue;
                }

                bool used = i < count;
                Sprite sprite = used ? content.GetImage(i) : null;

                view.enabled = sprite != null;

                if (!used || sprite == null)
                {
                    continue;
                }

                // 模板里图槽是带色占位框（红/橙/黄），贴真图时必须把颜色洗回白色，
                // 否则图片会被那层颜色染掉
                view.sprite = sprite;
                view.color = Color.white;
                visibleCount++;

                // 模板模式不碰布局，位置由场景里的模板决定
                if (!UsesTemplate)
                {
                    view.rectTransform.sizeDelta = new Vector2(widths[count - 1], heights[count - 1]);
                    view.rectTransform.anchoredPosition = new Vector2(offsets[i], -Layout.imageTop);
                }
            }

            VisibleImageCount = visibleCount;
            return visibleCount;
        }

        private void Update()
        {
            if (!visible)
            {
                return;
            }

            Keyboard keyboard = Keyboard.current;

            if (keyboard != null
                && (keyboard.enterKey.wasPressedThisFrame
                    || keyboard.spaceKey.wasPressedThisFrame
                    || keyboard.escapeKey.wasPressedThisFrame))
            {
                Confirm();
                return;
            }

            if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame)
            {
                return;
            }

            Vector2 position = Mouse.current.position.ReadValue();

            // 放大状态：点图外复原，点图内不动（这一下不能顺手把整个弹窗关掉）
            if (IsZoomed)
            {
                if (!IsInside(imageViews[zoomedIndex].rectTransform, position))
                {
                    Unzoom();
                }

                return;
            }

            // 点某张图 → 放大
            for (int i = 0; i < imageViews.Length; i++)
            {
                Image view = imageViews[i];

                if (view == null || !view.enabled || view.sprite == null)
                {
                    continue;
                }

                if (IsInside(view.rectTransform, position))
                {
                    ZoomImage(i);
                    return;
                }
            }

            if (buttonRect != null
                && RectTransformUtility.RectangleContainsScreenPoint(buttonRect, position, null))
            {
                Confirm();
                return;
            }

            // 点面板空白处也算确认：玩家不会去分辨「哪里才算按钮」
            if (panelRoot != null
                && RectTransformUtility.RectangleContainsScreenPoint(panelRoot, position, null))
            {
                Confirm();
            }
        }

        private void EnsureBuilt()
        {
            if (built)
            {
                return;
            }

            built = true;

            if (panelRoot != null)
            {
                BindExistingTemplate();
                return;
            }

            BuildRuntime();
        }

        /// <summary>模板模式：补齐引用，只在缺的时候按名字找。</summary>
        private void BindExistingTemplate()
        {
            Canvas parentCanvas = panelRoot.GetComponentInParent<Canvas>(true);

            canvasRoot = parentCanvas != null ? parentCanvas.gameObject : panelRoot.gameObject;

            if (titleText == null)
            {
                titleText = FindText("Title");
            }

            if (bodyText == null)
            {
                bodyText = FindText("Body");
            }

            if (buttonRect == null)
            {
                Transform button = panelRoot.Find("ConfirmButton");
                buttonRect = button as RectTransform;
            }

            if (imageViews == null || imageViews.Length == 0)
            {
                imageViews = new Image[3];
                imageViews[0] = FindImage("Image1");
                imageViews[1] = FindImage("Image2");
                imageViews[2] = FindImage("Image3");
            }

            // 这里**不要**隐藏自己：隐藏由运行时（BottleSystem.Awake 调 HideImmediate）负责，
            // 编辑期如果在这里关掉，右键菜单预览放大时会「看起来什么都没发生」。
        }

        private Text FindText(string childName)
        {
            Transform child = panelRoot.Find(childName);
            return child != null ? child.GetComponent<Text>() : null;
        }

        private Image FindImage(string childName)
        {
            Transform child = panelRoot.Find(childName);
            return child != null ? child.GetComponent<Image>() : null;
        }

        private void BuildRuntime()
        {
            canvasRoot = new GameObject("BottleIntroCanvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

            canvasRoot.transform.SetParent(transform, false);

            Canvas canvas = canvasRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 420;

            CanvasScaler scaler = canvasRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            GameObject panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(canvasRoot.transform, false);

            panelRoot = panel.GetComponent<RectTransform>();
            panelRoot.anchorMin = new Vector2(0.5f, 0.5f);
            panelRoot.anchorMax = new Vector2(0.5f, 0.5f);
            panelRoot.pivot = new Vector2(0.5f, 0.5f);
            panelRoot.sizeDelta = Layout.panelSize;

            Image panelImage = panel.GetComponent<Image>();
            panelImage.sprite = RuntimeUISprite.RoundedPanel;
            panelImage.type = Image.Type.Sliced;
            panelImage.color = Layout.panelColor;
            panelImage.raycastTarget = false;

            titleText = CreateText(panel.transform, "Title",
                new Vector2(Layout.padding, -(Layout.titleTop + Layout.titleHeight)),
                new Vector2(-Layout.padding, -Layout.titleTop),
                Layout.titleFontSize, TextAnchor.MiddleLeft);
            titleText.color = Layout.accentColor;

            imageViews = new Image[3];

            for (int i = 0; i < imageViews.Length; i++)
            {
                GameObject imageObject = new GameObject($"Image{i + 1}", typeof(RectTransform), typeof(Image));
                imageObject.transform.SetParent(panel.transform, false);

                RectTransform imageRect = imageObject.GetComponent<RectTransform>();
                imageRect.anchorMin = new Vector2(0.5f, 1f);
                imageRect.anchorMax = new Vector2(0.5f, 1f);
                imageRect.pivot = new Vector2(0.5f, 1f);
                imageRect.sizeDelta = Layout.imageSize;

                imageViews[i] = imageObject.GetComponent<Image>();
                imageViews[i].preserveAspect = true;
                imageViews[i].raycastTarget = false;
                imageViews[i].enabled = false;
            }

            bodyText = CreateText(panel.transform, "Body",
                new Vector2(Layout.padding, -Layout.bodyBottom),
                new Vector2(-Layout.padding, -Layout.bodyTopWithImage),
                Layout.bodyFontSize, TextAnchor.UpperLeft);
            bodyText.color = Layout.bodyColor;

            GameObject button = new GameObject("ConfirmButton", typeof(RectTransform), typeof(Image));
            button.transform.SetParent(panel.transform, false);

            buttonRect = button.GetComponent<RectTransform>();
            buttonRect.anchorMin = new Vector2(0.5f, 0f);
            buttonRect.anchorMax = new Vector2(0.5f, 0f);
            buttonRect.pivot = new Vector2(0.5f, 0f);
            buttonRect.anchoredPosition = new Vector2(0f, Layout.buttonBottom);
            buttonRect.sizeDelta = Layout.buttonSize;

            Image buttonBackground = button.GetComponent<Image>();
            buttonBackground.sprite = RuntimeUISprite.RoundedPanel;
            buttonBackground.type = Image.Type.Sliced;
            buttonBackground.color = new Color(Layout.accentColor.r, Layout.accentColor.g, Layout.accentColor.b, 0.22f);
            buttonBackground.raycastTarget = false;

            Text label = CreateText(button.transform, "Label", Vector2.zero, Vector2.zero,
                Layout.buttonFontSize, TextAnchor.MiddleCenter);
            label.text = "确认";
            label.color = Layout.accentColor;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = Vector2.zero;
            label.rectTransform.offsetMax = Vector2.zero;

            canvasRoot.SetActive(false);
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

            if (rect.rect.width < 0f || rect.rect.height < 0f)
            {
                Debug.LogError($"[BottleIntro] 文本「{name}」的矩形是 {rect.rect.size}，不会显示。" +
                               "检查 offsetMin / offsetMax 的 Y 是否写反。", textObject);
            }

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

        private void OnDestroy()
        {
            // 模板模式下的对象是场景资产，不能跟着组件一起销毁
            if (canvasRoot != null && !UsesTemplate)
            {
                Destroy(canvasRoot);
            }
        }
    }
}
