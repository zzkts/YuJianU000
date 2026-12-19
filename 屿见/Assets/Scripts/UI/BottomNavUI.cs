using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Yujian.Core;
using Yujian.Levels;

namespace Yujian.UI
{
    /// <summary>
    /// 阶段 6：屏幕底部的 [挖矿] [建筑] 导航条。
    /// 2026-11-05 商店策划案：商店不再是底部主系统，改由建筑区右下角的入口打开浮窗，
    /// 因此这里移除了「商店」按钮。
    ///
    /// 它**只做转发**：点哪个按钮就调 <see cref="GameAreaController.SetArea"/>，
    /// 相机与面板由订阅了区域事件的系统各自负责。本类不持有任何状态，
    /// 和阶段 3 的 <c>BuildingUI</c> 是同一种角色（见 开发进度.md 第五节）。
    ///
    /// 唯一的附加规则：**再次点击当前系统的按钮**不是「无操作」，而是退出该系统、
    /// 进入观察模式（<see cref="GameAreaController.EnterObservationMode"/>）。
    ///
    /// 「清洁」按钮会记住玩家上一次进入的关卡：
    ///   · 在关卡内：再点一次退出到观察模式（原行为）；
    ///   · 在岛上 / 建筑系统：回到上一次进入的关卡（走正常的关卡入口流程）；
    ///   · 从未进过关卡：自动进入关卡列表里编号最低的一关；
    ///   · 等级不够：由 LevelManager 提示「当前等级不足，请建更多建筑」。
    ///
    /// 按钮的 OnClick 由编辑器向导「屿见/整合/配置 MVP 整合（阶段 6）」接成持久监听
    /// （决策 15 的老做法：接线在场景里看得见、改得动）。
    /// 两个 Show* 方法就是给 UnityEvent 用的，所以必须是 public 且无参数。
    /// </summary>
    public class BottomNavUI : MonoBehaviour
    {
        [Header("依赖")]
        [Tooltip("区域状态。三个按钮都是转发给它的")]
        [SerializeField] private GameAreaController areas;

        [Tooltip("关卡管理器。用来记住并回到玩家上一次进入的关卡；留空会自动查找")]
        [SerializeField] private LevelManager levelManager;

        [Header("按钮")]
        [SerializeField] private Button miningButton;
        [SerializeField] private Button buildingButton;

        [Header("两侧布局")]
        [Tooltip("勾选后把「清洁」「建筑」分别贴到屏幕左下 / 右下，底部中间让给垃圾背包（2026-11-25 用户拍板）")]
        [SerializeField] private bool placeButtonsOnSides = true;

        [Tooltip("贴边留白（像素）")]
        [SerializeField] private Vector2 sidePadding = new Vector2(24f, 0f);

        [Header("高亮配色")]
        [Tooltip("不在当前区域时的按钮底色")]
        [SerializeField] private Color normalColor = new Color(1f, 1f, 1f, 1f);

        [Tooltip("当前区域的按钮底色")]
        [SerializeField] private Color activeColor = new Color(1f, 0.84f, 0.42f, 1f);

        [Header("调试")]
        [Tooltip("是否在 Console 打印导航点击日志")]
        [SerializeField] private bool logNavFlow = true;

        [Tooltip("给导航挂的嵌套 Canvas 排序。要高于主 Canvas 下所有内容和外部的 40 号采矿 HUD 层")]
        [SerializeField] private int navCanvasSortingOrder = 200;

        private bool promoted;

        /// <summary>
        /// 「建筑」按钮上一次被**处理**的帧号，用于同帧去重。
        ///
        /// 为什么需要它：这个按钮可能同时挂着两条监听——场景里的持久化 OnClick
        /// （决策 15 的老做法）加上本类 <see cref="OnEnable"/> 里兜底 AddListener 的那条。
        /// 一次点击会让 <see cref="ShowBuildingArea"/> 在同一帧被叫两次，
        /// 而本类对「再点一次当前系统」的语义是退出到观察模式，
        /// 于是第二次会把刚切进去的建筑区立刻退掉，外部看起来就是「点了完全没反应」。
        /// 所以同帧只认第一次。int 比较，不产生分配。
        /// </summary>
        private int lastBuildingNavFrame = -1;
        private int lastMiningNavFrame = -1;

