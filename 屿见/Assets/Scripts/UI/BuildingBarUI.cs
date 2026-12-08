using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Yujian.Building;
using Yujian.Core;
using Yujian.Player;
using Yujian.Shop;

namespace Yujian.UI
{
    /// <summary>
    /// 建筑栏位（策划案 3.7）。
    ///
    /// 玩家进入建筑区后，屏幕底部（底部导航上方）出现一条横向建筑栏：
    ///   · 建筑按钮横向排列，超出部分被裁剪；
    ///   · 鼠标滚轮横向滚动、按住空白处拖动、拖下方滑块跳转；
    ///   · 每个按钮按 BuildingUI.Evaluate 的结论显示 可建 / 选中 / 未选中 / 灰掉+原因；
    ///   · 原料刚好够时按钮边框微光；
    ///   · 普通 / 特殊 两组之间有一条竖分隔。
    ///
    /// 为什么整个界面是运行时用代码搭的：
    /// 这一条要改的结构太多（Viewport / Content / Scrollbar / 模板 / 分组），
    /// 手拖到场景里既容易漏接线，也没法在代码里一眼看出层级。
    /// 运行时搭出来，场景里只需要挂这一个组件。
    ///
    /// 本类不判定能不能建：判定只在 BuildingUI，它只负责把结论画出来。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public class BuildingBarUI : MonoBehaviour
    {
        [Header("依赖（留空会在运行时自动从场景里找）")]
        [Tooltip("建筑入口。提供建筑清单与可建判定")]
        [SerializeField] private BuildingUI buildingUI;

        [Tooltip("建筑管理器。读取「当前选中哪座」与已建数量")]
        [SerializeField] private BuildingManager buildingManager;

        [Tooltip("原料库存。库存变化时刷新按钮状态")]
        [SerializeField] private MaterialInventory inventory;

        [Tooltip("玩家等级。等级变化时刷新按钮状态")]
        [SerializeField] private PlayerLevel playerLevel;

        [Tooltip("玩家金币。金币到账 / 花费时刷新按钮状态。" +
                 "回收站持续产金币时，按钮就是从「金币不足」变回可点的")]
        [SerializeField] private PlayerCurrency currency;

        [Tooltip("里程碑进度。用来把主要建筑归入「特殊」分组")]
        [SerializeField] private MilestoneProgress milestones;

        [Tooltip("区域状态。只在建筑区显示栏位")]
        [SerializeField] private GameAreaController areas;

        [Header("栏位尺寸（Canvas 像素，参考分辨率 1920×1080）")]
        [Tooltip("栏位整体宽高")]
        [SerializeField] private Vector2 barSize = new Vector2(1100f, 186f);

        [Tooltip("距屏幕底部的距离。底部导航高 130，默认再让出 16")]
        [SerializeField] private float bottomOffset = 146f;

        [Tooltip("单个建筑按钮的宽高")]
        [SerializeField] private Vector2 itemSize = new Vector2(168f, 132f);

        [Tooltip("按钮之间的间距")]
        [SerializeField] private float itemSpacing = 12f;

        [Tooltip("栏位四周的内边距")]
        [SerializeField] private float innerPadding = 14f;

        [Tooltip("横向滑块的高度")]
        [SerializeField] private float scrollbarHeight = 12f;

        [Header("文字")]
        [SerializeField] private int nameFontSize = 22;
        [SerializeField] private int statusFontSize = 15;
        [SerializeField] private int groupFontSize = 16;
        [SerializeField] private int emptyFontSize = 20;

        [Header("建筑描述提示（跟随光标）")]
        [Tooltip("提示框宽度")]
        [SerializeField] private float tooltipWidth = 380f;

        [Tooltip("提示框底边相对光标向上抬多少像素")]
        [SerializeField] private float tooltipOffsetY = 22f;

        [Tooltip("提示框底色")]
        [SerializeField] private Color tooltipColor = new Color(0.05f, 0.06f, 0.08f, 0.94f);

        [Header("配色")]
        [SerializeField] private Color panelColor = new Color(0f, 0f, 0f, 0.72f);
        [SerializeField] private Color scrollbarTrackColor = new Color(1f, 1f, 1f, 0.12f);
        [SerializeField] private Color scrollbarHandleColor = new Color(1f, 1f, 1f, 0.45f);
        [SerializeField] private Color dividerColor = new Color(1f, 1f, 1f, 0.22f);
        [SerializeField] private Color mutedTextColor = new Color(0.62f, 0.62f, 0.62f, 1f);

        [Header("调试")]
        [Tooltip("是否在 Console 打印栏位初始化日志")]
        [SerializeField] private bool logFlow = true;

        private RectTransform visual;
        private RectTransform viewport;
        private RectTransform content;
        private ScrollRect scroll;
        private Scrollbar horizontalScrollbar;
        private RectTransform scrollbarRect;
        private Text emptyHint;

        private RectTransform tooltipRoot;
        private Text tooltipTitle;
        private Text tooltipBody;
        private Text tooltipStatus;

        private readonly List<BuildingBarEntry> entries = new List<BuildingBarEntry>();
        private readonly List<int> entryIndexes = new List<int>();
        private readonly List<BuildingData> entryBuildings = new List<BuildingData>();

        private bool built;
        private bool dirty = true;

        /// <summary>
        /// 上一次建列表时「哪些建筑可见」的指纹。解锁状态一变指纹就变，需要重建条目。
        /// int.MinValue 保证 Start 后第一次一定重建。
        /// </summary>
        private int visibleSignature = int.MinValue;
        private BuildingData lastSelected;
        private bool lastPlacing;
        private bool lastFilling;

        private void Awake()
        {
            if (!(transform is RectTransform))
            {
                Debug.LogError("[BuildingBarUI] 本组件必须挂在带 RectTransform 的 UI 物体上。" +
                               "请用菜单「屿见/建筑/配置建筑栏位（3.7）」创建。", this);
                enabled = false;
                return;
            }

            ResolveDependencies();
            BuildHierarchy();
            ApplyLayout();
            BuildTooltip();
        }

        private void OnEnable()
        {
            Subscribe();
            SyncVisibility();
        }

        private void OnDisable()
        {
            Unsubscribe();
            HideTooltip();
        }

        private void Start()
        {
            BuildEntries();
            MarkDirty();
        }

        private void Update()
        {
            // 解锁状态一变，可见条目数量就变——必须重建列表，光刷新状态会出现「解锁了但按钮还是不出现」。
            // 用一个指纹判定，避免每帧重建（重建会销毁并新建所有 UI 物体）。
            int signature = ComputeVisibleSignature();

            if (signature != visibleSignature)
            {
                visibleSignature = signature;
                BuildEntries();
                dirty = true;
            }

            bool placing = buildingManager != null && buildingManager.IsPlacing;
            bool filling = buildingManager != null && buildingManager.IsFilling;
            BuildingData selected = buildingManager != null ? buildingManager.SelectedBuilding : null;

            if (filling != lastFilling)
            {
                lastFilling = filling;
                SyncVisibility();

                if (filling)
                {
                    HideTooltip();
                }
            }

            if (selected != lastSelected || placing != lastPlacing)
            {
                lastSelected = selected;
                lastPlacing = placing;
                dirty = true;
            }

            if (!dirty)
            {
                return;
            }

            dirty = false;
            Refresh();
        }

        // ---------------- 依赖与订阅 ----------------

        private void ResolveDependencies()
        {
            if (buildingUI == null)
            {
                buildingUI = Object.FindFirstObjectByType<BuildingUI>();
            }

            if (buildingManager == null)
            {
                buildingManager = Object.FindFirstObjectByType<BuildingManager>();
            }

            // 原料被剔除时不要去找库存：找到就会被接进 BuildingUI，
            // 建筑栏随即按「原料不足」置灰，玩家没买料就再也点不动任何建筑。
            if (GameFeatureFlags.MaterialsEnabled && inventory == null)
            {
                inventory = Object.FindFirstObjectByType<MaterialInventory>();
            }

            if (playerLevel == null)
            {
                playerLevel = Object.FindFirstObjectByType<PlayerLevel>();
            }

            // 金币余额变了要刷新按钮：回收站持续产金币时，建筑栏不能一直停在「金币不足」。
            // 和 HUD / 建筑判定读的是同一个 PlayerCurrency 组件。
            if (currency == null)
            {
                currency = Object.FindFirstObjectByType<PlayerCurrency>();
            }

            if (milestones == null)
            {
                milestones = Object.FindFirstObjectByType<MilestoneProgress>();
            }

            if (areas == null)
            {
                areas = Object.FindFirstObjectByType<GameAreaController>();
            }

            if (buildingUI != null)
            {
                buildingUI.EnsureAvailabilitySources(
                    GameFeatureFlags.MaterialsEnabled ? inventory : null, playerLevel);
            }

            if (buildingUI == null)
            {
                Debug.LogError("[BuildingBarUI] 场景里找不到 BuildingUI，栏位里不会有任何建筑。", this);
            }

            if (logFlow)
            {
                string costSource = GameFeatureFlags.MaterialsEnabled
                    ? $"库存 {(inventory != null ? "有" : "缺")}"
                    : "金币建造（原料已剔除）";

                Debug.Log($"[BuildingBarUI] 已接线：建筑清单 {(buildingUI != null ? buildingUI.AvailableBuildingCount : 0)} 项，" +
                          $"{costSource}，等级 {(playerLevel != null ? "有" : "缺")}。", this);
            }
        }

        private void Subscribe()
        {
            if (inventory != null)
            {
                inventory.OnInventoryChanged += MarkDirty;
            }

            if (playerLevel != null)
            {
                playerLevel.OnLevelChanged += HandleLevelChanged;
            }

            if (currency != null)
            {
                currency.OnMoneyChanged += HandleMoneyChanged;
            }

            if (buildingManager != null)
            {
                buildingManager.OnBlueprintClosed += HandleBlueprintClosed;
                buildingManager.OnBuildingRemoved += HandleBuildingRemoved;
            }

            if (milestones != null)
            {
                milestones.OnProgressChanged += MarkDirty;
            }

            if (areas != null)
            {
                areas.OnAreaChanged += HandleAreaChanged;
            }
        }

        private void Unsubscribe()
        {
            if (inventory != null)
            {
                inventory.OnInventoryChanged -= MarkDirty;
            }

            if (playerLevel != null)
            {
                playerLevel.OnLevelChanged -= HandleLevelChanged;
            }

            if (currency != null)
            {
                currency.OnMoneyChanged -= HandleMoneyChanged;
            }

            if (buildingManager != null)
            {
                buildingManager.OnBlueprintClosed -= HandleBlueprintClosed;
                buildingManager.OnBuildingRemoved -= HandleBuildingRemoved;
            }

            if (milestones != null)
            {
                milestones.OnProgressChanged -= MarkDirty;
            }

            if (areas != null)
            {
                areas.OnAreaChanged -= HandleAreaChanged;
            }
        }

        private void HandleLevelChanged(int level)
        {
            MarkDirty();
        }

        /// <summary>金币到账 / 花费：下一帧重算每个按钮的价格与可点状态。</summary>
        private void HandleMoneyChanged(int money)
        {
            MarkDirty();
        }

        private void HandleBlueprintClosed(bool builtSuccessfully)
        {
            MarkDirty();
        }

        private void HandleBuildingRemoved(GameObject instance)
        {
            MarkDirty();
        }

        private void HandleAreaChanged(GameArea area)
        {
            SyncVisibility();

            if (area == GameArea.Building)
            {
                MarkDirty();
            }
        }

        /// <summary>
        /// 请求下一帧重新评估所有按钮。
        /// 2026-12-01 从 private 改为 public：解锁状态这类「没有对应玩法事件」的变更需要外部喊一声，
        /// 不新开一套订阅是因为本类已经在 Update 里读 dirty。
        /// </summary>
        public void MarkDirty()
        {
            dirty = true;
        }

        /// <summary>只在建筑区、且没有在填料时显示；没有配置区域系统时按区域视为一直在。</summary>
        private void SyncVisibility()
        {
            bool inBuildingArea = areas == null || areas.CurrentArea == GameArea.Building;

            // 蓝图已落位、材料面板滑出来的时候把栏位收起来：
            // 材料面板是底部居中的 380×560，和栏位（1100×186）在屏幕底部正中间完全重叠。
            // 这时候玩家在往蓝图里填料，本来也不需要再选建筑。
            bool filling = buildingManager != null && buildingManager.IsFilling;
            bool visible = inBuildingArea && !filling;

            if (visual != null && visual.gameObject.activeSelf != visible)
            {
                visual.gameObject.SetActive(visible);

                if (visible)
                {
                    MarkDirty();
                }
                else
                {
                    HideTooltip();
                }
            }
        }

        // ---------------- 搭界面 ----------------

        private void BuildHierarchy()
        {
            if (built)
            {
                return;
            }

            RectTransform root = (RectTransform)transform;

            visual = CreateUIObject("BarVisual", root).GetComponent<RectTransform>();
            Stretch(visual);

            Image background = visual.gameObject.AddComponent<Image>();
            background.sprite = UISprite();
            background.type = Image.Type.Sliced;
            background.color = panelColor;
            background.raycastTarget = true;

            scroll = visual.gameObject.AddComponent<ScrollRect>();

            viewport = CreateUIObject("Viewport", visual).GetComponent<RectTransform>();

            RectMask2D mask = viewport.gameObject.AddComponent<RectMask2D>();
            mask.padding = Vector4.zero;

            content = CreateUIObject("Content", viewport).GetComponent<RectTransform>();
            content.anchorMin = new Vector2(0f, 0f);
            content.anchorMax = new Vector2(0f, 1f);
            content.pivot = new Vector2(0f, 0.5f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            HorizontalLayoutGroup layout = content.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = itemSpacing;
            layout.padding = new RectOffset(4, 4, 0, 0);
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            ContentSizeFitter fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            BuildScrollbar();

            emptyHint = CreateText(visual, "EmptyHint", "暂无可用建筑", emptyFontSize,
                                   mutedTextColor, TextAnchor.MiddleCenter);
            Stretch((RectTransform)emptyHint.transform);
            emptyHint.raycastTarget = false;
            emptyHint.gameObject.SetActive(false);

            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = true;
            scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.elasticity = 0.1f;
            scroll.inertia = true;
            scroll.decelerationRate = 0.135f;
            scroll.scrollSensitivity = 40f;
            scroll.horizontalScrollbar = horizontalScrollbar;
            scroll.horizontalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            scroll.horizontalScrollbarSpacing = 0f;
            scroll.onValueChanged.AddListener(HandleScrollValueChanged);

            built = true;
        }

        private void BuildScrollbar()
        {
            scrollbarRect = CreateUIObject("Scrollbar", visual).GetComponent<RectTransform>();

            Image track = scrollbarRect.gameObject.AddComponent<Image>();
            track.color = scrollbarTrackColor;
            track.raycastTarget = true;

            RectTransform slidingArea = CreateUIObject("Sliding Area", scrollbarRect).GetComponent<RectTransform>();
            Stretch(slidingArea);

            RectTransform handle = CreateUIObject("Handle", slidingArea).GetComponent<RectTransform>();
            Stretch(handle);

            Image handleImage = handle.gameObject.AddComponent<Image>();
            handleImage.color = scrollbarHandleColor;
            handleImage.raycastTarget = true;

            horizontalScrollbar = scrollbarRect.gameObject.AddComponent<Scrollbar>();
            horizontalScrollbar.handleRect = handle;
            horizontalScrollbar.targetGraphic = handleImage;
            horizontalScrollbar.direction = Scrollbar.Direction.LeftToRight;
            horizontalScrollbar.size = 1f;
            horizontalScrollbar.transition = Selectable.Transition.ColorTint;

            ColorBlock colors = horizontalScrollbar.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 1f, 1f, 1f);
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            horizontalScrollbar.colors = colors;
        }

        private void ApplyLayout()
        {
            RectTransform root = (RectTransform)transform;
            root.anchorMin = new Vector2(0.5f, 0f);
            root.anchorMax = new Vector2(0.5f, 0f);
            root.pivot = new Vector2(0.5f, 0f);
            root.anchoredPosition = new Vector2(0f, bottomOffset);
            root.sizeDelta = new Vector2(Mathf.Max(200f, barSize.x), Mathf.Max(80f, barSize.y));

            if (visual != null)
            {
                Stretch(visual);
            }

            if (viewport != null)
            {
                viewport.anchorMin = Vector2.zero;
                viewport.anchorMax = Vector2.one;
                viewport.pivot = new Vector2(0.5f, 0.5f);
                viewport.offsetMin = new Vector2(innerPadding, innerPadding + scrollbarHeight + 6f);
                viewport.offsetMax = new Vector2(-innerPadding, -innerPadding);
            }

            if (scrollbarRect != null)
            {
                scrollbarRect.anchorMin = new Vector2(0f, 0f);
                scrollbarRect.anchorMax = new Vector2(1f, 0f);
                scrollbarRect.pivot = new Vector2(0.5f, 0f);
                scrollbarRect.anchoredPosition = new Vector2(0f, innerPadding * 0.5f);
                scrollbarRect.sizeDelta = new Vector2(-innerPadding * 2f, scrollbarHeight);
            }
        }

        // ---------------- 条目 ----------------

        /// <summary>
        /// 当前「哪些建筑会出现在栏位里」的指纹。
        /// 只关心两件事：清单下标、以及是否被解锁闸门挡住。
        /// 用乘法滚动而不是拼接字符串，是为了每帧调用也不产生 GC。
        /// </summary>
        private int ComputeVisibleSignature()
        {
            if (buildingUI == null)
            {
                return 0;
            }

            IReadOnlyList<BuildingData> list = buildingUI.AvailableBuildings;
            int signature = 17;

            for (int i = 0; i < list.Count; i++)
            {
                BuildingData data = list[i];
                bool visible = data != null && !BuildingUnlockGate.IsLocked(data, out _);
                signature = unchecked(signature * 31 + (visible ? i + 1 : 0));
            }

            return signature;
        }

        private void BuildEntries()
        {
            if (content == null)
            {
                return;
            }

            for (int i = content.childCount - 1; i >= 0; i--)
            {
                GameObject child = content.GetChild(i).gameObject;

                // Destroy 延迟到帧末，不先关掉的话，运行时重建的那一帧会同时看到新旧两排按钮
                child.SetActive(false);
                Destroy(child);
            }

            entries.Clear();
            entryIndexes.Clear();
            entryBuildings.Clear();

            if (buildingUI == null)
            {
                return;
            }

            IReadOnlyList<BuildingData> list = buildingUI.AvailableBuildings;
            int normalCount = 0;
            int specialCount = 0;

            for (int i = 0; i < list.Count; i++)
            {
                BuildingData data = list[i];

                if (data == null)
                {
                    continue;
                }

                // 未解锁的建筑不进栏位（2026-12-01）：策划案要的是「解锁后才出现」，
                // 置灰会让玩家在开局就先看到四座建不了的房子，反而制造信息过载。
                if (BuildingUnlockGate.IsLocked(data, out _))
                {
                    continue;
                }

                if (IsSpecial(data))
                {
                    specialCount++;
                }
                else
                {
                    normalCount++;
                }
            }

            // -1 = 还没出现任何一组，0 = 普通，1 = 特殊。
            // 组别变了就插一个标题；第一组不带竖分隔线，后面的组带一条。
            int currentGroup = -1;

            for (int i = 0; i < list.Count; i++)
            {
                BuildingData data = list[i];

                if (data == null)
                {
                    Debug.LogWarning($"[BuildingBarUI] 建筑清单第 {i} 项是空的，栏位里跳过它。", this);
                    continue;
                }

                if (BuildingUnlockGate.IsLocked(data, out _))
                {
                    continue;
                }

                int group = IsSpecial(data) ? 1 : 0;

                if (group != currentGroup)
                {
                    CreateGroupHeader(group == 1 ? "特\n殊" : "普\n通", currentGroup >= 0);
                    currentGroup = group;
                }

                BuildingBarEntry entry = CreateEntry(i, data);

                if (entry != null)
                {
                    entries.Add(entry);
                    entryIndexes.Add(i);
                    entryBuildings.Add(data);
                }
            }

            if (logFlow)
            {
                Debug.Log($"[BuildingBarUI] 生成 {entries.Count} 个建筑按钮（普通 {normalCount} / 特殊 {specialCount}）。", this);
            }
        }

        private BuildingBarEntry CreateEntry(int index, BuildingData data)
        {
            GameObject go = CreateUIObject($"Item_{data.BuildingName}", content);

            Image background = go.AddComponent<Image>();
            background.sprite = UISprite();
            background.type = Image.Type.Sliced;
            background.color = Color.white;
            background.raycastTarget = true;

            Button button = go.AddComponent<Button>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.None;

            LayoutElement layoutElement = go.AddComponent<LayoutElement>();
            layoutElement.preferredWidth = itemSize.x;
            layoutElement.minWidth = itemSize.x;
            layoutElement.preferredHeight = itemSize.y;
            layoutElement.minHeight = itemSize.y;

            Outline glow = go.AddComponent<Outline>();
            glow.effectColor = Color.white;
            glow.effectDistance = new Vector2(3f, 3f);
            glow.useGraphicAlpha = true;
            glow.enabled = false;

            CanvasGroup canvasGroup = go.AddComponent<CanvasGroup>();

            Text nameText = CreateText(go.transform, "NameText", data.BuildingName,
                                       nameFontSize, Color.white, TextAnchor.MiddleCenter);
            nameText.fontStyle = FontStyle.Bold;
            RectTransform nameRect = (RectTransform)nameText.transform;
            nameRect.anchorMin = new Vector2(0f, 0.42f);
            nameRect.anchorMax = new Vector2(1f, 1f);
            nameRect.pivot = new Vector2(0.5f, 1f);
            nameRect.offsetMin = new Vector2(8f, 0f);
            nameRect.offsetMax = new Vector2(-8f, -8f);

            Text statusText = CreateText(go.transform, "StatusText", string.Empty,
                                         statusFontSize, Color.white, TextAnchor.MiddleCenter);
            RectTransform statusRect = (RectTransform)statusText.transform;
            statusRect.anchorMin = new Vector2(0f, 0.04f);
            statusRect.anchorMax = new Vector2(1f, 0.44f);
            statusRect.pivot = new Vector2(0.5f, 0.5f);
            statusRect.offsetMin = new Vector2(8f, 0f);
            statusRect.offsetMax = new Vector2(-8f, 0f);

            BuildingBarEntry entry = go.AddComponent<BuildingBarEntry>();
            entry.Bind(background, glow, canvasGroup, nameText, statusText, button);
            entry.SetIndex(index);
            entry.HoverChanged += HandleEntryHover;
            entry.HoverMoved += HandleEntryHoverMoved;

            int captured = index;
            button.onClick.AddListener(() => HandleEntryClicked(captured));

            return entry;
        }

        private void CreateGroupHeader(string label, bool withDivider)
        {
            GameObject go = CreateUIObject("GroupDivider", content);

            LayoutElement layoutElement = go.AddComponent<LayoutElement>();
            layoutElement.preferredWidth = 40f;
            layoutElement.minWidth = 40f;
            layoutElement.preferredHeight = itemSize.y;
            layoutElement.minHeight = itemSize.y;

            if (withDivider)
            {
                GameObject lineObject = CreateUIObject("Line", go.transform);
                RectTransform lineRect = (RectTransform)lineObject.transform;
                lineRect.anchorMin = new Vector2(1f, 0f);
                lineRect.anchorMax = new Vector2(1f, 1f);
                lineRect.pivot = new Vector2(1f, 0.5f);
                lineRect.anchoredPosition = new Vector2(-6f, 0f);
                lineRect.sizeDelta = new Vector2(2f, -12f);

                Image line = lineObject.AddComponent<Image>();
                line.color = dividerColor;
                line.raycastTarget = false;
            }

            Text text = CreateText(go.transform, "GroupLabel", label, groupFontSize,
                                   mutedTextColor, TextAnchor.MiddleCenter);
            Stretch((RectTransform)text.transform);
            text.raycastTarget = false;
        }

        private void HandleEntryClicked(int index)
        {
            if (buildingUI == null)
            {
                return;
            }

            HideTooltip();
            buildingUI.SelectBuilding(index);
            MarkDirty();
        }

        // ---------------- 建筑描述提示 ----------------

        /// <summary>
        /// 在 Canvas 根部搭一个跟随光标的描述框。
        /// 不挂在 visual 下面：visual 会在离开建筑区时整体隐藏，提示框也会被一起关掉。
        /// </summary>
        private void BuildTooltip()
        {
            if (tooltipRoot != null)
            {
                return;
            }

            Canvas canvas = GetComponentInParent<Canvas>();
            Transform canvasRoot = canvas != null ? canvas.rootCanvas.transform : transform;

            GameObject rootObject = CreateUIObject("BuildingTooltip", canvasRoot);
            tooltipRoot = (RectTransform)rootObject.transform;
            tooltipRoot.anchorMin = new Vector2(0.5f, 0.5f);
            tooltipRoot.anchorMax = new Vector2(0.5f, 0.5f);
            tooltipRoot.pivot = new Vector2(0.5f, 0f);
            tooltipRoot.sizeDelta = new Vector2(tooltipWidth, 0f);

            Image background = rootObject.AddComponent<Image>();
            background.sprite = UISprite();
            background.type = Image.Type.Sliced;
            background.color = tooltipColor;
            background.raycastTarget = false;

            VerticalLayoutGroup layout = rootObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(16, 16, 12, 14);
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            ContentSizeFitter fitter = rootObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            tooltipTitle = CreateText(tooltipRoot, "Title", string.Empty, 24,
                                      Color.white, TextAnchor.UpperLeft);
            tooltipTitle.fontStyle = FontStyle.Bold;

            tooltipBody = CreateText(tooltipRoot, "Body", string.Empty, 18,
                                     new Color(0.86f, 0.88f, 0.92f, 1f), TextAnchor.UpperLeft);

            tooltipStatus = CreateText(tooltipRoot, "Status", string.Empty, 18,
                                       Color.white, TextAnchor.UpperLeft);

            tooltipRoot.gameObject.SetActive(false);
        }

        /// <summary>光标进入按钮：即时取一次判定，保证文案和按钮上的状态是同一份结论。</summary>
        private void HandleEntryHover(BuildingBarEntry entry, bool entered, Vector2 screenPosition)
        {
            if (!entered)
            {
                HideTooltip();
                return;
            }

            if (tooltipRoot == null || entry == null || entry.Data == null)
            {
                return;
            }

            if (buildingManager != null && buildingManager.IsFilling)
            {
                return;
            }

            BuildingData data = entry.Data;
            BuildingAvailabilityInfo info = buildingUI != null
                ? buildingUI.Evaluate(entry.Index)
                : BuildingAvailabilityInfo.Invalid("建筑系统未就绪");

            tooltipTitle.text = data.BuildingName;

            string footprint = data.HasValidFootprint
                ? $"{data.FootprintCells.x}×{data.FootprintCells.y} 格"
                : "未配置";
            tooltipBody.text = $"建造需要：{data.GetRequirementText()}\n占地：{footprint}";

            if (info.IsAvailable)
            {
                tooltipStatus.text = info.JustEnoughMaterials ? "状态：可建造（原料刚好够）" : "状态：可建造";
                tooltipStatus.color = new Color(0.62f, 0.92f, 0.66f, 1f);
            }
            else
            {
                tooltipStatus.text = $"状态：{(!string.IsNullOrEmpty(info.Reason) ? info.Reason : "暂不可建造")}";
                tooltipStatus.color = new Color(1f, 0.76f, 0.44f, 1f);
            }

            tooltipRoot.gameObject.SetActive(true);
            tooltipRoot.SetAsLastSibling();

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(tooltipRoot);
            PositionTooltip(screenPosition);
        }

        private void PositionTooltip(Vector2 screenPosition)
        {
            if (tooltipRoot == null)
            {
                return;
            }

            Canvas canvas = tooltipRoot.GetComponentInParent<Canvas>();
            RectTransform canvasRect = canvas != null ? canvas.rootCanvas.transform as RectTransform : null;

            if (canvasRect == null)
            {
                return;
            }

            Camera uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    canvasRect, screenPosition, uiCamera, out Vector2 localPoint))
            {
                return;
            }

