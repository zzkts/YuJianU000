using UnityEngine;
using UnityEngine.InputSystem;
using Yujian.Core;

namespace Yujian.Prototype
{
    /// <summary>
    /// 工作间（2026-12-07）：岛屿阶段里可点击的配置台。
    ///
    /// 需求原文：「在工作间（hierarchy 内名为"工作间"的 game object）玩家可以自行搭配钩爪」。
    /// 它不自己画 UI —— 点开的是 <see cref="PrototypeGrappleSelectWindow"/>（纯强化：三种钩爪升级 + 四项强化 + 加钩爪）。
    ///
    /// 和港口入口一样用**射线点击**，不走 EventSystem：岛屿是 3D 场景，
    /// 建筑系统本来就靠射线点东西，混两套会出现「UI 说点到了、场景说没点到」。
    ///
    /// 三个不响应的时机（和港口入口一致）：
    ///   · 已经在清洁/开船区域 —— 那时没有鼠标指针可用；
    ///   · 鼠标锁定 —— 第一人称状态，误触会把人送进面板；
    ///   · 射线第一命中不是自己 —— 被岛体或建筑挡住时不算点到。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeGrappleWorkbench : MonoBehaviour
    {
        [Header("判定")]
        [Tooltip("点击射线的最大距离，要覆盖从观察相机到工作间的距离")]
        [SerializeField, Min(5f)] private float maxRayDistance = 300f;

        [Header("表现")]
        [Tooltip("鼠标悬停时整体染上的颜色")]
        [SerializeField] private Color hoverTint = new Color(1f, 0.86f, 0.55f);

        [SerializeField, Range(0f, 1f)] private float hoverStrength = 0.35f;

        [Header("调试")]
        [SerializeField] private bool logFlow = true;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private PrototypeGrappleSelectWindow window;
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

            // 没碰撞体就点不到。这条不报错会变成「工作间完全没反应」的悬案
            if (GetComponent<Collider>() == null && GetComponentInChildren<Collider>() == null)
            {
                Debug.LogWarning("[Workbench] 工作间上没有 Collider，射线打不到，点击不会有任何反应。" +
                                 "请加一个 BoxCollider 覆盖模型。", this);
            }
        }

        private void Update()
        {
            // 开船阶段没有指针可用，工作间不响应
            if (areaController != null && areaController.CurrentArea != GameArea.Building
                && areaController.CurrentArea != GameArea.Observation)
            {
                SetHovered(false);
                return;
            }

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

            // 指针压在面板按钮上时不算点工作间：否则点「选项」的同时会把工作间再点开一次
            if (nowHovered && Mouse.current.leftButton.wasPressedThisFrame &&
                !PointerOverUI.IsOver(pointerPosition))
            {
                OpenWorkbench();
            }
        }

        /// <summary>打开配置 + 强化面板。</summary>
        public void OpenWorkbench()
        {
            if (window == null)
            {
                window = FindFirstObjectByType<PrototypeGrappleSelectWindow>(FindObjectsInactive.Include);
            }

            if (window == null)
            {
                Debug.LogWarning("[Workbench] 场景里没有钩爪配置窗口（PrototypeGrappleSelectWindow）。" +
                                 "开船战斗组件会在 Awake 里补挂一个，确认它是否在场景里。", this);
                return;
            }

            if (logFlow)
            {
                Debug.Log("[Workbench] 打开钩爪强化面板。", this);
            }

            window.Open();
        }

        private Camera ResolveCamera()
        {
            // 岛屿会在观察/建造相机之间切换，缓存的相机可能被停用
            return Camera.main != null
                ? Camera.main
                : FindFirstObjectByType<Camera>(FindObjectsInactive.Exclude);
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

                Color target = hovered ? Color.Lerp(baseColors[i], hoverTint, hoverStrength) : baseColors[i];

                // 用 PropertyBlock：工作间可能和别的物体共用材质，直接改 material 会把整座岛染色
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
            Gizmos.color = new Color(1f, 0.86f, 0.55f, 0.6f);
            Gizmos.DrawWireCube(transform.position, new Vector3(3f, 2.4f, 3f));
        }
    }
}