        private void OnEnable()
        {
            if (areas != null)
            {
                areas.OnAreaChanged += HandleAreaChanged;
            }
            else
            {
                Debug.LogError("[BottomNavUI] GameAreaController 未配置，底部导航点了不会有任何反应。" +
                               "请重新运行菜单「屿见/整合/配置 MVP 整合（阶段 6）」。", this);
            }

            ResolveLevelManager();

            WarnIfMissingButton(miningButton, "挖矿");
            WarnIfMissingButton(buildingButton, "建筑");

            // 兜底接线要放在高亮之前：断线时先接上，后面的逻辑才有意义
            BindBuildingButtonFallback();
            BindMiningButtonFallback();

            ApplySideLayout();
            PromoteAboveContent();
            RefreshHighlight(areas != null ? areas.CurrentArea : GameArea.Mining);
        }

        /// <summary>
        /// 把两个按钮贴到屏幕两侧。运行时改锚点，不动场景序列化值：
        /// 想回到居中布局，取消 Inspector 上的「Place Buttons On Sides」即可。
        /// 编辑器向导在配置背包时会调一次同名 public 方法，保证保存进场景的也是两侧布局。
        /// </summary>
        public void ApplySideLayout()
        {
            if (!placeButtonsOnSides)
            {
                return;
            }

            PlaceButtonAtSide(miningButton, true);
            PlaceButtonAtSide(buildingButton, false);
        }

        private void PlaceButtonAtSide(Button button, bool left)
        {
            if (button == null)
            {
                return;
            }

            RectTransform rect = button.transform as RectTransform;

            if (rect == null)
            {
                return;
            }

            // 父物体若挂了 LayoutGroup，锚点会被它每帧覆盖，先关掉（本项目导航栏目前没有）
            if (rect.parent != null)
            {
                LayoutGroup group = rect.parent.GetComponent<LayoutGroup>();

                if (group != null && group.enabled)
                {
                    group.enabled = false;
                }
            }

            Vector2 anchor = new Vector2(left ? 0f : 1f, 0.5f);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = new Vector2(left ? sidePadding.x : -sidePadding.x, sidePadding.y);

            if (logNavFlow)
            {
                Debug.Log($"[BottomNavUI] 「{(left ? "清洁" : "建筑")}」移到屏幕{(left ? "左" : "右")}侧。", this);
            }
        }

        private void OnDestroy()
        {
            // 阶段 5 的教训：不留残留订阅
            if (areas != null)
            {
                areas.OnAreaChanged -= HandleAreaChanged;
            }
        }

        // ---------------- 运行时自检与键盘兜底 ----------------

        /// <summary>
        /// 开机自检，只打一次。
        ///
        /// 为什么非要这一行：按钮「点了没反应」的几种成因在运行时**长得一模一样**——
        /// 物体被关、interactable=false、Image 的 raycastTarget 关了、被别的 Canvas 盖住、
        /// 或者干脆射线到了但监听没接上。这里把判定条件一次性摊平，就不必一个个去试。
        ///
        /// 这里的 GetComponentInParent 只在 Start 跑一次，不在 Update 里，
        /// 所以不违反「每帧不 GetComponent」的规范。
        /// </summary>
        private void Start()
        {
            if (buildingButton == null)
            {
                return;
            }

            GameObject target = buildingButton.gameObject;

            // 用 targetGraphic 而不是再查一次 Image：按钮真正参与射线的是 targetGraphic，
            // 两者不一致时问题就出在这儿
            Image image = buildingButton.targetGraphic as Image;

            if (image == null)
            {
                image = buildingButton.GetComponent<Image>();
            }

            // overrideSorting 看最近的 Canvas，sortingOrder 只有根 Canvas 才算数，
            // 所以两者分开取，避免被嵌套 Canvas 的 0 误导
            Canvas canvas = buildingButton.GetComponentInParent<Canvas>(true);
            Canvas rootCanvas = canvas != null ? canvas.rootCanvas : null;

            // 先把三种「不可用」的措辞算成短串再拼：一行日志里塞 6 个三元表达式几乎没法读
            string imageState = image == null
                ? "缺失(点不中)"
                : (image.raycastTarget ? "有，raycastTarget=true" : "有，但 raycastTarget=false(点不中)");

            string canvasState = rootCanvas == null
                ? "缺失"
                : "sortingOrder=" + rootCanvas.sortingOrder + "，overrideSorting=" + canvas.overrideSorting;

            string areaState = areas != null ? areas.CurrentArea.ToChineseName() : "缺失(null)";

            Debug.Log("[BottomNavUI] 自检：buildingButton=" + target.name +
                      "，activeInHierarchy=" + target.activeInHierarchy +
                      "，interactable=" + buildingButton.interactable +
                      "，Image=" + imageState +
                      "，Canvas=" + canvasState +
                      "，areas=" + areaState +
                      "（按钮点不到时先看这条：activeInHierarchy/interactable/raycastTarget 任一为假都点不中）", this);
        }

