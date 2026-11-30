using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 漂流瓶的纯表现层（2026-11-30 原型）。
    ///
    /// 一个瓶子就是「一个根物体 + 一个自己搭出来的低模 + 一个触发器碰撞体」，
    /// 不依赖任何预制体、材质资产或场景接线——用菜单「屿见/原型/漂流瓶/① 开启」生成根物体后
    /// 本组件会在 Awake 里把自己搭出来。删掉根物体即完全还原。
    ///
    /// 职责边界：只管「长什么样、怎么晃、怎么消失」。
    ///   · 什么时候生成、往哪漂、能不能点，全在 <see cref="PrototypeBottleSystem"/>；
    ///   · 本类不碰金币、不碰文化碎片、不碰区域。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBottleView : MonoBehaviour
    {
        [Header("外观")]
        [Tooltip("瓶身颜色。默认偏青，放在海面上不容易和海水混在一起")]
        [SerializeField] private Color bodyColor = new Color(0.42f, 0.92f, 0.95f, 1f);

        [Tooltip("软木塞颜色")]
        [SerializeField] private Color corkColor = new Color(0.72f, 0.55f, 0.34f, 1f);

        [Tooltip("整体缩放（世界单位）。相机在 60 距离、FOV 60 下，1 单位约等于 15 像素")]
        [SerializeField, Min(0.5f)] private float scale = 3f;

        [Tooltip("上下起伏的幅度（世界单位）")]
        [SerializeField, Min(0f)] private float bobAmplitude = 0.16f;

        [Tooltip("上下起伏的频率（次/秒）")]
        [SerializeField, Min(0.1f)] private float bobFrequency = 0.7f;

        [Header("高亮")]
        [Tooltip("鼠标悬停 / 可点击时的自发光强度倍数")]
        [SerializeField, Min(1f)] private float highlightEmission = 2.6f;

        private Transform visual;
        private Material bodyMaterial;
        private Material corkMaterial;
        private float bobPhase;
        private float baseY;
        private float currentEmission = 1f;
        private float targetEmission = 1f;
        private bool built;

        /// <summary>瓶子当前的世界半径，供系统做点击容差参考。</summary>
        public float WorldScale => scale;

        private void Awake()
        {
            bobPhase = Random.Range(0f, Mathf.PI * 2f);
            Build();
        }

        /// <summary>
        /// 系统在 AddComponent 之后调用（此时 Awake 已经跑过、模型已搭好），
        /// 所以这里要把颜色和尺寸真正刷到已经存在的物体上，而不是只改字段。
        /// </summary>
        public void Configure(Color color, float worldScale)
        {
            bodyColor = color;
            scale = Mathf.Max(0.5f, worldScale);

            if (!built)
            {
                return;
            }

            if (bodyMaterial != null)
            {
                if (bodyMaterial.HasProperty("_BaseColor"))
                {
                    bodyMaterial.SetColor("_BaseColor", bodyColor);
                }

                if (bodyMaterial.HasProperty("_Color"))
                {
                    bodyMaterial.SetColor("_Color", bodyColor);
                }

                ApplyEmission(currentEmission);
            }

            if (visual != null)
            {
                visual.localScale = Vector3.one * scale;
            }

            SphereCollider clickArea = GetComponent<SphereCollider>();

            if (clickArea != null)
            {
                clickArea.radius = scale * 0.75f;
            }
        }

        private void OnDestroy()
        {
            // 运行时 new 出来的材质不会自己回收，删物体时一起清掉，免得反复开关原型时泄漏
            if (bodyMaterial != null) Destroy(bodyMaterial);
            if (corkMaterial != null) Destroy(corkMaterial);
        }

        /// <summary>
        /// 把瓶子搭出来。用 CreatePrimitive 而不是预制体，是为了让原型不产生任何资产依赖。
        /// </summary>
        private void Build()
        {
            if (built)
            {
                return;
            }

            built = true;

            GameObject visualRoot = new GameObject("Visual");
            visual = visualRoot.transform;
            visual.SetParent(transform, false);
            visual.localRotation = Quaternion.Euler(0f, 0f, 12f);

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");

            if (shader == null)
            {
                shader = Shader.Find("Standard");
                Debug.LogWarning("[BottleView] 找不到 URP/Lit，已退回 Standard。水面颜色可能偏亮。", this);
            }

            bodyMaterial = CreateMaterial(shader, bodyColor);
            corkMaterial = CreateMaterial(shader, corkColor);

            Transform body = CreatePart(PrimitiveType.Cylinder, "Body", new Vector3(0f, 0f, 0f),
                new Vector3(0.62f, 0.78f, 0.62f), bodyMaterial);
            body.localRotation = Quaternion.identity;

            CreatePart(PrimitiveType.Cylinder, "Neck", new Vector3(0f, 0.92f, 0f),
                new Vector3(0.24f, 0.16f, 0.24f), bodyMaterial);

            CreatePart(PrimitiveType.Cylinder, "Cork", new Vector3(0f, 1.1f, 0f),
                new Vector3(0.28f, 0.09f, 0.28f), corkMaterial);

            visual.localScale = Vector3.one * scale;

            // 点击判定用一个大一点的触发器球：瓶子在远景里只有几十像素，按像素精确点会很难受
            SphereCollider clickArea = GetComponent<SphereCollider>();

            if (clickArea == null)
            {
                clickArea = gameObject.AddComponent<SphereCollider>();
            }

            clickArea.isTrigger = true;
            clickArea.radius = scale * 0.75f;
            clickArea.center = Vector3.zero;
        }

        private Transform CreatePart(PrimitiveType type, string name, Vector3 localPosition,
            Vector3 localScale, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;

            // CreatePrimitive 自带 Collider，这里全部删掉，只留根物体上的那个触发器
            Collider partCollider = part.GetComponent<Collider>();

            if (partCollider != null)
            {
                Destroy(partCollider);
            }

            Transform partTransform = part.transform;
            partTransform.SetParent(visual, false);
            partTransform.localPosition = localPosition;
            partTransform.localScale = localScale;

            MeshRenderer renderer = part.GetComponent<MeshRenderer>();

            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            return partTransform;
        }

        private static Material CreateMaterial(Shader shader, Color color)
        {
            Material material = new Material(shader) { name = "BottleRuntime" };

            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }

            if (material.HasProperty("_Color"))
            {
                material.SetColor("_Color", color);
            }

            if (material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * 1.1f);
            }

            if (material.HasProperty("_Smoothness"))
            {
                material.SetFloat("_Smoothness", 0.65f);
            }

            return material;
        }

        /// <summary>设定漂浮基准高度（水面高度 + 一点浮出水面的余量）。</summary>
        public void SetWaterLine(float waterY)
        {
            baseY = waterY;
            Vector3 position = transform.position;
            position.y = baseY;
            transform.position = position;
        }

        /// <summary>每帧由系统驱动：起伏 + 缓慢自转 + 高亮插值。</summary>
        public void Tick(float time)
        {
            if (visual == null)
            {
                return;
            }

            float bob = Mathf.Sin(time * Mathf.PI * 2f * bobFrequency + bobPhase) * bobAmplitude;
            visual.localPosition = new Vector3(0f, bob, 0f);

            // 只转 Y：瓶子倾斜 12° 是固定的，转起来才像漂在水上而不是在原地抖动
            visual.localRotation = Quaternion.Euler(0f, time * 26f, 12f);

            if (!Mathf.Approximately(currentEmission, targetEmission))
            {
                currentEmission = Mathf.MoveTowards(currentEmission, targetEmission, Time.deltaTime * 6f);
                ApplyEmission(currentEmission);
            }
        }

        /// <summary>鼠标悬停 / 刚生成时调用，让瓶子亮一点，提示「这个东西可以点」。</summary>
        public void SetHighlight(bool highlighted)
        {
            targetEmission = highlighted ? highlightEmission : 1f;
        }

        private void ApplyEmission(float multiplier)
        {
            if (bodyMaterial != null && bodyMaterial.HasProperty("_EmissionColor"))
            {
                bodyMaterial.SetColor("_EmissionColor", bodyColor * multiplier);
            }
        }

        /// <summary>被点开后播一下「放大 → 收缩」再交给系统销毁，避免奖励到账了但看不见发生了什么。</summary>
        public void PlayOpen()
        {
            StartCoroutine(PlayOpenRoutine());
        }

        private System.Collections.IEnumerator PlayOpenRoutine()
        {
            const float duration = 0.45f;
            float elapsed = 0f;
            Vector3 startScale = visual != null ? visual.localScale : Vector3.one;
            Vector3 peakScale = startScale * 1.35f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);

                if (visual != null)
                {
                    visual.localScale = t < 0.4f
                        ? Vector3.Lerp(startScale, peakScale, t / 0.4f)
                        : Vector3.Lerp(peakScale, Vector3.zero, (t - 0.4f) / 0.6f);
                }

                yield return null;
            }
        }
    }
}
