using UnityEngine;
using UnityEngine.UI;

namespace Yujian.Prototype
{
    /// <summary>
    /// 开船战斗原型的 HUD（2026-12-03）。
    ///
    /// 全部运行时创建：不改场景、不引用任何预制体，删掉父物体即消失。
    /// UI 用 uGUI + 旧版 Text（项目铁律：不引入 TextMeshPro）。
    ///
    /// 显示四件事：准星、攻击槽、绳长、以及一句「现在该做什么」。
    /// 原型阶段「该做什么」比数值更重要——测试的人第一次玩，没人告诉他要点左键。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBoatHud : MonoBehaviour
    {
        private static Font cachedFont;
        private static Sprite cachedSprite;

        private Text promptText;
        private Text stateText;
        private Text damageText;
        private Text ropeText;
        private Text controlsText;
        private Image gaugeFill;
        private float damageTimer;

        /// <summary>
        /// 建一套 HUD。返回挂在自建 Canvas 上的组件。
        /// </summary>
        public static PrototypeBoatHud Create()
        {
            GameObject canvasObject = new GameObject("BoatHudCanvas", typeof(RectTransform));
            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;

            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;

            // CanvasScaler 会强制要有 GraphicRaycaster 才能收事件；本 HUD 全只读，不加更省
            PrototypeBoatHud hud = canvasObject.AddComponent<PrototypeBoatHud>();
            hud.Build(canvasObject.transform);
            return hud;
        }

        private void Build(Transform root)
        {
            // 准星
            Text crosshair = CreateText(root, "Crosshair", "+", 46, new Color(1f, 1f, 1f, 0.85f), TextAnchor.MiddleCenter);
            Place(crosshair.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 0f), new Vector2(80f, 80f));

            // 顶部状态
            stateText = CreateText(root, "State", "空闲", 34, new Color(1f, 0.9f, 0.6f), TextAnchor.UpperCenter);
            Place(stateText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(800f, 60f));

            // 攻击槽：底板 + 填充
            Image gaugeBack = CreateImage(root, "GaugeBack", new Color(0f, 0f, 0f, 0.55f));
            Place(gaugeBack.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -190f), new Vector2(520f, 28f));

            gaugeFill = CreateImage(gaugeBack.transform, "GaugeFill", new Color(0.4f, 1f, 0.55f));
            gaugeFill.type = Image.Type.Filled;
            gaugeFill.fillMethod = Image.FillMethod.Horizontal;
            gaugeFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            gaugeFill.fillAmount = 0f;
            Place(gaugeFill.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            gaugeFill.rectTransform.offsetMin = new Vector2(2f, 2f);
            gaugeFill.rectTransform.offsetMax = new Vector2(-2f, -2f);

            // 绳长
            ropeText = CreateText(root, "Rope", string.Empty, 22, new Color(1f, 1f, 1f, 0.75f), TextAnchor.MiddleCenter);
            Place(ropeText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -228f), new Vector2(520f, 30f));

            // 提示
            promptText = CreateText(root, "Prompt", "左键发射钩爪", 30, Color.white, TextAnchor.MiddleCenter);
            Place(promptText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -290f), new Vector2(980f, 80f));

            // 伤害数字
            damageText = CreateText(root, "Damage", string.Empty, 64, new Color(1f, 0.85f, 0.3f), TextAnchor.MiddleCenter);
            Place(damageText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 150f), new Vector2(700f, 120f));

            // 操作说明
            controlsText = CreateText(root, "Controls",
                "WASD 开船（AD 左右平移）   ·   鼠标 转向   ·   左键 发射钩爪 / 连点拉锯   ·   Esc 解锁鼠标",
                22, new Color(1f, 1f, 1f, 0.55f), TextAnchor.LowerCenter);
            Place(controlsText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 90f), new Vector2(1060f, 90f));
        }

        private void Update()
        {
            if (damageTimer <= 0f)
            {
                return;
            }

            damageTimer -= Time.deltaTime;
            float alpha = Mathf.Clamp01(damageTimer / 0.9f);
            Color color = damageText.color;
            damageText.color = new Color(color.r, color.g, color.b, alpha);
        }

        /// <summary>左下角那句「现在该做什么」。</summary>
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

        /// <summary>绳长显示。超过 70% 变红，对应「快崩断了」。</summary>
        public void SetRopeInfo(float distance, float maxLength)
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

            float danger = maxLength > 0f ? distance / maxLength : 0f;
            ropeText.color = danger > 0.7f
                ? new Color(1f, 0.45f, 0.35f, 0.95f)
                : new Color(1f, 1f, 1f, 0.7f);

            ropeText.text = $"绳长 {distance:0.0} / {maxLength:0}";
        }

        /// <summary>重击伤害数字，1 秒内淡出。</summary>
        public void FlashDamage(string message)
        {
            if (damageText == null)
            {
                return;
            }

            damageText.text = message;
            damageText.color = new Color(1f, 0.85f, 0.3f, 1f);
            damageTimer = 0.9f;
        }

        private static void Place(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size)
        {
            Place(rect, anchorMin, anchorMax, position, size, new Vector2(0.5f, 0.5f));
        }

        private static void Place(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 position,
            Vector2 size, Vector2 pivot)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static Text CreateText(Transform parent, string name, string content, int fontSize, Color color,
            TextAnchor anchor)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);

            Text text = go.AddComponent<Text>();
            text.font = ResolveFont();
            text.fontSize = fontSize;
            text.text = content;
            text.color = color;
            text.alignment = anchor;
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
