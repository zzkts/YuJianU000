using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Yujian.UI;

namespace Yujian.Prototype
{
    /// <summary>
    /// 出海成长（设计稿 Docs/屿见-出海成长两方案.md）的运行时弹窗：
    ///   · 三选一（方案 A 局内三选一 / 方案 B 船上工作台共用）：标题 + 摘要 + 最多 3 个选项 + 「确认」；
    ///   · 单按钮消息（方案 A 本趟结算）：标题 + 正文 + 确认标签按钮。
    ///
    /// 面板根物体是场景根级（不挂在任何场景物体下），战斗清场时不会被连带销毁；
    /// 关闭时整棵根物体 Destroy（编辑模式/测试下 DestroyImmediate）。
    ///
    /// UI 用 uGUI + 旧版 Text（项目铁律：不引入 TextMeshPro）；
    /// 按钮走运行时 <c>button.onClick.AddListener</c>，构建阶段不要求 EventSystem 存在。
    /// 面板是纯静态构建，没有 Update，运行期不产生每帧分配。
    /// </summary>
    public static class RunBuffPanel
    {
        // ---------------- 常量与配色 ----------------

        /// <summary>Canvas 层级：高于钩爪强化窗口 410 / 漂流瓶 420~430，低于战斗 HUD 500。</summary>
        private const int SortingOrder = 460;

        // 2026-12-21：选项按钮放大到两行描述（流派选择：第一行标题 + 第二行 immediately 生效效果）
        private const float ChoicePanelWidth = 1120f;
        private const float ChoicePanelHeight = 700f;
        private const float MessagePanelWidth = 760f;
        private const float MessagePanelHeight = 420f;

        private const float OptionHeight = 120f;
        private const float OptionGap = 14f;
        private const float OptionSideMargin = 48f;
        private const float ConfirmButtonWidth = 280f;
        private const float ConfirmButtonHeight = 72f;
        private const int MaxOptions = 3;

        private static readonly Color panelColor = new Color(0.08f, 0.09f, 0.12f, 0.94f);
        private static readonly Color titleColor = new Color(1f, 0.9f, 0.6f, 1f);
        private static readonly Color summaryColor = new Color(0.85f, 0.88f, 0.92f, 1f);
        private static readonly Color bodyColor = new Color(0.92f, 0.94f, 0.97f, 1f);
        private static readonly Color optionNormalColor = new Color(0.18f, 0.21f, 0.28f, 0.98f);
        private static readonly Color optionSelectedColor = new Color(0.78f, 0.58f, 0.2f, 1f);
        private static readonly Color confirmColor = new Color(0.36f, 0.27f, 0.11f, 0.98f);
        private static readonly Color confirmDisabledColor = new Color(0.2f, 0.21f, 0.24f, 0.8f);
        private static readonly Color confirmLabelReadyColor = new Color(1f, 0.95f, 0.8f, 1f);
        private static readonly Color confirmLabelDisabledColor = new Color(0.62f, 0.66f, 0.72f, 1f);

        // ---------------- 状态 ----------------

        private static Font cachedFont;
        private static GameObject root;

        /// <summary>当前选中的选项下标；-1 表示尚未选择。</summary>
        private static int selectedIndex = -1;

        /// <summary>当前面板是否还在接收点击（关闭/确认后置 false，防止同帧重复触发）。</summary>
        private static bool acceptingInput;

        private static Action<int> pendingOnPicked;
        private static Action pendingOnClosed;
        private static Action pendingOnConfirm;

        /// <summary>
        /// 当前是否有面板打开。直接以存活的根物体为准：
        /// 场景重载等外部销毁根物体后自动变为 false，不会留下过期的静态开关。
        /// </summary>
        public static bool IsOpen => root != null;

        // ---------------- 对外 API ----------------

        /// <summary>三选一：标题 + 三个选项按钮 + 「确认」。选中后点确认 → 关闭面板 → onPicked(index) → onClosed?.()。</summary>
        public static void ShowChoice(string title, IReadOnlyList<string> optionLabels, Action<int> onPicked, Action onClosed = null)
        {
            ShowChoiceWithSummary(title, string.Empty, optionLabels, onPicked, onClosed);
        }

