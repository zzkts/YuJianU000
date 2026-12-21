using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Yujian.UI;

namespace Yujian.Prototype
{
    /// <summary>
    /// 工作间强化窗口（2026-12-07 建立，2026-12-21 改为**逐项直购**）。
    ///
    /// 唯一成长入口：不再有「抽 3 选 1」。每一行就是一个能直接点击购买的能力：
    ///   · 左栏：钩爪类型（震动 / 攻击 / 分裂，解锁或升一级）+ 钩爪槽位（同时发射只数）；
    ///   · 右栏：通用强化（基础伤害 / 抛出力度 / 暴击率 / 垃圾量）；
    ///   · 底部：船体（升级 / 每 10 级一次大额跃迁，与 PrototypeBoatCapacity 同步）。
    ///
    /// 操作：C 或 Tab 打开 / 关闭；鼠标左键点哪项就买哪项，立即扣金币并生效。
    /// 只在**非战斗**阶段可用（和升级面板同一条规矩：出海前配置，出海后专心打）。
    ///
    /// UI 用真实 Button（Canvas 带 GraphicRaycaster）。面板开着时相机仍能拖——视角读的是
    /// Mouse.current.delta，不走 EventSystem，所以按钮接收射线不会抢走镜头控制。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeGrappleSelectWindow : MonoBehaviour
    {
        [Header("开关")]
        [Tooltip("打开 / 关闭强化窗口")]
        [SerializeField] private Key toggleKey = Key.C;

        [Tooltip("另一个开关键（习惯按 Tab 的话不用改主键）")]
        [SerializeField] private Key alternateKey = Key.Tab;

        [Tooltip("战斗中禁止强化（和升级面板一致：出海前配置）")]
        [SerializeField] private bool blockDuringBattle = true;

        [Header("样式")]
        [SerializeField] private Color panelColor = new Color(0.08f, 0.09f, 0.12f, 0.94f);
        [SerializeField] private Color accentColor = new Color(1f, 0.78f, 0.35f);
        [SerializeField] private Color dimColor = new Color(0.62f, 0.66f, 0.72f);

        [Header("按钮配色")]
        [SerializeField] private Color itemButtonColor = new Color(0.18f, 0.21f, 0.28f, 0.98f);
        [SerializeField] private Color boatButtonColor = new Color(0.14f, 0.3f, 0.34f, 0.98f);

        // 布局（UI 坐标系，Panel 为 1100×620）
        private const float PanelWidth = 1100f;
        private const float PanelHeight = 620f;

        // 左栏（x 24 .. 524） / 右栏（x 548 .. 1076）
        private const float LeftColumnRightOffset = -576f;   // offsetMax.x（1100 - 576 = 524）
        private const float RightColumnLeftOffset = 548f;    // offsetMin.x

        private const float RowsTop = -110f;
        private const float RowHeight = 64f;
        private const float RowGap = 8f;

        private PrototypeGrappleLoadout loadout;
        private PrototypeBoatCombat combat;
        private Yujian.Player.PlayerCurrency currency;

        private GameObject canvasRoot;
        private Text headerText;
        private Text leftTitleText;
        private Text rightTitleText;
        private Text boatTitleText;
        private Text hintText;

        private readonly Button[] typeButtons = new Button[3];
        private readonly Text[] typeLabels = new Text[3];
        private readonly Button[] enhanceButtons = new Button[4];
        private readonly Text[] enhanceLabels = new Text[4];
        private Button slotButton;
        private Text slotLabel;
        private Button boatButton;
        private Text boatLabel;

        private bool built;
        private bool visible;

        /// <summary>窗口是否打开。</summary>
        public bool IsVisible => visible;

        private void Awake()
        {
            ResolveDependencies();
        }

        /// <summary>由战斗组件或测试注入依赖。参数可以为 null（会回退到自动查找）。</summary>
        public void Initialize(PrototypeGrappleLoadout loadoutRef, PrototypeBoatCombat combatRef)
        {
            if (loadoutRef != null)
            {
                loadout = loadoutRef;
            }

            if (combatRef != null)
            {
                combat = combatRef;
            }

            ResolveDependencies();
            Refresh();
        }

        private void ResolveDependencies()
        {
            if (loadout == null)
            {
                loadout = FindFirstObjectByType<PrototypeGrappleLoadout>(FindObjectsInactive.Include);
            }

            if (combat == null)
            {
                combat = FindFirstObjectByType<PrototypeBoatCombat>(FindObjectsInactive.Include);
            }

            if (currency == null)
            {
                currency = FindFirstObjectByType<Yujian.Player.PlayerCurrency>(FindObjectsInactive.Include);
            }
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;

            if (keyboard == null)
            {
                return;
            }

            if (keyboard[toggleKey].wasPressedThisFrame || keyboard[alternateKey].wasPressedThisFrame)
            {
                Toggle();
            }

            if (!visible)
            {
                return;
            }

            // 每帧刷新价格与「金币不足」置灰状态（按钮本体只建一次，不重建对象）
            Refresh();
        }

        // ---------------- 操作（测试也直接调这几个） ----------------

        /// <summary>打开 / 关闭。第一次打开时才建 UI。</summary>
        public void Toggle()
        {
            // 开船阶段不弹面板：那时鼠标是锁定的，弹出来只会挡住视线
            if (!visible && IsLockedDuringBattle())
            {
                return;
            }

            visible = !visible;

            if (visible && !built)
            {
                Build();
            }

            if (canvasRoot != null)
            {
                canvasRoot.SetActive(visible);

                if (visible)
                {
                    Refresh();
                }
            }
        }

        /// <summary>打开（已打开时无副作用）。工作间点击时用它。</summary>
        public void Open()
        {
            if (!visible)
            {
                Toggle();
            }
        }

        /// <summary>买下或升级一个钩爪类型（Lv.0 → Lv.1 为解锁）。</summary>
        public bool BuyType(GrappleType type)
        {
            if (loadout == null || IsLockedDuringBattle() || loadout.IsMaxed(type))
            {
                return false;
            }

            bool bought = loadout.TryPurchase(type);

            if (bought)
            {
                Debug.Log($"[Workbench] 钩爪类型 {type} 升到 Lv.{loadout.GetLevel(type)}。", this);
                Refresh();
            }

            return bought;
        }

        /// <summary>买下一级通用强化。</summary>
        public bool BuyEnhancement(GrappleEnhancement item)
        {
            if (loadout == null || IsLockedDuringBattle())
            {
                return false;
            }

            bool bought = loadout.TryPurchaseEnhancement(item);

            if (bought)
            {
                Debug.Log($"[Workbench] 强化 {item} 升到 Lv.{loadout.GetEnhancementLevel(item)}。", this);
                Refresh();
            }

            return bought;
        }

        /// <summary>买下一个槽位（= 多一只钩爪同时发射）。</summary>
        public bool BuySlot()
        {
            if (loadout == null || IsLockedDuringBattle())
            {
                return false;
            }

            bool bought = loadout.TryUnlockNextSlot();

            if (bought)
            {
                Debug.Log($"[Workbench] 槽位 +1，当前 {loadout.SlotCount} 只同时发射。", this);
                Refresh();
            }

            return bought;
        }

        /// <summary>
        /// 花金币升级船体（局外永久；2026-12-21）：
        /// 三档 × 10 级，Lv.10→11 / Lv.20→21 是大额跃迁。升级后本趟载重上限立即按新等级算。
        /// </summary>
        public bool UpgradeBoat()
        {
            if (IsLockedDuringBattle())
            {
                return false;
            }

            bool upgraded = PrototypeBoatCapacity.TryUpgrade(currency);

            if (upgraded)
            {
                Debug.Log($"[Workbench] 船体升到 Lv.{PrototypeBoatCapacity.Level}（{PrototypeBoatCapacity.TierName}），" +
                          $"载重 {PrototypeBoatCapacity.Capacity:N0}。", this);
                Refresh();
            }

            return upgraded;
        }

        private bool IsLockedDuringBattle()
        {
            return blockDuringBattle && combat != null && combat.IsBattleActive;
        }

        // ---------------- 显示 ----------------

        private void Refresh()
        {
            if (headerText == null || loadout == null)
            {
                return;
            }

            int money = currency != null ? currency.CurrentMoney : 0;
            string accent = ColorUtility.ToHtmlStringRGB(accentColor);
            string dim = ColorUtility.ToHtmlStringRGB(dimColor);

            headerText.text =
                $"<b>工作间 · 船体与钩爪</b>　<color=#{dim}>金币</color> <color=#{accent}>{money:N0}</color>" +
                $"　<color=#{dim}>钩爪数量</color> {loadout.SlotCount}";

            RefreshTypeRow(0, GrappleType.Shock, "震动型", money);
            RefreshTypeRow(1, GrappleType.Strike, "攻击型", money);
            RefreshTypeRow(2, GrappleType.Split, "分裂型", money);
            RefreshSlotRow(money);

            RefreshEnhanceRow(0, GrappleEnhancement.BaseDamage, "基础伤害", money);
            RefreshEnhanceRow(1, GrappleEnhancement.ThrowPower, "抛出力度", money);
            RefreshEnhanceRow(2, GrappleEnhancement.CritChance, "暴击率", money);
            RefreshEnhanceRow(3, GrappleEnhancement.LootGain, "垃圾量", money);

            RefreshBoatButton(money);

            if (hintText != null)
            {
                hintText.text = "点击任意一项花费金币强化　·　船体每 10 级可跃迁（外观大升级）　·　C / Tab 关闭";
            }
        }

        private void RefreshTypeRow(int index, GrappleType type, string name, int money)
        {
            Button button = typeButtons[index];
            Text label = typeLabels[index];

            if (button == null || label == null)
            {
                return;
            }

            int level = loadout.GetLevel(type);

            if (loadout.IsMaxed(type))
            {
                ApplyRow(button, label, $"{name}　Lv.{level}（已满级）", false);
                return;
            }

            int cost = loadout.GetNextUpgradeCost(type);
            bool affordable = money >= cost;
            string head = level <= 0
                ? $"{name}　未解锁 → Lv.1"
                : $"{name}　Lv.{level} → Lv.{level + 1}";
            string tail = affordable ? $"{cost:N0} 金币" : $"金币不足（需要 {cost:N0}）";

            ApplyRow(button, label, $"{head}　{tail}", affordable);
        }

        private void RefreshEnhanceRow(int index, GrappleEnhancement item, string name, int money)
        {
            Button button = enhanceButtons[index];
            Text label = enhanceLabels[index];

            if (button == null || label == null)
            {
                return;
            }

            int level = loadout.GetEnhancementLevel(item);
            int cost = loadout.GetNextEnhancementCost(item);
            bool affordable = money >= cost;
            string tail = affordable ? $"{cost:N0} 金币" : $"金币不足（需要 {cost:N0}）";

            ApplyRow(button, label, $"{name}　Lv.{level} → Lv.{level + 1}　{tail}", affordable);
        }

        private void RefreshSlotRow(int money)
        {
            if (slotButton == null || slotLabel == null)
            {
                return;
            }

            int slots = loadout.SlotCount;
            int cost = loadout.GetUnlockSlotCost();
            bool affordable = money >= cost;
            string tail = affordable ? $"{cost:N0} 金币" : $"金币不足（需要 {cost:N0}）";

            ApplyRow(slotButton, slotLabel, $"钩爪槽位　{slots} → {slots + 1} 只　{tail}", affordable);
        }

        /// <summary>船体升级按钮：满级 / 金币不足时置灰并写明原因；跃迁级标注「跃迁 · 外观大升级」。</summary>
        private void RefreshBoatButton(int money)
        {
            if (boatButton == null || boatLabel == null)
            {
                return;
            }

            if (PrototypeBoatCapacity.IsMaxLevel)
            {
                ApplyRow(boatButton, boatLabel,
                    $"船体 {PrototypeBoatCapacity.TierName} Lv.{PrototypeBoatCapacity.MaxLevel}" +
                    $"（载重 {PrototypeBoatCapacity.Capacity:N0}）　已满级", false);
                return;
            }

            int cost = PrototypeBoatCapacity.NextUpgradeCost;
            bool affordable = money >= cost;
            string current = $"船体 {PrototypeBoatCapacity.TierName} Lv.{PrototypeBoatCapacity.Level}" +
                             $"（载重 {PrototypeBoatCapacity.Capacity:N0}）";
            string next = PrototypeBoatCapacity.NextIsTierLeap
                ? $"跃迁！→ {PrototypeBoatCapacity.NextTierName} Lv.{PrototypeBoatCapacity.Level + 1}" +
                  $"（载重 {PrototypeBoatCapacity.NextCapacity:N0} · 外观大升级）"
                : $"升级船体 → {PrototypeBoatCapacity.NextTierName} Lv.{PrototypeBoatCapacity.Level + 1}" +
                  $"（载重 {PrototypeBoatCapacity.NextCapacity:N0}）";
            string tail = affordable ? $"{cost:N0} 金币" : $"金币不足（需要 {cost:N0}）";

            ApplyRow(boatButton, boatLabel, $"{current}　{next}　{tail}", affordable);
        }

        private void ApplyRow(Button button, Text label, string text, bool canClick)
        {
            if (label != null)
            {
                label.text = text;
                label.color = canClick ? new Color(0.92f, 0.96f, 1f, 1f) : dimColor;
            }

            if (button != null && button.interactable != canClick)
            {
                button.interactable = canClick;
            }
        }

        // ---------------- 构建 ----------------

        private void Build()
        {
            if (built)
            {
                return;
            }

            built = true;

            GameObject canvasObject = new GameObject("GrappleSelectCanvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

            canvasObject.transform.SetParent(transform, false);

            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 410;   // 高于升级面板 400，低于战斗 HUD 500

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            GameObject panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(canvasObject.transform, false);

            RectTransform panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.sizeDelta = new Vector2(PanelWidth, PanelHeight);

            Image panelImage = panel.GetComponent<Image>();
            panelImage.sprite = RuntimeUISprite.RoundedPanel;
            panelImage.type = Image.Type.Sliced;
            panelImage.color = panelColor;
            // 不接收射线：窗口开着时相机也要能拖
            panelImage.raycastTarget = false;

            // 注意 offsetMin / offsetMax 的 Y 是「下边 / 上边」：
            // 顶端锚点下，下边必须比上边更负。写反会得到负高度，Text 什么都不渲染（面板看着是空的）。
            headerText = CreateText(panel.transform, "Header", new Vector2(24f, -48f), new Vector2(-24f, -12f), 20,
                TextAnchor.UpperLeft);

            // 栏标题
            leftTitleText = CreateText(panel.transform, "LeftTitle", new Vector2(24f, -102f),
                new Vector2(LeftColumnRightOffset, -64f), 17, TextAnchor.UpperLeft);
            leftTitleText.color = dimColor;
            leftTitleText.text = "钩爪类型与槽位（点击升级）";

            rightTitleText = CreateText(panel.transform, "RightTitle", new Vector2(RightColumnLeftOffset, -102f),
                new Vector2(-24f, -64f), 17, TextAnchor.UpperLeft);
            rightTitleText.color = dimColor;
            rightTitleText.text = "通用强化（点击升级）";

            // 左栏：3 个钩爪类型 + 1 个槽位，每行一个直购按钮
            CreateRow(typeButtons, typeLabels, 0, panel.transform, "TypeShock",
                new Vector2(24f, 0f), new Vector2(LeftColumnRightOffset, 0f), RowHeight, RowGap,
                itemButtonColor, () => BuyType(GrappleType.Shock));
            CreateRow(typeButtons, typeLabels, 1, panel.transform, "TypeStrike",
                new Vector2(24f, 0f), new Vector2(LeftColumnRightOffset, 0f), RowHeight, RowGap,
                itemButtonColor, () => BuyType(GrappleType.Strike));
            CreateRow(typeButtons, typeLabels, 2, panel.transform, "TypeSplit",
                new Vector2(24f, 0f), new Vector2(LeftColumnRightOffset, 0f), RowHeight, RowGap,
                itemButtonColor, () => BuyType(GrappleType.Split));

            slotButton = CreateRowAt(panel.transform, "SlotUnlock", 3,
                new Vector2(24f, 0f), new Vector2(LeftColumnRightOffset, 0f), RowHeight, RowGap,
                itemButtonColor, () => BuySlot(), out slotLabel);

            // 右栏：4 项通用强化
            CreateRow(enhanceButtons, enhanceLabels, 0, panel.transform, "EnhanceBaseDamage",
                new Vector2(RightColumnLeftOffset, 0f), new Vector2(-24f, 0f), RowHeight, RowGap,
                itemButtonColor, () => BuyEnhancement(GrappleEnhancement.BaseDamage));
            CreateRow(enhanceButtons, enhanceLabels, 1, panel.transform, "EnhanceThrowPower",
                new Vector2(RightColumnLeftOffset, 0f), new Vector2(-24f, 0f), RowHeight, RowGap,
                itemButtonColor, () => BuyEnhancement(GrappleEnhancement.ThrowPower));
            CreateRow(enhanceButtons, enhanceLabels, 2, panel.transform, "EnhanceCritChance",
                new Vector2(RightColumnLeftOffset, 0f), new Vector2(-24f, 0f), RowHeight, RowGap,
                itemButtonColor, () => BuyEnhancement(GrappleEnhancement.CritChance));
            CreateRow(enhanceButtons, enhanceLabels, 3, panel.transform, "EnhanceLootGain",
                new Vector2(RightColumnLeftOffset, 0f), new Vector2(-24f, 0f), RowHeight, RowGap,
                itemButtonColor, () => BuyEnhancement(GrappleEnhancement.LootGain));

            // 船体（底部整行；升级 / 跃迁）
            boatTitleText = CreateText(panel.transform, "BoatTitle", new Vector2(24f, -434f),
                new Vector2(-24f, -400f), 17, TextAnchor.UpperLeft);
            boatTitleText.color = dimColor;
            boatTitleText.text = "船体（载重上限；每 10 级一次大额跃迁 + 外观大升级）";

            boatButton = CreateChoiceButton(panel.transform, "BoatUpgrade",
                new Vector2(24f, -508f), new Vector2(-24f, -438f), boatButtonColor,
                () => UpgradeBoat(), out boatLabel);
            boatLabel.fontSize = 18;
            boatLabel.alignment = TextAnchor.MiddleCenter;

            // 底栏
            hintText = CreateText(panel.transform, "Hint", new Vector2(24f, 12f), new Vector2(-24f, 42f), 14,
                TextAnchor.MiddleCenter);

            canvasRoot = canvasObject;
            canvasObject.SetActive(false);

            Debug.Log("[Workbench] 逐项直购面板已构建（钩爪类型 3 + 槽位 1 + 通用强化 4 + 船体 1）。", this);
        }

        private void CreateRow(Button[] buttons, Text[] labels, int index, Transform parent, string name,
            Vector2 leftAnchorOffsets, Vector2 rightAnchorOffsets, float rowHeight, float rowGap,
            Color color, UnityAction onClick)
        {
            float top = RowsTop - index * (rowHeight + rowGap);
            Vector2 offsetMin = new Vector2(leftAnchorOffsets.x, top - rowHeight);
            Vector2 offsetMax = new Vector2(rightAnchorOffsets.x, top);

            buttons[index] = CreateChoiceButton(parent, name, offsetMin, offsetMax, color, onClick, out labels[index]);
        }

        private Button CreateRowAt(Transform parent, string name, int index, Vector2 leftAnchorOffsets,
            Vector2 rightAnchorOffsets, float rowHeight, float rowGap, Color color, UnityAction onClick,
            out Text label)
        {
            float top = RowsTop - index * (rowHeight + rowGap);
            Vector2 offsetMin = new Vector2(leftAnchorOffsets.x, top - rowHeight);
            Vector2 offsetMax = new Vector2(rightAnchorOffsets.x, top);

            return CreateChoiceButton(parent, name, offsetMin, offsetMax, color, onClick, out label);
        }

        /// <summary>
        /// 建一个可点击的按钮：圆角底图（RuntimeUISprite）+ 左侧文字。
        /// 按钮的 Image 开 raycastTarget，里面的 Text 关掉——点文字时射线穿透到按钮本体。
        /// </summary>
        private Button CreateChoiceButton(Transform parent, string name, Vector2 offsetMin, Vector2 offsetMax,
            Color baseColor, UnityAction onClick, out Text label)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;

            Image image = go.GetComponent<Image>();
            image.sprite = RuntimeUISprite.RoundedPanel;
            image.type = Image.Type.Sliced;
            image.color = baseColor;
            image.raycastTarget = true;

            Button button = go.GetComponent<Button>();
            button.targetGraphic = image;

            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.95f, 0.84f, 1f);
            colors.pressedColor = new Color(0.82f, 0.78f, 0.68f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.55f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelObject.transform.SetParent(go.transform, false);

            RectTransform labelRect = labelObject.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(16f, 6f);
            labelRect.offsetMax = new Vector2(-16f, -6f);

            label = labelObject.GetComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 18;
            label.alignment = TextAnchor.MiddleLeft;
            label.color = Color.white;
            label.raycastTarget = false;
            label.supportRichText = true;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;

            if (onClick != null)
            {
                button.onClick.AddListener(onClick);
            }

            return button;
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

            if (alignment == TextAnchor.MiddleCenter)
            {
                rect.anchorMin = new Vector2(0f, 0f);
                rect.anchorMax = new Vector2(1f, 0f);
                rect.pivot = new Vector2(0.5f, 0f);
            }

            // 矩形为负（offset 的上下边写反）时 Text 会静默不渲染，面板看着是空的。
            // 这种错误编译和测试都发现不了，只能在这里喊一声。
            if (rect.rect.width <= 1f || rect.rect.height <= 1f)
            {
                Debug.LogError($"[Workbench] 文本「{name}」的矩形是 {rect.rect.size}，" +
                               "宽或高不为正，不会显示。检查 offsetMin / offsetMax 的 Y 是否写反。", textObject);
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
            if (canvasRoot != null)
            {
                Destroy(canvasRoot);
            }
        }
    }
}
