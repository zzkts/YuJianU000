using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Yujian.Codex;
using Yujian.Prototype;

namespace Yujian.UI
{
    /// <summary>
    /// 出海战斗右侧「本趟拾取图鉴物品」图标栏（2026-12-26）。
    ///
    /// 需求：
    ///   · 只在出海战斗期间显示（回岛/退出战斗隐藏）；
    ///   · 只显示「本次出海拾取到的」图鉴物品（数据来自 <see cref="CodexRunPickups"/>，每趟清零）；
    ///   · 靠屏幕右侧一列排物品图标，一列放不下（超过 <see cref="iconsPerColumn"/> 个）就向左叠第二列、再叠第三列；
    ///   · 点击图标弹出该物品详情（名称 / 类型 / 描述 / 效果），再点同一个或点别的图标切换。
    ///
    /// 为什么独立 Canvas + 运行时自动生成（与 CodexUI / CodexBootstrap 同一套做法）：
    ///   · 不依赖往场景里手摆一堆 UI 对象，也不会因为场景丢引用白屏；
    ///   · 排序 490 低于战斗 HUD（500），伤害飘字 / 警告仍盖在它上面；
    ///   · 不改战斗主类、钩爪等其它系统的代码，只读 <see cref="PrototypeBoatCombat.IsBattleActive"/>。
    ///
    /// 注意：出海战斗中鼠标默认锁定（转视角用）；要点图标详情先按 Esc 解锁鼠标（与点工作间同一操作）。
    /// </summary>
    [DisallowMultipleComponent]
    public class CodexBattleRailUI : MonoBehaviour
    {
        // ---------------- 配色（与 CodexUI 同一套） ----------------
        private static readonly Color IconBackColor = new Color(0.14f, 0.16f, 0.21f, 0.92f);
        private static readonly Color IconSelectedColor = new Color(0.28f, 0.34f, 0.44f, 0.98f);
        private static readonly Color PanelColor = new Color(0.06f, 0.075f, 0.10f, 0.96f);
        private static readonly Color TitleColor = new Color(0.96f, 0.96f, 0.98f, 1f);
        private static readonly Color MetaColor = new Color(0.62f, 0.72f, 0.86f, 1f);
        private static readonly Color DescriptionColor = new Color(0.80f, 0.83f, 0.88f, 1f);
        private static readonly Color EffectColor = new Color(1f, 0.86f, 0.42f, 1f);
        private static readonly Color CloseColor = new Color(0.32f, 0.19f, 0.19f, 0.96f);

        [Header("布局")]
        [Tooltip("每列最多放几个图标；超过就向左叠下一列（默认 6）")]
        [SerializeField, Min(1)] private int iconsPerColumn = 6;

        [Tooltip("图标边长（Canvas 参考单位，参考分辨率 1080×1920）")]
        [SerializeField, Min(16f)] private float iconSize = 76f;

        [Tooltip("同列上下 / 跨列左右的间距")]
        [SerializeField, Min(0f)] private float iconSpacing = 12f;

        [Tooltip("第一列相对屏幕右上角的偏移（HUD 右上两行文字在 y≈-106 之上，默认从 -128 开始让开）")]
        [SerializeField] private Vector2 topRightOffset = new Vector2(-32f, -128f);

        [Header("详情面板")]
        [SerializeField, Min(160f)] private float detailWidth = 400f;

        [Tooltip("详情面板与图标栏之间的水平间距")]
        [SerializeField, Min(0f)] private float detailGap = 16f;

        private static CodexBattleRailUI instance;

        private RectTransform canvasRect;
        private RectTransform railRoot;
        private RectTransform detailRoot;
        private Text detailTitle;
        private Text detailMeta;
        private Text detailDescription;
        private Text detailEffect;

        private readonly List<GameObject> iconObjects = new List<GameObject>();
        private readonly List<Image> iconBackgrounds = new List<Image>();
        private readonly List<string> iconIds = new List<string>();

        private string selectedId;
        private bool lastBattleActive;
        private bool built;

        /// <summary>全局唯一实例。没有时自动创建。</summary>
        public static CodexBattleRailUI Instance => EnsureInstance();

