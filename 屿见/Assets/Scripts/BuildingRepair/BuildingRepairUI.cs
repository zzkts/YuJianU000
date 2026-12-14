using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Yujian.BuildingRepair
{
    /// <summary>
    /// 建筑修复全屏界面（2026-12-12，原型）。
    ///
    /// 结构：左「建筑参照」、中「2D 目标图」、下「部位栏」，右上返回，下中撤销/重做/确认。
    /// 判定：确认时比对「已放置 ID 集合」与「定义里的 ID 集合」，不建槽位表（按用户口径）。
    /// 进度：已放置顺序存在 <see cref="BuildingRepairSite"/> 上，关掉再开还在。
    /// </summary>
    [DisallowMultipleComponent]
    public class BuildingRepairUI : MonoBehaviour
    {
        public static BuildingRepairUI Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance.canvas != null && Instance.canvas.gameObject.activeSelf;

        public Canvas Canvas => canvas;

        [SerializeField] private int sortingOrder = 300;
        [SerializeField] private Vector2 referenceResolution = new Vector2(1920f, 1080f);

        private Canvas canvas;
        private RectTransform root;
        private RectTransform targetRect;
        private RectTransform partsRow;
        private Image blueprintImage;
        private Text targetHint;
        private Text statusText;
        private Button undoButton;
        private Button redoButton;

        private BuildingRepairSite site;
        private BuildingRepairDefinition definition;

        private readonly List<PartCard> cards = new List<PartCard>();
        private readonly Dictionary<string, PartCard> cardsById = new Dictionary<string, PartCard>();
        private readonly List<string> placedOrder = new List<string>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            Build();
            canvas.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        // ---------------- 开关 ----------------

        public void Open(BuildingRepairSite repairSite, BuildingRepairDefinition def)
        {
            if (repairSite == null || def == null)
            {
                return;
            }

            site = repairSite;
            definition = def;

            BuildCards(def);

            placedOrder.Clear();
            placedOrder.AddRange(site.PlacedOrder);

            if (blueprintImage != null)
            {
                blueprintImage.sprite = def.blueprint;
                blueprintImage.enabled = def.blueprint != null;
            }

            if (targetHint != null)
            {
                targetHint.gameObject.SetActive(def.blueprint == null);
            }

            canvas.gameObject.SetActive(true);
            canvas.transform.SetAsLastSibling();

            SyncFromProgress();
            RefreshStatus("把部件拖到中间的图上");
        }

        public void Close()
        {
            if (canvas != null)
            {
                canvas.gameObject.SetActive(false);
            }
        }

        // ---------------- 拖动落点 ----------------

        /// <summary>松手时调用：落在目标图内就摆放，否则回弹到部位栏。</summary>
        internal void HandleDrop(PartCard card, Vector2 screenPosition)
        {
            if (card == null || card.Placed)
            {
                return;
            }

            bool inside = RectTransformUtility.RectangleContainsScreenPoint(targetRect, screenPosition, null);

            if (!inside)
            {
                card.ReturnToRow();
                return;
            }

            PlacePart(card.Id);
            site.RedoStack.Clear();
            RefreshStatus($"已放置 {placedOrder.Count}/{definition.parts.Count}");
        }

        private void PlacePart(string partId)
        {
            if (placedOrder.Contains(partId))
            {
                return;
            }

            if (!cardsById.TryGetValue(partId, out PartCard card))
            {
                return;
            }

            placedOrder.Add(partId);
            site.PlacedOrder.Clear();
            site.PlacedOrder.AddRange(placedOrder);

            card.PlaceInto(targetRect, FindPart(partId));
            SortPlacedLayers();
            RefreshButtons();
        }

        /// <summary>按 layer 从小到大重排已放置的部件：数字大的盖在上面（线稿2 盖线稿1）。</summary>
        private void SortPlacedLayers()
        {
            List<PartCard> placed = new List<PartCard>();

            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i] != null && cards[i].Placed)
                {
                    placed.Add(cards[i]);
                }
            }

            placed.Sort((a, b) => a.Layer.CompareTo(b.Layer));

            // 第 0 个兄弟是蓝图底图，部件从 1 开始排
            for (int i = 0; i < placed.Count; i++)
            {
                placed[i].transform.SetSiblingIndex(i + 1);
            }
        }

        private void Undo()
        {
            if (placedOrder.Count == 0)
            {
                RefreshStatus("没有可撤销的操作");
                return;
            }

            string last = placedOrder[placedOrder.Count - 1];
            placedOrder.RemoveAt(placedOrder.Count - 1);

            if (cardsById.TryGetValue(last, out PartCard card))
            {
                card.ReturnToRow();
            }

            site.PlacedOrder.Clear();
            site.PlacedOrder.AddRange(placedOrder);
            site.RedoStack.Push(last);

            RefreshButtons();
            RefreshStatus($"已撤销：{DisplayNameOf(last)}");
        }

        private void Redo()
        {
            if (site.RedoStack.Count == 0)
            {
                RefreshStatus("没有可重做的操作");
                return;
            }

            string id = site.RedoStack.Pop();

            if (placedOrder.Contains(id))
            {
                RefreshButtons();
                return;
            }

            placedOrder.Add(id);
            site.PlacedOrder.Clear();
            site.PlacedOrder.AddRange(placedOrder);

            if (cardsById.TryGetValue(id, out PartCard card))
            {
                card.PlaceInto(targetRect, FindPart(id));
            }

            RefreshButtons();
            RefreshStatus($"已重做：{DisplayNameOf(id)}");
        }

        // ---------------- 确认 ----------------

        private void Confirm()
        {
            if (definition == null || site == null)
            {
                return;
            }

            // 集合相等：不多、不少、不重复（同一栋楼里 ID 唯一，见 BuildingRepairDefinition.IsValid）
            HashSet<string> required = new HashSet<string>();
            for (int i = 0; i < definition.parts.Count; i++)
            {
                required.Add(definition.parts[i].id);
            }

            HashSet<string> placed = new HashSet<string>(placedOrder);

            bool same = required.Count == placed.Count && required.SetEquals(placed);

            if (!same)
            {
                List<string> missing = new List<string>();

                foreach (string id in required)
                {
                    if (!placed.Contains(id))
                    {
                        missing.Add(DisplayNameOf(id));
                    }
                }

                RefreshStatus(missing.Count > 0
                    ? "修复有误：还缺 " + string.Join("、", missing)
                    : "修复有误：有不该出现的部件");

                return;
            }

            site.MarkRepaired();
            RefreshStatus("修复完成！");
            Close();
        }

        // ---------------- 进度与状态 ----------------

        private void SyncFromProgress()
        {
            for (int i = 0; i < placedOrder.Count; i++)
            {
                if (cardsById.TryGetValue(placedOrder[i], out PartCard card))
                {
                    card.PlaceInto(targetRect, FindPart(placedOrder[i]));
                }
            }

            RefreshButtons();
        }

        private void RefreshButtons()
        {
            if (undoButton != null)
            {
                undoButton.interactable = placedOrder.Count > 0;
            }

            if (redoButton != null)
            {
                redoButton.interactable = site != null && site.RedoStack.Count > 0;
            }
        }

        private void RefreshStatus(string message)
        {
            if (statusText != null)
            {
                statusText.text = message;
            }
        }

        private BuildingPartEntry FindPart(string id)
        {
            for (int i = 0; i < definition.parts.Count; i++)
            {
                if (definition.parts[i].id == id)
                {
                    return definition.parts[i];
                }
            }

            return null;
        }

        private string DisplayNameOf(string id)
        {
            BuildingPartEntry part = FindPart(id);
            return part != null ? part.displayName : id;
        }

        // ---------------- 建 UI ----------------

        private void BuildCards(BuildingRepairDefinition def)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i] != null)
                {
                    Destroy(cards[i].gameObject);
                }
            }

            cards.Clear();
            cardsById.Clear();

            float spacing = 232f;
            float startX = -spacing * (def.parts.Count - 1) * 0.5f;

            for (int i = 0; i < def.parts.Count; i++)
            {
                BuildingPartEntry part = def.parts[i];
                PartCard card = PartCard.Create(partsRow, part, this);
                card.Rect.anchoredPosition = new Vector2(startX + spacing * i, 0f);
                card.RowPosition = card.Rect.anchoredPosition;
                cards.Add(card);
                cardsById[part.id] = card;
            }
        }

        private void Build()
        {
            GameObject canvasObject = new GameObject("BuildingRepairCanvas", typeof(RectTransform));
            canvasObject.transform.SetParent(transform, false);

            canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;

            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = referenceResolution;
            scaler.matchWidthOrHeight = 0.5f;

            canvasObject.AddComponent<GraphicRaycaster>();

            root = canvasObject.transform as RectTransform;
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;

            // 全屏底：不透明，盖住 3D 场景（用户要求 2D 全屏）
            Image backdrop = CreateImage(root, "Backdrop", new Color(0.06f, 0.07f, 0.09f, 0.98f));
            Stretch(backdrop.rectTransform);

            // 标题
            Text title = CreateText(root, "Title", 34, TextAnchor.MiddleLeft, Color.white);
            title.text = "建筑修复";
            Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -36f), new Vector2(600f, 48f));

            // 返回（右上）
            Button back = CreateButton(root, "返回", new Vector2(148f, 48f), new Color(0.24f, 0.26f, 0.3f, 1f));
            Place(back.transform as RectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-48f, -36f), new Vector2(148f, 48f));
            back.onClick.AddListener(Close);

            // 左侧：建筑参照
            Image refPanel = CreateImage(root, "ReferencePanel", new Color(0.12f, 0.13f, 0.16f, 1f));
            Place(refPanel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(48f, 40f), new Vector2(380f, 620f));

            Text refTitle = CreateText(refPanel.transform, "ReferenceTitle", 26, TextAnchor.UpperLeft, new Color(1f, 0.9f, 0.7f));
            refTitle.text = "建筑参照";
            Place(refTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -24f), new Vector2(330f, 36f));

            Text refBody = CreateText(refPanel.transform, "ReferenceBody", 22, TextAnchor.UpperLeft, new Color(0.85f, 0.87f, 0.9f));
            Place(refBody.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -76f), new Vector2(330f, 480f));
            refBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            refBody.verticalOverflow = VerticalWrapMode.Overflow;

            // 中间：2D 目标图
            Image target = CreateImage(root, "TargetImage", new Color(0.16f, 0.17f, 0.2f, 1f));
            targetRect = target.rectTransform;
            // 目标区必须和图片同比例（2048×1152 = 16:9），否则蓝图和放置图都会被拉伸
            Place(targetRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(180f, 140f), new Vector2(1200f, 675f));

            blueprintImage = CreateImage(targetRect, "Blueprint", Color.white);
            Stretch(blueprintImage.rectTransform);
            blueprintImage.preserveAspect = true;
            blueprintImage.enabled = false;

            targetHint = CreateText(targetRect, "Hint", 24, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.35f));
            targetHint.text = "把部件拖到这里";
            Stretch(targetHint.rectTransform);

            // 底部：部位栏
            Image row = CreateImage(root, "PartsRow", new Color(0.12f, 0.13f, 0.16f, 1f));
            partsRow = row.rectTransform;
            Place(partsRow, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(60f, 150f), new Vector2(1400f, 170f));

            // 按钮：撤销 / 重做 / 确认
            undoButton = CreateButton(root, "撤销", new Vector2(140f, 52f), new Color(0.24f, 0.26f, 0.3f, 1f));
            Place(undoButton.transform as RectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-260f, 84f), new Vector2(140f, 52f));
            undoButton.onClick.AddListener(Undo);

            redoButton = CreateButton(root, "重做", new Vector2(140f, 52f), new Color(0.24f, 0.26f, 0.3f, 1f));
            Place(redoButton.transform as RectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-90f, 84f), new Vector2(140f, 52f));
            redoButton.onClick.AddListener(Redo);

            Button confirm = CreateButton(root, "确认修复", new Vector2(180f, 52f), new Color(0.36f, 0.6f, 0.42f, 1f));
            Place(confirm.transform as RectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(120f, 84f), new Vector2(180f, 52f));
            confirm.onClick.AddListener(Confirm);

            // 状态栏
            statusText = CreateText(root, "Status", 24, TextAnchor.MiddleCenter, new Color(1f, 0.92f, 0.7f));
            Place(statusText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(900f, 36f));
        }

        // ---------------- 建 UI 工具 ----------------

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void Place(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 anchoredPosition, Vector2 size)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = new Vector2(
                Mathf.Approximately(anchorMin.x, anchorMax.x) ? anchorMin.x : 0.5f,
                Mathf.Approximately(anchorMin.y, anchorMax.y) ? anchorMin.y : 0.5f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
        }

        private static Image CreateImage(Transform parent, string name, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);

            Image image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static Text CreateText(Transform parent, string name, int size, TextAnchor anchor, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);

            Text text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.alignment = anchor;
            text.color = color;
            text.raycastTarget = false;
            text.supportRichText = false;
            return text;
        }

        private static Button CreateButton(Transform parent, string label, Vector2 size, Color color)
        {
            GameObject go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            Image image = go.GetComponent<Image>();
            image.color = color;

            Button button = go.GetComponent<Button>();
            button.targetGraphic = image;

            Text text = CreateText(go.transform, "Label", 24, TextAnchor.MiddleCenter, Color.white);
            text.text = label;
            Stretch(text.rectTransform);

            (go.transform as RectTransform).sizeDelta = size;
            return button;
        }
    }

    /// <summary>可拖拽的部位卡片。落点由 <see cref="BuildingRepairUI.HandleDrop"/> 决定。</summary>
    public class PartCard : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public string Id { get; private set; }
        public int Layer { get; private set; }
        public bool Placed { get; private set; }
        public RectTransform Rect { get; private set; }
        public Vector2 RowPosition { get; set; }

        private BuildingRepairUI ui;
        private Canvas canvas;
        private BuildingPartEntry part;
        private Image image;
        private Text label;
        private RectTransform rowParent;

        public static PartCard Create(RectTransform parent, BuildingPartEntry entry, BuildingRepairUI owner)
        {
            GameObject go = new GameObject("Part_" + entry.id, typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            go.transform.SetParent(parent, false);

            PartCard card = go.AddComponent<PartCard>();
            card.ui = owner;
            card.part = entry;
            card.Id = entry.id;
            card.Layer = entry.layer;
            card.Rect = go.transform as RectTransform;
            card.Rect.sizeDelta = new Vector2(200f, 140f);
            // 锚点/轴心统一成中心：拖动时会临时挂到 Canvas 下，
            // 只有锚点一致，ScreenPointToLocalPointInRectangle 算出来的坐标才对得上
            card.Rect.anchorMin = new Vector2(0.5f, 0.5f);
            card.Rect.anchorMax = new Vector2(0.5f, 0.5f);
            card.Rect.pivot = new Vector2(0.5f, 0.5f);

            card.image = go.GetComponent<Image>();

            if (entry.sprite != null)
            {
                card.image.sprite = entry.sprite;
                card.image.color = Color.white;
                card.image.preserveAspect = true;
            }
            else
            {
                card.image.color = entry.color;
            }

            // 文字必须是子物体：同一个物体只能挂一个 Graphic（Image 和 Text 都是 Graphic）
            GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelObject.transform.SetParent(go.transform, false);

            card.label = labelObject.GetComponent<Text>();
            card.label.text = entry.displayName;
            card.label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            card.label.fontSize = 22;
            card.label.alignment = TextAnchor.LowerCenter;
            card.label.color = Color.white;
            card.label.raycastTarget = false;
            card.label.rectTransform.anchorMin = Vector2.zero;
            card.label.rectTransform.anchorMax = Vector2.one;
            card.label.rectTransform.offsetMin = new Vector2(0f, 10f);
            card.label.rectTransform.offsetMax = new Vector2(0f, -10f);

            card.rowParent = parent;
            card.canvas = owner.Canvas;

            return card;
        }

        public void PlaceInto(RectTransform target, BuildingPartEntry entry)
        {
            Placed = true;
            transform.SetParent(target, false);

            if (entry != null && entry.overlay != null)
            {
                // 放上去展示"切下来的那块"；图标只在部位栏里用
                image.sprite = entry.overlay;
                image.preserveAspect = false;
            }

            if (entry != null && entry.fullFrame)
            {
                // 部件图与蓝图同框同尺寸：直接铺满，位置由图片本身决定
                Rect.anchorMin = Vector2.zero;
                Rect.anchorMax = Vector2.one;
                Rect.offsetMin = Vector2.zero;
                Rect.offsetMax = Vector2.zero;
            }
            else
            {
                float w = target.sizeDelta.x;
                float h = target.sizeDelta.y;
                Rect.sizeDelta = new Vector2(entry.size.x * w, entry.size.y * h);
                Rect.anchorMin = new Vector2(0.5f, 0.5f);
                Rect.anchorMax = new Vector2(0.5f, 0.5f);
                Rect.pivot = new Vector2(0.5f, 0.5f);
                Rect.anchoredPosition = new Vector2((entry.anchor.x - 0.5f) * w, (entry.anchor.y - 0.5f) * h);
            }

            image.raycastTarget = false;
            transform.SetAsLastSibling();
        }

        public void ReturnToRow()
        {
            Placed = false;

            if (rowParent != null && transform.parent != rowParent)
            {
                transform.SetParent(rowParent, false);
            }

            Rect.anchorMin = new Vector2(0.5f, 0.5f);
            Rect.anchorMax = new Vector2(0.5f, 0.5f);
            Rect.pivot = new Vector2(0.5f, 0.5f);
            Rect.sizeDelta = new Vector2(200f, 140f);
            Rect.anchoredPosition = RowPosition;
            image.raycastTarget = true;

            if (part != null && part.sprite != null)
            {
                image.sprite = part.sprite;
                image.preserveAspect = true;
            }
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (Placed)
            {
                return;
            }

            transform.SetParent(canvas.transform, false);
            transform.SetAsLastSibling();
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (Placed)
            {
                return;
            }

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    canvas.transform as RectTransform, eventData.position, null, out Vector2 local))
            {
                Rect.anchoredPosition = local;
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (Placed)
            {
                return;
            }

            ui.HandleDrop(this, eventData.position);
        }
    }
}
