using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Yujian.UI;

namespace Yujian.Prototype
{
    /// <summary>
    /// 钩爪选择窗口（2026-12-07）。
    ///
    /// 工作间的强化界面（唯一的成长入口，旧的 Tab 面板已删除）。
    ///
    /// 操作（2026-12-17 改为鼠标点击）：
    ///   C 或 Tab  打开 / 关闭
    ///   鼠标左键  点强化选项按钮 → 立即生效；没选项时点「抽取」按钮 → 花金币抽一组
    ///
    /// 只在**非战斗**阶段可用，和升级面板同一条规矩：出海前配装，出海后专心打。
    ///
    /// 2026-12-17：原来用 R 抽、1/2/3 选，现在整块换成真实 UI Button（Canvas 有 GraphicRaycaster，
    /// 场景里已有 EventSystem + InputSystemUIInputModule）。面板开着时相机仍能拖——视角读的是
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

        [Tooltip("战斗中禁止换装（和升级面板一致：出海前配置）")]
        [SerializeField] private bool blockDuringBattle = true;

        [Header("样式")]
        [SerializeField] private Color panelColor = new Color(0.08f, 0.09f, 0.12f, 0.94f);
        [SerializeField] private Color accentColor = new Color(1f, 0.78f, 0.35f);
        [SerializeField] private Color dimColor = new Color(0.62f, 0.66f, 0.72f);

        [Header("按钮配色")]
        [SerializeField] private Color optionButtonColor = new Color(0.18f, 0.21f, 0.28f, 0.98f);
        [SerializeField] private Color rollButtonColor = new Color(0.36f, 0.27f, 0.11f, 0.98f);

        private PrototypeGrappleLoadout loadout;
        private PrototypeBoatCombat combat;
        private Yujian.Player.PlayerCurrency currency;

        private GameObject canvasRoot;
        private Text headerText;
        private Text configText;
        private Text enhanceText;
        private Text hintText;
        private RectTransform optionsRoot;
        private readonly Button[] optionButtons = new Button[3];
        private readonly Text[] optionLabels = new Text[3];
        private Button rollButton;
        private Text rollLabel;
        private bool built;
        private bool visible;

        /// <summary>当前抽出的选项（最多 3 个）。没有抽取时为空。</summary>
        private readonly List<GrappleUpgradeOption> options = new List<GrappleUpgradeOption>();

        private bool HasOptions => options.Count > 0;

        /// <summary>当前抽出的选项（只读，供 UI/测试）。</summary>
        public IReadOnlyList<GrappleUpgradeOption> PendingOptions => options;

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

            // 2026-12-17：R / 1 / 2 / 3 键盘操作已取消，改为鼠标点击面板上的按钮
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

        /// <summary>买下或升级一个钩爪类型。</summary>
        public bool BuyType(GrappleType type)
        {
            if (loadout == null || IsLockedDuringBattle())
            {
                return false;
            }

            if (loadout.IsMaxed(type))
            {
                return false;
            }

            bool bought = loadout.TryPurchase(type);

            if (bought)
            {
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
                Refresh();
            }

            return bought;
        }

        private bool IsLockedDuringBattle()
        {
            return blockDuringBattle && combat != null && combat.IsBattleActive;
        }

        /// <summary>花金币抽一组强化选项。已有一组没选完时不允许再抽（避免误费金币）。</summary>
        public bool RollUpgrade()
        {
            if (loadout == null || IsLockedDuringBattle() || HasOptions)
            {
                return false;
            }

            bool rolled = loadout.TryRoll(options);

            if (rolled)
            {
                Debug.Log($"[Workbench] 抽到 {options.Count} 项强化，花费 {loadout.GetRollCost()} 之后的价。", this);
                Refresh();
            }
            else
            {
                Debug.LogWarning($"[Workbench] 抽取失败：金币 {currency?.CurrentMoney} / 是否已有未选项 {HasOptions}。", this);
            }

            return rolled;
        }

        /// <summary>选中第 index 个选项并生效。</summary>
        public bool PickOption(int index)
        {
            if (loadout == null || IsLockedDuringBattle())
            {
                return false;
            }

            if (index < 0 || index >= options.Count)
            {
                return false;
            }

            bool applied = loadout.ApplyUpgradeOption(options[index]);

            // 不论成败都清空：一是防重复领取，二是「已满级」时不该把面板卡死
            options.Clear();
            Refresh();

            return applied;
        }