        /// <summary>是否正显示（出海战斗且本趟有拾取）。</summary>
        public static bool IsVisible =>
            instance != null && instance.railRoot != null && instance.railRoot.gameObject.activeSelf;

        // 切场景兜底：场景单回调只在启动时跑一次，场景重载后要重新建
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterSceneHook()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (Application.isPlaying)
            {
                EnsureInstance();
            }
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (Application.isPlaying)
            {
                EnsureInstance();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic()
        {
            instance = null;
        }

        /// <summary>场景里没有就补一个宿主（挂在独立物体上，自带 Overlay Canvas）。</summary>
        public static CodexBattleRailUI EnsureInstance()
        {
            if (instance != null)
            {
                return instance;
            }

            instance = FindFirstObjectByType<CodexBattleRailUI>(FindObjectsInactive.Include);

            if (instance == null && Application.isPlaying)
            {
                GameObject host = new GameObject("[CodexBattleRailUI]");
                instance = host.AddComponent<CodexBattleRailUI>();
            }

            return instance;
        }

        /// <summary>第 index 个图标排在第几列、第几行（0 起；第 0 列是最靠右那列）。</summary>
        public static void GetSlot(int index, int perColumn, out int column, out int row)
        {
            int per = Mathf.Max(1, perColumn);
            int safe = Mathf.Max(0, index);
            column = safe / per;
            row = safe % per;
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Debug.LogWarning("[CodexBattleRailUI] 场景中存在多个右侧图鉴栏，已保留最先初始化的那个。", this);
                Destroy(this);
                return;
            }

            instance = this;
            Build();
        }

        private void OnEnable()
        {
            CodexRunPickups.Changed += HandleRunPickupsChanged;
        }

        private void OnDisable()
        {
            CodexRunPickups.Changed -= HandleRunPickupsChanged;
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        // ---------------- 搭界面 ----------------

        private void Build()
        {
            if (built)
            {
                return;
            }

            GameObject canvasObject = new GameObject("CodexBattleRailCanvas", typeof(RectTransform));
            canvasObject.layer = 5;
            canvasObject.transform.SetParent(transform, false);

            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 490;   // 低于战斗 HUD（500），别盖住伤害飘字/警告

            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasObject.AddComponent<GraphicRaycaster>();
            canvasRect = (RectTransform)canvasObject.transform;

            GameObject railObject = CreateUIObject("Rail", canvasRect);
            railRoot = (RectTransform)railObject.transform;
            railRoot.anchorMin = new Vector2(1f, 1f);
            railRoot.anchorMax = new Vector2(1f, 1f);
            railRoot.pivot = new Vector2(1f, 1f);
            railRoot.anchoredPosition = topRightOffset;
            railRoot.sizeDelta = Vector2.zero;
            railObject.SetActive(false);

            BuildDetail(canvasRect);

            built = true;
        }

        private void BuildDetail(RectTransform parent)
        {
            GameObject detailObject = CreateUIObject("Detail", parent);
            detailRoot = (RectTransform)detailObject.transform;
            detailRoot.anchorMin = new Vector2(1f, 1f);
            detailRoot.anchorMax = new Vector2(1f, 1f);
            detailRoot.pivot = new Vector2(1f, 1f);
            detailRoot.anchoredPosition = topRightOffset;
            detailRoot.sizeDelta = new Vector2(detailWidth, 0f);

            Image background = detailObject.AddComponent<Image>();
            background.color = PanelColor;
            background.raycastTarget = true;

            VerticalLayoutGroup layout = detailObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 20, 22);
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            ContentSizeFitter fitter = detailObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            detailTitle = CreateText(detailRoot, "Title", 28, TitleColor, TextAnchor.UpperLeft, true);
            detailMeta = CreateText(detailRoot, "Meta", 18, MetaColor, TextAnchor.UpperLeft);
            detailDescription = CreateText(detailRoot, "Description", 20, DescriptionColor, TextAnchor.UpperLeft);
            detailEffect = CreateText(detailRoot, "Effect", 18, EffectColor, TextAnchor.UpperLeft);

            // 关闭按钮：不参与 VerticalLayout（否则会占一行）
            GameObject closeObject = CreateUIObject("Button_关闭", detailRoot);
            RectTransform closeRect = (RectTransform)closeObject.transform;
            closeRect.anchorMin = new Vector2(1f, 1f);
            closeRect.anchorMax = new Vector2(1f, 1f);
            closeRect.pivot = new Vector2(1f, 1f);
            closeRect.anchoredPosition = new Vector2(-8f, -8f);
            closeRect.sizeDelta = new Vector2(32f, 32f);

            LayoutElement ignore = closeObject.AddComponent<LayoutElement>();
            ignore.ignoreLayout = true;

            Image closeImage = closeObject.AddComponent<Image>();
            closeImage.color = CloseColor;

            Button closeButton = closeObject.AddComponent<Button>();
            closeButton.targetGraphic = closeImage;
            closeButton.onClick.AddListener(CloseDetail);

            Text closeLabel = CreateText(closeObject.transform, "Text", 20, Color.white, TextAnchor.MiddleCenter, true);
            closeLabel.text = "×";
            Stretch((RectTransform)closeLabel.transform);

            detailObject.SetActive(false);
        }

