using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Yujian.Core;
using Yujian.Mining;
using Yujian.UI;

namespace Yujian.Prototype
{
    /// <summary>
    /// WASD 瞄准原型（2026-11-30）。
    ///
    /// 只验证一件事：**用键盘移动准星、左键攻击，比鼠标直接点更爽吗？**
    ///
    /// 它不动伤害、不动掉落、不动暴击点——点击结算完全复用
    /// <see cref="MiningInput.ProcessMiningAt"/>，只是把「点在哪」从鼠标位置换成准星位置。
    /// 所以这一版的暴击、背包、飘字、奖励全都是真实逻辑，不是假的。
    ///
    /// 边界（刻意不做）：
    ///   · 不做多目标 —— OreSpawner 只持有一只矿，多只要重写波次；
    ///   · 不做相机跟随 —— 准星在屏幕空间移动，相机保持原样，避免和关卡相机打架；
    ///   · 不做 Boss 门控 —— 属于完整功能，不是原型。
    ///
    /// 关闭方式：删掉挂本组件的 GameObject（或用菜单「屿见/原型/还原原版」），
    /// 静态开关 <see cref="MiningInput.SuppressPointerClick"/> 会一并复位。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeAim : MonoBehaviour
    {
        [Header("移动")]
        [Tooltip("准星移动速度（屏幕像素/秒）")]
        [SerializeField, Min(50f)] private float moveSpeed = 900f;

        [Tooltip("准星能到达的屏幕边缘留白（像素）")]
        [SerializeField, Min(0f)] private float screenMargin = 40f;

        [Header("准星")]
        [SerializeField] private Color idleColor = new Color(1f, 0.82f, 0.32f, 0.95f);
        [SerializeField] private Color targetColor = new Color(0.45f, 1f, 0.55f, 1f);
        [SerializeField, Min(8f)] private float reticleSize = 38f;

        [Tooltip("命中判定用哪一层。留空 = 全部层，靠组件类型识别矿石")]
        [SerializeField] private LayerMask aimLayers = ~0;

        [Header("提示")]
        [SerializeField] private bool showHint = true;
        [SerializeField] private string hintText = "WASD 移动准星 · 左键攻击（原型）";

        private MiningInput miningInput;
        private GameAreaController areas;
        private Camera viewCamera;

        private Canvas canvas;
        private RectTransform canvasRect;
        private Camera canvasCamera;

        private RectTransform reticle;
        private Image[] reticleParts;
        private Text hint;

        private Vector2 position;
        private Vector2 screenSize;
        private bool built;
        private bool aimedAtTarget;

        private void Awake()
        {
            miningInput = FindFirstObjectByType<MiningInput>(FindObjectsInactive.Include);
            areas = FindFirstObjectByType<GameAreaController>(FindObjectsInactive.Include);
            viewCamera = Camera.main;

            if (miningInput == null)
            {
                Debug.LogError("[PrototypeAim] 找不到 MiningInput，原型无法接管点击。" +
                               "请用菜单「屿见/原型/开启 WASD 瞄准」重新接线。", this);
                enabled = false;
                return;
            }

            BuildReticle();

            position = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            screenSize = new Vector2(Screen.width, Screen.height);
            ApplyPosition();

            // 只有建成功了才接管点击，否则会把整局点击吞掉
            MiningInput.SuppressPointerClick = true;
        }

        private void OnEnable()
        {
            if (built)
            {
                MiningInput.SuppressPointerClick = true;
            }
        }

        private void OnDisable()
        {
            // 一定要复位：否则关闭原型后整局点不动
            MiningInput.SuppressPointerClick = false;
            SetReticleVisible(false);
        }

        private void OnDestroy()
        {
            MiningInput.SuppressPointerClick = false;

            if (reticle != null)
            {
                Destroy(reticle.gameObject);
            }
        }

        private void Update()
        {
            if (!built)
            {
                return;
            }

            bool inMining = areas == null || areas.CurrentArea == GameArea.Mining;
            SetReticleVisible(inMining);

            // 每帧同步：离开关卡就交还点击，进关卡再接管。
            // 不这么做的话，退出关卡后鼠标点击会一直是「被原型吞掉」的状态。
            MiningInput.SuppressPointerClick = inMining;

            if (!inMining)
            {
                return;
            }

            if (Screen.width != (int)screenSize.x || Screen.height != (int)screenSize.y)
            {
                // 窗口尺寸变了，重新夹一次，避免准星跑到屏幕外
                screenSize = new Vector2(Screen.width, Screen.height);
                ApplyPosition();
            }

            Move();
            ApplyPosition();
            UpdateAimHighlight();

            Mouse mouse = Mouse.current;

            if (mouse != null &&
                mouse.leftButton.wasPressedThisFrame &&
                Time.timeScale > 0f)
            {
                // 完全复用真实点击结算：暴击点、掉落、背包、飘字都走原逻辑
                miningInput.ProcessMiningAt(position);
            }
        }

        private void Move()
        {
            Keyboard keyboard = Keyboard.current;

            if (keyboard == null)
            {
                return;
            }

            Vector2 direction = Vector2.zero;

            if (keyboard[Key.W].isPressed || keyboard[Key.UpArrow].isPressed) direction.y += 1f;
            if (keyboard[Key.S].isPressed || keyboard[Key.DownArrow].isPressed) direction.y -= 1f;
            if (keyboard[Key.A].isPressed || keyboard[Key.LeftArrow].isPressed) direction.x -= 1f;
            if (keyboard[Key.D].isPressed || keyboard[Key.RightArrow].isPressed) direction.x += 1f;

            if (direction.sqrMagnitude > 1f)
            {
                direction.Normalize();
            }

            if (direction.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            position += direction * (moveSpeed * Time.deltaTime);

            position.x = Mathf.Clamp(position.x, screenMargin, screenSize.x - screenMargin);
            position.y = Mathf.Clamp(position.y, screenMargin, screenSize.y - screenMargin);
        }

        /// <summary>准星压在可攻击的矿石上时变色——否则玩家不知道自己瞄没瞄上。</summary>
        private void UpdateAimHighlight()
        {
            Camera camera = viewCamera != null ? viewCamera : Camera.main;
            bool hit = false;

            if (camera != null)
            {
                Ray ray = camera.ScreenPointToRay(position);
                RaycastHit[] hits = Physics.RaycastAll(ray, 200f, aimLayers, QueryTriggerInteraction.Ignore);

                for (int i = 0; i < hits.Length; i++)
                {
                    if (hits[i].collider != null &&
                        hits[i].collider.GetComponentInParent<Ore>() != null)
                    {
                        hit = true;
                        break;
                    }
                }
            }

            if (hit == aimedAtTarget)
            {
                return;
            }

            aimedAtTarget = hit;
            TintReticle(hit ? targetColor : idleColor);
        }

        private void ApplyPosition()
        {
            if (reticle == null || canvasRect == null)
            {
                return;
            }

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    canvasRect, position, canvasCamera, out Vector2 local))
            {
                reticle.anchoredPosition = local;
            }
        }

