using UnityEngine;
using UnityEngine.InputSystem;
using Yujian.Core;

namespace Yujian.Prototype
{
    /// <summary>
    /// 港口入口（2026-12-06）：在岛屿建筑系统里点一下港口，进入清洁（海战）系统。
    ///
    /// 挂在你做的港口物体上即可。两个前提：
    ///   · 港口自己或子物体带 **Collider**（射线要打到它，否则点了没反应）；
    ///   · 场景里有 **GameAreaController**（岛屿主控），否则没法切区域。
    ///
    /// 判定用射线，不走 EventSystem：岛屿是 3D 场景，建筑系统本身就是靠射线点东西，
    /// 混用两套命中逻辑会出现「UI 说点到了、场景说没点到」。
    ///
    /// 三个不响应的时机，都是刻意的：
    ///   · 已经处于清洁区域 —— 玩家正在开船，港口在身后，点它没有意义；
    ///   · 鼠标被锁定 —— 第一人称战斗状态，误触会直接把人送回港口；
    ///   · 射线第一命中不是自己 —— 被岛体或建筑挡住时不算点到（<c>IsChildOf</c> 允许点到模型的子零件）。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypePortEntrance : MonoBehaviour
    {
        [Header("判定")]
        [Tooltip("点击射线的最大距离（米）。要覆盖从观察相机到港口的距离")]
        [SerializeField, Min(5f)] private float maxRayDistance = 300f;

        [Tooltip("鼠标悬停时整体染上的颜色，用来告诉玩家「这里可以点」")]
        [SerializeField] private Color hoverTint = new Color(1f, 0.92f, 0.65f);

        [Tooltip("高亮强度。0 = 无高亮")]
        [SerializeField, Range(0f, 1f)] private float hoverStrength = 0.35f;

        [Header("调试")]
        [SerializeField] private bool logFlow = true;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private Camera viewCamera;
        private GameAreaController areaController;
        private Renderer[] renderers;
        private Color[] baseColors;
        private MaterialPropertyBlock block;
        private bool hovered;

        private void Awake()
        {
            areaController = FindFirstObjectByType<GameAreaController>(FindObjectsInactive.Include);
            renderers = GetComponentsInChildren<Renderer>(true);
            block = new MaterialPropertyBlock();
            baseColors = new Color[renderers.Length];

            for (int i = 0; i < renderers.Length; i++)
            {
                baseColors[i] = ReadBaseColor(renderers[i] != null ? renderers[i].sharedMaterial : null);
            }

            // 没碰撞体就点不到。这条不报错就会变成「港口完全没反应」的悬案
            if (GetComponent<Collider>() == null && GetComponentInChildren<Collider>() == null)
            {
                Debug.LogWarning("[Port] 港口物体上没有 Collider，射线打不到，点击不会有任何反应。" +
                                 "请加一个 BoxCollider 并调成覆盖整个港口模型。", this);
            }

            if (areaController == null)
            {
                Debug.LogWarning("[Port] 场景里没有 GameAreaController，点港口切不了区域。", this);
            }
        }

        private void Update()
        {
            // 已经在清洁系统里：港口不再响应
            if (areaController != null && areaController.CurrentArea == GameArea.Mining)
            {
                SetHovered(false);
                return;
            }

            // 鼠标锁定 = 第一人称战斗状态，误触会直接把玩家送走
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                SetHovered(false);
                return;
            }

            if (Mouse.current == null)
            {
                return;
            }

            Camera camera = ResolveCamera();

            if (camera == null)
            {
                return;
            }

            Vector2 pointerPosition = Mouse.current.position.ReadValue();
            Ray ray = camera.ScreenPointToRay(pointerPosition);

            bool nowHovered = Physics.Raycast(ray, out RaycastHit hit, maxRayDistance)
                              && hit.collider.transform.IsChildOf(transform);

            SetHovered(nowHovered);

            // 指针压在 UI 上时不响应：点强化面板按钮不该同时触发「进入清洁系统」
            if (nowHovered && Mouse.current.leftButton.wasPressedThisFrame &&
                !PointerOverUI.IsOver(pointerPosition))
            {
                EnterCleanSystem();
            }
        }

        /// <summary>
        /// 点击港口 → 切到清洁区域。
        /// 真正的海战启动不在这里：<see cref="PrototypeBoatCombat"/> 监听区域变化自己会进场，
        /// 这样「点港口」和「点清洁页签」走的是同一条路，不会有两个入口各写一套逻辑。
        /// </summary>
        public void EnterCleanSystem()
        {
            if (areaController == null)
            {
                return;
            }

            if (logFlow)
            {
                Debug.Log("[Port] 点击港口 —— 进入清洁系统。", this);
            }

            areaController.SetArea(GameArea.Mining);
        }

        private Camera ResolveCamera()
        {
            // 岛屿会在观察/建造相机之间切换，缓存的相机可能被停用，所以要重新确认
            if (viewCamera != null && viewCamera.isActiveAndEnabled)
            {
                return viewCamera;
            }

            viewCamera = Camera.main != null
                ? Camera.main
                : FindFirstObjectByType<Camera>(FindObjectsInactive.Exclude);

            return viewCamera;
        }

        private void SetHovered(bool value)
        {
            if (hovered == value)
            {
                return;
            }

            hovered = value;
            ApplyHighlight();
        }

        private void ApplyHighlight()
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];

                if (renderer == null)
                {
                    continue;
                }

                Color target = hovered
                    ? Color.Lerp(baseColors[i], hoverTint, hoverStrength)
                    : baseColors[i];

                // 用 PropertyBlock 而不是改材质：港口模型可能和别的物体共用材质，
                // 直接改 material 会把整座岛一起染色
                renderer.GetPropertyBlock(block);
                block.SetColor(BaseColorId, target);
                block.SetColor(ColorId, target);
                renderer.SetPropertyBlock(block);
            }
        }

        private static Color ReadBaseColor(Material material)
        {
            if (material == null)
            {
                return Color.white;
            }

            // URP Lit 用 _BaseColor，Standard 用 _Color，两个都试一遍
            if (material.HasProperty(BaseColorId))
            {
                return material.GetColor(BaseColorId);
            }

            if (material.HasProperty(ColorId))
            {
                return material.GetColor(ColorId);
            }

            return Color.white;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.4f, 0.85f, 1f, 0.6f);
            Gizmos.DrawWireCube(transform.position, Vector3.one * 2f);
        }
    }
}