        /// <summary>
        /// 三选一（带摘要）：标题 + 摘要文本 + 选项 + 确认。
        /// 供船上工作台显示「零件数 + 当前永久强化列表」用；摘要为空时布局自动上移。
        /// </summary>
        internal static void ShowChoiceWithSummary(string title, string summaryText, IReadOnlyList<string> optionLabels,
            Action<int> onPicked, Action onClosed = null)
        {
            // 已有面板先静默关掉（替换面板不触发旧面板的 onClosed），再开新的
            if (IsOpen)
            {
                CloseInternal(false);
            }

            selectedIndex = -1;
            pendingOnPicked = onPicked;
            pendingOnClosed = onClosed;
            pendingOnConfirm = null;
            acceptingInput = true;

            BuildChoicePanel(title, summaryText, optionLabels);
        }

        /// <summary>单按钮消息面板（方案 A 结算）：标题 + 正文 + 确认标签按钮。点确认 → 关闭 → onConfirm()。</summary>
        public static void ShowMessage(string title, string body, string confirmLabel, Action onConfirm)
        {
            // 已有面板先静默关掉（替换面板不触发旧面板的 onClosed），再开新的
            if (IsOpen)
            {
                CloseInternal(false);
            }

            selectedIndex = -1;
            pendingOnPicked = null;
            pendingOnClosed = null;
            pendingOnConfirm = onConfirm;
            acceptingInput = true;

            BuildMessagePanel(title, body, confirmLabel);
        }

        /// <summary>关闭当前面板（不触发 onPicked / onConfirm；若之前有 onClosed 则调用它）。没有打开时安全无操作。</summary>
        public static void Close()
        {
            CloseInternal(true);
        }

        /// <summary>
        /// 关闭面板的内部实现。invokeClosed 为 false 时只关面板与清状态，不调用旧面板注册的 onClosed
        /// （用于「旧面板被新面板替换」的场景，避免旧回调误改新面板的状态/光标）。
        /// 根物体被外部销毁后（例如场景重载），IsOpen 为 false，但这里仍会清掉残留回调。
        /// </summary>
        private static void CloseInternal(bool invokeClosed)
        {
            if (!IsOpen && !acceptingInput && pendingOnPicked == null &&
                pendingOnClosed == null && pendingOnConfirm == null)
            {
                return;
            }

            acceptingInput = false;

            // 先取走并清空回调，防止回调里重入 Show / Close 造成重复触发
            Action onClosed = pendingOnClosed;
            pendingOnClosed = null;
            pendingOnPicked = null;
            pendingOnConfirm = null;
            selectedIndex = -1;

            ClosePanelInternal();

            if (invokeClosed && onClosed != null)
            {
                onClosed();
            }
        }

        // ---------------- 按钮回调 ----------------

        /// <summary>点中某个选项：记录下标并刷新高亮 / 确认按钮可用态。</summary>
        private static void SelectOption(int index, List<Image> optionImages, Button confirmButton, Image confirmImage,
            Text confirmLabel)
        {
            if (!acceptingInput || !IsOpen)
            {
                return;
            }

            if (index < 0 || index >= optionImages.Count)
            {
                return;
            }

            selectedIndex = index;
            RefreshSelection(optionImages, confirmButton, confirmImage, confirmLabel);
        }

        /// <summary>三选一「确认」：未选择时无操作；否则关闭面板，依次回调 onPicked(index) 与 onClosed。</summary>
        private static void ConfirmChoice()
        {
            if (!acceptingInput || !IsOpen)
            {
                return;
            }

            int index = selectedIndex;

            // 还没选任何选项：点确认什么都不做（按钮本身此时也是禁用态）
            if (index < 0)
            {
                return;
            }

            acceptingInput = false;

            Action<int> onPicked = pendingOnPicked;
            Action onClosed = pendingOnClosed;

            pendingOnPicked = null;
            pendingOnClosed = null;
            pendingOnConfirm = null;
            selectedIndex = -1;

            // 确认路径：这里只关面板，不调用 onClosed；onClosed 在 onPicked 之后按约定手动调用
            ClosePanelInternal();

            if (onPicked != null)
            {
                onPicked(index);
            }

            if (onClosed != null)
            {
                onClosed();
            }
        }