        // ---------------- 每帧：跟随战斗开关 ----------------

        private void Update()
        {
            if (!built)
            {
                return;
            }

            PrototypeBoatCombat combat = PrototypeBoatCombat.Instance;
            bool active = combat != null && combat.IsBattleActive;

            if (active == lastBattleActive)
            {
                return;
            }

            lastBattleActive = active;

            if (!active)
            {
                // 回岛 / 战斗结束：清掉选中与面板（数据本身由下一趟 EnterBattle 清零）
                selectedId = null;
            }

            RebuildIcons();
        }

        private void HandleRunPickupsChanged()
        {
            if (built && lastBattleActive)
            {
                RebuildIcons();
            }
        }

        // ---------------- 重画图标 ----------------

        private void RebuildIcons()
        {
            for (int i = 0; i < iconObjects.Count; i++)
            {
                if (iconObjects[i] != null)
                {
                    // 先隐藏再 Destroy：Destroy 到帧末才生效，不隐藏会和新建的重叠一帧
                    iconObjects[i].SetActive(false);
                    Destroy(iconObjects[i]);
                }
            }

            iconObjects.Clear();
            iconBackgrounds.Clear();
            iconIds.Clear();

            CodexCatalog catalog = null;
            CodexCollection collection = CodexCollection.Instance;

            if (collection != null)
            {
                catalog = collection.Catalog;
            }

            bool active = built && lastBattleActive;
            int shown = 0;

            if (active && catalog != null)
            {
                IReadOnlyList<string> ids = CodexRunPickups.Ids;
                float step = iconSize + iconSpacing;

                for (int i = 0; i < ids.Count; i++)
                {
                    CodexEntry entry = catalog.Find(ids[i]);

                    if (entry == null || !entry.IsValid)
                    {
                        continue;   // 配置表里没有的 id 不显示，也不占格
                    }

                    GetSlot(shown, iconsPerColumn, out int column, out int row);
                    CreateIcon(entry, new Vector2(-column * step, -row * step));
                    shown++;
                }
            }

            if (selectedId != null && !iconIds.Contains(selectedId))
            {
                selectedId = null;
            }

            bool hasIcons = shown > 0;

            if (railRoot != null && railRoot.gameObject.activeSelf != hasIcons)
            {
                railRoot.gameObject.SetActive(hasIcons);
            }

            RefreshSelectionVisuals();
            RefreshDetail(catalog, shown);
        }

