using System;
using UnityEngine;
using UnityEngine.UI;

namespace Yujian.Prototype
{
    /// <summary>
    /// 开船战斗原型的 HUD（2026-12-03 创建，12-05 软编码化）。
    ///
    /// **2026-12-05 的改动**：原来是运行时 <c>Create()</c> 建 Canvas 再 AddComponent，
    /// 所以 Inspector 里根本没有实例，字号、颜色、位置全写死在代码里，改一次就得重新编译。
    /// 现在改成**编辑期就挂在物体上的组件**：Canvas 由它自己在 Awake 里建，
    /// 但所有样式都成了 SerializeField，在 Hierarchy 选中 <c>PrototypeBoatCombat</c>
    /// 就能在 Inspector 里直接调。
    ///
    /// 参数用 <see cref="HudTextStyle"/> 分组，Inspector 里每个元素折叠成一行，
    /// 不会出现三十个字段平铺的面板。
    ///
    /// UI 用 uGUI + 旧版 Text（项目铁律：不引入 TextMeshPro）。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBoatHud : MonoBehaviour
    {
        /// <summary>一段 HUD 文字的样式。做成可折叠分组，Inspector 里不会爆。</summary>
        [Serializable]
        public class HudTextStyle
        {
            [Tooltip("初始文字")]
            public string content = string.Empty;

            [Tooltip("字号（像素，相对参考分辨率）")]
            [Min(8)] public int fontSize = 24;

            public Color color = Color.white;

            [Tooltip("相对锚点的偏移")]
            public Vector2 anchoredPosition = Vector2.zero;

            [Tooltip("文本框尺寸")]
            public Vector2 sizeDelta = new Vector2(600f, 60f);

            [Tooltip("锚点（同时作为 pivot 的基准）")]
            public TextAnchor anchor = TextAnchor.MiddleCenter;
        }

        [Header("画布")]
        [Tooltip("参考分辨率。改游戏窗口比例时，HUD 按这个比例缩放")]
        public Vector2 referenceResolution = new Vector2(1080f, 1920f);

        [Tooltip("HUD 层级。要高于游戏内其他 UI")]
        [Range(0, 32000)] public int sortingOrder = 500;

        [Header("调试")]
        [Tooltip("打印 HUD 构建与显隐日志。排查「HUD 不显示」时打开")]
        [SerializeField] private bool logBuild = true;

        [Header("准星")]
        public HudTextStyle crosshair = new HudTextStyle
        {
            content = "+",
            fontSize = 46,
            color = new Color(1f, 1f, 1f, 0.85f),
            sizeDelta = new Vector2(80f, 80f),
        };

        [Header("顶部状态")]
        public HudTextStyle state = new HudTextStyle
        {
            content = "空闲",
            fontSize = 34,
            color = new Color(1f, 0.9f, 0.6f),
            anchoredPosition = new Vector2(0f, -70f),
            sizeDelta = new Vector2(800f, 60f),
            anchor = TextAnchor.UpperCenter,
        };

        [Header("攻击槽")]
        [Tooltip("底板相对屏幕中心的偏移（负值 = 往下）")]
        public Vector2 gaugeOffset = new Vector2(0f, -190f);

        public Vector2 gaugeSize = new Vector2(520f, 28f);

        public Color gaugeBackColor = new Color(0f, 0f, 0f, 0.55f);

        [Tooltip("攻击槽满值时的默认颜色。运行时会被钩爪的状态色覆盖")]
        public Color gaugeFillColor = new Color(0.4f, 1f, 0.55f);

        [Tooltip("填充条相对底板的内缩")]
        [Min(0f)] public float gaugePadding = 2f;

        [Header("绳长")]
        public HudTextStyle rope = new HudTextStyle
        {
            fontSize = 22,
            color = new Color(1f, 1f, 1f, 0.75f),
            anchoredPosition = new Vector2(0f, -228f),
            sizeDelta = new Vector2(520f, 30f),
        };

        [Header("操作提示")]
        public HudTextStyle prompt = new HudTextStyle
        {
            content = "左键发射钩爪",
            fontSize = 30,
            color = Color.white,
            anchoredPosition = new Vector2(0f, -290f),
            sizeDelta = new Vector2(980f, 80f),
        };

        [Header("伤害数字")]
        public HudTextStyle damage = new HudTextStyle
        {
            fontSize = 64,
            color = new Color(1f, 0.85f, 0.3f),
            anchoredPosition = new Vector2(0f, 150f),
            sizeDelta = new Vector2(700f, 120f),
        };

        [Tooltip("伤害数字停留时间（秒）")]
        [Min(0.1f)] public float damageFlashSeconds = 0.9f;

        [Header("渔网状态（右上）")]
        public HudTextStyle net = new HudTextStyle
        {
            content = "渔网 就绪（右键）",
            fontSize = 22,
            color = new Color(1f, 1f, 1f, 0.8f),
            anchoredPosition = new Vector2(-42f, -42f),
            sizeDelta = new Vector2(420f, 30f),
            anchor = TextAnchor.UpperRight,
        };

        public Color netReadyColor = new Color(0.6f, 0.95f, 1f, 0.9f);
        public Color netBusyColor = new Color(1f, 1f, 1f, 0.45f);

        [Header("垃圾计数（右上第二行）")]
        public HudTextStyle trash = new HudTextStyle
        {
            content = "已回收垃圾 0",
            fontSize = 22,
            color = new Color(1f, 1f, 1f, 0.55f),
            anchoredPosition = new Vector2(-42f, -76f),
            sizeDelta = new Vector2(420f, 30f),
            anchor = TextAnchor.UpperRight,
        };

        [Header("操作说明（底部）")]
        public HudTextStyle controls = new HudTextStyle
        {
            content = "WASD 开船（AD 左右平移）   ·   鼠标 转向   ·   左键 钩爪   ·   逆时针拖鼠标 转摇杆   ·   右键 抛渔网   ·   Esc 解锁鼠标",
            fontSize = 22,
            color = new Color(1f, 1f, 1f, 0.55f),
            anchoredPosition = new Vector2(0f, 90f),
            sizeDelta = new Vector2(1060f, 90f),
            anchor = TextAnchor.LowerCenter,
        };

        private static Font cachedFont;
        private static Sprite cachedSprite;

        private Text promptText;
        private Text stateText;
        private Text damageText;
        private Text ropeText;
        private Text trashText;
        private Text netText;
        private Image gaugeFill;
        private float damageTimer;
        private bool built;
        private GameObject canvasRoot;

        /// <summary>
        /// 战斗 HUD 的 Canvas。给场景接管用：接管时要排除它，否则第二次进战斗
        /// 会把上一次建的 HUD 一起压掉，玩家就看不到准星、耐力条、伤害跳字了。
        /// </summary>
        public Canvas GetCanvas()
        {
            if (canvasRoot == null)
            {
                return null;
            }

            return canvasRoot.GetComponent<Canvas>();
        }

        /// <summary>
        /// 显示/隐藏整块 HUD。退出战斗时关掉，回来时再打开——
        /// 不销毁重建，因为重建会丢掉当前状态（耐力条、提示文案）。
        /// </summary>
        public void SetCanvasEnabled(bool value)
        {
            // 之前这里有个提前 return：canvasRoot 为空时只调 EnsureBuilt 就返回，
            // 结果 Canvas 建出来了却一直失活 —— 表现为「HUD 完全没有」。
            // 现在建完之后继续走下面的 SetActive。
            if (canvasRoot == null && value)
            {
                EnsureBuilt();
            }

            if (canvasRoot == null)
            {
                return;
            }

            canvasRoot.SetActive(value);

            if (logBuild)
            {
                Debug.Log($"[HUD] Canvas {(value ? "显示" : "隐藏")}：" +
                          $"activeInHierarchy={canvasRoot.activeInHierarchy}, " +
                          $"子物体={canvasRoot.transform.childCount}", canvasRoot);
            }
        }

        private void Awake()
        {
            EnsureBuilt();

            // **默认隐藏**：这套 HUD 属于开船阶段，岛屿建设阶段不该出现在屏幕上。
            // 由 PrototypeBoatCombat 在 EnterBattle 时打开、ExitBattle 时关闭。
            //
            // 为什么放在 Awake 而不是等调用方关：同物体上多个组件的 Awake 顺序不保证，
            // 如果战斗主类先跑了 BuildHud（此时 canvasRoot 还是 null，只触发 EnsureBuilt），
            // 之后再轮到本组件的 Awake，就不会再有「关掉」的时机了。
            SetCanvasEnabled(false);
        }

        /// <summary>
        /// 建 UI，只建一次。
        ///
        /// 做成公开的懒初始化，是因为同物体上 Awake 的执行顺序不保证：
        /// 战斗主类在它自己的 Awake 里就要 SetPrompt，而那时 HUD.Awake 可能还没跑。
        /// 由调用方显式 EnsureBuilt() 一次，比赌执行顺序可靠。
        /// </summary>
        public void EnsureBuilt()
        {
            if (built)
            {
                return;
            }

            built = true;
            BuildCanvas();
        }

        private void BuildCanvas()
        {
            GameObject canvasObject = new GameObject("BoatHudCanvas", typeof(RectTransform));
            canvasObject.transform.SetParent(transform, false);
            canvasRoot = canvasObject;

            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;

            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = referenceResolution;
            scaler.matchWidthOrHeight = 0.5f;

            Build(canvasObject.transform);
        }

        private void Build(Transform root)
        {
            // 准星
            Text crosshairText = CreateText(root, "Crosshair", crosshair);
            PlaceFromStyle(crosshairText.rectTransform, crosshair);

            // 顶部状态
            stateText = CreateText(root, "State", state);
            PlaceFromStyle(stateText.rectTransform, state);

            // 攻击槽：底板 + 填充
            Image gaugeBack = CreateImage(root, "GaugeBack", gaugeBackColor);
            PlaceCentered(gaugeBack.rectTransform, gaugeOffset, gaugeSize);

            gaugeFill = CreateImage(gaugeBack.transform, "GaugeFill", gaugeFillColor);
            gaugeFill.type = Image.Type.Filled;
            gaugeFill.fillMethod = Image.FillMethod.Horizontal;
            gaugeFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            gaugeFill.fillAmount = 0f;

            RectTransform fillRect = gaugeFill.rectTransform;
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.pivot = new Vector2(0.5f, 0.5f);
            fillRect.offsetMin = new Vector2(gaugePadding, gaugePadding);
            fillRect.offsetMax = new Vector2(-gaugePadding, -gaugePadding);

            // 绳长
            ropeText = CreateText(root, "Rope", rope);
            PlaceFromStyle(ropeText.rectTransform, rope);

            // 提示
            promptText = CreateText(root, "Prompt", prompt);
            PlaceFromStyle(promptText.rectTransform, prompt);

            // 伤害数字
            damageText = CreateText(root, "Damage", damage);
            PlaceFromStyle(damageText.rectTransform, damage);

            // 渔网状态（右上角）
            netText = CreateText(root, "Net", net);
            PlaceFromStyle(netText.rectTransform, net);

            // 已回收垃圾计数（右上角第二行）
            trashText = CreateText(root, "Trash", trash);
            PlaceFromStyle(trashText.rectTransform, trash);

            // 操作说明
            Text controlsText = CreateText(root, "Controls", controls);
            PlaceFromStyle(controlsText.rectTransform, controls);
        }

        private void Update()
        {
            if (damageTimer <= 0f || damageText == null)
            {
                return;
            }

            damageTimer -= Time.deltaTime;
            float alpha = Mathf.Clamp01(damageTimer / Mathf.Max(0.01f, damageFlashSeconds));
            Color color = damage.color;
            damageText.color = new Color(color.r, color.g, color.b, alpha);
        }

        /// <summary>底部那句「现在该做什么」。</summary>
        public void SetPrompt(string message)
        {
            if (promptText != null)
            {
                promptText.text = message;
            }
        }

        /// <summary>顶部状态：空闲 / 拉锯中 / 命中。</summary>
        public void SetState(string message)
        {
            if (stateText != null)
            {
                stateText.text = message;
            }
        }

        /// <summary>攻击槽填充。ratio 0~1。</summary>
        public void SetGauge(float ratio, Color color)
        {
            if (gaugeFill == null)
            {
                return;
            }

            gaugeFill.fillAmount = Mathf.Clamp01(ratio);
            gaugeFill.color = color;
        }

        /// <summary>绳长显示。绳子没有上限，所以只报当前长度。</summary>
        public void SetRopeInfo(float distance)
        {
            if (ropeText == null)
            {
                return;
            }

            if (distance <= 0.01f)
            {
                ropeText.text = string.Empty;
                return;
            }

            ropeText.color = rope.color;
            ropeText.text = $"绳长 {distance:0.0} m";
        }

        /// <summary>渔网状态：就绪 / 已定第一条边 / 冷却秒数。</summary>
        public void SetNetStatus(string message, bool ready)
        {
            if (netText == null)
            {
                return;
            }

            netText.text = message;
            netText.color = ready ? netReadyColor : netBusyColor;
        }

        /// <summary>已回收垃圾数量。开船压过去和渔网收的都算在这里。</summary>
        public void SetTrashCount(int count)
        {
            if (trashText != null)
            {
                trashText.text = $"已回收垃圾 {count}";
            }
        }

        /// <summary>伤害数字，淡出。</summary>
        public void FlashDamage(string message)
        {
            if (damageText == null)
            {
                return;
            }

            damageText.text = message;
            damageText.color = damage.color;
            damageTimer = damageFlashSeconds;
        }

        // ---------------- 建 UI 工具 ----------------

        private static void PlaceCentered(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        /// <summary>按 <see cref="HudTextStyle.anchor"/> 换算锚点与 pivot。九宫格锚点用同值当 pivot 最直观。</summary>
        private static void PlaceFromStyle(RectTransform rect, HudTextStyle style)
        {
            Vector2 anchor = AnchorToVector(style.anchor);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = style.anchoredPosition;
            rect.sizeDelta = style.sizeDelta;
        }

        private static Vector2 AnchorToVector(TextAnchor anchor)
        {
            switch (anchor)
            {
                case TextAnchor.UpperLeft: return new Vector2(0f, 1f);
                case TextAnchor.UpperCenter: return new Vector2(0.5f, 1f);
                case TextAnchor.UpperRight: return new Vector2(1f, 1f);
                case TextAnchor.MiddleLeft: return new Vector2(0f, 0.5f);
                case TextAnchor.MiddleCenter: return new Vector2(0.5f, 0.5f);
                case TextAnchor.MiddleRight: return new Vector2(1f, 0.5f);
                case TextAnchor.LowerLeft: return new Vector2(0f, 0f);
                case TextAnchor.LowerCenter: return new Vector2(0.5f, 0f);
                case TextAnchor.LowerRight: return new Vector2(1f, 0f);
                default: return new Vector2(0.5f, 0.5f);
            }
        }

        private static Text CreateText(Transform parent, string name, HudTextStyle style)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);

            Text text = go.AddComponent<Text>();
            text.font = ResolveFont();
            text.fontSize = style.fontSize;
            text.text = style.content;
            text.color = style.color;
            text.alignment = style.anchor;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.supportRichText = false;

            return text;
        }

        private static Image CreateImage(Transform parent, string name, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);

            Image image = go.AddComponent<Image>();
            image.sprite = ResolveSprite();
            image.color = color;
            image.raycastTarget = false;

            return image;
        }

        /// <summary>
        /// 中文字体：优先用系统字体（雅黑/黑体），内置 LegacyRuntime 没有汉字，会显示成方块。
        /// 这一步在编辑器里能过，打包后如果系统字体缺失会退回内置字体——原型阶段够用。
        /// </summary>
        private static Font ResolveFont()
        {
            if (cachedFont != null)
            {
                return cachedFont;
            }

            cachedFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei", "SimHei", "SimSun", "Arial" }, 28);

            if (cachedFont == null)
            {
                cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            return cachedFont;
        }

        /// <summary>纯白 4×4 贴图做成 Sprite，供进度条与底板使用。</summary>
        private static Sprite ResolveSprite()
        {
            if (cachedSprite != null)
            {
                return cachedSprite;
            }

            Texture2D texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[16];

            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = Color.white;
            }

            texture.SetPixels(pixels);
            texture.Apply();

            cachedSprite = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f));
            cachedSprite.name = "BoatHudWhite";

            return cachedSprite;
        }
    }
}