            Rect bounds = canvasRect.rect;
            float halfWidth = tooltipWidth * 0.5f;
            float margin = 10f;

            float x = Mathf.Clamp(localPoint.x, bounds.xMin + halfWidth + margin, bounds.xMax - halfWidth - margin);
            float height = tooltipRoot.rect.height;

            // 光标靠近屏幕顶部时把提示翻到光标下方，避免被屏幕裁掉
            bool flipBelow = localPoint.y + tooltipOffsetY + height > bounds.yMax - margin;

            tooltipRoot.pivot = flipBelow ? new Vector2(0.5f, 1f) : new Vector2(0.5f, 0f);
            float y = flipBelow ? localPoint.y - tooltipOffsetY : localPoint.y + tooltipOffsetY;
            tooltipRoot.anchoredPosition = new Vector2(x, y);
        }

        private void HandleEntryHoverMoved(Vector2 screenPosition)
        {
            if (tooltipRoot == null || !tooltipRoot.gameObject.activeSelf)
            {
                return;
            }

            PositionTooltip(screenPosition);
        }

        private void HideTooltip()
        {
            if (tooltipRoot != null && tooltipRoot.gameObject.activeSelf)
            {
                tooltipRoot.gameObject.SetActive(false);
            }
        }

        /// <summary>滚动时条目会从光标下滑过，旧描述立刻作废，先收起等下一次悬停。</summary>
        private void HandleScrollValueChanged(Vector2 _)
        {
            HideTooltip();
        }

        // ---------------- 刷新 ----------------

        private void Refresh()
        {
            if (!built || buildingUI == null)
            {
                return;
            }

            int availableCount = 0;

            for (int i = 0; i < entries.Count; i++)
            {
                BuildingData data = entryBuildings[i];
                BuildingAvailabilityInfo info = buildingUI.Evaluate(entryIndexes[i]);
                bool selected = buildingManager != null &&
                                buildingManager.IsPlacing &&
                                buildingManager.SelectedBuilding == data;

                entries[i].Apply(data, info, selected);

                if (info.IsAvailable)
                {
                    availableCount++;
                }
            }

            if (emptyHint != null)
            {
                emptyHint.gameObject.SetActive(entries.Count == 0);
            }

            RefreshScrollbar();
        }

        private void RefreshScrollbar()
        {
            if (content == null || viewport == null)
            {
                return;
            }

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);

            bool scrollable = content.rect.width > viewport.rect.width + 1f;

            if (scrollbarRect != null && scrollbarRect.gameObject.activeSelf != scrollable)
            {
                scrollbarRect.gameObject.SetActive(scrollable);
            }
        }

        private bool IsSpecial(BuildingData data)
        {
            if (data == null)
            {
                return false;
            }

            if (data.IsSpecial)
            {
                return true;
            }

            return milestones != null && milestones.IsMilestone(data);
        }

        // ---------------- 小工具 ----------------

        private static Sprite cachedUISprite;
        private static bool triedUISprite;

        /// <summary>
        /// 底图。改用项目里现成的 <see cref="RuntimeUISprite.RoundedPanel"/>。
        ///
        /// 原来调 <c>Resources.GetBuiltinResource&lt;Sprite&gt;("UI/Skin/UISprite.psd")</c>，
        /// 但 Unity 6 已经不提供这个内置资源了——调用会连刷两条 Error，
        /// 而且 sprite 为 null 时 <c>Image.Type.Sliced</c> 失效，面板变成生硬的纯色矩形。
        /// </summary>
        private static Sprite UISprite()
        {
            if (triedUISprite)
            {
                return cachedUISprite;
            }

            triedUISprite = true;
            cachedUISprite = RuntimeUISprite.RoundedPanel;
            return cachedUISprite;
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

        private static Font BuiltinFont()
        {
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
    }
}