        /// <summary>
        /// 键盘兜底：B＝Building，效果等同点击底部「建筑」按钮（含「再按一次退出」的语义）。
        ///
        /// 为什么要有它：按钮可能被别的 UI 挡在前面、或所在 Canvas 排序太靠下，
        /// 那样鼠标射线根本到不了按钮，改代码也救不回来——这时还有一条键盘路能进建筑区。
        ///
        /// 规范：Update 里不 new、不 GetComponent；Keyboard.current 是静态缓存的读取，每帧取不算分配。
        /// </summary>
        /// <summary>
        /// 点击穿透探针：左键按下时打印鼠标位置最上层的 UI 是谁。
        ///
        /// 「点了没反应」有两种完全不同的原因：监听没接上，或点击被别的 UI 吃掉了。
        /// 后者只能在**按钮收到点击之前**看光标下是谁，所以这里在按下那一帧查一次事件系统。
        /// </summary>
        /// <summary>
        /// 把导航条搬进一个独立的顶层 Canvas（排序 200）。
        ///
        /// 为什么不能再留在主 Canvas 里：主 Canvas 下 BottomNav 排第 4，后面还有 BagPanel /
        /// BuildingBar / 建筑强化节点界面 等十几个兄弟，uGUI 里后画的压先画的 —— 任一个带遮罩的
        /// 兄弟处于激活状态，导航上的点击就全被吃掉（建筑、清洁同时失效）。
        /// 挪到独立 Canvas 后，主 Canvas 里怎么叠都影响不到它；CanvasScaler 用同一套参数
        /// （1920×1080、match 0.5），锚点布局不变。
        /// </summary>
        private void PromoteAboveContent()
        {
            if (promoted)
            {
                return;
            }

            promoted = true;

            Canvas current = GetComponentInParent<Canvas>();

            if (current != null && current.rootCanvas != null &&
                current.rootCanvas.sortingOrder >= navCanvasSortingOrder)
            {
                transform.SetAsLastSibling();
                return;
            }

            GameObject layerObject = new GameObject("BottomNavTopCanvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

            RectTransform layerRect = layerObject.GetComponent<RectTransform>();
            layerRect.SetParent(null, false);

            Canvas layer = layerObject.GetComponent<Canvas>();
            layer.renderMode = RenderMode.ScreenSpaceOverlay;
            layer.sortingOrder = navCanvasSortingOrder;

            CanvasScaler scaler = layerObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            transform.SetParent(layerRect, false);

            // 重新按当前 Canvas 尺寸应用一次两侧布局（锚点没变，这里只是保险）
            ApplySideLayout();

            if (logNavFlow)
            {
                Debug.Log($"[BottomNavUI] 导航已移到独立 Canvas（sortingOrder={navCanvasSortingOrder}），不再受主 Canvas 遮挡。");
            }
        }

        private void ProbeClickTarget()
        {
            if (!logNavFlow || Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame)
            {
                return;
            }

            if (EventSystem.current == null)
            {
                return;
            }

            PointerEventData pointer = new PointerEventData(EventSystem.current)
            {
                position = Mouse.current.position.ReadValue(),
            };

            List<RaycastResult> results = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, results);

            if (results.Count == 0)
            {
                Debug.Log("[BottomNavUI] 点击探针：光标下没有 UI（点到了 3D 场景）");
                return;
            }

            for (int i = 0; i < results.Count && i < 3; i++)
            {
                GameObject hit = results[i].gameObject;
                Canvas canvas = hit.GetComponentInParent<Canvas>();

                Debug.Log($"[BottomNavUI] 点击探针 #{i}：{hit.name}" +
                          $"（canvas={(canvas != null ? canvas.name + "/order=" + canvas.sortingOrder : "无")}）");
            }
        }

        private void Update()
        {
            ProbeClickTarget();

            Keyboard keyboard = Keyboard.current;

            if (keyboard == null || !keyboard.bKey.wasPressedThisFrame)
            {
                return;
            }

            if (logNavFlow)
            {
                Debug.Log("[BottomNavUI] 键盘快捷键 B：等同点击「建筑」。");
            }

            ShowBuildingArea();
        }