        private void CreateIcon(CodexEntry entry, Vector2 anchoredPosition)
        {
            GameObject iconObject = CreateUIObject("Item_" + entry.id, railRoot);
            RectTransform rect = (RectTransform)iconObject.transform;
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.sizeDelta = new Vector2(iconSize, iconSize);
            rect.anchoredPosition = anchoredPosition;

            Image background = iconObject.AddComponent<Image>();
            background.color = IconBackColor;
            background.raycastTarget = true;

            Button button = iconObject.AddComponent<Button>();
            button.targetGraphic = background;

            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
            colors.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            button.colors = colors;

            string capturedId = entry.id;
            button.onClick.AddListener(() => OnIconClicked(capturedId));

            GameObject spriteObject = CreateUIObject("Icon", iconObject.transform);
            RectTransform spriteRect = (RectTransform)spriteObject.transform;
            Stretch(spriteRect);
            float inset = Mathf.Max(6f, iconSize * 0.12f);
            spriteRect.offsetMin = new Vector2(inset, inset);
            spriteRect.offsetMax = new Vector2(-inset, -inset);

            Image icon = spriteObject.AddComponent<Image>();
            icon.sprite = entry.icon != null ? entry.icon : CodexIconFactory.Get(entry.category);
            icon.color = entry.icon != null ? Color.white : entry.iconColor;
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            iconObjects.Add(iconObject);
            iconBackgrounds.Add(background);
            iconIds.Add(entry.id);
        }

        private void OnIconClicked(string id)
        {
            selectedId = selectedId == id ? null : id;
            RefreshSelectionVisuals();

            CodexCatalog catalog = null;
            CodexCollection collection = CodexCollection.Instance;

            if (collection != null)
            {
                catalog = collection.Catalog;
            }

            RefreshDetail(catalog, iconIds.Count);
        }

        private void CloseDetail()
        {
            selectedId = null;
            RefreshSelectionVisuals();
            RefreshDetail(null, iconIds.Count);
        }

        private void RefreshSelectionVisuals()
        {
            for (int i = 0; i < iconBackgrounds.Count; i++)
            {
                if (iconBackgrounds[i] == null)
                {
                    continue;
                }

                bool selected = i < iconIds.Count && iconIds[i] == selectedId;
                iconBackgrounds[i].color = selected ? IconSelectedColor : IconBackColor;
            }
        }

        private void RefreshDetail(CodexCatalog catalog, int shownCount)
        {
            if (detailRoot == null)
            {
                return;
            }

            CodexEntry entry = null;

            if (!string.IsNullOrEmpty(selectedId) && catalog != null)
            {
                entry = catalog.Find(selectedId);
            }

            if (entry == null || !entry.IsValid)
            {
                if (detailRoot.gameObject.activeSelf)
                {
                    detailRoot.gameObject.SetActive(false);
                }

                return;
            }

            // 面板摆到「最左一列图标」的左侧 16px，顶端和图标栏对齐
            int columns = Mathf.Max(1, Mathf.CeilToInt(shownCount / (float)Mathf.Max(1, iconsPerColumn)));
            float railWidth = columns * iconSize + Mathf.Max(0, columns - 1) * iconSpacing;
            detailRoot.anchoredPosition = new Vector2(
                topRightOffset.x - railWidth - detailGap, topRightOffset.y);

            if (detailTitle != null)
            {
                detailTitle.text = entry.displayName;
            }

            if (detailMeta != null)
            {
                string categoryName = entry.category.ToChineseName();
                detailMeta.text = $"图鉴 · {categoryName}";
            }

            if (detailDescription != null)
            {
                detailDescription.text = entry.description;
            }

            bool hasEffect = !string.IsNullOrEmpty(entry.effectText);

            if (detailEffect != null)
            {
                detailEffect.text = hasEffect ? entry.effectText : string.Empty;
                detailEffect.gameObject.SetActive(hasEffect);
            }

            if (!detailRoot.gameObject.activeSelf)
            {
                detailRoot.gameObject.SetActive(true);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(detailRoot);
        }

        // ---------------- 小工具 ----------------

        private static GameObject CreateUIObject(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static Text CreateText(Transform parent, string name, int fontSize, Color color,
                                       TextAnchor alignment, bool bold = false)
        {
            GameObject go = CreateUIObject(name, parent);
            Text text = go.AddComponent<Text>();
            text.font = BuiltinFont();
            text.fontSize = fontSize;
            text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = false;
            return text;
        }

        private static Font BuiltinFont()
        {
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
    }
}
