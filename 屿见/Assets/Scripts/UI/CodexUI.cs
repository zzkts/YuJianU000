using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Yujian.Codex;

namespace Yujian.UI
{
    /// <summary>
    /// 图鉴界面（策划案 2026-12-13）。
    ///
    /// 职责：
    ///   1. 半透明黑底整屏盖住游戏画面，点右上角「关闭」或再点一次「图鉴」收起来；
    ///   2. 顶部按类型切页签（全部 / 配方 / 蓝图 / 文物），下方网格显示物品；
    ///   3. 已解锁显示彩色 icon + 描述，未解锁显示黑色剪影 + 「未解锁」；
    ///   4. 鼠标滚轮上下浏览。
    ///
    /// 为什么界面是运行时用代码搭的：和建筑栏同一套做法——场景里只挂一个组件，
    /// 布局全部由字段控制，不用手拖几十个 UI 物体，也不会因为场景丢引用而白屏。
    /// 以后想改成场景里手摆，把本组件放到场景里、删掉自动创建即可（Bootstrap 会跳过已有实例）。
    ///
    /// 判定与数据全部来自 <see cref="CodexCollection"/> 与 <see cref="CodexCatalog"/>，
    /// 本类只负责画出来。
    /// </summary>
    [DisallowMultipleComponent]
    public class CodexUI : MonoBehaviour
    {
        private static readonly Color DimColor = new Color(0f, 0f, 0f, 0.50f);
        private static readonly Color PanelColor = new Color(0.06f, 0.075f, 0.10f, 0.98f);
        private static readonly Color CardUnlockedColor = new Color(0.14f, 0.16f, 0.21f, 0.98f);
        private static readonly Color CardLockedColor = new Color(0.10f, 0.10f, 0.12f, 0.98f);
        private static readonly Color SilhouetteColor = new Color(0.03f, 0.03f, 0.04f, 1f);
        private static readonly Color NameUnlockedColor = new Color(0.95f, 0.95f, 0.96f, 1f);
        private static readonly Color NameLockedColor = new Color(0.50f, 0.50f, 0.53f, 1f);
        private static readonly Color DescriptionUnlockedColor = new Color(0.78f, 0.81f, 0.86f, 1f);
        private static readonly Color DescriptionLockedColor = new Color(0.44f, 0.44f, 0.47f, 1f);
        private static readonly Color TabNormalColor = new Color(0.13f, 0.15f, 0.19f, 1f);
        private static readonly Color TabActiveColor = new Color(0.26f, 0.31f, 0.39f, 1f);
        private static readonly Color TabNormalTextColor = new Color(0.72f, 0.74f, 0.78f, 1f);
        private static readonly Color CloseButtonColor = new Color(0.32f, 0.19f, 0.19f, 1f);

        // 页签顺序与 tabValues 一一对应
        private static readonly string[] TabLabels = { "全部", "配方", "蓝图", "文物" };

        private readonly CodexCategory?[] tabValues =
        {
            null,
            CodexCategory.Recipe,
            CodexCategory.Blueprint,
            CodexCategory.Relic,
        };

        private static CodexUI instance;

        private CodexCollection collection;
        private RectTransform root;
        private RectTransform content;
        private ScrollRect scroll;
        private Text countLabel;
        private Text emptyHint;

        private readonly List<Button> tabButtons = new List<Button>();
        private readonly List<Image> tabBackgrounds = new List<Image>();
        private readonly List<Text> tabLabels = new List<Text>();

        private CodexCategory? selectedCategory;
        private bool built;

        /// <summary>全局唯一实例。没有时在 Play Mode 自动补一个。</summary>
        public static CodexUI Instance => EnsureInstance();

        /// <summary>图鉴是否正开着。</summary>
        public static bool IsOpen =>
            instance != null && instance.root != null && instance.root.gameObject.activeSelf;

        /// <summary>开关图鉴。底部导航的「图鉴」按钮接的就是它。</summary>
        public static void Toggle()
        {
            CodexUI ui = EnsureInstance();

            if (ui == null)
            {
                return;
            }

            if (IsOpen)
            {
                ui.Hide();
            }
            else
            {
                ui.Show();
            }
        }

        /// <summary>打开图鉴。</summary>
        public void Show()
        {
            // 关闭「场景重载」的 Play Mode 设置下，上一局建出来的 root 可能已经随场景销毁，
            // 这时虽然 built 还是 true，也必须重建，否则点了图鉴什么都不出现
            if (!built || root == null)
            {
                Build();
            }

            if (root == null)
            {
                return;
            }

            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            RefreshTabs();
            RebuildEntries();
        }