        /// <summary>消息面板「确认」：关闭面板后回调 onConfirm。</summary>
        private static void ConfirmMessage()
        {
            if (!acceptingInput || !IsOpen)
            {
                return;
            }

            acceptingInput = false;

            Action onConfirm = pendingOnConfirm;
            Action onClosed = pendingOnClosed;

            pendingOnConfirm = null;
            pendingOnPicked = null;
            pendingOnClosed = null;
            selectedIndex = -1;

            ClosePanelInternal();

            if (onConfirm != null)
            {
                onConfirm();
            }

            if (onClosed != null)
            {
                onClosed();
            }
        }

        // ---------------- 关闭与销毁 ----------------

        /// <summary>把当前面板标记为关闭并销毁根物体（不触发任何回调）。</summary>
        private static void ClosePanelInternal()
        {
            acceptingInput = false;
            DestroyRoot();
        }

        private static void DestroyRoot()
        {
            GameObject toDestroy = root;
            root = null;

            if (toDestroy == null)
            {
                return;
            }

            // 先隐藏：Destroy 在运行期要等到帧尾才真正移除，先隐藏避免旧面板残留一帧
            toDestroy.SetActive(false);

            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(toDestroy);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(toDestroy);
            }
        }

        // ---------------- 构建：三选一面板 ----------------

        private static void BuildChoicePanel(string title, string summaryText, IReadOnlyList<string> optionLabels)
        {
            GameObject rootObject = CreateCanvasRoot();
            root = rootObject;

            GameObject panelObject = CreatePanel(rootObject.transform, "Panel", ChoicePanelWidth, ChoicePanelHeight);

            // 标题
            Text titleText = CreateText(panelObject.transform, "Title",
                new Vector2(24f, -66f), new Vector2(-24f, -14f), 28, TextAnchor.MiddleCenter, titleColor);
            titleText.text = title ?? string.Empty;

            bool hasSummary = !string.IsNullOrEmpty(summaryText);

            if (hasSummary)
            {
                // 摘要：工作台的零件数与当前永久强化列表，多行左对齐
                Text summaryBlock = CreateText(panelObject.transform, "Summary",
                    new Vector2(44f, -186f), new Vector2(-44f, -74f), 20, TextAnchor.UpperLeft, summaryColor);
                summaryBlock.text = summaryText;
            }

            // 三选一「确认」按钮（先建，方便选项按钮闭包直接引用）
            float confirmTop = -ChoicePanelHeight + 16f + ConfirmButtonHeight;
            BuildActionButton(
                panelObject.transform, "Confirm", "确认",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(-ConfirmButtonWidth * 0.5f, confirmTop - ConfirmButtonHeight),
                new Vector2(ConfirmButtonWidth * 0.5f, confirmTop),
                confirmColor, 24, ConfirmChoice,
                out Button confirmButton, out Image confirmImage, out Text confirmLabel);

            // 选项区起点：有摘要时紧贴摘要下方；无摘要时在标题与确认按钮之间垂直居中
            float optionsTop;

            if (hasSummary)
            {
                optionsTop = -198f;
            }
            else
            {
                // 标题底 -66 到确认按钮顶之间的可用高度里，把三个选项块垂直居中
                float available = (-66f) - (-(ChoicePanelHeight - 16f - ConfirmButtonHeight));
                float blockHeight = MaxOptions * OptionHeight + (MaxOptions - 1) * OptionGap;
                optionsTop = -66f - (available - blockHeight) * 0.5f;
            }

            int optionCount = optionLabels != null ? Mathf.Min(optionLabels.Count, MaxOptions) : 0;
            List<Image> optionImages = new List<Image>(optionCount);

            for (int i = 0; i < optionCount; i++)
            {
                int captured = i;
                float top = optionsTop - i * (OptionHeight + OptionGap);
                string labelText = optionLabels[i] ?? string.Empty;

                BuildActionButton(
                    panelObject.transform, "Option" + (i + 1), labelText,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(OptionSideMargin, top - OptionHeight),
                    new Vector2(-OptionSideMargin, top),
                    optionNormalColor, 21,
                    () => SelectOption(captured, optionImages, confirmButton, confirmImage, confirmLabel),
                    out Button optionButton, out Image optionImage, out Text optionLabel);

                // 两行描述的选项用左对齐，读起来比居中自然
                if (optionLabel != null)
                {
                    optionLabel.alignment = TextAnchor.MiddleLeft;
                }

                if (optionImage != null)
                {
                    optionImages.Add(optionImage);
                }
            }

            // 初始状态：无选中，确认按钮灰掉且不可点
            RefreshSelection(optionImages, confirmButton, confirmImage, confirmLabel);
        }

