using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Yujian.UI;

namespace Yujian.Prototype
{
    /// <summary>
    /// 漂流瓶的开发者面板（2026-12-08）。
    ///
    /// 需求：「按下 F1 后开启调试面板，需要能够直接刷新一个漂流瓶，能够选择普通的或是特殊的」。
    ///
    /// 操作：
    ///   1 → 刷一个普通瓶
    ///   2 → 刷一个特殊瓶
    ///   3 → 清掉现在漂浮的所有瓶子
    ///   F1 → 开关面板
    ///
    /// 只在编辑器里生效（`#if UNITY_EDITOR` 包裹不了组件本身，所以在运行时判断
    /// <see cref="Application.isEditor"/> 决定是否响应 F1），避免带进正式包被玩家按出来。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBottleDevPanel : MonoBehaviour
    {
        [Header("开关")]
        [SerializeField] private Key toggleKey = Key.F1;

        [Tooltip("正式包里是否也允许 F1。默认关：调试面板不该出现在玩家手里")]
        [SerializeField] private bool allowInBuild = false;

        [Header("样式")]
        [SerializeField] private Color panelColor = new Color(0.05f, 0.06f, 0.08f, 0.94f);
        [SerializeField] private Color accentColor = new Color(1f, 0.62f, 0.35f);
        [SerializeField] private Color dimColor = new Color(0.62f, 0.66f, 0.72f);

        private PrototypeBottleSystem system;

        private GameObject canvasRoot;
        private Text bodyText;
        private bool built;
        private bool visible;

        public bool IsVisible => visible;

        private void Awake()
        {
            system = GetComponent<PrototypeBottleSystem>();

            if (system == null)
            {
                system = FindFirstObjectByType<PrototypeBottleSystem>(FindObjectsInactive.Include);
            }
        }

        private void Update()
        {
            if (!allowInBuild && !Application.isEditor)
            {
                return;
            }

            Keyboard keyboard = Keyboard.current;

            if (keyboard == null)
            {
                return;
            }

            if (keyboard[toggleKey].wasPressedThisFrame)
            {
                Toggle();
            }

            if (!visible)
            {
                return;
            }

            if (keyboard.digit1Key.wasPressedThisFrame)
            {
                Spawn(BottleKind.Normal);
            }

            if (keyboard.digit2Key.wasPressedThisFrame)
            {
                Spawn(BottleKind.Special);
            }

            if (keyboard.digit3Key.wasPressedThisFrame && system != null)
            {
                system.ClearAll("开发者面板");
                Refresh();
            }

            if (keyboard.digit4Key.wasPressedThisFrame)
            {
                ShowPictureDemo();
            }
        }

        public void Toggle()
        {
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

        /// <summary>刷一个指定种类的瓶子。返回是否成功（上限、依赖缺失都会失败）。</summary>
        public bool Spawn(BottleKind kind)
        {
            if (system == null)
            {
                Debug.LogWarning("[BottleDev] 找不到 PrototypeBottleSystem，刷不出瓶子。", this);
                return false;
            }

            bool spawned = system.TrySpawn($"开发者面板：{kind}", kind);

            if (!spawned)
            {
                Debug.LogWarning("[BottleDev] 生成失败：可能已经到屏幕上限，或场景依赖缺失。", this);
            }

            Refresh();
            return spawned;
        }

        /// <summary>
        /// 原型演示：直接拿 Assets/Resources/Pictures 里的 11.png / 22.png 拼一份内容给弹窗，
        /// 只为看两张图并排的效果。图片是 Default 导入类型，所以这里在运行时 Sprite.Create，
        /// 不需要改导入设置，也不生成任何资产。
        /// </summary>
        public void ShowPictureDemo()
        {
            PrototypeBottleIntroUI intro = FindFirstObjectByType<PrototypeBottleIntroUI>(
                FindObjectsInactive.Include);

            if (intro == null)
            {
                Debug.LogWarning("[BottleDev] 场景里没有介绍界面，先运行一次漂流瓶系统让它补挂。", this);
                return;
            }

            Sprite one = LoadSprite("Pictures/1");
            Sprite two = LoadSprite("Pictures/2");
            Sprite three = LoadSprite("Pictures/3");

            if (one == null && two == null && three == null)
            {
                Debug.LogWarning("[BottleDev] Resources/Pictures 下没有 1 / 2 / 3，无法演示。", this);
                return;
            }

            BottleContentData demo = ScriptableObject.CreateInstance<BottleContentData>();
            demo.Initialize(BottleKind.Special, one, "三张残页",
                "瓶子里塞着三张残页：一张画着岛屿轮廓，一张是写到一半的信，还有一张只剩几行账目。\n拼起来像是有人在这里住过。",
                new[] { "沉船", "家书" });
            demo.SetImages(new[] { one, two, three });

            intro.Show(demo, BottleKind.Special, "演示：三张图并排（原型）");
        }

        private static Sprite LoadSprite(string resourcePath)
        {
            Texture2D texture = Resources.Load<Texture2D>(resourcePath);

            if (texture == null)
            {
                return null;
            }

            return Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), 100f);
        }

