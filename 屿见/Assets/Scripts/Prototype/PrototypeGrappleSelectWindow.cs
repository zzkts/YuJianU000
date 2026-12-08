using System.Collections.Generic;
using UnityEngine;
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
    /// 操作：
    ///   C 或 Tab  打开 / 关闭
    ///   R         花金币抽三项强化
    ///   1 / 2 / 3 选中其中一项
    ///
    /// 只在**非战斗**阶段可用，和升级面板同一条规矩：出海前配装，出海后专心打。
    ///
    /// 为什么不接收鼠标点击：面板开着时相机还要能拖，而且这个原型里没有常驻的 EventSystem
    /// 与鼠标指针。全键盘既不抢输入，也不用维护焦点状态。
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

        private PrototypeGrappleLoadout loadout;
        private PrototypeBoatCombat combat;
        private Yujian.Player.PlayerCurrency currency;

        private GameObject canvasRoot;
        private Text headerText;
        private Text configText;
        private Text enhanceText;
        private Text hintText;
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

            if (keyboard.rKey.wasPressedThisFrame)
            {
                RollUpgrade();
            }

            if (HasOptions)
            {
                if (keyboard.digit1Key.wasPressedThisFrame) PickOption(0);
                if (keyboard.digit2Key.wasPressedThisFrame) PickOption(1);
                if (keyboard.digit3Key.wasPressedThisFrame) PickOption(2);
            }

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

            // 右栏：强化选择
            string right;

            if (HasOptions)
            {
                right = $"<color=#{accent}><b>选一个</b></color>　<color=#{dim}>不选就作废</color>\n\n";

                for (int i = 0; i < options.Count; i++)
                {
                    right += $"[{i + 1}] <b>{Describe(options[i])}</b>\n\n";
                }
            }
            else
            {
                int cost = loadout.GetRollCost();
                bool affordable = money >= cost;

                right = $"<color=#{dim}>强化选择</color>\n\n";
                right += $"[<b>R</b>] 抽取三项强化\n\n";
                right += $"花费 <color=#{(affordable ? accent : dim)}><b>{cost:N0}</b></color> 金币\n\n";
                right += $"<color=#{dim}>每次抽取后价格会上涨</color>";
            }

            if (enhanceText == null)
            {
                Debug.LogError("[Workbench] 右栏文本没建出来，选项无法显示。请检查 Build 是否被调用。", this);
                return;
            }

            enhanceText.text = right;

            hintText.text = HasOptions
                ? "1 / 2 / 3 选一个　·　C 关闭"
                : "R 抽取　·　C 关闭";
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
            enhanceText = CreateText(panel.transform, "Enhance", new Vector2(404f, -354f), new Vector2(-24f, -54f), 16,
                TextAnchor.UpperLeft);

            // 底栏
            hintText = CreateText(panel.transform, "Hint", new Vector2(24f, 12f), new Vector2(-24f, 42f), 14,
                TextAnchor.MiddleCenter);

            canvasRoot = canvasObject;
            canvasObject.SetActive(false);

            Debug.Log("[Workbench] 强化面板已构建（Header / Config / Enhance / Hint 四块文本）。", this);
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