        /// <summary>刷新选项高亮与确认按钮可用态。</summary>
        private static void RefreshSelection(List<Image> optionImages, Button confirmButton, Image confirmImage,
            Text confirmLabel)
        {
            for (int i = 0; i < optionImages.Count; i++)
            {
                Image image = optionImages[i];

                if (image != null)
                {
                    image.color = i == selectedIndex ? optionSelectedColor : optionNormalColor;
                }
            }

            bool ready = selectedIndex >= 0 && selectedIndex < optionImages.Count;

            if (confirmButton != null)
            {
                confirmButton.interactable = ready;
            }

            if (confirmImage != null)
            {
                confirmImage.color = ready ? confirmColor : confirmDisabledColor;
            }

            if (confirmLabel != null)
            {
                confirmLabel.color = ready ? confirmLabelReadyColor : confirmLabelDisabledColor;
            }
        }

        // ---------------- 构建：消息面板 ----------------

        private static void BuildMessagePanel(string title, string body, string confirmLabel)
        {
            GameObject rootObject = CreateCanvasRoot();
            root = rootObject;

            GameObject panelObject = CreatePanel(rootObject.transform, "Panel", MessagePanelWidth, MessagePanelHeight);

            // 标题
            Text titleText = CreateText(panelObject.transform, "Title",
                new Vector2(24f, -66f), new Vector2(-24f, -14f), 30, TextAnchor.MiddleCenter, titleColor);
            titleText.text = title ?? string.Empty;

            // 正文：支持多行（\n），自动换行，超出也不裁剪
            Text bodyText = CreateText(panelObject.transform, "Body",
                new Vector2(44f, -288f), new Vector2(-44f, -78f), 22, TextAnchor.UpperLeft, bodyColor);
            bodyText.text = body ?? string.Empty;

            string label = string.IsNullOrEmpty(confirmLabel) ? "确认" : confirmLabel;
            float confirmTop = -MessagePanelHeight + 24f + ConfirmButtonHeight; // -324

            BuildActionButton(
                panelObject.transform, "Confirm", label,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(-ConfirmButtonWidth * 0.5f, confirmTop - ConfirmButtonHeight),
                new Vector2(ConfirmButtonWidth * 0.5f, confirmTop),
                confirmColor, 24, ConfirmMessage,
                out Button confirmButton, out Image confirmImage, out Text confirmText);

            // 消息面板的确认按钮始终可用
            if (confirmButton != null)
            {
                confirmButton.interactable = true;
            }

            if (confirmImage != null)
            {
                confirmImage.color = confirmColor;
            }

            if (confirmText != null)
            {
                confirmText.color = confirmLabelReadyColor;
            }
        }

        // ---------------- 建 UI 工具 ----------------

