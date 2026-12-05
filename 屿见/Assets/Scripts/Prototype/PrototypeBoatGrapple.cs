using System;
using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 开船战斗原型的钩爪 + 攻击槽（2026-12-03 创建，12-05 按新机制重写）。
    ///
    /// 核心循环（一次交锋）：
    ///   左键抛钩（不需要瞄准，按下就飞）→ 路上碰到聚合体才咬上
    ///   → 没碰到就原路收回
    ///   → 咬上立刻掉 80 血，并锁定视角（由操控层执行）
    ///   → **逆时针拖动鼠标转摇杆**：每转 30° 加一次攻击槽，每转满一圈（360°）对聚合体造成 50 伤害
    ///   → 顺时针拖则扣槽
    ///   → 攻击槽自己持续衰减，掉到 0 就脱钩；充满则给对方一记重击（450）
    ///
    /// 2026-12-05 的机制变更（用户拍板）：
    ///   · **删掉了「朝反方向移动积槽」**。原来不后退就顶不满槽，现在移动与攻击槽完全无关，
    ///     移动只用于走位和调整钩爪距离。
    ///   · 攻击槽改为「逆时针拖动累积、顺时针拖动扣减」。
    ///   · 新增「每转一圈造成伤害」，让转动本身有即时反馈，而不是只在最后结算一次。
    ///   · 攻击槽耗尽后钩爪**不会瞬移回手**，而是留在原地，玩家要继续逆时针拖才能把它收回来
    ///     （收绳期间不积槽、不扣槽）。
    ///
    /// 「逆时针」在本工程的定义：**鼠标向左拖为逆时针、向右拖为顺时针**。
    /// 只读水平位移是刻意的——真画圆的判定在鼠标上极不稳定，而摇杆语义本来就是左右转。
    /// 判定给得很宽松：见 <see cref="clockwiseDeadZoneDegrees"/> 与 <see cref="minTurnSpeedPerSecond"/>。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBoatGrapple : MonoBehaviour
    {
        private enum State
        {
            Idle = 0,
            Tension = 1,
            Flying = 2,
            Retracting = 3,
            Reeling = 4,
        }

        [Header("钩爪")]
        [Tooltip("钩爪抛出力度（米/秒）。62 配 14 的重力：出膛方向与准星完全一致，" +
                 "20 米内下坠不到 0.8 米，基本瞄哪打哪")]
        [SerializeField, Min(5f)] private float hookSpeed = 62f;

        [Tooltip("重力加速度。14 比渔网点的 28 小得多——钩爪的出膛方向必须与准星一致")]
        [SerializeField, Min(1f)] private float gravity = 14f;

        [Tooltip("在相机俯仰角上额外抬高的角度。默认 0：钩爪沿准星方向出膛")]
        [SerializeField, Range(0f, 45f)] private float launchLiftDegrees = 0f;

        [Tooltip("仰角下限。允许负数：钩爪打的是水上目标")]
        [SerializeField, Range(-45f, 80f)] private float minElevationDegrees = -20f;
        [SerializeField, Range(10f, 89f)] private float maxElevationDegrees = 60f;

        [Header("弹道预览")]
        [SerializeField] private bool showTrajectory = true;
        [SerializeField] private Color trajectoryColor = new Color(1f, 0.95f, 0.75f, 0.35f);
        [SerializeField, Min(4)] private int trajectorySteps = 34;

        [Tooltip("没钩到时的收回速度（米/秒）。比抛出快：落空不该让玩家等")]
        [SerializeField, Min(5f)] private float hookRetractSpeed = 70f;

        [Tooltip("命中瞬间的伤害。结算一次，和敌人血量无关")]
        [SerializeField, Min(0f)] private float hookDamage = 80f;

        [Header("攻击槽")]
        [Tooltip("每秒自动衰减。这是张力来源：不转摇杆就会掉光")]
        [SerializeField, Min(1f)] private float decayPerSecond = 35f;

        [Tooltip("每次结算所需的转动角度。30° 结算一次 → 转一圈（360°）结算 12 次")]
        [SerializeField, Min(1f)] private float gaugeDegreesPerStep = 30f;

        [Tooltip("逆时针每结算一次加多少槽。12 次/圈 × 5 = 60/圈，" +
                 "配 35/秒的衰减，转一圈净赚 25 左右")]
        [SerializeField, Min(0f)] private float gaugeGainPerStep = 5f;

        [Tooltip("顺时针每结算一次扣多少槽。比加法略重，转错方向有代价但不致命")]
        [SerializeField, Min(0f)] private float gaugeLossPerStep = 8f;

        [Tooltip("钩中瞬间给个起始槽，免得玩家一钩上就来不及反应")]
        [SerializeField, Range(0f, 60f)] private float gaugeOnHook = 25f;

        [Header("转动判定（画圈）")]
        [Tooltip("鼠标单帧位移小于这个像素数就不采样：静止或微抖时方向不可靠")]
        [SerializeField, Min(0.5f)] private float minTurnPixels = 2f;

        [Tooltip("单帧可信的最大转角。超过视为采样跳变（画太快过了零点），丢弃这一帧")]
        [SerializeField, Min(1f)] private float maxStepDegrees = 90f;

        [Tooltip("低于这个角速度视为手抖，不结算也不扣槽（度/秒）")]
        [SerializeField, Min(0f)] private float minTurnSpeedPerSecond = 45f;

        [Tooltip("顺时针死区（度）。小于它的转角不判为「转错方向」，避免画圈时手抖被扣槽")]
        [SerializeField, Min(0f)] private float clockwiseDeadZoneDegrees = 3f;

        [Header("转动伤害")]
        [Tooltip("每转满一圈（360°）对聚合体造成的伤害。转动本身要有即时反馈，" +
                 "否则玩家只是在等槽满")]
        [SerializeField, Min(0f)] private float damagePerRevolution = 50f;

        [Header("脱钩收绳")]
        [Tooltip("攻击槽耗尽后，逆时针每结算一次收回多少米。距离 25 米约需 1.7 圈")]
        [SerializeField, Min(0.1f)] private float reelMetersPerStep = 0.5f;

        private Camera viewCamera;
        private Transform boat;
        private PrototypeBoatHud hud;
        private LineRenderer rope;
        private LineRenderer preview;

        private State state = State.Idle;
        private PrototypeBoatEnemy target;
        private float gauge;
        private float successFovKick;

        private GameObject hookHead;
        private Material hookHeadMaterial;
        private Vector3 hookVelocity;
        private float waterLevel = -1.4f;

        /// <summary>绳子的视觉起点（发射器机头）。为空时退回相机前方。</summary>
        private Transform ropeOrigin;

        /// <summary>未结算的转动角度（正 = 逆时针）。</summary>
        private float pendingDegrees;

        /// <summary>距下一次「一圈伤害」还差多少度。</summary>
        private float revolutionAccumulator;

        /// <summary>上一帧的鼠标位移向量，用来算「这一帧相对上一帧转了多少度」。</summary>
        private Vector2 previousMouseDelta;

        /// <summary>
        /// 累计旋转角度（逆时针为正，不归一化，可无限增长）。
        /// 甲板转杆直接读它做视觉旋转，所以「转杆转多少」和「槽涨多少」永远同一个来源。
        /// </summary>
        private float crankAngleDegrees;

        /// <summary>成功打出重击时触发，参数是伤害值。</summary>
        public event Action<float> OnSmash;

        /// <summary>钩爪是否处于「咬住敌人」的拉锯状态。移动速度会因此打折。</summary>
        public bool IsTensioning => state == State.Tension;

        /// <summary>攻击槽耗尽后的收绳状态。</summary>
        public bool IsReeling => state == State.Reeling;

        /// <summary>钩爪当前锁定的目标，没有则为空。操控层靠它做视角锁定。</summary>
        public PrototypeBoatEnemy Target => target;

        /// <summary>攻击槽 0~1。</summary>
        public float Gauge01 => Mathf.Clamp01(gauge / 100f);

        /// <summary>
        /// 累计旋转角度（逆时针为正，不归一化）。
        /// 甲板转杆直接读它做视觉旋转——转杆和攻击槽同一个来源，永远不会脱节。
        /// </summary>
        public float CrankAngleDegrees => crankAngleDegrees;

        /// <summary>由 <see cref="PrototypeBoatCombat"/> 在创建时注入依赖。</summary>
        public void Configure(Camera camera, Transform boatTransform, PrototypeBoatHud boatHud, float waterY)
        {
            viewCamera = camera;
            boat = boatTransform;
            hud = boatHud;
            waterLevel = waterY;
            BuildRope();
        }

        private void BuildRope()
        {
            GameObject ropeObject = new GameObject("Rope");
            ropeObject.transform.SetParent(transform, false);

            rope = ropeObject.AddComponent<LineRenderer>();
            rope.useWorldSpace = true;
            rope.positionCount = 2;
            rope.startWidth = 0.16f;
            rope.endWidth = 0.10f;
            rope.numCapVertices = 4;
            rope.alignment = LineAlignment.View;
            rope.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rope.receiveShadows = false;

            rope.material = PrototypeBoatMaterials.CreateUnlit(Color.white, "RopeRuntime");
            rope.enabled = false;

            GameObject previewObject = new GameObject("HookTrajectory");
            previewObject.transform.SetParent(transform, false);

            preview = previewObject.AddComponent<LineRenderer>();
            preview.useWorldSpace = true;
            preview.startWidth = 0.05f;
            preview.endWidth = 0.02f;
            preview.numCapVertices = 2;
            preview.alignment = LineAlignment.View;
            preview.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            preview.receiveShadows = false;
            preview.material = PrototypeBoatMaterials.CreateUnlit(trajectoryColor, "HookTrajectoryRuntime");
            preview.positionCount = 0;
            preview.enabled = false;
        }

        private void UpdateTrajectoryPreview()
        {
            if (preview == null)
            {
                return;
            }

            if (!showTrajectory || state != State.Idle || viewCamera == null)
            {
                if (preview.enabled)
                {
                    preview.enabled = false;
                }

                return;
            }

            Vector3 position = PrototypeBoatBallistics.LaunchPoint(viewCamera);
            Vector3 velocity = PrototypeBoatBallistics.LaunchVelocity(
                viewCamera, hookSpeed, launchLiftDegrees, minElevationDegrees, maxElevationDegrees);

            preview.enabled = true;
            preview.positionCount = trajectorySteps;

            const float step = 0.02f;
            int count = 0;

            for (int i = 0; i < trajectorySteps; i++)
            {
                velocity += Vector3.down * (gravity * step);
                Vector3 next = position + velocity * step;

                float toWater = PrototypeBoatBallistics.WaterContactDistance(position, next, waterLevel);

                if (toWater >= 0f)
                {
                    next = position + (next - position).normalized * toWater;
                }

                preview.SetPosition(count, next);
                count++;
                position = next;

                if (toWater >= 0f)
                {
                    break;
                }
            }

            preview.positionCount = count;
        }

        /// <summary>左键：空闲时抛钩。拉锯与收绳阶段左键不再参与攻击槽——改由鼠标转动驱动。</summary>
        public void PressAttack(Vector3 netVelocity, Vector3 inputVelocity)
        {
            if (state == State.Idle)
            {
                TryFire();
            }
        }

        private void TryFire()
        {
            if (viewCamera == null)
            {
                return;
            }

            EnsureHookHead();
            hookHead.SetActive(true);
            hookHead.transform.position = PrototypeBoatBallistics.LaunchPoint(viewCamera);

            hookVelocity = PrototypeBoatBallistics.LaunchVelocity(
                viewCamera, hookSpeed, launchLiftDegrees, minElevationDegrees, maxElevationDegrees);

            target = null;
            state = State.Flying;
            pendingDegrees = 0f;
            revolutionAccumulator = 0f;

            hud.SetPrompt("钩爪飞出去了…");
            hud.SetState("抛钩");

            if (rope != null)
            {
                rope.enabled = true;
            }
        }

        private void EnsureHookHead()
        {
            if (hookHead != null)
            {
                return;
            }

            hookHead = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            hookHead.name = "HookHead";
            hookHead.transform.SetParent(transform, false);
            hookHead.transform.localScale = Vector3.one * 0.34f;

            Collider headCollider = hookHead.GetComponent<Collider>();

            if (headCollider != null)
            {
                Destroy(headCollider);
            }

            hookHeadMaterial = PrototypeBoatMaterials.CreateUnlit(new Color(1f, 0.86f, 0.45f), "HookHeadRuntime");

            MeshRenderer renderer = hookHead.GetComponent<MeshRenderer>();

            if (renderer != null)
            {
                renderer.sharedMaterial = hookHeadMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private void AdvanceHook(float deltaTime)
        {
            if (hookHead == null)
            {
                Finish(false, "钩爪丢失");
                return;
            }

            Vector3 position = hookHead.transform.position;

            hookVelocity += Vector3.down * (gravity * deltaTime);
            Vector3 next = position + hookVelocity * deltaTime;
            float stepLength = Vector3.Distance(position, next);

            if (stepLength <= 0.0001f)
            {
                BeginRetract("钩爪停住了");
                return;
            }

            Vector3 direction = (next - position) / stepLength;

            bool hasHit = Physics.Raycast(position, direction, out RaycastHit hit, stepLength,
                PrototypeBoatLayers.HookMask, QueryTriggerInteraction.Ignore);

            float toWater = PrototypeBoatBallistics.WaterContactDistance(position, next, waterLevel);

            if (toWater >= 0f && (!hasHit || toWater < hit.distance))
            {
                hookHead.transform.position = position + direction * toWater;
                BeginRetract("钩爪落水了");
                return;
            }

            if (hasHit)
            {
                hookHead.transform.position = hit.point;

                int layer = hit.collider.gameObject.layer;

                if (PrototypeBoatLayers.IsEnemyLayer(layer))
                {
                    PrototypeBoatEnemy enemy = hit.collider.GetComponentInParent<PrototypeBoatEnemy>();

                    if (enemy != null && enemy.IsAlive)
                    {
                        target = enemy;
                        Attach();
                        return;
                    }
                }

                BeginRetract(PrototypeBoatLayers.IsWaterLayer(layer) ? "钩爪落水了" : "钩到别的东西了");
                return;
            }

            hookHead.transform.position = next;
            DrawRope();
        }

        private void BeginRetract(string reason)
        {
            state = State.Retracting;
            target = null;

            hud.SetPrompt(reason + " —— 钩爪收回中");
            hud.SetState("收回");
        }

        private void AdvanceRetract(float deltaTime)
        {
            if (hookHead == null || viewCamera == null)
            {
                Finish(false, "钩爪丢失");
                return;
            }

            Vector3 position = hookHead.transform.position;
            Vector3 toMuzzle = Muzzle() - position;
            float step = hookRetractSpeed * deltaTime;

            if (toMuzzle.magnitude <= step)
            {
                Finish(false, "钩爪已收回（左键重新抛）");
                return;
            }

            hookHead.transform.position = position + toMuzzle.normalized * step;
            DrawRope();
        }

        /// <summary>钩头咬住：结算命中伤害、进入拉锯、给起始槽。</summary>
        private void Attach()
        {
            if (target == null || !target.IsAlive)
            {
                Finish(false, "目标在飞行途中消失了");
                return;
            }

            state = State.Tension;
            gauge = gaugeOnHook;
            pendingDegrees = 0f;
            revolutionAccumulator = 0f;

            target.TakeDamage(hookDamage);

            hud.SetPrompt("钩住了！逆时针拖动鼠标转摇杆");
            hud.SetState("拉锯中");
        }

        private Vector3 Muzzle()
        {
            // 有发射器就从机头出绳：玩家在甲板上看得见绳子从机器里伸出去。
            // 弹道本身仍从相机算（LaunchPoint），否则准星和落点会对不上。
            if (ropeOrigin != null)
            {
                return ropeOrigin.position;
            }

            return viewCamera.transform.position + viewCamera.transform.forward * 0.6f;
        }

        /// <summary>设置绳子起点（甲板发射器的机头）。由操控层在建好船之后调用。</summary>
        public void SetRopeOrigin(Transform origin)
        {
            ropeOrigin = origin;
        }

        /// <summary>
        /// 每帧由操控层喂进来的鼠标位移**向量**（不是单个分量）。
        ///
        /// 2026-12-05 改成「真画圈」判定：
        ///   旧版只看水平位移，向左拖 360 像素就等于转了一整圈——
        ///   而且玩家真画圈时，左半边的负位移和右半边的正位移会互相抵消，槽根本涨不上去。
        ///   现在取相邻两帧位移向量的夹角（<see cref="Vector2.SignedAngle"/>，逆时针为正）：
        ///     · 纯水平拖动 → 位移方向不变 → 转角 ≈ 0 → 不转，也不积槽；
        ///     · 真正逆时针画圈 → 方向连续旋转 → 转角逐帧累加 → 槽和转杆一起走。
        /// </summary>
        /// <param name="mouseDelta">本帧鼠标位移向量（像素，右为 +x、上为 +y）。</param>
        /// <param name="deltaTime">本帧时长，用于把转角换成角速度。</param>
        public void ApplyMouseTurn(Vector2 mouseDelta, float deltaTime)
        {
            if (state != State.Tension && state != State.Reeling)
            {
                // 不在拉锯/收绳：清掉方向基准，下次进拉锯从新方向重新起算
                previousMouseDelta = Vector2.zero;
                return;
            }

            if (deltaTime <= 0.0001f)
            {
                return;
            }

            float minSqr = minTurnPixels * minTurnPixels;

            // 鼠标几乎没动：方向不可靠，清掉基准
            if (mouseDelta.sqrMagnitude < minSqr)
            {
                previousMouseDelta = Vector2.zero;
                return;
            }

            // 还没有基准方向：这一帧只用来定基准
            if (previousMouseDelta.sqrMagnitude < minSqr)
            {
                previousMouseDelta = mouseDelta;
                return;
            }

            float step = Vector2.SignedAngle(previousMouseDelta, mouseDelta);
            previousMouseDelta = mouseDelta;

            float absStep = Mathf.Abs(step);

            // 采样跳变（画太快、绕过了零点）不可信，丢弃这一帧
            if (absStep <= 0.0001f || absStep > maxStepDegrees)
            {
                return;
            }

            // 角速度太慢视为手抖：既不结算也不扣槽
            if (absStep / deltaTime < minTurnSpeedPerSecond)
            {
                return;
            }

            crankAngleDegrees += step;

            if (state == State.Reeling)
            {
                // 收绳只认逆时针，而且不积槽——槽已经归零，这里只把钩子拉回来
                if (step > 0f && absStep >= clockwiseDeadZoneDegrees)
                {
                    ReelIn(absStep);
                }

                return;
            }

            // 拉锯阶段
            if (step > 0f)
            {
                OnCounterClockwise(absStep);
            }
            else if (absStep >= clockwiseDeadZoneDegrees)
            {
                OnClockwise(absStep);
            }
        }

        /// <summary>逆时针：积槽 + 累计转圈伤害。</summary>
        private void OnCounterClockwise(float degrees)
        {
            pendingDegrees += degrees;

            int steps = Mathf.FloorToInt(pendingDegrees / Mathf.Max(1f, gaugeDegreesPerStep));

            if (steps > 0)
            {
                pendingDegrees -= steps * gaugeDegreesPerStep;
                gauge = Mathf.Min(100f, gauge + steps * gaugeGainPerStep);
            }

            // 转圈伤害：转满 360° 打一次，转得再快也按整圈结算
            revolutionAccumulator += degrees;

            while (revolutionAccumulator >= 360f)
            {
                revolutionAccumulator -= 360f;
                ApplyRevolutionDamage();
            }

            if (hud != null)
            {
                hud.SetGauge(Gauge01, new Color(0.4f, 1f, 0.55f));
            }

            if (gauge >= 100f)
            {
                gauge = 100f;
                Smash();
            }
        }

        /// <summary>顺时针：扣槽。扣得比加得重一点，转错方向有代价。</summary>
        private void OnClockwise(float degrees)
        {
            int steps = Mathf.FloorToInt(degrees / Mathf.Max(1f, gaugeDegreesPerStep));

            if (steps <= 0)
            {
                return;
            }

            gauge = Mathf.Max(0f, gauge - steps * gaugeLossPerStep);

            if (hud != null)
            {
                hud.SetGauge(Gauge01, new Color(1f, 0.42f, 0.38f));
                hud.SetPrompt("转反了！逆时针转回来");
            }

            if (gauge <= 0f)
            {
                gauge = 0f;
                BeginReel("攻击槽耗尽 —— 钩爪脱开了，逆时针把钩爪收回来");
            }
        }

        /// <summary>每转满一圈的伤害。判定敌人还活着才打，避免对着尸体转圈刷伤害。</summary>
        private void ApplyRevolutionDamage()
        {
            if (target == null || !target.IsAlive)
            {
                return;
            }

            if (damagePerRevolution <= 0f)
            {
                return;
            }

            target.TakeDamage(damagePerRevolution);

            if (hud != null)
            {
                hud.FlashDamage($"{damagePerRevolution:0} 伤害");
            }
        }

        /// <summary>槽耗尽：钩爪脱开，留在原地，等玩家摇回来。不瞬移回手。</summary>
        private void BeginReel(string message)
        {
            // 钩头必须留在原地可见——「脱开了但还挂在那儿」是玩家能直接看懂的状态。
            // 如果因为任何原因钩头没了（被销毁、被关掉），这里补一个出来，
            // 否则收绳阶段会对着一个不存在的物体算距离，表现为「拖鼠标没反应」。
            if (hookHead == null || !hookHead.activeSelf)
            {
                EnsureHookHead();
                hookHead.SetActive(true);
                hookHead.transform.position = target != null ? target.transform.position : Muzzle();
            }

            target = null;
            state = State.Reeling;
            pendingDegrees = 0f;
            revolutionAccumulator = 0f;

            hud.SetPrompt(message + " —— 按住鼠标向左拖，把钩爪摇回来");
            hud.SetState("收绳");

            if (rope != null)
            {
                rope.enabled = true;
            }
        }

        /// <summary>收绳：按转动角度把钩头往枪口拉。绳子画出来，玩家能看到进度。</summary>
        private void ReelIn(float degrees)
        {
            if (hookHead == null || viewCamera == null)
            {
                Finish(false, "钩爪丢失");
                return;
            }

            int steps = Mathf.FloorToInt(degrees / Mathf.Max(1f, gaugeDegreesPerStep));

            if (steps <= 0)
            {
                return;
            }

            Vector3 muzzle = Muzzle();
            Vector3 position = hookHead.transform.position;
            Vector3 toMuzzle = muzzle - position;
            float distance = toMuzzle.magnitude;

            if (distance <= 0.001f)
            {
                Finish(false, "钩爪已收回（左键重新抛）");
                return;
            }

            float pull = steps * reelMetersPerStep;

            if (distance <= pull)
            {
                Finish(false, "钩爪已收回（左键重新抛）");
                return;
            }

            hookHead.transform.position = position + toMuzzle.normalized * pull;
            DrawRope();

            if (hud != null)
            {
                hud.SetPrompt($"收绳中… 还剩 {Mathf.Max(0f, distance - pull):0.0} 米（继续逆时针）");
                hud.SetRopeInfo(Mathf.Max(0f, distance - pull));
            }
        }

        public void Tick(float deltaTime, Vector3 netVelocity, Vector3 inputVelocity)
        {
            UpdateTrajectoryPreview();

            if (state == State.Flying)
            {
                AdvanceHook(deltaTime);
                return;
            }

            if (state == State.Retracting)
            {
                AdvanceRetract(deltaTime);
                return;
            }

            if (state == State.Reeling)
            {
                // 收绳进度完全由转动驱动，这里只负责画绳子
                DrawRope();
                return;
            }

            if (state != State.Tension)
            {
                return;
            }

            if (target == null || !target.IsAlive)
            {
                Finish(false, "目标碎了");
                return;
            }

            gauge -= decayPerSecond * deltaTime;

            if (gauge <= 0f)
            {
                gauge = 0f;
                BeginReel("攻击槽耗尽 —— 钩爪脱开了，逆时针把钩爪收回来");
                return;
            }

            float distance = Vector3.Distance(boat.position, target.transform.position);

            DrawRope();

            if (hud != null)
            {
                hud.SetGauge(Gauge01, ResolveGaugeColor());
                hud.SetRopeInfo(distance);
            }
        }

        /// <summary>
        /// 槽色：绿 = 槽在涨（刚才在逆时针转），橙 = 静止等衰减，红 = 正在被扣。
        /// 转动是瞬时判断，所以这里读的是「最近一次结算的方向」。
        /// </summary>
        private Color ResolveGaugeColor()
        {
            return gauge > gaugeOnHook
                ? new Color(0.4f, 1f, 0.55f)
                : new Color(1f, 0.72f, 0.3f);
        }

        private void DrawRope()
        {
            if (rope == null || viewCamera == null)
            {
                return;
            }

            bool headDriven = state == State.Flying || state == State.Retracting || state == State.Reeling;

            if (!headDriven && target == null)
            {
                return;
            }

            Vector3 tip = headDriven && hookHead != null
                ? hookHead.transform.position
                : target.transform.position;

            rope.SetPosition(0, Muzzle());
            rope.SetPosition(1, tip);
        }

        private void Smash()
        {
            float damage = target.SmashDamage;
            target.TakeDamage(damage);

            OnSmash?.Invoke(damage);
            successFovKick = 1f;

            if (hud != null)
            {
                hud.FlashDamage($"{damage:0} 伤害！");
            }

            Finish(true, "重击命中！");
        }

        private void Finish(bool success, string message)
        {
            target = null;
            state = State.Idle;
            gauge = 0f;
            pendingDegrees = 0f;
            revolutionAccumulator = 0f;
            previousMouseDelta = Vector2.zero;

            if (hookHead != null)
            {
                hookHead.SetActive(false);
            }

            if (rope != null)
            {
                rope.enabled = false;
            }

            if (hud != null)
            {
                hud.SetGauge(0f, Color.white);
                hud.SetRopeInfo(0f);
                hud.SetPrompt(success ? message : message + "（左键重新发射）");
                hud.SetState(success ? "命中" : "空闲");
            }
        }

        /// <summary>重击时的视野冲击，由操控层每帧读走。</summary>
        public float ConsumeFovKick(float deltaTime)
        {
            if (successFovKick <= 0f)
            {
                return 0f;
            }

            successFovKick = Mathf.Max(0f, successFovKick - deltaTime * 3.5f);
            return Mathf.Sin(successFovKick * Mathf.PI) * 6f;
        }
    }
}