        /// <summary>关闭图鉴（只关 UI，不切区域）。</summary>
        public void Hide()
        {
            if (root != null)
            {
                root.gameObject.SetActive(false);
            }
        }

        /// <summary>场景里没有就补一个图鉴界面宿主。</summary>
        public static CodexUI EnsureInstance()
        {
            if (instance != null)
            {
                return instance;
            }

            instance = FindFirstObjectByType<CodexUI>(FindObjectsInactive.Include);

            if (instance == null && Application.isPlaying)
            {
                GameObject host = new GameObject("[CodexUI]");
                instance = host.AddComponent<CodexUI>();
            }

            return instance;
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Debug.LogWarning("[CodexUI] 场景中存在多个图鉴界面，已保留最先初始化的那个。", this);
                Destroy(this);
                return;
            }

            instance = this;
            collection = CodexCollection.EnsureInstance();
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        private void OnEnable()
        {
            if (collection != null)
            {
                collection.OnEntryUnlocked += HandleEntryUnlocked;
            }
        }

        private void OnDisable()
        {
            if (collection != null)
            {
                collection.OnEntryUnlocked -= HandleEntryUnlocked;
            }
        }

        /// <summary>开着图鉴时正好解锁了一件，立刻重画，不用关掉再开。</summary>
        private void HandleEntryUnlocked(CodexEntry entry)
        {
            if (IsOpen)
            {
                RebuildEntries();
            }
        }

        // ---------------- 搭界面 ----------------

        private void Build()
        {
            if (built && root != null)
            {
                return;
            }

            Canvas canvas = FindMainCanvas();

            if (canvas == null)
            {
                Debug.LogError("[CodexUI] 场景里找不到 Canvas，图鉴界面无法创建。", this);
                return;
            }

            GameObject rootObject = new GameObject("图鉴界面", typeof(RectTransform), typeof(Image));
            rootObject.layer = 5;
            rootObject.transform.SetParent(canvas.transform, false);

            root = (RectTransform)rootObject.transform;
            Stretch(root);

            Image dim = rootObject.GetComponent<Image>();
            dim.color = DimColor;
            dim.raycastTarget = true;

            GameObject windowObject = CreateUIObject("Window", root);
            RectTransform window = (RectTransform)windowObject.transform;
            window.anchorMin = new Vector2(0.5f, 0.5f);
            window.anchorMax = new Vector2(0.5f, 0.5f);
            window.pivot = new Vector2(0.5f, 0.5f);
            window.sizeDelta = new Vector2(1500f, 800f);
            window.anchoredPosition = Vector2.zero;

            Image windowImage = windowObject.AddComponent<Image>();
            windowImage.color = PanelColor;
            windowImage.raycastTarget = true;

            Text title = CreateText(window, "Title", "图鉴", 36, Color.white, TextAnchor.MiddleLeft);
            title.fontStyle = FontStyle.Bold;
            RectTransform titleRect = (RectTransform)title.transform;
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(0f, 1f);
            titleRect.pivot = new Vector2(0f, 1f);
            titleRect.anchoredPosition = new Vector2(40f, -24f);
            titleRect.sizeDelta = new Vector2(320f, 56f);

            countLabel = CreateText(window, "Count", string.Empty, 20,
                                    new Color(0.72f, 0.75f, 0.80f, 1f), TextAnchor.MiddleRight);
            RectTransform countRect = (RectTransform)countLabel.transform;
            countRect.anchorMin = new Vector2(1f, 1f);
            countRect.anchorMax = new Vector2(1f, 1f);
            countRect.pivot = new Vector2(1f, 1f);
            countRect.anchoredPosition = new Vector2(-180f, -24f);
            countRect.sizeDelta = new Vector2(320f, 56f);

            Button closeButton = CreateButton(window, "Button_关闭", "关闭", new Vector2(120f, 52f),
                                              CloseButtonColor, Hide);
            RectTransform closeRect = (RectTransform)closeButton.transform;
            closeRect.anchorMin = new Vector2(1f, 1f);
            closeRect.anchorMax = new Vector2(1f, 1f);
            closeRect.pivot = new Vector2(1f, 1f);
            closeRect.anchoredPosition = new Vector2(-28f, -26f);

            CreateTabs(window);
            BuildScrollArea(window);

            built = true;
            rootObject.SetActive(false);
        }