        /// <summary>运行时根 Canvas：ScreenSpaceOverlay + CanvasScaler(1920×1080, match 0.5) + GraphicRaycaster。</summary>
        private static GameObject CreateCanvasRoot()
        {
            GameObject rootObject = new GameObject("RunBuffPanelRoot",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

            Canvas canvas = rootObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;

            CanvasScaler scaler = rootObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            return rootObject;
        }

        /// <summary>居中面板底图（圆角九宫格，不接收射线，只有按钮接收射线）。</summary>
        private static GameObject CreatePanel(Transform parent, string name, float width, float height)
        {
            GameObject panelObject = new GameObject(name, typeof(RectTransform), typeof(Image));
            panelObject.transform.SetParent(parent, false);

            RectTransform panelRect = panelObject.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;
            panelRect.sizeDelta = new Vector2(width, height);

            Image panelImage = panelObject.GetComponent<Image>();
            panelImage.sprite = RuntimeUISprite.RoundedPanel;
            panelImage.type = Image.Type.Sliced;
            panelImage.color = panelColor;
            panelImage.raycastTarget = false;

            return panelObject;
        }

        /// <summary>
        /// 建一个可点击按钮：圆角底图（RuntimeUISprite）+ 居中文字。
        /// 按钮 Image 开 raycastTarget，文字关掉——点文字时射线穿透到按钮本体。
        /// 锚点/偏移由调用方给出，可做横向拉伸（选项）或定宽居中（确认）。
        /// </summary>
        private static Button BuildActionButton(Transform parent, string name, string text,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 offsetMin, Vector2 offsetMax,
            Color baseColor, int fontSize, UnityAction onClick,
            out Button button, out Image image, out Text label)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;

            if (rect.rect.width <= 1f || rect.rect.height <= 1f)
            {
                Debug.LogError($"[RunBuffPanel] 按钮「{name}」的矩形是 {rect.rect.size}，" +
                               "宽或高不为正，不会显示。检查 offsetMin / offsetMax 的 Y 是否写反。", go);
            }

            image = go.GetComponent<Image>();
            image.sprite = RuntimeUISprite.RoundedPanel;
            image.type = Image.Type.Sliced;
            image.color = baseColor;
            image.raycastTarget = true;

            button = go.GetComponent<Button>();
            button.targetGraphic = image;

            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.95f, 0.84f, 1f);
            colors.pressedColor = new Color(0.82f, 0.78f, 0.68f, 1f);
            colors.selectedColor = Color.white;
            // 禁用态颜色统一由 RefreshSelection 手动写 image.color / label.color 控制；
            // ColorBlock 的 disabledColor 用白色做乘法单位元，避免二次压暗 [PLACEHOLDER]
            colors.disabledColor = Color.white;
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            label = CreateButtonLabel(go.transform, text, fontSize);

            if (onClick != null)
            {
                button.onClick.AddListener(onClick);
            }

            return button;
        }

        private static Text CreateButtonLabel(Transform parent, string text, int fontSize)
        {
            GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelObject.transform.SetParent(parent, false);

            RectTransform labelRect = labelObject.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(16f, 6f);
            labelRect.offsetMax = new Vector2(-16f, -6f);

            Text label = labelObject.GetComponent<Text>();
            label.font = ResolveFont();
            label.fontSize = fontSize;
            label.text = text ?? string.Empty;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.raycastTarget = false;
            label.supportRichText = true;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;

            return label;
        }

        /// <summary>
        /// 在面板顶部锚点下建一块文字：offsetMin 的 Y 是底边、offsetMax 的 Y 是顶边（都比 0 小，底边更负）。
        /// 写反会得到负高度，Text 静默不渲染，所以这里加一条矩形检查。
        /// </summary>
        private static Text CreateText(Transform parent, string name, Vector2 offsetMin, Vector2 offsetMax,
            int size, TextAnchor alignment, Color color)
        {
            GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(Text));
            textObject.transform.SetParent(parent, false);

            RectTransform rect = textObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;

            if (rect.rect.width <= 1f || rect.rect.height <= 1f)
            {
                Debug.LogError($"[RunBuffPanel] 文本「{name}」的矩形是 {rect.rect.size}，" +
                               "宽或高不为正，不会显示。检查 offsetMin / offsetMax 的 Y 是否写反。", textObject);
            }

            Text text = textObject.GetComponent<Text>();
            text.font = ResolveFont();
            text.fontSize = size;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;

            return text;
        }

        /// <summary>
        /// 中文字体：优先用系统字体（雅黑/黑体），内置 LegacyRuntime 没有汉字，会显示成方块。
        /// 与 PrototypeBoatHud.ResolveFont 保持同一策略。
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
    }
}
