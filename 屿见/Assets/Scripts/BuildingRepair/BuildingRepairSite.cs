using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Yujian.Core;
using Yujian.Core.Events;

namespace Yujian.BuildingRepair
{
    /// <summary>
    /// 特殊建筑遗址（2026-12-12）。
    /// 玩家在观察模式 / 建筑系统里点它 → 打开全屏 2D 修理界面。
    /// 修好之后把占位外观换成"正常建筑"的颜色，并且不再可点。
    /// </summary>
    [DisallowMultipleComponent]
    public class BuildingRepairSite : MonoBehaviour
    {
        [SerializeField] private BuildingRepairDefinition definition;

        [Tooltip("点击检测用的相机。留空取 Camera.main")]
        [SerializeField] private Camera viewCamera;

        [SerializeField] private GameAreaController areas;

        [Header("占位外观")]
        [SerializeField] private Renderer bodyRenderer;

        [Header("3D 预制体（优先）")]
        [Tooltip("未修复时显示的蓝图预制体（半透明建筑）")]
        [SerializeField] private GameObject blueprintPrefab;

        [Tooltip("修复完成后实例化的建筑预制体")]
        [SerializeField] private GameObject repairedPrefab;

        [Tooltip("模型竖直偏移（米）。模型陷进地里就调大，浮空就调小。预制体原点不在底座时用这个补")]
        [SerializeField] private float modelYOffset = 0f;

        [Tooltip("按实际渲染包围盒把修好后的模型贴到遗址底面并对中（默认开）。\n\n" +
                 "为什么需要：展示预制体的「模型」子物体抬升写在 localPosition.y 上，" +
                 "实例化时整棵 prefab 还会被 ModelRotation（X-90、Z180）旋转——抬升会从竖直被转成水平，" +
                 "模型轴心留在 y=0 → 半截沉进地里（八卦楼 -4.35m）且横向偏 4.35m。\n" +
                 "开了之后：bounds.min.y 落在遗址底面（再叠 modelYOffset），xz 以遗址中心对中。\n" +
                 "关掉 = 回到旧行为（只按 ModelPoint + ModelRotation 放，不再修原点问题）。")]
        [SerializeField] private bool autoGroundToSite = true;

        [Tooltip("模型朝向修正。项目里的建筑模型是 Z 轴朝上的原始导出（Blender），" +
                 "必须 X -90、Z 180 才是站立且正面朝外。换模型也照这个来")]
        [SerializeField] private Vector3 modelEuler = new Vector3(-90f, 0f, 180f);

        private GameObject blueprintInstance;
        private GameObject buildingInstance;

        [Header("修复完成后的显示（没有预制体时的兜底）")]
        [Tooltip("修好后在遗址位置竖一块公告板显示这张图（没有 3D 模型时用）")]
        [SerializeField] private Sprite repairedSprite;

        [Tooltip("公告板高度（世界单位）")]
        [SerializeField, Min(0.5f)] private float repairedHeight = 5f;

        private Transform billboard;

        [Header("调试")]
        [SerializeField] private bool logFlow = true;

        /// <summary>已经修好，不再可点。</summary>
        public bool IsRepaired { get; private set; }

        /// <summary>已放置部件的顺序（也是撤销栈）：中途退出再进来能接着修。</summary>
        public List<string> PlacedOrder { get; } = new List<string>();

        private readonly Stack<string> redoStack = new Stack<string>();

        public BuildingRepairDefinition Definition => definition;

        public Stack<string> RedoStack => redoStack;

        private void Awake()
        {
            if (bodyRenderer == null)
            {
                bodyRenderer = GetComponentInChildren<Renderer>();
            }

            if (areas == null)
            {
                areas = FindFirstObjectByType<GameAreaController>(FindObjectsInactive.Include);
            }

            if (viewCamera == null)
            {
                viewCamera = Camera.main;
            }

            ApplyVisual();
            ShowBlueprintVisual();
        }

        private void Update()
        {
            if (IsRepaired || BuildingRepairUI.IsOpen)
            {
                return;
            }

            if (!AllowedHere())
            {
                return;
            }

            if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame)
            {
                return;
            }

            if (viewCamera == null)
            {
                viewCamera = Camera.main;

                if (viewCamera == null)
                {
                    return;
                }
            }

