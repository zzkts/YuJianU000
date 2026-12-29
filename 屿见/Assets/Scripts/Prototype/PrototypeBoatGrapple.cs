using System;
using System.Collections.Generic;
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
    ///   → **向下滚轮回收**：每转 30° 加一次攻击槽，每转满一圈（360°）对聚合体造成 50 伤害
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

            /// <summary>命中后挂太久：钩爪自行脱落，自由落体到水面，再走收回。</summary>
            Falling = 5,

            /// <summary>槽满重击的子弹时间：伤害已结算，钩爪仍咬在目标上，等慢放结束再收绳。</summary>
            BulletTime = 6,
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

        [Header("多钩爪")]
        [Tooltip("每只钩爪发射时的散射偏差（度）。0 = 全部打同一点")]
        [SerializeField, Range(0f, 15f)] private float fireScatterDegrees = 4f;

        [Tooltip("攻击槽积满时的暴击倍率。重击伤害 = 钩爪伤害 × 这个值（默认 2 = 双倍暴击）")]
        [SerializeField, Min(1f)] private float critMultiplier = 2f;

        [Header("转动灵敏度")]
        [Tooltip("每结算一次所需的转动角度。30° 结算一次 → 转一圈（360°）结算 12 次。\n\n" +
                 "这里只管「转多少度算一次有效操作」。耐力上限、每次涨多少、每秒衰减多快，" +
                 "全部在敌人身上（PrototypeBoatEnemy）——那条槽本质是敌人的耐力条，" +
                 "每个敌人可以有自己的长度和恢复速度")]
        [SerializeField, Min(1f)] private float gaugeDegreesPerStep = 30f;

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

        [Header("滚轮回收（2026-12-17 取代画圈拖拽）")]
        [Tooltip("鼠标滚轮每滚一格等效转动的角度。默认 30° = 一结算步；12 格 = 一圈（触发一次转动伤害）")]
        [SerializeField, Min(1f)] private float wheelDegreesPerNotch = 30f;

        [Tooltip("一次滚轮事件算一格的原始值阈值：Windows 一格报 120，部分平台报 1；小于 10 按 1 处理")]
        [SerializeField, Min(1f)] private float wheelRawPerNotch = 120f;

        [Header("脱钩收绳")]
        [Tooltip("攻击槽耗尽后，逆时针每结算一次收回多少米。距离 25 米约需 1.7 圈")]
        [SerializeField, Min(0.1f)] private float reelMetersPerStep = 0.5f;

        private Camera viewCamera;
        private Transform boat;
        private PrototypeBoatHud hud;
        private LineRenderer rope;
        private LineRenderer preview;

        private State state = State.Idle;

        // 脱落后的下落速度
        private Vector3 fallVelocity;
        private PrototypeBoatEnemy target;
        private float successFovKick;

        /// <summary>钩爪养成（等级 / 装备槽 / 效果换算）。留空自动找。</summary>
        [SerializeField] private PrototypeGrappleLoadout loadout;

        /// <summary>震动型的持续伤害计时器。</summary>
        private float shockTimer;

        /// <summary>每转完一圈的视野脉冲（1 = 刚触发，随时间衰减到 0）。</summary>
        private float revolutionFovKick;

        /// <summary>主钩爪之外的钩爪。主钩爪沿用原有状态机，其余的走这套轻量流程。</summary>
        private class ExtraHook
        {
            public GameObject Head;
            public LineRenderer Rope;
            public Vector3 Velocity;
            public PrototypeBoatEnemy Target;
            public Vector3 Anchor;
            public bool Retracting;

            /// <summary>2026-12-19 模型②：自动武器投出的钩爪（不占主钩爪状态机，不受手动收绳牵连）。</summary>
            public bool IsAutoWeapon;

            /// <summary>模型② 的武器类型（只有 IsAutoWeapon 为 true 时有意义）。</summary>
            public GrappleType Weapon;

            /// <summary>震动型自动钩爪的 tick 计时。</summary>
            public float ShockTimer;
        }

        private readonly List<ExtraHook> extras = new List<ExtraHook>();

        [Header("重击演出")]
        [Tooltip("槽满后子弹时间持续多久（真实时间，不受 timeScale 影响）。应与强反馈组件的 Duration 对齐")]
        [SerializeField, Min(0.1f)] private float bulletTimeSeconds = 1f;

        [Tooltip("子弹时间里船的移动速度倍率。0.2 = 只剩两成速度")]
        [SerializeField, Range(0.05f, 1f)] private float bulletTimeMoveScale = 0.2f;

        /// <summary>本轮是否打出过重击。收绳结束时的提示语要用「命中」而不是「收回」。</summary>
        private bool smashedThisAttack;

        private float bulletTimeRemaining;

        /// <summary>音效播放器（同物体）。缺了不影响玩法，只是没声音。</summary>
        private PrototypeBoatAudio audio;

        private GameObject hookHead;
        private Material hookHeadMaterial;
        private Vector3 hookVelocity;

        /// <summary>
        /// 钩爪咬住的那个点（世界坐标）。绳子终点与钩头都停在这里，
        /// **不跟着聚合体中心走**——把钩子吸到怪的中心在视觉上说不通，
        /// 钩子应该钉在它打中的地方。
        /// </summary>
        private Vector3 attachPoint;
        private float waterLevel = -1.4f;

        /// <summary>绳子的视觉起点（发射器机头）。为空时退回相机前方。</summary>
        private Transform ropeOrigin;

        /// <summary>未结算的转动角度（正 = 逆时针）。</summary>
        private float pendingDegrees;

        /// <summary>距下一次「一圈伤害」还差多少度。</summary>
        private float revolutionAccumulator;

        /// <summary>上一帧的鼠标位移向量，用来算「这一帧相对上一帧转了多少度」。</summary>
        private Vector2 previousMouseDelta;

        /// <summary>滚轮不足一格的余量（归一成「格」后的小数部分）。</summary>
        private float wheelNotchRemainder;

        /// <summary>
        /// 向下滚轮后回收循环音的保持窗口（真实秒）。向下滚刷新并保持响，
        /// 停滚 / 向上滚归零后由 Tick 淡出。用真实时间计时，子弹时间也能照常淡出。
        /// 调小更跟手；太小的话连续慢滚会在两格之间断音。
        /// </summary>
        [Header("钩爪回收音响应")]
        [Tooltip("停滚后回收音还保持多久（秒）。越小越跟手，太小连续慢滚会断音")]
        [SerializeField, Range(0.05f, 1f)] private float wheelRetractHoldSeconds = 0.2f;
        private float wheelRetractHold;

        /// <summary>脱钩那一刻钩头到枪口的距离：收绳阶段向上滚（放绳）不能超过它。</summary>
        private float reelOutLimit;

        /// <summary>
        /// 累计旋转角度（逆时针为正，不归一化，可无限增长）。
        /// 甲板转杆直接读它做视觉旋转，所以「转杆转多少」和「槽涨多少」永远同一个来源。
        /// </summary>
        private float crankAngleDegrees;

        /// <summary>成功打出重击时触发，参数是伤害值。</summary>
        public event Action<float> OnSmash;

        /// <summary>
        /// **攻击槽累满、打出重击**的那一刻。参数是钩爪咬住的位置（世界坐标）。
        ///
        /// 2026-12-10 修正：原来挂在「攻击结束」上，结果正常收绳也会触发。
        /// 现在只认「槽满重击」——这是唯一值得放慢动作的瞬间。
        /// 多钩时副目标的槽满（SmashTarget）不触发，避免同一帧连播多次。
        /// 第二个参数 = **这一下是否把目标打死**，用来区分普通反馈与击杀反馈。
        /// </summary>
        public event Action<Vector3, bool> Released;

        /// <summary>钩爪是否处于「咬住敌人」的拉锯状态。移动速度会因此打折。</summary>
        /// <summary>
        /// 是否处于「钩爪还咬着」的状态。子弹时间也算——否则 <see cref="PrototypeBoatCombat"/>
        /// 会在那一秒里每帧把视角锁解开，镜头就会飘回去。
        /// </summary>
        public bool IsTensioning => state == State.Tension || state == State.BulletTime || HasEngagedExtras();

        /// <summary>镜头该看哪：优先看钩头（子弹时间要「聚焦鱼钩」），没有就退回目标本体。</summary>
        public Transform LookFocus
        {
            get
            {
                if (hookHead != null && hookHead.activeSelf)
                {
                    return hookHead.transform;
                }

                return target != null ? target.transform : null;
            }
        }

        /// <summary>攻击槽耗尽后的收绳状态。</summary>
        public bool IsReeling => state == State.Reeling;

        /// <summary>是否处于槽满重击的子弹时间。</summary>
        public bool IsInBulletTime => state == State.BulletTime;

        /// <summary>主钩爪是否空闲（没有咬住 / 没有飞行 / 没有收绳）。模型② 自动回收只在空闲时补，避免干扰手动。</summary>
        public bool IsIdle => state == State.Idle;

        /// <summary>当前场上还有几只附加钩爪（模型② 自动武器 / 手动多钩都算，供测试与调试用）。</summary>
        public int ExtraHookCount => extras.Count;

        /// <summary>子弹时间里船的移动速度倍率。</summary>
        public float BulletTimeMoveScale => bulletTimeMoveScale;

        /// <summary>钩爪当前锁定的目标，没有则为空。操控层靠它做视角锁定。</summary>
        public PrototypeBoatEnemy Target => NearestEngagedTarget();

        /// <summary>
        /// 已咬住的目标里离船最近的一只。牵引力只按这一只算（多钩叠加会把船拽穿）。
        /// </summary>
        private PrototypeBoatEnemy NearestEngagedTarget()
        {
            PrototypeBoatEnemy best = null;
            float bestDistance = float.MaxValue;
            Vector3 origin = boat != null ? boat.position : Vector3.zero;

            List<PrototypeBoatEnemy> engaged = CollectEngagedTargets();

            for (int i = 0; i < engaged.Count; i++)
            {
                float distance = Vector3.Distance(origin, engaged[i].transform.position);

                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = engaged[i];
                }
            }

            return best;
        }

        /// <summary>钩爪咬住的世界坐标（不是聚合体中心）。</summary>
        public Vector3 AttachPoint => attachPoint;

        /// <summary>攻击槽 0~1。</summary>
        public float Gauge01 => target != null ? target.Stamina01 : 0f;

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
                viewCamera, EffectiveHookSpeed(), launchLiftDegrees, minElevationDegrees, maxElevationDegrees);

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
            smashedThisAttack = false;

            if (viewCamera == null)
            {
                return;
            }

            // 发射时也要能读到配置：这里只在 Tick 里懒加载的话，
            // 「第一帧就按左键」会退化成单钩爪（多钩/分裂全失效）
            if (loadout == null)
            {
                loadout = GetComponent<PrototypeGrappleLoadout>();
            }

            EnsureHookHead();
            hookHead.SetActive(true);
            hookHead.transform.position = PrototypeBoatBallistics.LaunchPoint(viewCamera);

            hookVelocity = PrototypeBoatBallistics.LaunchVelocity(
                viewCamera, EffectiveHookSpeed(), launchLiftDegrees, minElevationDegrees, maxElevationDegrees);

            target = null;
            state = State.Flying;
            pendingDegrees = 0f;
            revolutionAccumulator = 0f;
            wheelNotchRemainder = 0f;
            wheelRetractHold = 0f;   // 新的一钩：上一轮滚轮保持窗口作废
            RefreshRetractAudio();

            hud.SetPrompt("钩爪飞出去了…");
            hud.SetState("抛钩");

            if (rope != null)
            {
                rope.enabled = true;
            }

            SpawnExtraHooks();
        }

        /// <summary>
        /// 一次左键要发射的钩爪总数：每个槽一只；装备分裂型的槽再按 <see cref="PrototypeGrappleLoadout.GetSplitHeadCount"/> 分出多个钩头。
        /// 主钩爪已经占了第一只，这里只补剩下的。
        /// </summary>
        private void SpawnExtraHooks()
        {
            int total = 1;
            float speed = EffectiveHookSpeed();

            if (loadout != null)
            {
                List<GrappleType> types = loadout.GetEquippedTypes();

                if (types.Count > 0)
                {
                    total = 0;

                    for (int i = 0; i < types.Count; i++)
                    {
                        // 2026-12-19 模型① 分裂流「钩头 +1/层」也算进发射总数
                        total += types[i] == GrappleType.Split
                            ? Mathf.Max(1, loadout.GetSplitHeadCount() + PrototypeGrowthModelFlow.SplitHeadsBonus)
                            : 1;
                    }
                }
            }

            if (total <= 1)
            {
                return;
            }

            Vector3 baseVelocity = PrototypeBoatBallistics.LaunchVelocity(
                viewCamera, speed, launchLiftDegrees, minElevationDegrees, maxElevationDegrees);

            for (int i = 1; i < total; i++)
            {
                extras.Add(CreateExtra(Scatter(baseVelocity, total)));
            }
        }

        /// <summary>给速度加一个随机散射。只改朝向，不改速度大小。</summary>
        private Vector3 Scatter(Vector3 baseVelocity, int total)
        {
            if (fireScatterDegrees <= 0f || total <= 1)
            {
                return baseVelocity;
            }

            float yaw = UnityEngine.Random.Range(-fireScatterDegrees, fireScatterDegrees);
            float pitch = UnityEngine.Random.Range(-fireScatterDegrees * 0.5f, fireScatterDegrees * 0.5f);

            return Quaternion.Euler(pitch, yaw, 0f) * baseVelocity;
        }

        private ExtraHook CreateExtra(Vector3 velocity)
        {
            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "HookExtra";
            head.transform.SetParent(transform, false);
            head.transform.localScale = Vector3.one * 0.34f;
            head.transform.position = PrototypeBoatBallistics.LaunchPoint(viewCamera);

            Collider headCollider = head.GetComponent<Collider>();

            if (headCollider != null)
            {
                DestroySafely(headCollider);
            }

            MeshRenderer renderer = head.GetComponent<MeshRenderer>();

            if (renderer != null && hookHeadMaterial != null)
            {
                renderer.sharedMaterial = hookHeadMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            GameObject ropeObject = new GameObject("RopeExtra");
            ropeObject.transform.SetParent(transform, false);

            LineRenderer extraRope = ropeObject.AddComponent<LineRenderer>();
            extraRope.useWorldSpace = true;
            extraRope.positionCount = 2;
            extraRope.startWidth = 0.12f;
            extraRope.endWidth = 0.07f;
            extraRope.numCapVertices = 4;
            extraRope.alignment = LineAlignment.View;
            extraRope.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            extraRope.receiveShadows = false;
            extraRope.material = PrototypeBoatMaterials.CreateUnlit(Color.white, "RopeExtraRuntime");

            return new ExtraHook
            {
                Head = head,
                Rope = extraRope,
                Velocity = velocity,
            };
        }

        /// <summary>
        /// 模型② 自动武器出手：朝指定目标抛一把「该类型武器」的钩爪（走附加钩爪通道，不占主钩爪状态机）。
        /// 命中 / 伤害沿用 AttachExtra 的结算，不复制；冷却与射程由 PrototypeGrowthModelFlow 管。
        /// 返回是否真的抛出去了（目标无效 / 弹道打不到返回 false）。
        /// </summary>
        public bool TryAutoWeapon(GrappleType type, PrototypeBoatEnemy targetOverride)
        {
            if (viewCamera == null || targetOverride == null || !targetOverride.IsAlive)
            {
                return false;
            }

            Vector3 origin = PrototypeBoatBallistics.LaunchPoint(viewCamera);
            Vector3 aimPoint = targetOverride.transform.position;

            if (!TrySolveAimVelocity(origin, aimPoint, EffectiveHookSpeed(), gravity, out Vector3 velocity))
            {
                return false;
            }

            int heads = 1;

            if (type == GrappleType.Split)
            {
                int level = PrototypeGrowthModelFlow.GetVampireWeaponLevel(GrappleType.Split);
                heads = Mathf.Max(1, 2 + Mathf.FloorToInt(level / 3f));
            }

            for (int i = 0; i < heads; i++)
            {
                Vector3 launch = velocity;

                if (i > 0)
                {
                    // 分裂型的其余钩头：绕 Y 轴散开一点（和手动多钩同一个「散射」语义）
                    launch = Quaternion.Euler(
                        UnityEngine.Random.Range(-2f, 2f),
                        UnityEngine.Random.Range(-4f, 4f),
                        0f) * velocity;
                }

                ExtraHook hook = CreateExtra(launch);
                hook.IsAutoWeapon = true;
                hook.Weapon = type;
                extras.Add(hook);
            }

            return true;
        }

        /// <summary>抛射物瞄准解算：已知出手点、目标点、初速与重力，求低弧线的初速度。</summary>
        private static bool TrySolveAimVelocity(Vector3 origin, Vector3 aim, float speed, float gravityValue,
            out Vector3 velocity)
        {
            velocity = Vector3.zero;
            Vector3 delta = aim - origin;
            float horizontal = new Vector2(delta.x, delta.z).magnitude;
            float v2 = speed * speed;
            float g = Mathf.Max(0.01f, gravityValue);

            if (horizontal < 0.05f)
            {
                if (delta.sqrMagnitude < 0.0001f)
                {
                    return false;
                }

                velocity = delta.normalized * speed;
                return true;
            }

            float discriminant = v2 * v2 - g * (g * horizontal * horizontal + 2f * delta.y * v2);

            if (discriminant < 0f)
            {
                return false;
            }

            float tan = (v2 - Mathf.Sqrt(discriminant)) / (g * horizontal);
            float angle = Mathf.Atan(tan);
            Vector3 flat = new Vector3(delta.x, 0f, delta.z) / horizontal;
            velocity = (flat * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle)) * speed;
            return true;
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
                DestroySafely(headCollider);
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

            HookFlightResult result = PrototypeHookFlight.Step(
                hookHead.transform, ref hookVelocity, gravity, deltaTime, waterLevel,
                out RaycastHit hit, out Vector3 stop);

            hookHead.transform.position = stop;

            switch (result)
            {
                case HookFlightResult.Stalled:
                    BeginRetract("钩爪停住了");
                    return;

                case HookFlightResult.Water:
                    BeginRetract("钩爪落水了");
                    return;

                case HookFlightResult.HitEnemy:
                    target = hit.collider.GetComponentInParent<PrototypeBoatEnemy>();
                    Attach();
                    return;

                case HookFlightResult.HitOther:
                    // 打到别的东西：分清「落水」和「砸到岛」，两句话对玩家意义不同
                    BeginRetract(hit.point.y <= waterLevel + 0.25f ? "钩爪落水了" : "钩到别的东西了");
                    return;
            }

            DrawRope();
        }


        private void BeginRetract(string reason)
        {
            state = State.Retracting;
            target = null;

            // hud 允许为空：EditMode 测试与无 HUD 的调用方都会走到这里
            if (hud != null)
            {
                hud.SetPrompt(reason + " —— 钩爪收回中");
                hud.SetState("收回");
            }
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

            // 2026-12-22 通用项「回收速度 +15%/层」
            float step = hookRetractSpeed * (1f + PrototypeGrowthModelFlow.HookRetractSpeedBonus) * deltaTime;

            if (toMuzzle.magnitude <= step)
            {
                Finish(smashedThisAttack, smashedThisAttack ? "重击命中！钩爪收回" : "钩爪已收回（左键重新抛）");
                return;
            }

            hookHead.transform.position = position + toMuzzle.normalized * step;
            DrawRope();
        }

        /// <summary>
        /// 咬住太久没有收回来：钩爪从命中点自行脱开，按重力掉向水面。
        /// 落到水面后再交给 <see cref="BeginRetract"/> 走原来的收回流程。
        /// </summary>
        private void BeginDetach(string reason)
        {
            target = null;
            state = State.Falling;
            fallVelocity = Vector3.zero;

            hud.SetPrompt(reason + " —— 钩爪脱开了，正掉向水面");
            hud.SetState("脱落");

            if (rope != null)
            {
                rope.enabled = true;
            }
        }

        private void AdvanceFalling(float deltaTime)
        {
            if (hookHead == null)
            {
                Finish(false, "钩爪丢失");
                return;
            }

            fallVelocity += Vector3.down * (gravity * deltaTime);

            Vector3 position = hookHead.transform.position;
            Vector3 next = position + fallVelocity * deltaTime;

            // 先看水面：钩爪掉进水里就停在水面，不再往下钻海床
            if (next.y <= waterLevel)
            {
                next.y = waterLevel;
                hookHead.transform.position = next;
                DrawRope();
                BeginRetract("钩爪落水了");
                return;
            }

            // 再看有没有实体：只认地面层，避免被正下方的敌人接住（那就变成"钩爪落地"了）
            int groundMask = PrototypeBoatLayers.Ground;
            float travel = Mathf.Max(0.01f, Vector3.Distance(position, next));

            if (groundMask != 0 &&
                Physics.Raycast(position, Vector3.down, out RaycastHit ground, travel,
                    groundMask, QueryTriggerInteraction.Ignore))
            {
                hookHead.transform.position = ground.point;
                DrawRope();
                BeginRetract("钩爪落地了");
                return;
            }

            hookHead.transform.position = next;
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

            // 钉在命中点：钩头留在它打中的位置，绳子也到这里为止
            attachPoint = hookHead != null ? hookHead.transform.position : target.transform.position;

            // 耐力在敌人身上：钩住即给它一个起始值，之后由转动推着走
            target.BeginStamina();
            pendingDegrees = 0f;
            revolutionAccumulator = 0f;

            float hookDamage = RollHookDamage();
            target.TakeDamage(hookDamage);

            if (hud != null)
            {
                hud.ShowFloatingDamage(attachPoint, hookDamage.ToString("0"));
            }

            PlayHookHit();
            hud.SetPrompt("钩住了！向下滚轮回收（向上回退）");
            hud.SetState("拉锯中");
        }

        /// <summary>
        /// 浮动伤害数字的锚点：优先用钩爪咬住的那个点；万一还没记下来就退回目标/枪口。
        /// 玩家要求「数字显示在钩住的地方」，所以这里不能用屏幕固定位置。
        /// </summary>
        private Vector3 FloatingAnchor()
        {
            if (attachPoint != Vector3.zero)
            {
                return attachPoint;
            }

            if (target != null)
            {
                return target.transform.position;
            }

            return Muzzle();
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
        /// 退出战斗时复位状态机。
        /// 绳索和钩头挂在战斗物体下（不随船销毁），所以要主动关掉，
        /// 否则下次进来会看到一根还在半空中的绳子。
        /// </summary>
        public void ResetForBattle()
        {
            DestroyAllExtras();

            target = null;
            state = State.Idle;

            // 退出战斗时把回收循环一并掐掉：Tick 不再跑，不能指望它来关
            ResolveAudio()?.SetHookRetract(false);
            pendingDegrees = 0f;
            smashedThisAttack = false;
            revolutionAccumulator = 0f;
            previousMouseDelta = Vector2.zero;
            wheelNotchRemainder = 0f;
            wheelRetractHold = 0f;
            reelOutLimit = 0f;
            crankAngleDegrees = 0f;
            successFovKick = 0f;
            revolutionFovKick = 0f;

            if (hookHead != null)
            {
                hookHead.SetActive(false);
            }

            if (rope != null)
            {
                rope.enabled = false;
            }

            if (preview != null)
            {
                preview.enabled = false;
            }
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
        /// <summary>
        /// 外部（收尾特效）期间为 true：忽略鼠标转向。
        /// 转摇杆是按鼠标位移累积的，和 deltaTime 无关，所以慢动作压不住它——
        /// 想不晕只能直接不吃输入。这是给「攻击结束后的那 1 秒」用的。
        /// </summary>
        public static bool SuppressMouseTurn { get; set; }

        /// <summary>
        /// 鼠标滚轮输入（2026-12-17）：**取代画圈拖拽**驱动摇杆/收绳。
        ///
        /// 方向约定（用户要求）：**向下滚 = 回收**，等效于原来的逆时针拖拽（涨槽 / 收绳 / 转杆正转）；
        /// **向上滚 = 相反方向**，等效于顺时针拖拽（扣槽 / 放绳）。
        /// 原来的鼠标位移画圈不再驱动摇杆——鼠标专心瞄准，滚轮专职回收，两件事不再抢同一只手。
        /// </summary>
        /// <param name="scroll">Mouse.current.scroll.ReadValue()：y 向上为正、向下为负。</param>
        public void ApplyWheelScroll(Vector2 scroll)
        {
            if (SuppressMouseTurn)
            {
                return;
            }

            if (scroll.y == 0f)
            {
                return;
            }

            if (state != State.Tension && state != State.Reeling && !HasEngagedExtras())
            {
                wheelNotchRemainder = 0f;
                return;
            }

            // 归一成「格」：Windows 滚一格报 ±120，有些平台报 ±1。
            // 用 10 当分界：120 明显大于它，1 明显小于它。
            float unit = Mathf.Abs(scroll.y) >= 10f ? wheelRawPerNotch : 1f;
            wheelNotchRemainder += scroll.y / unit;

            int notches = (int)wheelNotchRemainder;   // 向零取整：不足一格不触发
            if (notches == 0)
            {
                return;
            }

            wheelNotchRemainder -= notches;

            float degrees = Mathf.Abs(notches) * wheelDegreesPerNotch;
            bool reelingIn = notches < 0;   // 向下滚（y<0）= 回收

            // 回收循环音（2026-12-17）：只有向下滚才起播并刷新保持窗口；
            // 向上滚立刻清窗口 → 由 Tick 淡出，向上滑不触发回收音。
            wheelRetractHold = reelingIn ? wheelRetractHoldSeconds : 0f;
            RefreshRetractAudio();

            // 转杆视觉跟同一个来源：向下滚角度正涨，向上滚回退
            crankAngleDegrees += reelingIn ? degrees : -degrees;

            if (state == State.Reeling)
            {
                ReelBy(reelingIn ? degrees : -degrees);
                return;
            }

            if (reelingIn)
            {
                OnCounterClockwise(degrees);
            }
            else
            {
                OnClockwise(degrees);
            }
        }

        public void ApplyMouseTurn(Vector2 mouseDelta, float deltaTime)
        {
            if (SuppressMouseTurn)
            {
                previousMouseDelta = mouseDelta;
                return;
            }

            if (state != State.Tension && state != State.Reeling && !HasEngagedExtras())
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
        /// <summary>
        /// 攻击槽是否已满。带 0.5% 容差：HUD 画到满格时数值常常还差一点点，
        /// 而耐力又在按秒衰减——玩家看着「满了」却打不出来，只能再补一下。
        /// </summary>
        public static bool IsGaugeFull(PrototypeBoatEnemy enemy)
        {
            return enemy != null && (enemy.IsStaminaFull || enemy.Stamina01 >= 0.995f);
        }

        private void OnCounterClockwise(float degrees)
        {
            pendingDegrees += degrees;

            int steps = Mathf.FloorToInt(pendingDegrees / Mathf.Max(1f, gaugeDegreesPerStep));

            if (steps > 0)
            {
                pendingDegrees -= steps * gaugeDegreesPerStep;

                // 攻击型：每 10 级额外增加每次结算的槽获取量
                // 2026-12-19：模型①「攻击流 · 每次回收涨槽 +1 步」也加在这里
                int bonus = (loadout != null ? loadout.GetStrikeGaugeBonusSteps() : 0)
                            + PrototypeGrowthModelFlow.StrikeGaugeStepsBonus;

                if (target != null)
                {
                    target.AddStamina(steps * (target.StaminaGainPerStep + bonus));
                }

                // 附加钩爪咬住的其它怪：各自一条槽，同时推进
                for (int i = 0; i < extras.Count; i++)
                {
                    PrototypeBoatEnemy extraTarget = extras[i] != null ? extras[i].Target : null;

                    if (extraTarget == null || extraTarget == target || !extraTarget.IsAlive)
                    {
                        continue;
                    }

                    extraTarget.AddStamina(steps * (extraTarget.StaminaGainPerStep + bonus));
                }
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

            if (IsGaugeFull(target))
            {
                Smash();
            }

            // 附加钩爪的目标：满了各吃一记，清槽后继续拉（主钩爪那条走 Smash() 的收尾流程）
            for (int i = 0; i < extras.Count; i++)
            {
                PrototypeBoatEnemy extraTarget = extras[i] != null ? extras[i].Target : null;

                if (extraTarget == null || extraTarget == target || !extraTarget.IsAlive)
                {
                    continue;
                }

                if (IsGaugeFull(extraTarget))
                {
                    SmashTarget(extraTarget);
                    extraTarget.BeginStamina();
                }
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

            if (target != null)
            {
                target.DrainStamina(steps * target.StaminaLossPerStep);
            }

            for (int i = extras.Count - 1; i >= 0; i--)
            {
                ExtraHook hook = extras[i];

                if (hook == null || hook.Target == null)
                {
                    continue;
                }

                hook.Target.DrainStamina(steps * hook.Target.StaminaLossPerStep);

                if (hook.Target.Stamina01 <= 0f)
                {
                    // 这只崩了：单独脱开收回，不影响其它目标
                    RetractExtra(hook);
                }
            }

            if (hud != null)
            {
                hud.SetGauge(Gauge01, new Color(1f, 0.42f, 0.38f));
                hud.SetPrompt("滚反了！向下滚轮拉回来");
            }

            if (target == null || target.Stamina01 <= 0f)
            {
                BeginReel();
            }
        }

        /// <summary>每转满一圈的伤害 + 反馈。判定敌人还活着才打，避免对着尸体转圈刷伤害。</summary>
        private void ApplyRevolutionDamage()
        {
            // 屏幕反馈：FOV 收缩一下。和伤害解耦，哪怕每圈伤害配成 0，转满一圈也该有回应。
            revolutionFovKick = 1f;

            if (damagePerRevolution <= 0f)
            {
                return;
            }

            // 攻击型：每圈伤害 ×（1 + 等级加成 + 出海成长加成）
            // 设计稿 B5：两条加成按加法叠加，不是互相相乘。
            // 成长关闭时 RevolutionDamageScale == 1 → growthBonus == 0，结果与旧版一致。
            float multiplier = loadout != null ? loadout.GetStrikeDamageMultiplier() : 1f;
            float loadoutBonus = multiplier - 1f;
            float growthBonus = PrototypeGrowthModifiers.RevolutionDamageScale - 1f;

            // 2026-12-19 模型①：攻击流「每圈伤害 +20%/层」（加法进括号，和上面两条线并排）
            float modelBonus = PrototypeGrowthModelFlow.StrikeRevolutionBonus;

            // 2026-12-22 通用项「每圈伤害 +15%/层」（加法进括号，与其余每圈加成并排）
            float commonBonus = PrototypeGrowthModelFlow.HookRevDamageBonus;

            // 2026-12-21 攻击流基础效果：所有伤害 +50%（每圈伤害同样乘 1.5）
            // 2026-12-24 特殊道具「定潮木牌」：停船时造成的伤害 +100%
            float damage = damagePerRevolution * (1f + loadoutBonus + growthBonus + modelBonus + commonBonus)
                           * (1f + PrototypeGrowthModelFlow.StrikeDamageBonus)
                           * PrototypeBoatRelicBuffs.DamageMultiplier;
            int finalDamage = Mathf.RoundToInt(damage);

            // 所有咬住的目标各吃一次（主目标 + 附加钩爪的目标，已去重）
            List<PrototypeBoatEnemy> engaged = CollectEngagedTargets();

            for (int i = 0; i < engaged.Count; i++)
            {
                if (!engaged[i].IsAlive)
                {
                    continue;
                }

                engaged[i].TakeDamage(finalDamage);
            }

            if (engaged.Count > 0)
            {
                PlayDamageTick();
            }

            if (hud != null && engaged.Count > 0)
            {
                // 2026-12-12：伤害数字锚在钩爪咬住的位置，不再走屏幕中央
                string text = engaged.Count > 1 ? $"{finalDamage:0} ×{engaged.Count}" : $"{finalDamage:0}";
                hud.ShowFloatingDamage(FloatingAnchor(), text);
            }
        }
        /// <summary>槽耗尽：钩爪脱开，留在原地，等玩家摇回来。不瞬移回手。</summary>
        private void BeginReel()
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
            wheelNotchRemainder = 0f;
            reelOutLimit = hookHead != null ? Vector3.Distance(Muzzle(), hookHead.transform.position) : 0f;

            if (rope != null)
            {
                rope.enabled = true;
            }

            // 收绳时其余钩爪一并收回（它们的目标已经崩了）
            RetractAllExtras();

            // 2026-12-10：槽耗尽即脱手，不再给手摇窗口，也不再等任何计时
            BeginDetach("攻击槽耗尽");
        }

        private void ReelIn(float degrees)
        {
            ReelBy(degrees);
        }

        /// <summary>
        /// 收绳/放绳：正数 = 向枪口拉回（向下滚轮 / 旧逆时针），负数 = 往回放（向上滚轮 / 旧顺时针）。
        /// 放绳不超过脱钩那一刻的绳长（<see cref="reelOutLimit"/>），否则钩子会越放越远。
        /// </summary>
        private void ReelBy(float signedDegrees)
        {
            if (hookHead == null || viewCamera == null)
            {
                Finish(false, "钩爪丢失");
                return;
            }

            int steps = Mathf.FloorToInt(Mathf.Abs(signedDegrees) / Mathf.Max(1f, gaugeDegreesPerStep));

            if (steps <= 0)
            {
                return;
            }

            Vector3 muzzle = Muzzle();
            Vector3 position = hookHead.transform.position;
            Vector3 toMuzzle = muzzle - position;
            float distance = toMuzzle.magnitude;

            if (signedDegrees > 0f)
            {
                if (distance <= 0.001f)
                {
                    Finish(smashedThisAttack, smashedThisAttack ? "重击命中！钩爪收回" : "钩爪已收回（左键重新抛）");
                    return;
                }

                float pull = steps * reelMetersPerStep;

                if (distance <= pull)
                {
                    Finish(smashedThisAttack, smashedThisAttack ? "重击命中！钩爪收回" : "钩爪已收回（左键重新抛）");
                    return;
                }

                hookHead.transform.position = position + toMuzzle.normalized * pull;
                distance -= pull;
            }
            else
            {
                // 向上滚 = 放绳：沿原路送回，上限 = 脱钩时的绳长
                float push = steps * reelMetersPerStep;
                float limit = Mathf.Max(distance, reelOutLimit);
                float nextDistance = Mathf.Min(limit, distance + push);

                if (toMuzzle.sqrMagnitude > 0.000001f)
                {
                    hookHead.transform.position = muzzle - toMuzzle.normalized * nextDistance;
                }

                distance = nextDistance;
            }

            DrawRope();

            if (hud != null)
            {
                hud.SetPrompt($"收绳中… 还剩 {Mathf.Max(0f, distance):0.0} 米（滚轮向下收回 / 向上放回）");
                hud.SetRopeInfo(Mathf.Max(0f, distance));
            }
        }

        public void Tick(float deltaTime, Vector3 netVelocity, Vector3 inputVelocity)
        {
            // 懒加载养成数据：本组件没有自己的 Awake（靠 Combat 注入），
            // 而养成组件和它在同一个物体上，第一次 Tick 时找一次就够。
            if (loadout == null)
            {
                loadout = GetComponent<PrototypeGrappleLoadout>();
            }
            UpdateTrajectoryPreview();
            TickExtras(deltaTime);

            // 回收循环音（2026-12-17）：两个来源——
            //   1) 自动收回（没打中/落水/子弹时间结束）：整段 Retracting 都响，保持原样；
            //   2) 滚轮向下：ApplyWheelScroll 里把保持窗口刷满，停滚后自然淡出。
            // 注意「收绳 Reeling」不再无条件响：那一阶段向上滚是放绳，必须静音。
            // 每帧传同一个值只做比较，不会重启动（起停由 PrototypeBoatAudio 按翻转处理）。
            if (wheelRetractHold > 0f)
            {
                wheelRetractHold = Mathf.Max(0f,
                    wheelRetractHold - Mathf.Max(deltaTime, Time.unscaledDeltaTime));
            }

            RefreshRetractAudio();

            // 槽满就炸，**不等下一次转圈输入**。
            // 玩家看到槽满通常会停手（甚至以为已经打完了），而原来只在 OnCounterClockwise 里判定，
            // 停手就等于永远不触发——必须等到下一次攻击再动鼠标才「补」出来。
            // 这里改成每帧判定，满的那一刻当帧就打。
            if (state == State.Tension && IsGaugeFull(target))
            {
                Smash();
            }

            if (state == State.BulletTime)
            {
                // 慢放期间 timeScale 变小，这里必须用真实时间，否则 1 秒会被拖成 3 秒多。
                // 取两者较大值：游戏里 unscaled 更大（正确）；EditMode 测试里传一个大 delta 也能驱动。
                bulletTimeRemaining -= Mathf.Max(deltaTime, Time.unscaledDeltaTime);

                if (bulletTimeRemaining <= 0f)
                {
                    BeginRetract(smashedThisAttack ? "重击命中！" : "钩爪脱落");
                }

                return;
            }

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

            if (state == State.Falling)
            {
                AdvanceFalling(deltaTime);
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

            // 耐力在敌人身上：拉锯期间由敌人自己掉，掉光即脱钩
            // 出海成长「钩住时间 +20%」= 衰减速度按 StaminaDecayScale 放慢，钩得更久
            // 2026-12-19 模型① 震动流「缠紧」= 再乘 GripDecayScale（×0.85/层）
            // 2026-12-22 通用项「钩住时间 +20%/层」= 衰减 × 1/(1+加成)
            target.DecayStamina(deltaTime * PrototypeGrowthModifiers.StaminaDecayScale
                                * PrototypeGrowthModelFlow.HookHoldDecayScale
                                * PrototypeGrowthModelFlow.GripDecayScale);

            if (target.Stamina01 <= 0f)
            {
                BeginReel();
                return;
            }

            float distance = Vector3.Distance(boat.position, target.transform.position);

            // 震动型：拉锯期间按固定间隔持续掉血（不消耗耐力，纯输出）。
            // 用 while 而不是 if：万一某帧卡顿（interval 很短时会追帧），
            // 一次性补足欠下的几次，避免「帧率越低伤害越少」。
            if (loadout != null)
            {
                // 2026-12-19 模型① 震动流：震伤 +25%/层（加法）；震频 tick 间隔 ×0.85/层（乘法）
                // 2026-12-21：选震动流基础 +25% tick（含在 ShockTickDamageScale 里）；
                // 若锁的是攻击流而另槽带着震动型，同样吃「所有伤害 +50%」
                // 2026-12-24 特殊道具「定潮木牌」：停船时持续伤害同样 +100%
                float tickDamage = loadout.GetShockTickDamage() * PrototypeGrowthModelFlow.ShockTickDamageScale
                                   * (1f + PrototypeGrowthModelFlow.StrikeDamageBonus)
                                   * PrototypeBoatRelicBuffs.DamageMultiplier;

                if (tickDamage > 0f)
                {
                    float interval = Mathf.Max(0.05f,
                        loadout.GetShockTickInterval() * PrototypeGrowthModelFlow.ShockTickIntervalScale);
                    shockTimer += deltaTime;

                    while (shockTimer >= interval && target.IsAlive)
                    {
                        shockTimer -= interval;

                        // 2026-12-21：震动型的持续伤害也弹伤害数字（与普通钩爪命中同款 UI，锚在咬住点）
                        Vector3 anchor = FloatingAnchor();
                        target.TakeDamage(tickDamage);

                        if (hud != null)
                        {
                            hud.ShowFloatingDamage(anchor, $"{tickDamage:0}");
                        }
                    }
                }
            }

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
            if (target == null)
            {
                return new Color(1f, 0.72f, 0.3f);
            }

            // 耐力过了起始值（25%）就说明玩家在有效推进，给绿色正反馈
            return target.Stamina01 > 0.25f
                ? new Color(0.4f, 1f, 0.55f)
                : new Color(1f, 0.72f, 0.3f);
        }

        private void DrawRope()
        {
            if (rope == null || viewCamera == null)
            {
                return;
            }

            bool headDriven = state == State.Flying || state == State.Retracting ||
                              state == State.Reeling || state == State.Falling;

            if (!headDriven && target == null)
            {
                return;
            }

            Vector3 tip = headDriven && hookHead != null
                ? hookHead.transform.position
                : attachPoint;

            rope.SetPosition(0, Muzzle());
            rope.SetPosition(1, tip);
        }

        /// <summary>
        /// 编辑期调用 Destroy 会报错且不销毁（Unity 的限制）。
        /// 走这个包装，编辑期用 DestroyImmediate，运行期照常 Destroy。
        /// </summary>
        private static void DestroySafely(UnityEngine.Object target)
        {
            if (target == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(target);
            }
            else
            {
                DestroyImmediate(target);
            }
        }

        private void PlayHookHit() => ResolveAudio()?.PlayHookHit();

        private void PlayDamageTick() => ResolveAudio()?.PlayDamageTick();

        private void PlayCrit() => ResolveAudio()?.PlayCrit();

        private void PlayGaugeFull() => ResolveAudio()?.PlayGaugeFull();

        /// <summary>
        /// 把当前是否该响回收循环音推给音效组件。
        /// 两种情形算「该响」：自动收回状态（保持原样），或滚轮向下的保持窗口还没走完。
        /// 每帧传同一个值只做比较，不会重启动循环（起停仍由 PrototypeBoatAudio 处理）。
        /// </summary>
        private void RefreshRetractAudio()
        {
            bool active = state == State.Retracting || wheelRetractHold > 0f;
            ResolveAudio()?.SetHookRetract(active);
        }

        /// <summary>同物体上的音效组件；没有就返回 null（不报错，没声音而已）。</summary>
        private PrototypeBoatAudio ResolveAudio()
        {
            if (audio == null)
            {
                audio = GetComponent<PrototypeBoatAudio>();
            }

            return audio;
        }

#if UNITY_EDITOR
        /// <summary>测试用：跳过飞行，直接把目标设为咬住状态。</summary>
        public void AttachForTest(PrototypeBoatEnemy enemy)
        {
            target = enemy;
            state = State.Tension;
            attachPoint = enemy != null ? enemy.transform.position : Vector3.zero;
        }

        /// <summary>测试用：直接打一记重击，用来验证 Released 是否真的抛出。</summary>
        public void SmashForTest()
        {
            Smash();
        }
#endif

        /// <summary>强化后的钩爪伤害（不含暴击）。</summary>
        private float EffectiveHookDamage()
        {
            float damage = PrototypeGrappleDamage.BaseDamage(hookDamage, loadout);

            // 2026-12-21 模型① 攻击流：选中流派即生效的「所有伤害 +50%」
            // （钩住命中 / 附加钩爪命中走这里；重击也拿这个当基础伤害。未锁攻击流时为 0）
            // 2026-12-22 通用项「钩爪伤害 +10%/层」也乘在这里
            return damage * (1f + PrototypeGrowthModelFlow.StrikeDamageBonus)
                          * (1f + PrototypeGrowthModelFlow.HookDamageBonus);
        }

        /// <summary>
        /// 2026-12-19 模型① 分裂流：重击按「最大生命百分比」结算时，把三层专属强化算进去 ——
        /// 钩头 +1/层、单头 5%+2%/层、分叉衰减 0.75+0.07/层（未装分裂型 / 没锁分裂流 → 返回原值）。
        /// </summary>
        private float EffectiveSplitSmashPercent()
        {
            if (loadout == null)
            {
                return 0f;
            }

            float basePercent = loadout.GetSplitTotalPercent();

            if (basePercent <= 0f)
            {
                return 0f;
            }

            int headsBonus = PrototypeGrowthModelFlow.SplitHeadsBonus;
            float perHeadBonus = PrototypeGrowthModelFlow.SplitPerHeadBonus;
            float decayBonus = PrototypeGrowthModelFlow.SplitDecayBonus;

            if (headsBonus == 0 && perHeadBonus <= 0f && decayBonus <= 0f)
            {
                return basePercent;
            }

            int heads = Mathf.Max(1, loadout.GetSplitHeadCount() + headsBonus);
            float single = loadout.GetSplitBasePercent() + perHeadBonus;
            float decay = 0.75f + decayBonus;
            float total = 0f;

            for (int i = 0; i < heads; i++)
            {
                total += single * Mathf.Pow(decay, i);
            }

            return total;
        }

        /// <summary>钩爪命中伤害：按暴击率掷一次。暴击率来自工作间强化。</summary>
        private float RollHookDamage()
        {
            bool isCrit = UnityEngine.Random.value < PrototypeGrappleDamage.CritChance(loadout);

            if (isCrit)
            {
                PlayCrit();
            }

            // 2026-12-24 特殊道具「定潮木牌」：停船时造成的伤害 +100%（含暴击后的最终值）
            return PrototypeGrappleDamage.WithCrit(EffectiveHookDamage(), isCrit, critMultiplier)
                   * PrototypeBoatRelicBuffs.DamageMultiplier;
        }

        /// <summary>强化后的抛出力度。弹道预览要用同一个值，否则预览和实弹不一致。</summary>
        private float EffectiveHookSpeed()
        {
            float multiplier = loadout != null ? loadout.GetThrowSpeedMultiplier() : 1f;

            // 2026-12-22 通用项「抛钩力度 +10%/层」：预览与实弹一起缩放
            return hookSpeed * multiplier * (1f + PrototypeGrowthModelFlow.HookThrowSpeedBonus);
        }

        // ---------------- 附加钩爪 ----------------

        /// <summary>每帧推进所有附加钩爪：飞行 / 咬住后保持绳子 / 收回。</summary>
        private void TickExtras(float deltaTime)
        {
            // 附加钩爪咬住的怪也要随时间内耗，否则它们永远不会脱钩。
            // 用去重列表扣，避免「同一只怪被 3 只钩爪咬住 → 衰减三倍」。
            List<PrototypeBoatEnemy> decaying = CollectEngagedTargets();

            for (int i = 0; i < decaying.Count; i++)
            {
                if (decaying[i] != target)
                {
                    decaying[i].DecayStamina(deltaTime * PrototypeGrowthModifiers.StaminaDecayScale
                                             * PrototypeGrowthModelFlow.HookHoldDecayScale
                                             * PrototypeGrowthModelFlow.GripDecayScale);
                }
            }

            for (int i = extras.Count - 1; i >= 0; i--)
            {
                ExtraHook hook = extras[i];

                if (hook == null || hook.Head == null)
                {
                    extras.RemoveAt(i);
                    continue;
                }

                // 目标被打碎：脱开并收回
                if (hook.Target != null && !hook.Target.IsAlive)
                {
                    hook.Target = null;
                    hook.Retracting = true;
                }

                if (hook.Target != null)
                {
                    // 2026-12-19 模型②：震动型自动钩爪咬住期间按间隔 tick 掉血（纯输出，不动耐力）
                    if (hook.IsAutoWeapon && hook.Weapon == GrappleType.Shock && hook.Target.IsAlive)
                    {
                        hook.ShockTimer += deltaTime;
                        float shockInterval = PrototypeGrowthModelCatalog.VampireShockTickInterval;
                        int shockGuard = 0;

                        while (hook.ShockTimer >= shockInterval && hook.Target != null && hook.Target.IsAlive && shockGuard++ < 8)
                        {
                            hook.ShockTimer -= shockInterval;

                            // 2026-12-21：模型② 自动震动型 tick 同样弹伤害数字（锚在该钩爪的咬住点）
                            float shockTick = PrototypeGrowthModelCatalog.VampireShockTickBase
                                              * PrototypeGrowthModelFlow.GetVampireWeaponDamageMultiplier(GrappleType.Shock)
                                              * PrototypeBoatRelicBuffs.DamageMultiplier;
                            Vector3 shockAnchor = hook.Anchor != Vector3.zero
                                ? hook.Anchor
                                : hook.Target.transform.position + Vector3.up;

                            hook.Target.TakeDamage(shockTick);

                            if (hud != null)
                            {
                                hud.ShowFloatingDamage(shockAnchor, $"{shockTick:0}");
                            }
                        }
                    }

                    UpdateExtraRope(hook, hook.Anchor);
                    continue;
                }

                if (hook.Retracting)
                {
                    AdvanceExtraRetract(hook, i, deltaTime);
                    continue;
                }

                AdvanceExtraFlight(hook, i, deltaTime);
            }
        }

        private void AdvanceExtraFlight(ExtraHook hook, int index, float deltaTime)
        {
            HookFlightResult result = PrototypeHookFlight.Step(
                hook.Head.transform, ref hook.Velocity, gravity, deltaTime, waterLevel,
                out RaycastHit hit, out Vector3 stop);

            hook.Head.transform.position = stop;

            switch (result)
            {
                case HookFlightResult.HitEnemy:
                    AttachExtra(hook, hit.collider.GetComponentInParent<PrototypeBoatEnemy>(), hit.point);
                    return;

                case HookFlightResult.Flying:
                    UpdateExtraRope(hook, stop);
                    return;

                default:
                    RetractExtra(hook);
                    return;
            }
        }


        private void AttachExtra(ExtraHook hook, PrototypeBoatEnemy enemy, Vector3 point)
        {
            hook.Target = enemy;
            hook.Anchor = point;

            // 同一只怪只初始化一次耐力：多只钩爪咬同一只时共用同一条槽
            if (!IsTargetEngaged(enemy))
            {
                enemy.BeginStamina();
            }

            float damage = RollHookDamage();

            // 2026-12-19 模型②：自动武器的命中伤害 = 钩爪基础伤害 × 武器等级倍率 × 该类型系数
            if (hook != null && hook.IsAutoWeapon)
            {
                damage *= PrototypeGrowthModelFlow.GetVampireWeaponDamageMultiplier(hook.Weapon)
                          * PrototypeGrowthModelCatalog.VampireWeaponImpactFactor(hook.Weapon);
            }

            enemy.TakeDamage(damage);
            PlayHookHit();
            UpdateExtraRope(hook, point);
        }

        private void AdvanceExtraRetract(ExtraHook hook, int index, float deltaTime)
        {
            Vector3 position = hook.Head.transform.position;
            Vector3 toMuzzle = Muzzle() - position;

            // 2026-12-22 通用项「回收速度 +15%/层」
            float step = hookRetractSpeed * (1f + PrototypeGrowthModelFlow.HookRetractSpeedBonus) * deltaTime;

            if (toMuzzle.magnitude <= step)
            {
                DestroyExtra(hook);
                return;
            }

            hook.Head.transform.position = position + toMuzzle.normalized * step;
            UpdateExtraRope(hook, hook.Head.transform.position);
        }

        private void RetractExtra(ExtraHook hook)
        {
            hook.Target = null;
            hook.Retracting = true;
        }

        private void RetractAllExtras()
        {
            for (int i = 0; i < extras.Count; i++)
            {
                // 2026-12-19：模型② 的自动武器独立于主钩爪，不随主钩爪收绳被牵连
                if (extras[i] != null && !extras[i].IsAutoWeapon)
                {
                    RetractExtra(extras[i]);
                }
            }
        }

        private void DestroyExtra(ExtraHook hook)
        {
            if (hook.Head != null)
            {
                DestroySafely(hook.Head);
            }

            if (hook.Rope != null)
            {
                DestroySafely(hook.Rope.gameObject);
            }

            extras.Remove(hook);
        }

        private void DestroyAllExtras()
        {
            for (int i = extras.Count - 1; i >= 0; i--)
            {
                ExtraHook hook = extras[i];

                if (hook == null)
                {
                    extras.RemoveAt(i);
                    continue;
                }

                if (hook.Head != null)
                {
                    DestroySafely(hook.Head);
                }

                if (hook.Rope != null)
                {
                    DestroySafely(hook.Rope.gameObject);
                }

                extras.RemoveAt(i);
            }
        }

        private void UpdateExtraRope(ExtraHook hook, Vector3 tip)
        {
            if (hook.Rope == null)
            {
                return;
            }

            hook.Rope.SetPosition(0, Muzzle());
            hook.Rope.SetPosition(1, tip);
        }

        /// <summary>还有没有附加钩爪咬着活着的目标。</summary>
        public bool HasEngagedExtras()
        {
            for (int i = 0; i < extras.Count; i++)
            {
                ExtraHook hook = extras[i];

                if (hook != null && hook.Target != null && hook.Target.IsAlive)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>这只怪是不是已经被某只钩爪咬住（主钩爪或附加）。</summary>
        private bool IsTargetEngaged(PrototypeBoatEnemy enemy)
        {
            if (enemy == null)
            {
                return false;
            }

            if (target == enemy)
            {
                return true;
            }

            for (int i = 0; i < extras.Count; i++)
            {
                if (extras[i] != null && extras[i].Target == enemy)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>所有咬住的敌人（去重）。转向、每圈伤害都按它遍历。</summary>
        private List<PrototypeBoatEnemy> CollectEngagedTargets()
        {
            List<PrototypeBoatEnemy> list = new List<PrototypeBoatEnemy>();

            if (target != null && target.IsAlive)
            {
                list.Add(target);
            }

            for (int i = 0; i < extras.Count; i++)
            {
                ExtraHook hook = extras[i];

                if (hook == null || hook.Target == null || !hook.Target.IsAlive)
                {
                    continue;
                }

                if (!list.Contains(hook.Target))
                {
                    list.Add(hook.Target);
                }
            }

            return list;
        }

        /// <summary>
        /// 主钩爪收尾时，如果还有附加钩爪咬在别的怪身上，就把它提升为主钩爪，
        /// 让拉锯继续——否则主钩爪一断，整条攻击槽就停了，多钩等于白搭。
        /// </summary>
        private bool TryPromoteExtra()
        {
            for (int i = 0; i < extras.Count; i++)
            {
                ExtraHook hook = extras[i];

                // 自动武器的钩爪不参与「提升为主钩爪」（它们不走主钩爪状态机）
                if (hook == null || hook.IsAutoWeapon || hook.Target == null || !hook.Target.IsAlive)
                {
                    continue;
                }

                target = hook.Target;
                attachPoint = hook.Anchor;
                state = State.Tension;
                pendingDegrees = 0f;
                revolutionAccumulator = 0f;
                shockTimer = 0f;

                if (hookHead != null)
                {
                    hookHead.SetActive(true);
                    hookHead.transform.position = hook.Anchor;
                }

                if (rope != null)
                {
                    rope.enabled = true;
                }

                hud.SetPrompt("钩住了！向下滚轮回收（向上回退）");
                hud.SetState("拉锯中");

                DestroyExtra(hook);
                return true;
            }

            return false;
        }

        /// <summary>对指定敌人打一记重击（槽满）。多钩时每只被咬住的各吃一次。</summary>
        private void SmashTarget(PrototypeBoatEnemy enemy)
        {
            if (enemy == null || !enemy.IsAlive)
            {
                return;
            }

            float damage = PrototypeGrappleDamage.SmashDamage(
                EffectiveHookDamage(),
                critMultiplier + PrototypeGrowthModelFlow.StrikeCritBonus,
                loadout,
                enemy.MaxHealth,
                EffectiveSplitSmashPercent())
                * PrototypeBoatRelicBuffs.DamageMultiplier;

            enemy.TakeDamage(damage);
            PlayGaugeFull();

            OnSmash?.Invoke(damage);
            successFovKick = 1f;

            if (hud != null)
            {
                hud.ShowFloatingDamage(enemy.transform.position + Vector3.up, $"{damage:0}", true);
            }
        }

        private void Smash()
        {
            if (target == null)
            {
                return;
            }

            Debug.Log($"[Grapple] 槽满重击：目标 {target.name}，血量 {target.MaxHealth:0}，" +
                      $"耐力 {target.Stamina01:0.000}", this);

            // 默认：钩爪常规伤害的暴击倍数 —— 这样它永远跟着钩爪伤害走，
            // 调高钩爪，暴击一起变强，不用两头对表。
            // 2026-12-19：模型① 攻击流「重击倍率 +0.5/层」直接加在 critMultiplier 上。
            float damage = PrototypeGrappleDamage.SmashDamage(
                EffectiveHookDamage(),
                critMultiplier + PrototypeGrowthModelFlow.StrikeCritBonus,
                loadout,
                target != null ? target.MaxHealth : 0f,
                EffectiveSplitSmashPercent())
                * PrototypeBoatRelicBuffs.DamageMultiplier;

            // 先算「会不会打死」再扣血：扣完血就查不到了
            bool lethal = target != null && damage >= target.CurrentHealth;

            target.TakeDamage(damage);
            PlayGaugeFull();

            OnSmash?.Invoke(damage);
            successFovKick = 1f;

            if (hud != null)
            {
                hud.ShowFloatingDamage(FloatingAnchor(), $"{damage:0}", true);
            }

            // 先抛事件再进入演出：之后 target 会在收绳开始时清掉，就拿不到位置了
            if (Released != null)
            {
                Released.Invoke(attachPoint != Vector3.zero ? attachPoint : Muzzle(), lethal);
            }
            else
            {
                // 重击打出来了，但没人接——多半是强反馈没开（菜单 屿见/原型/钩爪/⑨）
                Debug.LogWarning("[Grapple] 槽满重击了，但强反馈没有订阅者。检查菜单「屿见/原型/钩爪/⑨ 开启强反馈」。", this);
            }

            // 状态机：槽满 → **子弹时间**（伤害已结算，钩爪还咬着）→ 时长到了才收绳 → 收回到位才 Idle。
            // 原来是打完立刻 Finish（钩爪瞬间消失），完全看不到「打完再收回」这一拍。
            smashedThisAttack = true;

            if (Released == null)
            {
                // 没人接演出就别空等：直接走收绳，维持原来的节奏
                BeginRetract("重击命中！");
                return;
            }

            state = State.BulletTime;
            bulletTimeRemaining = bulletTimeSeconds;

            if (hud != null)
            {
                hud.SetGauge(0f, Color.white);
                hud.SetState("子弹时间");
                hud.SetPrompt("重击命中！");
            }
        }

        private void Finish(bool success, string message)
        {
            // 还有附加钩爪咬着活着的目标：让它接管，拉锯继续。
            // 不做这一步的话，主目标一碎整条攻击槽就停了，多钩等于白搭。
            if (TryPromoteExtra())
            {
                if (hud != null && success)
                {
                    hud.FlashDamage(message);
                }

                return;
            }

            target = null;
            state = State.Idle;
            pendingDegrees = 0f;
            smashedThisAttack = false;
            revolutionAccumulator = 0f;
            previousMouseDelta = Vector2.zero;

            // 震动型的计时器要跟着钩爪一起归零，否则下一次钩上会立刻补一记持续伤害
            shockTimer = 0f;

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

        /// <summary>
        /// 视野冲击。由操控层每帧读走，加到 Camera.fieldOfView 上。
        ///
        /// 两个来源，方向相反，这是刻意的：
        ///   · 重击（Smash）：**正值** → FOV 变大 → 画面拉远，冲击感；
        ///   · 每转一圈：**负值** → FOV 变小 → 画面轻微放大，像「往前顶了一下」。
        /// 一圈的反馈如果是拉远，玩家会觉得在退开；缩小才对得上「用力拽」的动作。
        /// </summary>
        public float ConsumeFovKick(float deltaTime)
        {
            float kick = 0f;

            if (successFovKick > 0f)
            {
                successFovKick = Mathf.Max(0f, successFovKick - deltaTime * 3.5f);
                kick += Mathf.Sin(successFovKick * Mathf.PI) * 6f;
            }

            if (revolutionFovKick > 0f)
            {
                // 衰减比重击快：一圈的反馈要短促，否则连续转圈时会糊成一片
                revolutionFovKick = Mathf.Max(0f, revolutionFovKick - deltaTime * 5.5f);
                kick -= Mathf.Sin(revolutionFovKick * Mathf.PI) * 3.5f;
            }

            return kick;
        }
    }
}
