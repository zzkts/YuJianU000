using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 钩爪攻击结束时的强反馈（2026-12-10，原型）。
    ///
    /// 触发时机：钩爪从聚合体上脱落（<see cref="PrototypeBoatGrapple.Released"/>）。
    /// 四件事同时发生，总时长 1 秒：
    ///   1. 脱落点炸一圈白色粒子；
    ///   2. 摄像机朝脱落点推近、拉低 FOV（聚焦）；
    ///   3. Time.timeScale 1 → 0.5 缓降，保持 0.5 秒，再缓升回 1；
    ///   4. 期间**忽略鼠标转向**——转摇杆是按鼠标位移累积的，慢动作压不住它，不吃输入才真不晕。
    ///
    /// 为什么摄像机是「叠加偏移」而不是「接管」：
    /// 小船的运动相机每帧在 Update 里写位姿，本类在 LateUpdate 里叠加一个会衰减到 0 的偏移。
    /// 权重归零时偏移也就是零，相机自然回到小船视角，不需要「还原到某个存档位姿」——
    /// 那种做法在船还在动的时候一定会有一次硬跳。
    ///
    /// 还原：菜单「屿见 / 原型 / 钩爪 / ⑩ 还原强反馈」会把本组件删掉并把 timeScale 复位。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeGrappleFinisher : MonoBehaviour
    {
        [Header("引用（留空自动找）")]
        [SerializeField] private PrototypeBoatGrapple grapple;
        [SerializeField] private Camera viewCamera;

        [Header("节奏")]
        [Tooltip("整段时长（秒，真实时间，不受 timeScale 影响）")]
        [SerializeField, Min(0.2f)] private float duration = 1f;

        [Tooltip("推近/减速分别占多少秒。两段加起来应小于 duration")]
        [SerializeField, Min(0.01f)] private float rampSeconds = 0.25f;

        [Tooltip("慢动作目标倍率")]
        [SerializeField, Range(0.05f, 1f)] private float slowTimeScale = 0.3f;

        [Header("摄像机")]
        [Tooltip("镜头放大倍率。2 = 画面里物体大一倍，3 = 大两倍。按 FOV 的几何关系换算，不是简单乘系数")]
        [SerializeField, Range(1f, 6f)] private float zoomMagnification = 2.5f;

        [Tooltip("朝脱落点推进多少（占相机到该点距离的比例）。英雄镜头建议 0.3~0.45")]
        [SerializeField, Range(0f, 0.7f)] private float focusMoveRatio = 0.35f;

        [Tooltip("绕目标转多少度：给一点弧线，比直线推进更像运镜")]
        [SerializeField, Range(-90f, 90f)] private float heroOrbitDegrees = 22f;

        [Tooltip("转向脱落点的强度。1 = 完全看过去")]
        [SerializeField, Range(0f, 1f)] private float focusLookStrength = 1f;

        [Header("粒子")]
        [SerializeField, Range(4, 80)] private int particleCount = 28;
        [SerializeField, Min(0.01f)] private float particleLifetime = 0.55f;
        [SerializeField, Min(0f)] private float particleSpeed = 3.5f;
        [SerializeField, Min(0.01f)] private float particleSize = 0.16f;
        [SerializeField] private Color particleColor = Color.white;

        [Header("击杀反馈（规模与强度都更大）")]
        [Tooltip("这一下把目标打死时的放大倍率")]
        [SerializeField, Range(1f, 8f)] private float killMagnification = 4f;

        [Tooltip("击杀时的推近比例")]
        [SerializeField, Range(0f, 0.8f)] private float killPushRatio = 0.5f;

        [Tooltip("击杀时的环绕角")]
        [SerializeField, Range(-90f, 90f)] private float killOrbitDegrees = 34f;

        [Tooltip("击杀时的朝向锁定强度。1 = 完全锁死看向目标点；普通反馈用上面的 Focus Look Strength")]
        [SerializeField, Range(0f, 1f)] private float killFocusLookStrength = 1f;

        [Tooltip("击杀时的粒子数量")]
        [SerializeField, Range(4, 200)] private int killParticleCount = 90;

        [Tooltip("击杀时的粒子初速")]
        [SerializeField, Min(0f)] private float killParticleSpeed = 5.5f;

        [Tooltip("击杀时的慢放倍率（更慢一点）")]
        [SerializeField, Range(0.05f, 1f)] private float killSlowTimeScale = 0.18f;

        [Tooltip("击杀时的整段时长")]
        [SerializeField, Min(0.2f)] private float killDuration = 1.4f;

        [Header("调试")]
        [SerializeField] private bool logFlow = false;

        private bool playing;
        private bool lethalShot;
        private float elapsed;
        private Vector3 focusPoint;
        private float baseFov;

        /// <summary>相机挂在船的下面，位置只在创建时设过一次。特效必须相对它做偏移，不能直接传送。</summary>
        private float currentMagnification;
        private float currentPushRatio;
        private float currentOrbitDegrees;
        private int currentParticleCount;
        private float currentParticleSpeed;
        private float currentSlowTimeScale;
        private float currentDuration;
        private float currentLookStrength;

        // 触发瞬间把「机位到焦点」的距离与方向定死：之后相机在固定点上，
        // 不再随着船往前开而沿视线滑动（这就是「镜头没锁住」的手感来源）
        private float lockedDistance = 1f;
        private Vector3 lockedDirection = Vector3.back;

        private Vector3 naturalLocalPosition;
        private bool hasNaturalLocalPosition;
        private ParticleSystem burstSystem;

        /// <summary>特效是否正在播。</summary>
        public bool IsPlaying => playing;

        private void Awake()
        {
            ResolveReferences();

            if (grapple != null)
            {
                grapple.Released += OnReleased;
            }

            if (viewCamera != null)
            {
                baseFov = viewCamera.fieldOfView;
            }
        }

        private void OnDestroy()
        {
            if (grapple != null)
            {
                grapple.Released -= OnReleased;
            }

            RestoreAll();
        }

        private void OnDisable()
        {
            RestoreAll();
        }

        private void ResolveReferences()
        {
            if (grapple == null)
            {
                grapple = GetComponent<PrototypeBoatGrapple>();
            }

            if (grapple == null)
            {
                grapple = FindFirstObjectByType<PrototypeBoatGrapple>(FindObjectsInactive.Include);
            }

            if (viewCamera == null)
            {
                // 战斗相机是运行时创建的 BoatCamera（depth 100），没有 MainCamera 标签。
                // 直接拿 Camera.main / 第一个相机，很可能拿到被它压在下面的岛屿相机——改了也看不见。
                PrototypeBoatCombat combat = FindFirstObjectByType<PrototypeBoatCombat>(
                    FindObjectsInactive.Include);

                if (combat != null)
                {
                    viewCamera = combat.BoatCamera;
                }
            }

            if (viewCamera == null)
            {
                // 兜底：取 depth 最大的那台（合成时在最上面的就是它）
                Camera[] cameras = FindObjectsByType<Camera>(FindObjectsInactive.Exclude,
                    FindObjectsSortMode.None);

                for (int i = 0; i < cameras.Length; i++)
                {
                    if (viewCamera == null || cameras[i].depth > viewCamera.depth)
                    {
                        viewCamera = cameras[i];
                    }
                }
            }

            if (viewCamera == null)
            {
                viewCamera = Camera.main;
            }
        }

        private void OnReleased(Vector3 point, bool lethal)
        {
            Trigger(point, lethal);
        }

        /// <summary>
        /// 触发一次（默认普通反馈）。**正在播时再次触发会重播**——原来直接 return，
        /// 只要上一次因为任何原因停在 playing=true，后面的触发就全被吞掉（表现为「要再打一次才出现」）。
        /// </summary>
        public void Trigger(Vector3 point)
        {
            Trigger(point, false);
        }

        /// <summary>触发一次。<paramref name="lethal"/> = 这一下把目标打死了。</summary>
        public void Trigger(Vector3 point, bool lethal)
        {
            if (playing)
            {
                RestoreAll();
            }

            ResolveReferences();

            if (viewCamera == null)
            {
                Debug.LogWarning("[Finisher] 没找到相机，这次不播（慢放与推近都依赖相机）。", this);
                return;
            }

            playing = true;
            elapsed = 0f;
            focusPoint = point;
            lethalShot = lethal;

            // 两套参数：普通反馈 / 击杀反馈。击杀那套倍率更大、粒子更多、慢放更狠、时长更长。
            currentMagnification = lethal ? killMagnification : zoomMagnification;
            currentPushRatio = lethal ? killPushRatio : focusMoveRatio;
            currentOrbitDegrees = lethal ? killOrbitDegrees : heroOrbitDegrees;
            currentParticleCount = lethal ? killParticleCount : particleCount;
            currentParticleSpeed = lethal ? killParticleSpeed : particleSpeed;
            currentSlowTimeScale = lethal ? killSlowTimeScale : slowTimeScale;
            currentDuration = lethal ? killDuration : duration;

            // 击杀：默认完全锁死朝向；普通反馈沿用 Focus Look Strength（0.838 = 保留一点船身晃动）
            currentLookStrength = lethal ? killFocusLookStrength : focusLookStrength;
            baseFov = viewCamera.fieldOfView;

            naturalLocalPosition = viewCamera.transform.localPosition;
            hasNaturalLocalPosition = true;

            // 锁机位：距离与方向取触发那一刻，整段演出不再重算
            Vector3 toFocusAtTrigger = viewCamera.transform.position - focusPoint;
            lockedDistance = Mathf.Max(0.05f, toFocusAtTrigger.magnitude);
            lockedDirection = lockedDistance > 0.0001f
                ? toFocusAtTrigger / lockedDistance
                : Vector3.back;

            // 这一段不让人继续甩鼠标——这就是用户要的「不晕」
            PrototypeBoatGrapple.SuppressMouseTurn = true;

            SpawnBurst(point);

            Debug.Log($"[Finisher] 触发（{(lethal ? "击杀" : "普通")}）：时长 {currentDuration}s，" +
                      $"目标 timeScale {currentSlowTimeScale}，放大 {currentMagnification:0.0}×，" +
                      $"相机 {(viewCamera != null ? viewCamera.name : "缺失")}，" +
                      $"当前 timeScale {Time.timeScale:0.00}", this);
        }

        private void Update()
        {
            Tick(Time.unscaledDeltaTime);
        }

        /// <summary>
        /// 推进时间轴。单独暴露出来是为了能在 EditMode 里逐帧驱动、验证包络，
        /// 不必真的进 Play。（测试里直接调它。）
        /// </summary>
        public void Tick(float unscaledDeltaTime)
        {
            if (!playing)
            {
                return;
            }

            // 用真实时间推进：timeScale 正在被自己改，不能用 scaled delta
            elapsed += unscaledDeltaTime;

            // 看门狗：如果因为这个组件被禁用 / Update 断档，时间轴卡住，强制收尾
            if (elapsed > currentDuration * 3f)
            {
                Debug.LogWarning($"[Finisher] 时间轴异常（elapsed {elapsed:0.00}s），强制收尾。", this);
                RestoreAll();
                return;
            }

            float t = Mathf.Clamp01(elapsed / currentDuration);

            Time.timeScale = Mathf.Lerp(1f, currentSlowTimeScale, Weight(t));

            if (elapsed >= currentDuration)
            {
                RestoreAll();
            }
        }

        private void LateUpdate()
        {
            if (!playing || viewCamera == null || grapple == null)
            {
                return;
            }

            float weight = Weight(Mathf.Clamp01(elapsed / currentDuration));

            // 在 LateUpdate 再写一次 timeScale：如果有别的脚本在 Update 里每帧重置它，
            // 这一下能在同一帧末尾把它按回去，慢放才不会被悄悄吃掉。
            Time.timeScale = Mathf.Lerp(1f, currentSlowTimeScale, weight);

            if (weight <= 0f)
            {
                return;
            }

            Transform cameraTransform = viewCamera.transform;

            // 相机的「自然位姿」：位置由它在船上的原始局部坐标推出来（船在动，所以每帧重算），
            // 旋转由运动相机在本帧 Update 里写好。所有特效都在这个基座上插值，
            // 权重归零时就精确回到自然位姿——不会把相机永久挪走。
            Vector3 naturalPosition = hasNaturalLocalPosition && cameraTransform.parent != null
                ? cameraTransform.parent.TransformPoint(naturalLocalPosition)
                : cameraTransform.position;

            Quaternion naturalRotation = cameraTransform.rotation;

            if (lockedDistance > 0.01f)
            {
                // 英雄镜头：沿弧线推到更近的位置再看向目标。
                // 距离/方向用触发瞬间锁定的值——否则船一往前开，机位就跟着滑，看起来像没锁住。
                Vector3 orbited = Quaternion.Euler(0f, currentOrbitDegrees * weight, 0f) * lockedDirection;
                Vector3 heroPosition = focusPoint + orbited * (lockedDistance * (1f - currentPushRatio * weight));

                Vector3 finalPosition = Vector3.Lerp(naturalPosition, heroPosition, weight);
                cameraTransform.position = finalPosition;

                Quaternion look = Quaternion.LookRotation(focusPoint - finalPosition, Vector3.up);
                cameraTransform.rotation = Quaternion.Slerp(naturalRotation, look,
                    Mathf.Clamp01(currentLookStrength * weight));
            }

            viewCamera.fieldOfView = Mathf.Lerp(baseFov, FovForMagnification(baseFov, currentMagnification), weight);
        }

        /// <summary>
        /// 把「放大 N 倍」换算成 FOV。
        ///
        /// 直觉上会写成 fov = baseFov / N，那是错的：画面里物体的视高与 tan(fov/2) 成反比。
        /// 放大 N 倍要求 tan(fov/2) = tan(fov₀/2) / N。
        /// 例：fov₀ = 60°，N = 2 → tan(30°)/2 → fov ≈ 32.2°（不是 30°）。
        /// </summary>
        public static float FovForMagnification(float baseFov, float magnification)
        {
            if (magnification <= 1.001f)
            {
                return baseFov;
            }

            float tanHalf = Mathf.Tan(baseFov * 0.5f * Mathf.Deg2Rad) / magnification;

            return 2f * Mathf.Atan(tanHalf) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// 0 → 1 → 0 的权重曲线：前 rampSeconds 缓入，中间保持，最后 rampSeconds 缓出。
        /// </summary>
        public float Weight(float t)
        {
            float ramp = Mathf.Clamp01(rampSeconds / Mathf.Max(0.01f, currentDuration));
            float outStart = 1f - ramp;

            if (t < ramp)
            {
                return Mathf.SmoothStep(0f, 1f, t / ramp);
            }

            if (t > outStart)
            {
                return Mathf.SmoothStep(1f, 0f, (t - outStart) / ramp);
            }

            return 1f;
        }

        /// <summary>
        /// 复用同一套粒子系统：每次重击只是 `Emit` 一批粒子，不再 new GameObject / new Material。
        /// 原来每打一次重击都要建一个物体 + 材质 + 销毁，GC 抖动全落在最需要稳帧的那一秒。
        /// </summary>
        private void SpawnBurst(Vector3 point)
        {
            EnsureBurstSystem();

            if (burstSystem == null)
            {
                return;
            }

            ParticleSystem.MainModule main = burstSystem.main;
            main.startSpeed = currentParticleSpeed;
            main.startSize = particleSize;
            main.startLifetime = particleLifetime;
            main.startColor = particleColor;
            main.maxParticles = Mathf.Max(64, currentParticleCount * 4);

            burstSystem.transform.position = point;

            ParticleSystem.EmitParams emitParams = new ParticleSystem.EmitParams
            {
                position = point,
                applyShapeToPosition = false,
            };

            burstSystem.Emit(emitParams, currentParticleCount);
        }

        private void EnsureBurstSystem()
        {
            if (burstSystem != null)
            {
                return;
            }

            GameObject burstObject = new GameObject("GrappleFinisherBurst");
            burstObject.transform.SetParent(transform, false);

            // 先禁用再挂组件：AddComponent<ParticleSystem> 会立刻自动播放，
            // 播放中写 main.duration 会报 "Setting the duration while system is still playing"
            burstObject.SetActive(false);
            burstSystem = burstObject.AddComponent<ParticleSystem>();

            // 只配一次：这些值在播放中改会报错（duration 尤其），所以放创建期写死
            ParticleSystem.MainModule main = burstSystem.main;
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0.55f;
            main.maxParticles = 512;

            ParticleSystem.EmissionModule emission = burstSystem.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = burstSystem.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.15f;

            ParticleSystemRenderer particleRenderer = burstObject.GetComponent<ParticleSystemRenderer>();
            Material material = CreateParticleMaterial();

            if (material != null)
            {
                particleRenderer.material = material;
            }

            particleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            burstSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            burstObject.SetActive(true);
        }

        private Material CreateParticleMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");

            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            // 无头/批处理环境里 Shader.Find 可能一个都找不到；new Material(null) 会直接抛异常，
            // 这里退回渲染器自带的默认材质，宁可白方块也不能让整段特效崩掉。
            if (shader == null)
            {
                Debug.LogWarning("[Finisher] 找不到粒子 shader，粒子会用默认材质显示。", this);
                return null;
            }

            Material material = new Material(shader) { hideFlags = HideFlags.DontSave };

            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", particleColor);
            }

            if (material.HasProperty("_Color"))
            {
                material.SetColor("_Color", particleColor);
            }

            return material;
        }

        [ContextMenu("测试：立刻触发一次")]
        private void TestTrigger()
        {
            // 编辑期不要动全局 timeScale，否则会污染编辑器本身
            if (!Application.isPlaying)
            {
                Debug.Log("[Finisher] 这个测试要在 Play 中点。");
                return;
            }

            ResolveReferences();

            Vector3 point = viewCamera != null
                ? viewCamera.transform.position + viewCamera.transform.forward * 6f
                : transform.position + Vector3.forward * 6f;

            Trigger(point);
        }

        /// <summary>把全局状态全部复位。还原按钮和组件销毁都走这里。</summary>
        private void RestoreAll()
        {
            if (Time.timeScale != 1f)
            {
                Time.timeScale = 1f;
            }

            PrototypeBoatGrapple.SuppressMouseTurn = false;

            if (viewCamera != null && baseFov > 0f)
            {
                viewCamera.fieldOfView = baseFov;

                if (hasNaturalLocalPosition)
                {
                    viewCamera.transform.localPosition = naturalLocalPosition;
                }
            }

            if (logFlow)
            {
                Debug.Log("[Finisher] 复位：timeScale → 1，鼠标转向恢复。", this);
            }

            playing = false;
            elapsed = 0f;

            if (burstSystem != null)
            {
                // 只是清掉正在飞的粒子，不销毁系统本身
                burstSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }
    }
}