        /// <summary>
        /// 给「建筑」按钮兜底接一条运行时监听。
        ///
        /// 为什么 OnEnable 里也要接：场景里的持久化 OnClick 属于序列化数据，
        /// 向导没跑过、或有人手动清了列表，代码这边完全看不出来，按钮就静默失效。
        ///
        /// 为什么先 Remove 再 Add：OnEnable 在每次物体重新启用时都会再跑一遍，
        /// 不先摘掉就会叠出 N 条监听（一次点击被处理 N 次）。
        /// RemoveListener 动不了场景里的持久化调用，所以两条并存时由同帧守卫负责去重。
        /// </summary>
        private void BindBuildingButtonFallback()
        {
            if (buildingButton == null)
            {
                return;
            }

            // 场景里已经配了**有效**的持久化调用就不要再加一个：
            // 两个都触发时，「进入建筑区」和「再点一次=退出」会在同一帧互相抵消，表现为点了没反应。
            // 2026-12-17：Test.unity 的拷贝里 m_Target 是 fileID 0（组件被删了），
            // GetPersistentEventCount 仍返回 1 但目标为空 —— 只看数量会把这种悬空监听当成"已配"，
            // 于是既不补监听、点击也永远不生效。必须逐个看 target 是否非空。
            if (HasValidPersistentCall(buildingButton))
            {
                return;
            }

            buildingButton.onClick.RemoveListener(ShowBuildingArea);
            buildingButton.onClick.AddListener(ShowBuildingArea);
        }

        /// <summary>「清洁」按钮同款兜底：只在场景没配持久化调用时才补监听。</summary>
        private void BindMiningButtonFallback()
        {
            if (miningButton == null)
            {
                return;
            }

            if (HasValidPersistentCall(miningButton))
            {
                return;
            }

            miningButton.onClick.RemoveListener(ShowMiningArea);
            miningButton.onClick.AddListener(ShowMiningArea);
        }

        /// <summary>
        /// 按钮上是否挂着至少一条**目标非空**的持久化点击。
        /// 只看 GetPersistentEventCount 会把「target 是 fileID 0 的悬空调用」当成已接线。
        /// </summary>
        private static bool HasValidPersistentCall(Button button)
        {
            int count = button.onClick.GetPersistentEventCount();

            for (int i = 0; i < count; i++)
            {
                if (button.onClick.GetPersistentTarget(i) != null)
                {
                    return true;
                }
            }

            return false;
        }

        // ---------------- 给 UnityEvent（按钮 OnClick）用的入口 ----------------

        /// <summary>
        /// 「清洁」按钮。
        /// 已经在关卡内：沿用原行为（再点一次退出到观察模式）；
        /// 不在关卡内：上一次进的关还没通关就继续那一关；
        /// 已通关 / 从未进过关卡：自动进入编号最低的未通关关卡（等级不够时由 LevelManager 提示）。
        /// </summary>
        public void ShowMiningArea()
        {
            if (logNavFlow)
            {
                Debug.Log($"[BottomNavUI] 收到「清洁」点击（帧 {Time.frameCount}）");
            }

            if (lastMiningNavFrame == Time.frameCount)
            {
                return;
            }

            lastMiningNavFrame = Time.frameCount;

            if (areas != null && areas.CurrentArea == GameArea.Mining)
            {
                RequestArea(GameArea.Mining);
                return;
            }

            LevelManager manager = ResolveLevelManager();

            if (manager == null)
            {
                ToastUI.Show("关卡系统未就绪");
                return;
            }

            LevelEntrance last = manager.LastEnteredLevel;

            if (last != null && !manager.IsLevelCleared(last))
            {
                if (logNavFlow)
                {
                    Debug.Log($"[BottomNavUI] 继续上一次进入的关卡「{last.name}」");
                }

                // 走正常的关卡入口流程：解锁检查 + 黑场转场 + 区域切换。
                manager.TryEnter(last);
                return;
            }

            LevelEntrance nextLevel = manager.FindNextLevelEntrance();

            if (nextLevel != null)
            {
                if (logNavFlow)
                {
                    Debug.Log($"[BottomNavUI] 自动进入下一关「{nextLevel.name}」");
                }

                manager.TryEnter(nextLevel);
                return;
            }

            ToastUI.Show("暂无可进入的关卡");
        }

        private LevelManager ResolveLevelManager()
        {
            if (levelManager == null)
            {
                levelManager = FindFirstObjectByType<LevelManager>(FindObjectsInactive.Include);
            }

            return levelManager;
        }