            Ray ray = viewCamera.ScreenPointToRay(Mouse.current.position.ReadValue());

            if (!Physics.Raycast(ray, out RaycastHit hit, 500f, ~0, QueryTriggerInteraction.Ignore))
            {
                return;
            }

            // 点中遗址方块本身，或点中它挂出来的蓝图预制体，都算点开这个遗址。
            // 蓝图预制体是整个建筑大小，比占位方块大得多，只判方块的话玩家会点不动。
            if (hit.collider == null)
            {
                return;
            }

            Transform hitTransform = hit.collider.transform;
            bool belongsHere = hitTransform == transform ||
                               (blueprintInstance != null &&
                                hitTransform.IsChildOf(blueprintInstance.transform));

            if (!belongsHere)
            {
                return;
            }

            Open();
        }

        /// <summary>只在观察模式与建筑系统里能进（清洁系统里点不到遗址）。</summary>
        private bool AllowedHere()
        {
            if (areas == null)
            {
                return true;
            }

            GameArea area = areas.CurrentArea;
            return area == GameArea.Observation || area == GameArea.Building;
        }

        public void Open()
        {
            if (IsRepaired || definition == null)
            {
                return;
            }

            if (BuildingRepairUI.Instance == null)
            {
                Debug.LogError("[建筑修复] 场景里没有 BuildingRepairUI，无法打开修复界面。", this);
                return;
            }

            if (logFlow)
            {
                Debug.Log($"[建筑修复] 打开 {definition.displayName}，已放置 {PlacedOrder.Count}/{definition.parts.Count}", this);
            }

            BuildingRepairUI.Instance.Open(this, definition);
        }

        /// <summary>确认通过：遗址变成正常建筑。</summary>
        public void MarkRepaired()
        {
            IsRepaired = true;

            if (blueprintInstance != null)
            {
                Destroy(blueprintInstance);
                blueprintInstance = null;
            }

            ApplyVisual();
            ShowRepairedVisual();

            if (logFlow)
            {
                Debug.Log($"[建筑修复] {definition.displayName} 修复完成。", this);
            }

            EventBus.Publish(new BuildingRepairCompleted(
                definition != null ? definition.buildingId : string.Empty,
                definition != null ? definition.displayName : string.Empty));
        }

        /// <summary>重新打开一个已修复的遗址（读档用）。</summary>
        public void RestoreRepaired()
        {
            MarkRepaired();
        }

        /// <summary>未修复时把蓝图预制体放到遗址位置，代替占位方块。</summary>
        private void ShowBlueprintVisual()
        {
            if (IsRepaired || blueprintPrefab == null || blueprintInstance != null)
            {
                return;
            }

            blueprintInstance = Instantiate(blueprintPrefab, ModelPoint, ModelRotation);

            if (bodyRenderer != null)
            {
                bodyRenderer.enabled = false;
            }
        }

        /// <summary>
        /// 修好后用真模型替换。
        /// 优先实例化 repairedPrefab；没有预制体时才退回公告板贴图。
        /// 实例化**不挂在遗址下面**：遗址方块缩放是 3 倍，挂上去模型会跟着被拉伸。
        /// </summary>
        /// 等真正的 3D 模型做出来，把这里替换成 Instantiate 模型即可。
        /// </summary>
        private void ShowRepairedVisual()
        {
            if (buildingInstance != null || billboard != null)
            {
                return;
            }

            if (repairedPrefab != null)
            {
                buildingInstance = Instantiate(repairedPrefab, ModelPoint, ModelRotation);

                // 2026-12-26：修好后按实际包围盒贴地+对中，否则 prefab 的抬升被子物体旋转
                // 转成水平偏移，模型会沉进地里（八卦楼 -4.35m）并横向错位。
                GroundToSite(buildingInstance);

                if (bodyRenderer != null)
                {
                    bodyRenderer.enabled = false;
                }

                if (logFlow)
                {
                    Debug.Log($"[建筑修复] 已实例化建筑预制体 {repairedPrefab.name}", this);
                }

                return;
            }

            if (repairedSprite == null)
            {
                Debug.LogWarning("[建筑修复] repairedPrefab 与 repairedSprite 都没配：修复完成后场景不会变化。" +
                                 "请重跑菜单「屿见/建筑修复/①」把引用接上。", this);
                return;
            }

            Debug.LogWarning("[建筑修复] 没有配 repairedPrefab，退回公告板贴图。" +
                             "要显示真模型请重跑菜单「屿见/建筑修复/①」。", this);

            if (bodyRenderer != null)
            {
                bodyRenderer.enabled = false;
            }

            GameObject go = new GameObject("RepairedBillboard");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, repairedHeight * 0.5f, 0f);

            SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = repairedSprite;

            // 按图片自身尺寸换算缩放，保证高度正好是 repairedHeight
            float spriteHeight = Mathf.Max(0.001f, repairedSprite.bounds.size.y);
            float scale = repairedHeight / spriteHeight;
            go.transform.localScale = new Vector3(scale, scale, 1f);

            billboard = go.transform;
            FaceCamera();
        }

        /// <summary>公告板始终正对相机。只有一个物体，每帧一次 LookRotation，开销可忽略。</summary>
        private void LateUpdate()
        {
            if (billboard != null)
            {
                FaceCamera();
            }
        }

        /// <summary>遗址方块的底面中心：模型预制体的原点通常在底座，按这个点放才不悬空。</summary>
        private Vector3 BasePoint =>
            transform.position - Vector3.up * (transform.lossyScale.y * 0.5f);

        /// <summary>实际放置点 = 底面中心 + 手动偏移。 Inspector 里能直接调。</summary>
        private Vector3 ModelPoint => BasePoint + Vector3.up * modelYOffset;

        /// <summary>
        /// 模型摆放朝向 = 遗址朝向 × 模型修正角（X -90、Z 180）。
        /// 项目里的建筑模型都是 Z-up 导出，不转这个角度会躺倒。
        /// </summary>
        private Quaternion ModelRotation => transform.rotation * Quaternion.Euler(modelEuler);

        /// <summary>
        /// 按实际渲染包围盒把实例化出来的建筑贴到遗址底面并对中（2026-12-26）。
        ///
        /// 修的是什么：模型是 Z-up 导出，靠实例化时统一给的 ModelRotation 立起来。
        /// 但 prefab 里「模型」子物体的抬升写在 localPosition.y —— 这个值是**旋转前**的坐标，
        /// 被整棵旋转后变成水平偏移；同时模型轴心仍在 y=0，于是：
        ///   · 竖直方向：底面 = -半高（八卦楼 -4.35m，半截埋进地里）；
        ///   · 水平方向：整体沿 z 偏 4.35m，和遗址方块对不上。
        ///
        /// 现在直接看算出来的世界包围盒：
        ///   · bounds.min.y 对齐 ModelPoint.y（遗址底面 + modelYOffset）；
        ///   · bounds 的 xz 中心对齐 ModelPoint 的 xz（遗址中心）。
        /// 这样 prefab 原点在底座/中心/任意处都能摆对，也不依赖 prefab 内部结构。
        /// </summary>
        private void GroundToSite(GameObject instance)
        {
            if (!autoGroundToSite || instance == null)
            {
                return;
            }

            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Bounds bounds = new Bounds();

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];

                if (renderer == null || !renderer.enabled)
                {
                    continue;
                }

                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            if (!hasBounds)
            {
                return;
            }

            Vector3 anchor = ModelPoint;

            instance.transform.position += new Vector3(
                anchor.x - bounds.center.x,
                anchor.y - bounds.min.y,
                anchor.z - bounds.center.z);
        }

        /// <summary>给其它系统复用的同一条规则：放置建筑模型时的默认修正角。</summary>
        public static Quaternion CorrectModelRotation(Quaternion baseRotation) =>
            baseRotation * Quaternion.Euler(-90f, 0f, 180f);

        private void FaceCamera()
        {
            Camera camera = viewCamera != null ? viewCamera : Camera.main;

            if (camera != null && billboard != null)
            {
                billboard.rotation = camera.transform.rotation;
            }
        }

        private void ApplyVisual()
        {
            if (bodyRenderer == null || definition == null)
            {
                return;
            }

            Color color = IsRepaired ? definition.repairedColor : definition.silhouetteColor;
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            bodyRenderer.GetPropertyBlock(block);
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            bodyRenderer.SetPropertyBlock(block);
        }
    }
}