        private void CreateTabs(RectTransform window)
        {
            for (int i = 0; i < TabLabels.Length; i++)
            {
                int index = i;
                Button button = CreateButton(window, $"Tab_{TabLabels[i]}", TabLabels[i],
                                             new Vector2(150f, 52f), TabNormalColor,
                                             () => SelectTab(index));

                RectTransform rect = (RectTransform)button.transform;
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0f, 1f);
                rect.anchoredPosition = new Vector2(40f + i * 166f, -96f);

                tabButtons.Add(button);
                tabBackgrounds.Add(button.GetComponent<Image>());
                tabLabels.Add(button.GetComponentInChildren<Text>(true));
            }
        }

        private void BuildScrollArea(RectTransform window)
        {
            GameObject areaObject = CreateUIObject("Scroll", window);
            RectTransform area = (RectTransform)areaObject.transform;
            area.anchorMin = new Vector2(0f, 0f);
            area.anchorMax = new Vector2(1f, 1f);
            area.pivot = new Vector2(0.5f, 0.5f);
            area.offsetMin = new Vector2(40f, 28f);
            area.offsetMax = new Vector2(-40f, -164f);

            // ScrollRect 需要一个可接收拖拽的 Graphic；这里用透明图占位
            Image areaImage = areaObject.AddComponent<Image>();
            areaImage.color = new Color(1f, 1f, 1f, 0f);
            areaImage.raycastTarget = true;

            GameObject viewportObject = CreateUIObject("Viewport", area);
            RectTransform viewport = (RectTransform)viewportObject.transform;
            Stretch(viewport);
            viewportObject.AddComponent<RectMask2D>();

            Image viewportImage = viewportObject.AddComponent<Image>();
            viewportImage.color = new Color(1f, 1f, 1f, 0f);
            viewportImage.raycastTarget = false;

            GameObject contentObject = CreateUIObject("Content", viewport);
            content = (RectTransform)contentObject.transform;
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            GridLayoutGroup grid = contentObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(260f, 280f);
            grid.spacing = new Vector2(16f, 16f);
            grid.padding = new RectOffset(4, 4, 4, 4);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 5;
            grid.childAlignment = TextAnchor.UpperCenter;

            ContentSizeFitter fitter = contentObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll = areaObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = true;
            scroll.decelerationRate = 0.1f;
            scroll.scrollSensitivity = 0f;

            // 面板空白处也能滚轮滚动（不依赖指针是否落在某张图上）
            ScrollWheelRelay relay = areaObject.AddComponent<ScrollWheelRelay>();
            relay.Configure(scroll, 0.12f);

            emptyHint = CreateText(viewport, "EmptyHint", "这一类还没有配置物品", 24,
                                   new Color(0.62f, 0.64f, 0.68f, 1f), TextAnchor.MiddleCenter);
            Stretch((RectTransform)emptyHint.transform);
            emptyHint.gameObject.SetActive(false);
        }

        // ---------------- 刷新 ----------------

        private void SelectTab(int index)
        {
            selectedCategory = tabValues[index];
            RefreshTabs();
            RebuildEntries();
        }

        private void RefreshTabs()
        {
            for (int i = 0; i < tabButtons.Count; i++)
            {
                bool active = selectedCategory == tabValues[i];

                if (tabBackgrounds[i] != null)
                {
                    tabBackgrounds[i].color = active ? TabActiveColor : TabNormalColor;
                }

                if (tabLabels[i] != null)
                {
                    tabLabels[i].color = active ? Color.white : TabNormalTextColor;
                }
            }
        }

        private void RebuildEntries()
        {
            if (content == null)
            {
                return;
            }

            for (int i = content.childCount - 1; i >= 0; i--)
            {
                Destroy(content.GetChild(i).gameObject);
            }

            CodexCatalog catalog = collection != null ? collection.Catalog : null;

            int total = 0;
            int unlocked = 0;
            int shown = 0;

            if (catalog != null)
            {
                for (int i = 0; i < catalog.Entries.Count; i++)
                {
                    CodexEntry entry = catalog.Entries[i];

                    if (entry == null || !entry.IsValid)
                    {
                        continue;
                    }

                    if (selectedCategory.HasValue && entry.category != selectedCategory.Value)
                    {
                        continue;
                    }

                    total++;

                    if (collection != null && collection.IsUnlocked(entry.id))
                    {
                        unlocked++;
                    }

                    CreateCard(entry);
                    shown++;
                }
            }

            if (countLabel != null)
            {
                countLabel.text = $"已收集 {unlocked} / {total}";
            }

            if (emptyHint != null)
            {
                emptyHint.gameObject.SetActive(shown == 0);
            }

            if (scroll != null)
            {
                Canvas.ForceUpdateCanvases();
                scroll.verticalNormalizedPosition = 1f;
            }
        }