        /// <summary>打开（已打开时无副作用）。工作间点击时用它。</summary>
        public void Open()
        {
            if (!visible)
            {
                Toggle();
            }
        }

        /// <summary>购买一级通用强化。返回是否买成。</summary>
        public bool BuyEnhancement(GrappleEnhancement item)
        {
            if (loadout == null || IsLockedDuringBattle())
            {
                return false;
            }

            bool bought = loadout.TryPurchaseEnhancement(item);

            if (bought)
            {
                Refresh();
            }

            return bought;
        }

        // ---------------- 显示 ----------------

        private void Refresh()
        {
            if (configText == null || loadout == null)
            {
                return;
            }

            int money = currency != null ? currency.CurrentMoney : 0;
            string accent = ColorUtility.ToHtmlStringRGB(accentColor);
            string dim = ColorUtility.ToHtmlStringRGB(dimColor);

            headerText.text =
                $"<b>工作间 · 钩爪强化</b>　<color=#{dim}>金币</color> <color=#{accent}>{money:N0}</color>" +
                $"　<color=#{dim}>钩爪数量</color> {loadout.SlotCount}";

            // 左栏：当前等级一览
            string left = $"<color=#{dim}>当前等级</color>\n\n";
            left += $"震动型 Lv.{loadout.GetLevel(GrappleType.Shock)}　" +
                    $"攻击型 Lv.{loadout.GetLevel(GrappleType.Strike)}\n";
            left += $"分裂型 Lv.{loadout.GetLevel(GrappleType.Split)}\n\n";

            left += $"<color=#{dim}>强化</color>\n";
            left += $"基础伤害 Lv.{loadout.GetEnhancementLevel(GrappleEnhancement.BaseDamage)}\n";
            left += $"抛出力度 Lv.{loadout.GetEnhancementLevel(GrappleEnhancement.ThrowPower)}\n";
            left += $"暴击率 Lv.{loadout.GetEnhancementLevel(GrappleEnhancement.CritChance)}\n";
            left += $"垃圾量 Lv.{loadout.GetEnhancementLevel(GrappleEnhancement.LootGain)}\n\n";

            left += $"<color=#{dim}>钩爪数量</color> {loadout.SlotCount} 只（同时发射）";

            configText.text = left;

            // 右栏：强化选择标题（按钮本体在 Build 里建好，这里只更新文字与显隐）
            if (enhanceText != null)
            {
                enhanceText.text = HasOptions
                    ? $"<color=#{accent}><b>选一个强化</b></color>　<color=#{dim}>点击按钮立即生效，不选就作废</color>"
                    : $"<color=#{dim}>强化选择</color>";
            }

            RefreshChoiceButtons(money);

            hintText.text = HasOptions
                ? "点击选项按钮生效　·　C / Tab 关闭"
                : "点击「抽取」按钮　·　C / Tab 关闭";
        }

        /// <summary>按当前状态刷新三个选项按钮与抽取按钮的显隐/文字/可用性。每帧调用，不建对象。</summary>
        private void RefreshChoiceButtons(int money)
        {
            int count = options.Count;

            for (int i = 0; i < optionButtons.Length; i++)
            {
                Button button = optionButtons[i];

                if (button == null)
                {
                    continue;
                }

                bool show = HasOptions && i < count;

                if (button.gameObject.activeSelf != show)
                {
                    button.gameObject.SetActive(show);
                }

                if (show && optionLabels[i] != null)
                {
                    optionLabels[i].text = Describe(options[i]);
                }
            }

            if (rollButton == null)
            {
                return;
            }

            bool showRoll = !HasOptions;

            if (rollButton.gameObject.activeSelf != showRoll)
            {
                rollButton.gameObject.SetActive(showRoll);
            }

            if (!showRoll || rollLabel == null)
            {
                return;
            }

            int cost = loadout.GetRollCost();
            bool affordable = money >= cost;

            rollLabel.text = affordable
                ? $"抽取三项强化（{cost:N0} 金币）"
                : $"金币不足（需要 {cost:N0} 金币）";
            rollLabel.color = affordable ? new Color(1f, 0.92f, 0.72f, 1f) : dimColor;

            if (rollButton.interactable != affordable)
            {
                rollButton.interactable = affordable;
            }
        }

