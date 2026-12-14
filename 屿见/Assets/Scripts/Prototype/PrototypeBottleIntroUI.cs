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
    /// <summary>放大尺寸的算法。</summary>
    public enum BottleZoomMode
    {
        /// <summary>按整块画布（屏幕）的百分比。放大后是「几乎铺满屏幕」，和面板大小无关。</summary>
        ScreenPercent = 0,

        /// <summary>按面板的百分比。</summary>
        PanelPercent = 1,

        /// <summary>写死最终像素尺寸。需要精确控制时用。</summary>
        FixedSize = 2,
    }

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
        [Tooltip("Panel Percent：按面板的百分比（推荐）；Fixed Size：写死最终像素")]
        [SerializeField] private BottleZoomMode zoomMode = BottleZoomMode.PanelPercent;

        [Tooltip("放大到整屏的百分之多少。0.8 = 屏幕的 80%")]
        [SerializeField, Range(0.3f, 1f)] private float zoomScreenPercent = 0.8f;

        [Tooltip("放大到面板的百分之多少。0.85 = 面板的 85%")]
        [SerializeField, Range(0.3f, 1f)] private float zoomPanelPercent = 0.85f;

        [Tooltip("Fixed Size 模式下放大后的统一尺寸。不管这张图原本多大，都按这个显示")]
        [SerializeField] private Vector2 zoomTargetSize = new Vector2(720f, 480f);

        [Tooltip("目标尺寸超过面板时自动收进面板内（留 48px 边）")]
        [SerializeField] private bool zoomClampToPanel = true;

        [Tooltip("放大时是否保留图片原本的旋转。默认转正，看起来更像「看大图」")]
        [SerializeField] private bool zoomKeepRotation = false;

        [Header("相框（鼓浪屿：暖沙墙面 + 海蓝细线）")]
        [Tooltip("给图片套一圈卡纸边框，像旧照片钉在墙上")]
        [SerializeField] private bool frameEnabled = true;

        [Tooltip("外框颜色。默认暖沙色，接近老别墅外墙")]
        [SerializeField] private Color frameColor = new Color(0.93f, 0.87f, 0.74f, 1f);

        [Tooltip("内细线颜色。默认海蓝，取自鼓浪屿的海")]
        [SerializeField] private Color frameAccentColor = new Color(0.20f, 0.38f, 0.45f, 1f);

        [Tooltip("外框往外扩出的宽度（像素）")]
        [SerializeField, Range(0f, 30f)] private float framePadding = 9f;

        [Tooltip("内细线相对图片边缘外扩的宽度（像素）")]
        [SerializeField, Range(0f, 10f)] private float frameAccentPadding = 2.5f;

        [Header("点击容差")]
        [Tooltip("命中区比图片实际显示区外扩多少像素。0 = 严格按图，10 = 手抖也能点中")]
        [SerializeField, Range(0f, 30f)] private float clickTolerance = 10f;

        [Header("悬停反馈")]
        [Tooltip("鼠标移到图上时轻微放大并投下阴影，提示「这里可以点」")]
        [SerializeField] private bool hoverEnabled = true;

        [Tooltip("悬停时放大到原来的多少倍")]
        [SerializeField, Range(1f, 1.2f)] private float hoverScale = 1.05f;

        [Tooltip("数值越大跟手越快")]
        [SerializeField, Min(1f)] private float hoverSmooth = 14f;

        [Tooltip("阴影相对图片的偏移。默认右下")]
        [SerializeField] private Vector2 hoverShadowOffset = new Vector2(8f, -8f);

        [Tooltip("阴影最深时的透明度")]
        [SerializeField, Range(0f, 1f)] private float hoverShadowAlpha = 0.4f;

        [Header("放大遮罩（渐变）")]
        [Tooltip("遮罩颜色。默认纯黑")]
        [SerializeField] private Color backdropColor = Color.black;

        [Tooltip("遮罩底边的透明度。1 = 完全不透明")]
        [SerializeField, Range(0f, 1f)] private float backdropBottomAlpha = 1f;

        [Tooltip("遮罩顶边的透明度。0.1 = 只剩一成黑")]
        [SerializeField, Range(0f, 1f)] private float backdropTopAlpha = 0.1f;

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
        private Canvas hostCanvas;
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
        private Vector3 zoomSavedScale;
        private int zoomSavedSiblingIndex;
        private Color zoomSavedColor;

        private Image[] shadowViews = new Image[0];
        private Image[] frameViews = new Image[0];
        private Image[] accentViews = new Image[0];
        private readonly float[] hoverAmounts = new float[3];
        private int hoveredIndex = -1;

        /// <summary>放大时盖在面板上的渐变遮罩（运行时生成，不写进场景）。</summary>
        private RectTransform backdrop;

        /// <summary>按当前两端透明度生成的渐变贴图。参数一变就重建。</summary>
        private Sprite backdropSprite;

        /// <summary>放大时用的参数快照。任一参数变了就重算。</summary>
        private Vector2 zoomAppliedSize;
        private float zoomAppliedPercent;
        private float zoomAppliedScreenPercent;
        private BottleZoomMode zoomAppliedMode;

        /// <summary>放大时用的那个图序号，值变化时用它重放。</summary>
        private int zoomAppliedIndex = -1;

        /// <summary>界面是否开着。</summary>
        public bool IsVisible => visible;

        /// <summary>最近一次显示的内容（测试用）。</summary>
        public BottleContentData Current { get; private set; }

        /// <summary>当前实际显示了几张图（测试用）。</summary>
        public int VisibleImageCount { get; private set; }

        /// <summary>放大算法：按面板百分比 / 写死像素。</summary>
        public BottleZoomMode ZoomMode
        {
            get => zoomMode;
            set => zoomMode = value;
        }

        /// <summary>遮罩底边透明度（0~1）。</summary>
        public float BackdropBottomAlpha
        {
            get => backdropBottomAlpha;
            set
            {
                backdropBottomAlpha = Mathf.Clamp01(value);
                RebuildBackdrop();
            }
        }

        /// <summary>遮罩顶边透明度（0~1）。</summary>
        public float BackdropTopAlpha
        {
            get => backdropTopAlpha;
            set
            {
                backdropTopAlpha = Mathf.Clamp01(value);
                RebuildBackdrop();
            }
        }

        /// <summary>按整屏百分比放大时用的比例（0.3~1）。</summary>
        public float ZoomScreenPercent
        {
            get => zoomScreenPercent;
            set => zoomScreenPercent = Mathf.Clamp(value, 0.3f, 1f);
        }

        /// <summary>按面板百分比放大时用的比例（0.3~1）。</summary>
        public float ZoomPanelPercent
        {
            get => zoomPanelPercent;
            set => zoomPanelPercent = Mathf.Clamp(value, 0.3f, 1f);
        }

        /// <summary>Fixed Size 模式下的统一尺寸。改这一个数就影响所有图片。</summary>
        public Vector2 ZoomTargetSize
        {
            get => zoomTargetSize;
            set => zoomTargetSize = new Vector2(Mathf.Max(64f, value.x), Mathf.Max(64f, value.y));
        }

        /// <summary>是否有图片处于放大状态。</summary>
        public bool IsZoomed => zoomedIndex >= 0;

        /// <summary>是否使用场景模板（而不是运行时自建）。</summary>
        public bool UsesTemplate => panelRoot != null;

        /// <summary>所属画布。悬停命中每一帧都要问 scaleFactor，缓存一次别每帧 GetComponentInParent。</summary>
        private Canvas HostCanvas
        {
            get
            {
                if (hostCanvas == null)
                {
                    hostCanvas = GetComponentInParent<Canvas>(true);

                    if (hostCanvas == null && panelRoot != null)
                    {
                        hostCanvas = panelRoot.GetComponentInParent<Canvas>(true);
                    }
                }

                return hostCanvas;
            }
        }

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

            // 先把阴影与相框建好，再排图：ApplyImages 内部会给每个槽套框，
            // 如果框还没建出来，那一步会静默什么都不做（相框永远不显示）。
            EnsureShadows();
            EnsureFrames();
            EnsureBackdrop();   // 同样预建：第一次点图时不该临时分配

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

            if (backdrop != null)
            {
                backdrop.gameObject.SetActive(false);
            }

            if (canvasRoot != null)
            {
                canvasRoot.SetActive(false);
                return;
            }

            if (panelRoot != null)
            {
                Canvas parentCanvas = HostCanvas;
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

            if (backdrop != null)
            {
                backdrop.gameObject.SetActive(false);
            }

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
            zoomSavedScale = rect.localScale;
            zoomSavedSiblingIndex = rect.GetSiblingIndex();
            zoomSavedColor = view.color;

            EnsureBackdrop();

            if (backdrop != null)
            {
                // 跟着画布尺寸走：换分辨率、换参考分辨率都不会露出边
                RectTransform canvasRect = HostCanvas != null ? HostCanvas.GetComponent<RectTransform>() : null;

                backdrop.sizeDelta = canvasRect != null && canvasRect.rect.size.x > 1f
                    ? canvasRect.rect.size + new Vector2(200f, 200f)
                    : new Vector2(Screen.width + 200f, Screen.height + 200f);

                backdrop.SetAsLastSibling();
                backdrop.gameObject.SetActive(true);
            }

            rect.SetAsLastSibling();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;

            if (!zoomKeepRotation)
            {
                rect.localRotation = Quaternion.identity;
            }

            rect.localScale = Vector3.one;

            Vector2 target = ComputeZoomSize(out Vector2 sourceSize, out RectTransform bounds);
            rect.sizeDelta = target;

            string mode = zoomMode switch
            {
                BottleZoomMode.ScreenPercent => $"整屏 {zoomScreenPercent:P0}",
                BottleZoomMode.PanelPercent => $"面板 {zoomPanelPercent:P0}",
                _ => "固定像素",
            };

            Debug.Log($"[BottleIntro] 放大第 {index + 1} 张：{mode} → 实际 {target.x:0}×{target.y:0}" +
                      $"（基准 {sourceSize.x:0}×{sourceSize.y:0}，夹取 {zoomClampToPanel}）", this);

            view.color = Color.white;
            zoomedIndex = index;
            ApplyFrame(index);
            zoomAppliedSize = zoomTargetSize;
            zoomAppliedPercent = zoomPanelPercent;
            zoomAppliedScreenPercent = zoomScreenPercent;
            zoomAppliedMode = zoomMode;
            zoomAppliedIndex = index;

            return true;
        }

        /// <summary>底部不透明、顶部 10% 的黑色渐变，盖住面板内容但让图片压在它上面。</summary>
        private void EnsureBackdrop()
        {
            if (backdrop != null || panelRoot == null)
            {
                return;
            }

            GameObject backdropObject = new GameObject("ZoomBackdrop", typeof(RectTransform), typeof(Image));
            backdropObject.transform.SetParent(panelRoot, false);

            backdrop = backdropObject.GetComponent<RectTransform>();

            // 居中铺满整块画布：不是铺满面板，否则面板外面那块不会变暗
            backdrop.anchorMin = new Vector2(0.5f, 0.5f);
            backdrop.anchorMax = new Vector2(0.5f, 0.5f);
            backdrop.pivot = new Vector2(0.5f, 0.5f);
            backdrop.anchoredPosition = Vector2.zero;
            backdrop.sizeDelta = new Vector2(4096f, 4096f);

            Image image = backdropObject.GetComponent<Image>();
            image.sprite = GetBackdropSprite();
            image.type = Image.Type.Simple;
            image.color = backdropColor;
            image.raycastTarget = false;

            backdropObject.SetActive(false);
        }

        /// <summary>
        /// 1×128 的渐变：底边 alpha = Backdrop Bottom Alpha，顶边 = Backdrop Top Alpha。
        /// 贴图本身是白色（只带 alpha），颜色由 Image.color 上色，所以改色不用重建贴图。
        /// </summary>
        private Sprite GetBackdropSprite()
        {
            if (backdropSprite != null)
            {
                return backdropSprite;
            }

            const int height = 128;
            Texture2D texture = new Texture2D(1, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };

            // Unity 贴图 y=0 在底部
            for (int y = 0; y < height; y++)
            {
                float t = y / (height - 1f);
                float alpha = Mathf.Lerp(backdropBottomAlpha, backdropTopAlpha, t);
                texture.SetPixel(0, y, new Color(1f, 1f, 1f, alpha));
            }

            texture.Apply();

            backdropSprite = Sprite.Create(texture, new Rect(0f, 0f, 1f, height),
                new Vector2(0.5f, 0.5f), 100f);
            backdropSprite.hideFlags = HideFlags.DontSave;

            return backdropSprite;
        }

        /// <summary>两端透明度改了之后重建贴图，并把新图挂回遮罩。</summary>
        private void RebuildBackdrop()
        {
            if (backdropSprite != null)
            {
                // 编辑期用 DestroyImmediate 才能立刻换图；运行期必须走 Destroy，否则会报「不要在播放中销毁」
                if (Application.isPlaying)
                {
                    Destroy(backdropSprite.texture);
                    Destroy(backdropSprite);
                }
                else
                {
                    DestroyImmediate(backdropSprite.texture);
                    DestroyImmediate(backdropSprite);
                }

                backdropSprite = null;
            }

            if (backdrop == null)
            {
                return;
            }

            Image image = backdrop.GetComponent<Image>();

            if (image != null)
            {
                image.sprite = GetBackdropSprite();
                image.color = backdropColor;
            }
        }

        /// <summary>
        /// 算出放大后的尺寸。放大与 Gizmo 预览共用这一份，保证「框看到的」和「真放大后的」一致。
        /// </summary>
        private Vector2 ComputeZoomSize(out Vector2 sourceSize, out RectTransform bounds)
        {
            bounds = panelRoot != null ? panelRoot : transform as RectTransform;

            Vector2 panelSize = bounds != null ? bounds.rect.size : new Vector2(640f, 480f);
            RectTransform canvasRect = HostCanvas != null ? HostCanvas.GetComponent<RectTransform>() : null;
            Vector2 screenSize = canvasRect != null && canvasRect.rect.size.x > 1f
                ? canvasRect.rect.size
                : new Vector2(Screen.width, Screen.height);

            Vector2 size;
            sourceSize = panelSize;

            switch (zoomMode)
            {
                case BottleZoomMode.ScreenPercent:
                    sourceSize = screenSize;
                    size = screenSize * zoomScreenPercent;
                    break;

                case BottleZoomMode.PanelPercent:
                    size = panelSize * zoomPanelPercent;
                    break;

                default:
                    size = zoomTargetSize;
                    break;
            }

            if (zoomClampToPanel)
            {
                // 按屏幕放大时**故意**允许超出面板（那就是「看大图」的意思），
                // 只把它压进屏幕；按面板/固定像素时才压进面板。
                RectTransform limitRect = zoomMode == BottleZoomMode.ScreenPercent ? canvasRect : bounds;

                if (limitRect != null)
                {
                    Vector2 limit = zoomMode == BottleZoomMode.ScreenPercent
                        ? new Vector2(screenSize.x - 40f, screenSize.y - 40f)
                        : panelSize - new Vector2(48f, 48f);

                    size = Vector2.Min(size, limit);
                }
            }

            return size;
        }

        /// <summary>
        /// Scene 视图里画一个橙色线框，标出「点击放大后」图片会占多大。
        /// 改 Zoom 参数时框会跟着变，不用真点开也知道大小。
        /// </summary>
        private void OnDrawGizmosSelected()
        {
            if (panelRoot == null || !isActiveAndEnabled)
            {
                return;
            }

            Vector2 size = ComputeZoomSize(out _, out RectTransform bounds);

            if (bounds == null)
            {
                return;
            }

            Gizmos.matrix = bounds.localToWorldMatrix;
            Gizmos.color = new Color(1f, 0.62f, 0.25f, 0.9f);

            Vector2 center = bounds.rect.center;
            Gizmos.DrawWireCube(new Vector3(center.x, center.y, 0f), new Vector3(size.x, size.y, 1f));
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
            rect.localScale = zoomSavedScale;
            rect.SetSiblingIndex(zoomSavedSiblingIndex);

            view.color = zoomSavedColor;

            if (backdrop != null)
            {
                backdrop.gameObject.SetActive(false);
            }

            for (int i = 0; i < 3; i++)
            {
                ApplyFrame(i);
            }
        }

        /// <summary>
        /// 悬停反馈：鼠标移到图上轻微放大 + 右下角投影，提示「这里可以点」。
        /// 只在没放大的时候做；放大状态下让位给「看大图」。
        /// </summary>
        private void UpdateHover(float deltaTime)
        {
            if (!hoverEnabled)
            {
                return;
            }

            EnsureShadows();

            int target = -1;

            if (!IsZoomed && Mouse.current != null)
            {
                Vector2 position = Mouse.current.position.ReadValue();

                for (int i = 0; i < imageViews.Length && i < 3; i++)
                {
                    if (IsInsideDisplayedImage(imageViews[i], position))
                    {
                        target = i;
                        break;
                    }
                }
            }

            hoveredIndex = target;

            // 指数逼近，帧率无关；hoverSmooth 越大跟手越快
            float t = 1f - Mathf.Exp(-hoverSmooth * deltaTime);

            for (int i = 0; i < 3; i++)
            {
                float goal = i == target ? 1f : 0f;
                hoverAmounts[i] = Mathf.Lerp(hoverAmounts[i], goal, t);
                ApplyHover(i);
            }
        }

        private void ApplyHover(int index)
        {
            if (index >= imageViews.Length || imageViews[index] == null)
            {
                return;
            }

            Image view = imageViews[index];
            float amount = hoverAmounts[index];

            // 放大中的那张图不参与悬停缩放，否则会和放大尺寸打架
            if (!(IsZoomed && zoomedIndex == index))
            {
                float scale = 1f + (hoverScale - 1f) * amount;
                view.rectTransform.localScale = new Vector3(scale, scale, 1f);
            }

            if (shadowViews.Length <= index || shadowViews[index] == null)
            {
                return;
            }

            Image shadow = shadowViews[index];
            float alpha = amount * hoverShadowAlpha;

            shadow.enabled = alpha > 0.002f;

            if (!shadow.enabled)
            {
                return;
            }

            RectTransform source = view.rectTransform;
            RectTransform target = shadow.rectTransform;

            target.anchorMin = source.anchorMin;
            target.anchorMax = source.anchorMax;
            target.pivot = source.pivot;
            target.localRotation = source.localRotation;
            target.localScale = source.localScale;

            // 阴影跟「图片实际画出来的那块」走，不是整块框：
            // preserveAspect 留白时，框比图大一圈，照抄框会显得阴影飘在外面。
            Vector2 oldSize = source.rect.size;
            Vector2 fitted = view.preserveAspect && view.sprite != null
                ? ComputeFittedSize(oldSize, view.sprite.rect.size, true)
                : oldSize;

            // 锚点被拉伸时 sizeDelta 不是「绝对尺寸」，这种情况退回整块框
            bool stretched = !Mathf.Approximately(source.anchorMin.x, source.anchorMax.x)
                             || !Mathf.Approximately(source.anchorMin.y, source.anchorMax.y);

            if (stretched)
            {
                fitted = oldSize;
            }

            target.sizeDelta = fitted;

            // 绕同一个轴心缩小后，中心会偏移；补回来，保证阴影仍居中于图片
            Vector2 pivotShift = (new Vector2(0.5f, 0.5f) - source.pivot) * (oldSize - fitted);

            target.anchoredPosition = source.anchoredPosition + pivotShift + hoverShadowOffset;

            shadow.color = new Color(0f, 0f, 0f, alpha);
        }

        /// <summary>
        /// 每个图槽一套「卡纸边」：外层暖沙、内层海蓝细线，都排在图片之前（渲染在下方）。
        /// 全部运行时生成——你的场景不会多出任何对象。
        /// </summary>
        private void EnsureFrames()
        {
            if (!frameEnabled || panelRoot == null)
            {
                return;
            }

            if (frameViews.Length == 3 && frameViews[0] != null)
            {
                return;
            }

            frameViews = new Image[3];
            accentViews = new Image[3];

            for (int i = 0; i < 3; i++)
            {
                if (i >= imageViews.Length || imageViews[i] == null)
                {
                    continue;
                }

                int imageIndex = imageViews[i].transform.GetSiblingIndex();

                frameViews[i] = CreateFramePiece($"Frame{i + 1}", frameColor, imageIndex);
                accentViews[i] = CreateFramePiece($"FrameAccent{i + 1}", frameAccentColor, imageIndex + 1);
            }
        }

        private Image CreateFramePiece(string name, Color color, int siblingIndex)
        {
            GameObject piece = new GameObject(name, typeof(RectTransform), typeof(Image));
            piece.transform.SetParent(panelRoot, false);

            Image image = piece.GetComponent<Image>();
            image.sprite = RuntimeUISprite.RoundedPanel;
            image.type = Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = false;
            image.enabled = false;

            piece.transform.SetSiblingIndex(Mathf.Clamp(siblingIndex, 0, panelRoot.childCount - 1));

            return image;
        }

        /// <summary>
        /// 把相框贴到第 index 张图上。尺寸用**实际显示区**（等比缩放后的），不是整块框。
        /// 悬停放大时框不动、图往外顶——像把照片从卡纸里轻轻抽出来。
        /// </summary>
        private void ApplyFrame(int index)
        {
            if (!frameEnabled || frameViews.Length <= index || frameViews[index] == null)
            {
                return;
            }

            if (index >= imageViews.Length || imageViews[index] == null || imageViews[index].sprite == null)
            {
                frameViews[index].enabled = false;

                if (accentViews[index] != null)
                {
                    accentViews[index].enabled = false;
                }

                return;
            }

            Image view = imageViews[index];
            RectTransform source = view.rectTransform;

            bool stretched = !Mathf.Approximately(source.anchorMin.x, source.anchorMax.x)
                             || !Mathf.Approximately(source.anchorMin.y, source.anchorMax.y);

            Vector2 baseSize = source.rect.size;
            Vector2 fitted = stretched || !view.preserveAspect
                ? baseSize
                : ComputeFittedSize(baseSize, view.sprite.rect.size, true);

            // 放大中的那张不套框：整个屏幕都给它了，加框反而碍事
            bool hidden = IsZoomed && zoomedIndex == index;

            frameViews[index].enabled = !hidden;
            accentViews[index].enabled = !hidden && accentViews[index] != null;

            if (hidden)
            {
                return;
            }

            ApplyPiece(frameViews[index], source, fitted + Vector2.one * (framePadding * 2f));
            ApplyPiece(accentViews[index], source, fitted + Vector2.one * (frameAccentPadding * 2f));
        }

        private static void ApplyPiece(Image piece, RectTransform source, Vector2 size)
        {
            if (piece == null)
            {
                return;
            }

            RectTransform target = piece.rectTransform;
            target.anchorMin = source.anchorMin;
            target.anchorMax = source.anchorMax;
            target.pivot = source.pivot;
            target.sizeDelta = size;
            target.localRotation = source.localRotation;

            Vector2 pivotShift = (new Vector2(0.5f, 0.5f) - source.pivot) * (source.rect.size - size);
            target.anchoredPosition = source.anchoredPosition + pivotShift;
        }

        /// <summary>每个图槽配一块阴影，排在对应图片之前（渲染在它下面）。</summary>
        private void EnsureShadows()
        {
            if (shadowViews.Length == 3 && shadowViews[0] != null && shadowViews[1] != null
                && shadowViews[2] != null)
            {
                return;
            }

            if (panelRoot == null)
            {
                return;
            }

            shadowViews = new Image[3];

            for (int i = 0; i < 3; i++)
            {
                GameObject shadowObject = new GameObject($"Shadow{i + 1}", typeof(RectTransform), typeof(Image));
                shadowObject.transform.SetParent(panelRoot, false);

                shadowViews[i] = shadowObject.GetComponent<Image>();
                shadowViews[i].sprite = RuntimeUISprite.RoundedPanel;
                shadowViews[i].type = Image.Type.Sliced;
                shadowViews[i].raycastTarget = false;
                shadowViews[i].color = new Color(0f, 0f, 0f, 0f);
                shadowViews[i].enabled = false;

                if (i < imageViews.Length && imageViews[i] != null)
                {
                    shadowObject.transform.SetSiblingIndex(imageViews[i].transform.GetSiblingIndex());
                }
            }
        }

        /// <summary>
        /// 点是否落在**图片实际画出来的那部分**上。
        ///
        /// Image 开了 preserveAspect 时，图会在框内等比缩放、两侧或上下留白；
        /// 如果按 RectTransform 判定，点留白也算命中，玩家会觉得「没点到图却放大了」。
        /// 这里把框和精灵的比例算一遍，只认图真正占的那块。
        ///
        /// 顺带好处：判定在局部坐标里做，图片被旋转过也照样准。
        /// </summary>
        private bool IsInsideDisplayedImage(Image view, Vector2 screenPosition)
        {
            if (view == null || !view.enabled || view.sprite == null)
            {
                return false;
            }

            RectTransform rect = view.rectTransform;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screenPosition, null,
                    out Vector2 local))
            {
                return false;
            }

            Vector2 fitted = ComputeFittedSize(rect.rect.size, view.sprite.rect.size, view.preserveAspect);
            Vector2 delta = local - rect.rect.center;

            // 容差按屏幕像素给，先换算成局部单位（CanvasScaler 缩放后两者不等）
            Canvas cachedCanvas = HostCanvas;
            float scale = cachedCanvas != null ? Mathf.Max(0.01f, cachedCanvas.scaleFactor) : 1f;
            float tolerance = clickTolerance / scale;

            return Mathf.Abs(delta.x) <= fitted.x * 0.5f + tolerance
                   && Mathf.Abs(delta.y) <= fitted.y * 0.5f + tolerance;
        }

        /// <summary>
        /// 精灵放在框里等比缩放后的实际尺寸。
        /// preserveAspect 关掉时就是整块框（拉伸显示）。
        /// </summary>
        public static Vector2 ComputeFittedSize(Vector2 rectSize, Vector2 spriteSize, bool preserveAspect)
        {
            if (!preserveAspect || spriteSize.x <= 0f || spriteSize.y <= 0f)
            {
                return rectSize;
            }

            float spriteAspect = spriteSize.x / spriteSize.y;
            float width = rectSize.x;
            float height = width / spriteAspect;

            if (height > rectSize.y)
            {
                height = rectSize.y;
                width = height * spriteAspect;
            }

            return new Vector2(width, height);
        }

        private static bool IsInside(RectTransform rect, Vector2 screenPosition)
        {
            return rect != null && RectTransformUtility.RectangleContainsScreenPoint(rect, screenPosition, null);
        }

        private void OnValidate()
        {
            // Inspector 改值后，如果当前正处于放大态，立刻按新值重放一遍。
            // 没有这一步，用户在右边改完只会看到「没反应」。
            if (!Application.isPlaying && IsZoomed && imageViews != null)
            {
                int index = zoomedIndex;
                Unzoom();
                ZoomImage(index);
            }

            zoomTargetSize = new Vector2(Mathf.Max(64f, zoomTargetSize.x), Mathf.Max(64f, zoomTargetSize.y));

            // 两端透明度 / 颜色改了 → 立刻重建遮罩贴图，Inspector 里能当场看到
            if (backdrop != null)
            {
                RebuildBackdrop();
            }
        }

        [ContextMenu("诊断：打印当前配置")]
        private void PrintConfig()
        {
            int withSprite = 0;

            for (int i = 0; i < imageViews.Length; i++)
            {
                if (imageViews[i] != null && imageViews[i].sprite != null)
                {
                    withSprite++;
                }
            }

            Debug.Log($"[BottleIntro] 实例：{name}（哈希 {GetInstanceID()}）\n" +
                      $"· 模板模式：{UsesTemplate}（Panel Root = {(panelRoot != null ? panelRoot.name : "null")}）\n" +
                      $"· 放大目标：{zoomTargetSize.x:0}×{zoomTargetSize.y:0}，收进面板：{zoomClampToPanel}，保留旋转：{zoomKeepRotation}\n" +
                      $"· 图槽：{imageViews.Length} 个，其中 {withSprite} 个已贴图\n" +
                      $"· 当前界面：{(visible ? "打开" : "关闭")}，放大中：{IsZoomed}", this);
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
                Canvas parentCanvas = HostCanvas;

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

            // 图槽按 3:2 设：现在这批素材是 340×220 左右，16:9 的槽会上下留边
            float[] widths = { 360f, 260f, 172f };
            float[] heights = { 240f, 173f, 115f };
            float[] offsets = { 0f, 0f, 0f };

            if (count == 2)
            {
                offsets[0] = -134f;
                offsets[1] = 134f;
            }
            else if (count == 3)
            {
                offsets[0] = -180f;
                offsets[1] = 0f;
                offsets[2] = 180f;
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

            for (int i = 0; i < 3; i++)
            {
                ApplyFrame(i);
            }

            return visibleCount;
        }

        private void Update()
        {
            // 放大中改了目标尺寸 → 立刻按新值重放，不用退出再点一次
            if (IsZoomed && zoomAppliedIndex == zoomedIndex
                && (zoomAppliedSize != zoomTargetSize
                    || !Mathf.Approximately(zoomAppliedPercent, zoomPanelPercent)
                    || !Mathf.Approximately(zoomAppliedScreenPercent, zoomScreenPercent)
                    || zoomAppliedMode != zoomMode))
            {
                Unzoom();
                ZoomImage(zoomedIndex);
            }

            if (!visible)
            {
                return;
            }

            UpdateHover(Time.deltaTime);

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
                if (!IsInsideDisplayedImage(imageViews[zoomedIndex], position))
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

                if (IsInsideDisplayedImage(view, position))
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
            Canvas parentCanvas = HostCanvas;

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
            hostCanvas = canvas;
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

            // offsetMin.y 是相对**顶部锚点**的：底边 = -(面板高 - 底部内边距)。
            // 之前直接写 -bodyBottom（90），得到的是「距顶 90」，和顶边 -300 算出来的高度是负的。
            bodyText = CreateText(panel.transform, "Body",
                new Vector2(Layout.padding, -(Layout.panelSize.y - Layout.bodyBottom)),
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