        private void CreateCard(CodexEntry entry)
        {
            bool unlocked = collection != null && collection.IsUnlocked(entry.id);

            GameObject cardObject = CreateUIObject("条目_" + entry.id, content);
            Image card = cardObject.AddComponent<Image>();
            card.color = unlocked ? CardUnlockedColor : CardLockedColor;
            card.raycastTarget = true;

            GameObject iconObject = CreateUIObject("Icon", cardObject.transform);
            RectTransform iconRect = (RectTransform)iconObject.transform;
            iconRect.anchorMin = new Vector2(0.5f, 1f);
            iconRect.anchorMax = new Vector2(0.5f, 1f);
            iconRect.pivot = new Vector2(0.5f, 1f);
            iconRect.sizeDelta = new Vector2(124f, 124f);
            iconRect.anchoredPosition = new Vector2(0f, -24f);

            Image icon = iconObject.AddComponent<Image>();
            icon.sprite = entry.icon != null ? entry.icon : CodexIconFactory.Get(entry.category);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            icon.color = !unlocked
                ? SilhouetteColor
                : (entry.icon != null ? Color.white : entry.iconColor);

            Text name = CreateText(cardObject.transform, "Name", entry.displayName, 22,
                                   unlocked ? NameUnlockedColor : NameLockedColor,
                                   TextAnchor.MiddleCenter);
            RectTransform nameRect = (RectTransform)name.transform;
            nameRect.anchorMin = new Vector2(0f, 0f);
            nameRect.anchorMax = new Vector2(1f, 0f);
            nameRect.pivot = new Vector2(0.5f, 0f);
            nameRect.anchoredPosition = new Vector2(0f, 64f);
            nameRect.sizeDelta = new Vector2(-16f, 32f);

            string statusText = !unlocked
                ? "未解锁"
                : (string.IsNullOrEmpty(entry.effectText) ? entry.description : entry.effectText);

            Text status = CreateText(cardObject.transform, "Status", statusText, 16,
                                     unlocked ? DescriptionUnlockedColor : DescriptionLockedColor,
                                     TextAnchor.MiddleCenter);
            RectTransform statusRect = (RectTransform)status.transform;
            statusRect.anchorMin = new Vector2(0f, 0f);
            statusRect.anchorMax = new Vector2(1f, 0f);
            statusRect.pivot = new Vector2(0.5f, 0f);
            statusRect.anchoredPosition = new Vector2(0f, 14f);
            statusRect.sizeDelta = new Vector2(-20f, 44f);
        }

        // ---------------- 小工具 ----------------

        private static Canvas FindMainCanvas()
        {
            GameObject canvasObject = GameObject.Find("Canvas");

            if (canvasObject != null && canvasObject.TryGetComponent(out Canvas namedCanvas))
            {
                return namedCanvas;
            }

            Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None);

            for (int i = 0; i < canvases.Length; i++)
            {
                if (canvases[i] != null && canvases[i].isRootCanvas && canvases[i].renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    return canvases[i];
                }
            }

            return canvases.Length > 0 ? canvases[0] : null;
        }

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

        private static Text CreateText(Transform parent, string name, string content, int fontSize,
                                       Color color, TextAnchor alignment)
        {
            GameObject go = CreateUIObject(name, parent);

            Text text = go.AddComponent<Text>();
            text.font = BuiltinFont();
            text.text = content;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = false;

            return text;
        }

        private static Button CreateButton(Transform parent, string name, string label, Vector2 size,
                                           Color background, UnityAction onClick)
        {
            GameObject go = CreateUIObject(name, parent);
            RectTransform rect = (RectTransform)go.transform;
            rect.sizeDelta = size;

            Image image = go.AddComponent<Image>();
            image.color = background;

            Button button = go.AddComponent<Button>();
            button.targetGraphic = image;

            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
            colors.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            button.colors = colors;

            if (onClick != null)
            {
                button.onClick.AddListener(onClick);
            }

            Text text = CreateText(go.transform, "Text", label, 20, Color.white, TextAnchor.MiddleCenter);
            Stretch((RectTransform)text.transform);

            return button;
        }

        private static Font BuiltinFont()
        {
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
    }
}