        private string Describe(GrappleUpgradeOption option)
        {
            GrappleType type = option switch
            {
                GrappleUpgradeOption.ShockLevel => GrappleType.Shock,
                GrappleUpgradeOption.StrikeLevel => GrappleType.Strike,
                _ => GrappleType.Split,
            };

            bool isTypeOption = option == GrappleUpgradeOption.ShockLevel
                                || option == GrappleUpgradeOption.StrikeLevel
                                || option == GrappleUpgradeOption.SplitLevel;

            int level = isTypeOption ? loadout.GetLevel(type) : 0;

            return PrototypeGrappleLoadout.DescribeOption(option, level);
        }

        private static string NameOf(GrappleType type)
        {
            return type switch
            {
                GrappleType.Shock => "震动型",
                GrappleType.Strike => "攻击型",
                _ => "分裂型",
            };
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
            panelRect.sizeDelta = new Vector2(820f, 400f);

            Image panelImage = panel.GetComponent<Image>();
            panelImage.sprite = RuntimeUISprite.RoundedPanel;
            panelImage.type = Image.Type.Sliced;
            panelImage.color = panelColor;
            // 不接收射线：窗口开着时相机也要能拖
            panelImage.raycastTarget = false;

            // 注意 offsetMin / offsetMax 的 Y 是「下边 / 上边」：
            // 顶端锚点下，下边必须比上边更负。写反会得到负高度，Text 什么都不渲染（面板看着是空的）。
            // 顶栏
            headerText = CreateText(panel.transform, "Header", new Vector2(24f, -44f), new Vector2(-24f, -10f), 18,
                TextAnchor.UpperLeft);

            // 左栏：当前等级
            configText = CreateText(panel.transform, "Config", new Vector2(24f, -354f), new Vector2(-432f, -54f), 16,
                TextAnchor.UpperLeft);

            // 右栏：强化选择
            enhanceText = CreateText(panel.transform, "Enhance", new Vector2(404f, -110f), new Vector2(-24f, -54f), 16,
                TextAnchor.UpperLeft);

            // 右侧按钮区（2026-12-17）：上三格是三个强化选项，下方一格是抽取
            GameObject optionsObject = new GameObject("Options", typeof(RectTransform));
            optionsObject.transform.SetParent(panel.transform, false);

            optionsRoot = optionsObject.GetComponent<RectTransform>();
            optionsRoot.anchorMin = new Vector2(0f, 1f);
            optionsRoot.anchorMax = new Vector2(1f, 1f);
            optionsRoot.pivot = new Vector2(0f, 1f);
            optionsRoot.offsetMin = new Vector2(404f, -354f);
            optionsRoot.offsetMax = new Vector2(-24f, -114f);

            const float rowHeight = 66f;
            const float rowGap = 10f;

            for (int i = 0; i < optionButtons.Length; i++)
            {
                int captured = i;
                float top = -(i * (rowHeight + rowGap));

                optionButtons[i] = CreateChoiceButton(optionsRoot, "Option" + (i + 1),
                    new Vector2(0f, top - rowHeight), new Vector2(0f, top), optionButtonColor,
                    () => PickOption(captured), out optionLabels[i]);

                optionButtons[i].gameObject.SetActive(false);
            }

            rollButton = CreateChoiceButton(optionsRoot, "Roll",
                new Vector2(0f, -74f), new Vector2(0f, 0f), rollButtonColor,
                () => RollUpgrade(), out rollLabel);
            rollLabel.fontSize = 20;
            rollLabel.alignment = TextAnchor.MiddleCenter;

            // 底栏
            hintText = CreateText(panel.transform, "Hint", new Vector2(24f, 12f), new Vector2(-24f, 42f), 14,
                TextAnchor.MiddleCenter);

            canvasRoot = canvasObject;
            canvasObject.SetActive(false);

            Debug.Log("[Workbench] 强化面板已构建（Header / Config / Enhance / Hint 四块文本）。", this);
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