        private void SetReticleVisible(bool visible)
        {
            if (reticle != null && reticle.gameObject.activeSelf != visible)
            {
                reticle.gameObject.SetActive(visible);
            }

            if (hint != null && hint.gameObject.activeSelf != (visible && showHint))
            {
                hint.gameObject.SetActive(visible && showHint);
            }
        }

        private void TintReticle(Color color)
        {
            if (reticleParts == null)
            {
                return;
            }

            for (int i = 0; i < reticleParts.Length; i++)
            {
                if (reticleParts[i] != null)
                {
                    reticleParts[i].color = color;
                }
            }
        }

        // ---------------- 界面 ----------------

        private void BuildReticle()
        {
            canvas = ResolveCanvas();

            if (canvas == null)
            {
                Debug.LogError("[PrototypeAim] 找不到 Canvas，准星无法显示。", this);
                enabled = false;
                return;
            }

            canvasRect = canvas.transform as RectTransform;
            canvasCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;

            GameObject root = new GameObject("PrototypeReticle", typeof(RectTransform));
            root.transform.SetParent(canvas.transform, false);
            root.transform.SetAsLastSibling();

            reticle = root.GetComponent<RectTransform>();
            reticle.anchorMin = new Vector2(0.5f, 0.5f);
            reticle.anchorMax = new Vector2(0.5f, 0.5f);
            reticle.pivot = new Vector2(0.5f, 0.5f);
            reticle.sizeDelta = Vector2.zero;

            float half = reticleSize * 0.5f;
            float gap = reticleSize * 0.22f;
            float thickness = Mathf.Max(2f, reticleSize * 0.07f);

            reticleParts = new Image[5];

            // 十字四段，中间留口，避免挡住准心上的暴击点
            reticleParts[0] = CreateBar(reticle, "Left", new Vector2(-half, 0f),
                new Vector2(half - gap, thickness));
            reticleParts[1] = CreateBar(reticle, "Right", new Vector2(half, 0f),
                new Vector2(half - gap, thickness));
            reticleParts[2] = CreateBar(reticle, "Top", new Vector2(0f, half),
                new Vector2(thickness, half - gap));
            reticleParts[3] = CreateBar(reticle, "Bottom", new Vector2(0f, -half),
                new Vector2(thickness, half - gap));
            reticleParts[4] = CreateBar(reticle, "Dot", Vector2.zero,
                new Vector2(thickness * 1.6f, thickness * 1.6f));

            TintReticle(idleColor);

            if (showHint)
            {
                hint = CreateHint(canvas.transform);
            }

            built = true;
        }

        private static Image CreateBar(Transform parent, string name, Vector2 offset, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;

            Image image = go.GetComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        private Text CreateHint(Transform parent)
        {
            GameObject go = new GameObject("PrototypeHint", typeof(RectTransform), typeof(Text));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, 28f);
            rect.sizeDelta = new Vector2(640f, 28f);

            Text text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = hintText;
            text.fontSize = 16;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color(1f, 1f, 1f, 0.5f);
            text.raycastTarget = false;
            return text;
        }

        private static Canvas ResolveCanvas()
        {
            BottomNavUI nav = FindFirstObjectByType<BottomNavUI>(FindObjectsInactive.Include);

            if (nav != null)
            {
                Canvas navCanvas = nav.GetComponentInParent<Canvas>();

                if (navCanvas != null)
                {
                    return navCanvas;
                }
            }

            return FindFirstObjectByType<Canvas>(FindObjectsInactive.Exclude);
        }
    }
}