        /// <summary>「建筑」按钮。</summary>
        public void ShowBuildingArea()
        {
            // 第一行就留痕：这是判断「点击到底有没有到」的唯一信号。
            // 所有分支都排在它之后，所以 Console 里连这行都没有 = 射线的监听没接上；
            // 有这行但后面没有切换日志 = 问题在 RequestArea 之后。
            if (logNavFlow)
            {
                Debug.Log($"[BottomNavUI] 收到「建筑」点击（帧 {Time.frameCount}）");
            }

            // 同帧去重：持久化调用 + 运行时监听器会为同一次点击各叫一次，
            // 而「再点一次当前系统＝退出观察模式」的语义会让第二次把刚切好的建筑区退掉，
            // 外部看起来就是「点了完全没反应」。所以同帧只处理第一次。
            if (lastBuildingNavFrame == Time.frameCount)
            {
                if (logNavFlow)
                {
                    Debug.Log($"[BottomNavUI] 「建筑」点击在帧 {Time.frameCount} 内被重复触发，已忽略这一次");
                }

                return;
            }

            lastBuildingNavFrame = Time.frameCount;
            RequestArea(GameArea.Building);
        }

        // ---------------- 内部 ----------------

        private void RequestArea(GameArea area)
        {
            if (areas == null)
            {
                // 兜底：少接一根线不该让整条导航失效（项目准则第 2 条）。
                // 只在这里查一次，找到就顺手补订阅，OnEnable 时为空也不会漏。
                areas = FindFirstObjectByType<GameAreaController>(FindObjectsInactive.Include);

                if (areas == null)
                {
                    Debug.LogError($"[BottomNavUI] 点了「{area.ToChineseName()}」但在场景里找不到 " +
                                   "GameAreaController，区域不会切换。请运行菜单「屿见/诊断/① 检查建筑系统入口」。", this);
                    return;
                }

                areas.OnAreaChanged += HandleAreaChanged;
                Debug.LogWarning("[BottomNavUI] GameAreaController 在 OnEnable 时为空，已在点击时兜底接上。", this);
            }

            if (areas.CurrentArea == area)
            {
                // 再点一次已经在的系统 = 退出它，落到观察模式。
                // 这里必须由导航判断，不能交给 SetArea：SetArea 对「切到当前区域」
                // 是刻意忽略的（避免重复点按钮重置相机），语义不同。
                if (logNavFlow)
                {
                    Debug.Log($"[BottomNavUI] 再次点击「{area.ToChineseName()}」，退出该系统，进入观察模式");
                }

                areas.EnterObservationMode();
                return;
            }

            if (logNavFlow)
            {
                Debug.Log($"[BottomNavUI] 点击「{area.ToChineseName()}」");
            }

            areas.SetArea(area);

            if (logNavFlow)
            {
                // 点击结果要留痕：卡住时这一行能直接告诉我们是「没切」还是「切了但界面没出来」
                Debug.Log($"[BottomNavUI] 「{area.ToChineseName()}」点击后：CurrentArea=" +
                          $"{(areas != null ? areas.CurrentArea.ToChineseName() : "缺失")}");
            }
        }

        private void HandleAreaChanged(GameArea area)
        {
            RefreshHighlight(area);
        }

        private void RefreshHighlight(GameArea current)
        {
            ApplyTint(miningButton, current == GameArea.Mining);
            ApplyTint(buildingButton, current == GameArea.Building);
        }

        /// <summary>
        /// 给按钮上色。
        ///
        /// 这里改的是 <see cref="ColorBlock"/> 而**不是** <c>Image.color</c>：
        /// Selectable 的状态机（normal/highlighted/pressed/selected）每次状态变化都会
        /// 拿 ColorBlock 重算一次 targetGraphic 的颜色，直接写 Image.color 会在鼠标悬停时被覆盖掉。
        /// 所以把四个状态色一起写成同一个值——顺带让悬停不会闪。
        /// </summary>
        private void ApplyTint(Button button, bool active)
        {
            if (button == null)
            {
                return;
            }

            Color tint = active ? activeColor : normalColor;

            ColorBlock block = button.colors;
            block.normalColor = tint;
            block.highlightedColor = tint;
            block.selectedColor = tint;
            block.pressedColor = new Color(tint.r * 0.85f, tint.g * 0.85f, tint.b * 0.85f, tint.a);
            button.colors = block;
        }

        private void WarnIfMissingButton(Button button, string label)
        {
            if (button == null)
            {
                Debug.LogError($"[BottomNavUI] 「{label}」按钮未配置，这个按钮不会被高亮。" +
                               "请重新运行菜单「屿见/整合/配置 MVP 整合（阶段 6）」。", this);
            }
        }
    }
}