        private void Refresh()
        {
            if (bodyText == null)
            {
                return;
            }

            string accent = ColorUtility.ToHtmlStringRGB(accentColor);
            string dim = ColorUtility.ToHtmlStringRGB(dimColor);

            int alive = system != null ? system.AliveCount : 0;

            PrototypeBottleIntroUI intro = FindFirstObjectByType<PrototypeBottleIntroUI>(
                FindObjectsInactive.Include);

            string introLine = intro != null
                ? $"<color=#{dim}>界面</color> {intro.name}　<color=#{dim}>放大</color> " +
                  $"{intro.ZoomTargetSize.x:0}×{intro.ZoomTargetSize.y:0}\n"
                : $"<color=#{dim}>界面：未找到</color>\n";

            bodyText.text =
                $"<b>漂流瓶 · 开发者面板</b>\n\n" +
                $"<color=#{dim}>屏幕上</color> <color=#{accent}>{alive}</color> <color=#{dim}>个</color>\n" +
                introLine + "\n" +
                $"[<b>1</b>] 刷一个普通瓶\n" +
                $"[<b>2</b>] 刷一个特殊瓶\n" +
                $"[<b>3</b>] 清掉全部\n" +
                $"[<b>4</b>] 看图片演示（Pictures 1 / 2 / 3）\n\n" +
                $"<color=#{dim}>F1 关闭</color>";
        }

        private void Build()
        {
            if (built)
            {
                return;
            }

            built = true;

            canvasRoot = new GameObject("BottleDevCanvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

            canvasRoot.transform.SetParent(transform, false);

            Canvas canvas = canvasRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 430;

            CanvasScaler scaler = canvasRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            GameObject panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(canvasRoot.transform, false);

            RectTransform panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0f, 1f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 1f);
            panelRect.anchoredPosition = new Vector2(24f, -24f);
            panelRect.sizeDelta = new Vector2(360f, 300f);

            Image panelImage = panel.GetComponent<Image>();
            panelImage.sprite = RuntimeUISprite.RoundedPanel;
            panelImage.type = Image.Type.Sliced;
            panelImage.color = panelColor;
            panelImage.raycastTarget = false;

            GameObject textObject = new GameObject("Body", typeof(RectTransform), typeof(Text));
            textObject.transform.SetParent(panel.transform, false);

            RectTransform rect = textObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.offsetMin = new Vector2(18f, -282f);
            rect.offsetMax = new Vector2(-18f, -16f);

            bodyText = textObject.GetComponent<Text>();
            bodyText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            bodyText.fontSize = 17;
            bodyText.alignment = TextAnchor.UpperLeft;
            bodyText.color = Color.white;
            bodyText.raycastTarget = false;
            bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bodyText.verticalOverflow = VerticalWrapMode.Overflow;

            canvasRoot.SetActive(false);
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
