using UnityEngine;
using UnityEngine.InputSystem;

namespace Yujian.Prototype
{
    /// <summary>
    /// 驱动小船甲板上的两件设备（2026-12-05 重构）。
    ///
    /// **重构说明**：这个类原来自己用 <c>CreatePrimitive</c> 建模型，但那是运行时创建——
    /// 退出 Play 就没了，Inspector 里也没有实例，模型既不能手动摆也不能拖引用。
    /// 现在模型由编辑器菜单「屿见/原型/开船战斗/③ 生成小船模型」建**实体**，
    /// 本类只保留两件事：
    ///   · <see cref="Configure"/>：把引用接上（Inspector 拖好的优先，没拖就按名字找）；
    ///   · <see cref="Tick"/>：每帧转那两个枢轴。
    ///
    /// 模型层级（由生成器建，可在 Hierarchy 里直接改）：
    ///   Boat
    ///   ├ LeftStick / BasePlate, Guard, StickPivot / Shaft, Knob
    ///   └ Launcher / Body, Nozzle, Muzzle, CrankPivot / Axle, Arm, Grip
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBoatDeckGear : MonoBehaviour
    {
        [Header("模型引用（场景实体，不填会自动按名字找）")]
        [Tooltip("船根节点")]
        [SerializeField] private Transform boatRoot;

        [Tooltip("摇杆的倾斜枢轴（LeftStick/StickPivot）")]
        [SerializeField] private Transform stickPivot;

        [Tooltip("转杆的旋转枢轴（Launcher/CrankPivot）")]
        [SerializeField] private Transform crankPivot;

        [Tooltip("转杆的圆柱轴（Launcher/CrankPivot/Axle）。\n\n" +
                 "转杆必须绕**它自己的轴线**转。这个轴是 Cylinder，轴线就是它的局部 Y 轴，" +
                 "模型里被摆成任意朝向都可以——脚本会实时读它的朝向，不需要硬编码 X 还是 Z")]
        [SerializeField] private Transform crankAxle;

        [Tooltip("钩爪绳子的起点（Launcher/Muzzle）")]
        [SerializeField] private Transform launcherMuzzle;

        [Header("摇杆")]
        [Tooltip("满舵时的倾斜角度。太大像要翻倒，太小看不出在动")]
        [SerializeField, Range(5f, 45f)] private float stickMaxTilt = 26f;

        [Tooltip("回中速度。松手后杆子回正有多快")]
        [SerializeField, Min(0.5f)] private float stickReturnSpeed = 9f;

        [Tooltip("跟手速度。越大越硬，越小越像有阻尼的机械杆")]
        [SerializeField, Min(0.5f)] private float stickFollowSpeed = 14f;

        [Header("转杆")]
        [Tooltip("转杆追目标的平滑时间（秒，SmoothDamp 的 smoothTime）。\n\n" +
                 "0 = 直接瞬移到目标（旧行为：滚一格 30° 一帧跳过去，像瞬移）；" +
                 "越大越软越慢。0.10~0.15 是「跟手但带一点阻尼」")]
        [SerializeField, Range(0f, 0.5f)] private float crankSmoothTime = 0.12f;

        [Tooltip("自己每帧读输入驱动设备，不依赖战斗主类调用。\n\n" +
                 "为什么这样：原来靠 PrototypeBoatCombat 每帧调 Tick，只要调用链上有任何一处" +
                 "提前 return（钩爪未发射、组件没解析到），转杆就整个不动，而且不报错。" +
                 "自己驱动自己，状态怎么变都不影响「操作 → 设备有反应」这条最基本的反馈")]
        [SerializeField] private bool selfDriven = true;

        [Tooltip("读 WASD 输入的来源。留空时自动找场景里的 PrototypeBoatMotor")]
        [SerializeField] private PrototypeBoatMotor motor;

        [Tooltip("钩爪状态的来源。留空时自动找。\n\n" +
                 "转杆的角度直接取它的累计旋转角，所以转杆和攻击槽永远同步——" +
                 "不会出现「转杆转了一圈但槽没动」这种两个算法各算各的")]
        [SerializeField] private PrototypeBoatGrapple grapple;

        [Header("转杆响应条件")]
        [Tooltip("只在钩爪处于拉锯 / 收绳状态时，转杆才跟着鼠标转。\n\n" +
                 "打开（默认）：未发射时转鼠标只是在转视角，转杆不动——转杆代表「机器正在回收」，" +
                 "没东西可回收时它跟着空转会让玩家以为在操作什么。\n" +
                 "关掉：任何时候转鼠标都带动转杆。")]
        [SerializeField] private bool crankOnlyWhileReeling = true;

        private Quaternion currentTilt = Quaternion.identity;

        /// <summary>
        /// 两个枢轴在「动画开始之前」的朝向。
        ///
        /// 动画必须**叠加在它上面**，不能直接写 <c>localRotation = Euler(angle, 0, 0)</c>——
        /// 那样你在 Inspector 里把转杆或摇杆转个角度、保存场景，运行时会被脚本一帧覆盖掉，
        /// 表现得像「改了没用」。位置同理：本组件从不碰 position，摆哪儿就是哪儿。
        /// </summary>
        private Quaternion stickBaseRotation = Quaternion.identity;
        private Quaternion crankBaseRotation = Quaternion.identity;

        /// <summary>
        /// 转杆原始朝向是否已经记下（只在第一次 Configure 时采样一次）。
        /// 不能每趟开战都重采样：上一趟结束后转杆停在某个旋转过的角度，
        /// 若把它当新基准，下一趟的「原始朝向」就被污染、越玩越偏。
        /// </summary>
        [System.NonSerialized] private bool crankBaseCaptured;

        /// <summary>
        /// 转杆的旋转轴，已换算到 CrankPivot 的局部空间。
        ///
        /// 取的是 Axle 的世界 Y 轴（Cylinder 的轴线）再转进枢轴空间，
        /// 所以不管 Axle 在场景里被摆成什么朝向，转杆永远是绕它自己的轴转——
        /// 不会出现「轴横着但把手在另一个平面上转」的错位。
        /// </summary>
        private Vector3 crankAxisLocal = Vector3.left;

        /// <summary>转杆当前显示角度（度，已含平滑、**不折算到 ±180°**），和 <see cref="grapple.CrankAngleDegrees"/> 之间差一小段追赶时间。</summary>
        private float currentCrankAngle;

        /// <summary>
        /// 转杆的平滑目标角（度，已含平滑、**不折算圈数**）。
        /// 2026-12-26：以前目标会先折算到离当前显示角最近的等价角（±360°），
        /// 结果输入已转过整整一圈、显示还没追上时，那一圈会被直接抹掉、跳过不转；
        /// 现在目标改成按输入增量逐度累加（见 <see cref="DriveCrank"/>），输入转多少度就补多少度。
        /// </summary>
        private float targetCrankAngle;

        /// <summary>上一帧读到的 grapple 原始累计角（未取反），用来求这一帧的输入增量（可超过 360°）。</summary>
        private float lastRawCrankAngle;

        /// <summary>是否已经用原始角初始化过（Configure 或第一帧）。</summary>
        private bool hasCrankSample;

        /// <summary>SmoothDamp 用的角速度状态。</summary>
        private float crankAngleVelocity;

        private void Awake()
        {
            if (motor == null)
            {
                motor = FindFirstObjectByType<PrototypeBoatMotor>(FindObjectsInactive.Include);
            }

            if (grapple == null)
            {
                grapple = FindFirstObjectByType<PrototypeBoatGrapple>(FindObjectsInactive.Include);
            }
        }

        /// <summary>
        /// 自驱动。不依赖战斗主类调用——那条链上任何一个提前 return 都会让转杆静默停摆，
        /// 而且不会有任何报错，排查起来只能靠猜。
        ///
        /// 两个设备的响应条件不一样：
        ///   · 摇杆：任何时候都跟 WASD（移动时玩家一直在操作船）；
        ///   · 转杆：只有钩爪处于拉锯 / 收绳时才跟鼠标（见 <see cref="crankOnlyWhileReeling"/>）。
        /// </summary>
        private void Update()
        {
            if (!selfDriven)
            {
                return;
            }

            Vector2 move = motor != null ? motor.MoveInput : Vector2.zero;
            DriveStick(move, Time.deltaTime);

            if (!ShouldDriveCrank())
            {
                // 不驱动时（空闲 / 飞行 / 回岛重置）：转杆保持原地不动，不自己转回去；
                // 只同步原始角基线，免得重置后再驱动时把旧累计量当成输入增量。
                SyncCrankTrackingWhileIdle();
                return;
            }

            DriveCrank(Time.deltaTime);
        }

        /// <summary>
        /// 转杆该不该响应鼠标。
        ///
        /// 默认只在「钩爪已经咬住敌人（拉锯）」或「槽耗尽正在收绳」时为 true。
        /// 其余状态（闲置 / 飞行 / 落空收回）鼠标位移是拿来看四周的，
        /// 让转杆跟着空转会让玩家以为自己在操作一台没连接的机器。
        /// </summary>
        private bool ShouldDriveCrank()
        {
            if (!crankOnlyWhileReeling)
            {
                return true;
            }

            if (grapple == null)
            {
                return false;
            }

            return grapple.IsTensioning || grapple.IsReeling;
        }

        /// <summary>钩爪绳子的起点。发射器机头正前方。</summary>
        public Vector3 MuzzlePosition => launcherMuzzle != null
            ? launcherMuzzle.position
            : transform.position;

        /// <summary>绳子起点的 Transform，交给钩爪做收绳终点。</summary>
        public Transform MuzzleTransform => launcherMuzzle;

        /// <summary>
        /// 接上场景里的模型。引用已经拖好的不动；空的按名字在船下面找——
        /// 这样生成器建完就能跑，手删了引用也不会静默失效。
        /// </summary>
        public void Configure(Transform boat)
        {
            if (boat != null)
            {
                boatRoot = boat;
            }

            if (boatRoot == null)
            {
                return;
            }

            if (stickPivot == null)
            {
                stickPivot = FindDeep(boatRoot, "StickPivot");
            }

            if (crankPivot == null)
            {
                crankPivot = FindDeep(boatRoot, "CrankPivot");
            }

            if (crankAxle == null)
            {
                crankAxle = FindDeep(boatRoot, "Axle");
            }

            if (launcherMuzzle == null)
            {
                launcherMuzzle = FindDeep(boatRoot, "Muzzle");
            }

            if (stickPivot == null || crankPivot == null)
            {
                Debug.LogWarning("[DeckGear] 船下面找不到 StickPivot / CrankPivot，" +
                                 "摇杆和转杆不会动。请确认模型是用菜单「③ 生成小船模型」建的，" +
                                 "或者在 Inspector 里手动拖引用。", this);
            }

            // 记下模型当前的朝向，动画全部基于它叠加。
            // 这样在场景里把转杆掰个角度、或者挪位置，运行时都不会被脚本抹掉。
            if (stickPivot != null)
            {
                stickBaseRotation = stickPivot.localRotation;
            }

            if (crankPivot != null)
            {
                // 只记一次原始朝向：多趟共用一个组件，不能把上一趟转过的角度当新基准
                if (!crankBaseCaptured)
                {
                    crankBaseRotation = crankPivot.localRotation;
                    crankBaseCaptured = true;
                }

                // 转杆的旋转轴 = Axle 的局部 Y 轴（Cylinder 的轴线），换算到枢轴空间。
                // 这样无论 Axle 在场景里被摆成什么角度，转杆都绕它自己的轴转，不会轴手分离。
                Vector3 axis = Vector3.left;

                if (crankAxle != null)
                {
                    Vector3 localAxis = crankPivot.InverseTransformDirection(crankAxle.up);

                    if (localAxis.sqrMagnitude > 0.0001f)
                    {
                        axis = localAxis.normalized;
                    }
                }
                else
                {
                    Debug.LogWarning("[DeckGear] 找不到转杆的轴（Axle），" +
                                     "退回到默认的 −X 轴。请确认模型层级里有 Launcher/CrankPivot/Axle。",
                        this);
                }

                crankAxisLocal = axis;

                // 初始化角度跟踪：直接对齐到当前累计角（新一趟 CrankAngleDegrees 已被钩爪归零，这里就是基准姿态）。
                SampleCrankFromGrapple();
            }
        }

        /// <summary>用钩爪当前累计角初始化/重新锚定转杆目标（不做动画，直接对齐）。</summary>
        private void SampleCrankFromGrapple()
        {
            if (grapple == null)
            {
                return;
            }

            float raw = grapple.CrankAngleDegrees;
            lastRawCrankAngle = raw;
            targetCrankAngle = -raw;
            currentCrankAngle = targetCrankAngle;
            crankAngleVelocity = 0f;
            hasCrankSample = true;

            // 直接还原到模型原始朝向 + 基准角（新一趟开战即回到原始位置，不做动画）
            ApplyCrankRotation();
        }

        /// <summary>
        /// 外部接管驱动（<see cref="selfDriven"/> 关掉时才用）。
        /// 注意 <paramref name="mouseDeltaX"/> 这里已经没用了——转杆角度改为从钩爪读，
        /// 保留参数只是为了不破坏旧调用点。
        /// </summary>
        public void Tick(Vector2 moveInput, float mouseDeltaX, float deltaTime)
        {
            DriveStick(moveInput, deltaTime);
            DriveCrank(deltaTime);
        }

        /// <summary>
        /// 摇杆按输入向量**整体倾倒**，支持 360° 任意方向（2026-12-05）。
        ///
        /// 为什么不能沿用「X 轴一倾斜 + Z 轴一倾斜」：
        ///   那样两个轴独立叠加，斜向输入（W+D）时两个角同时吃满，
        ///   合成后的实际倾角是 √2 倍、超过 <see cref="stickMaxTilt"/>，
        ///   而且杆顶走的轨迹是方形而不是圆形。玩家会看出「斜着推比直着推更歪」。
        ///
        /// 现在的做法：
        ///   1. 输入向量 (x, y) → 局部方向 (x, 0, y)，x = 右舷、y = 船头；
        ///   2. 绕「竖直轴 × 该方向」的叉积轴，转「输入大小 × 最大倾角」；
        ///   3. 四元数插值平滑，方向变了是绕过去而不是两个轴各走各的。
        ///
        /// 因为读的是**向量**而不是按键，手柄左摇杆天然就是 360°：
        /// 推半圈就是半倾，绕一圈就是杆顶画一个圆——和键盘共用同一条路径。
        /// </summary>
        private void DriveStick(Vector2 moveInput, float deltaTime)
        {
            if (stickPivot == null)
            {
                return;
            }

            float magnitude = Mathf.Clamp01(moveInput.magnitude);

            // 局部空间：+X = 右舷，+Z = 船头。和 WASD 的 (x, y) 一一对应。
            Vector3 direction = new Vector3(moveInput.x, 0f, moveInput.y);

            Quaternion target;
            float axisMagnitude = 0f;

            if (magnitude > 0.0001f && direction.sqrMagnitude > 0.0001f)
            {
                // 旋转轴 = 竖直方向 × 目标方向（两者垂直，叉积得到「让杆往那边倒」的轴）
                Vector3 axis = Vector3.Cross(Vector3.up, direction.normalized);
                axisMagnitude = axis.magnitude;

                if (axisMagnitude > 0.0001f)
                {
                    float angle = magnitude * stickMaxTilt;
                    target = Quaternion.AngleAxis(angle, axis / axisMagnitude);
                }
                else
                {
                    target = Quaternion.identity;
                }
            }
            else
            {
                target = Quaternion.identity;
            }

            // 有输入就跟手，松手用回中速度
            float speed = axisMagnitude > 0.0001f ? stickFollowSpeed : stickReturnSpeed;

            currentTilt = Quaternion.Slerp(currentTilt, target, Mathf.Clamp01(deltaTime * speed));

            // 叠加在模型的原始朝向上：你在 Inspector 里掰过的角度会保留
            stickPivot.localRotation = stickBaseRotation * currentTilt;
        }

        /// <summary>
        /// 转杆视觉旋转（2026-12-24：加了平滑）。角度取 <see cref="PrototypeBoatGrapple.CrankAngleDegrees"/> 的**反向**，
        /// 旋转轴取 <see cref="crankAxisLocal"/>——那是 Axle 圆柱轴线的方向，不是猜的 X 或 Z。
        ///
        /// 方向说明（2026-12-24）：以玩家视角（船尾朝前看）水平向右转 90°、正对转杆圆面时，
        /// 玩家看到的画面右方 = 船尾方向、上方 = 船顶。场景里转杆轴（Axle.up）指向船头/右舷，
        /// 正向绕它会把手柄从「上」转向「画面左」＝ 逆时针——这就是之前向下滚轮时转杆转反的原因。
        /// 这里取负号：向下滚轮回收（角度增加）→ 画面顺时针；向上滚轮放绳 → 逆时针。
        ///
        /// 只反转视觉，不动 <see cref="PrototypeBoatGrapple.CrankAngleDegrees"/> 的语义
        /// （它同时是攻击槽的累计量，逆时针为正）。想再整体反向：把下面的负号去掉即可（一处）。
        ///
        /// **平滑**：滚一格是 30° 的阶跃，原来直接赋值等于一帧跳过去，看起来像瞬移。
        /// 用 SmoothDamp 追目标——有加速-减速的弧线，停下后精确到达，且与帧率无关。
        ///
        /// **不折算圈数（2026-12-26）**：目标角按「输入增量」逐度累加：
        ///   `targetCrankAngle -= (CrankAngleDegrees - 上一帧)`。
        /// 以前把目标折到离显示角最近的 ±360° 等价角，一旦输入已转过整整一圈、显示还没追上，
        /// 那一圈（甚至几圈）就被直接抹掉、永远补不回来；现在输入累计多少度，转杆就补转多少度
        /// （多圈也逐度经过，不跳角）。停止输入后 SmoothDamp 会在原目标上精确停住。
        ///
        /// 新一趟 / 回岛重置（CrankAngleDegrees 归零）不在驱动期发生：
        /// 不驱动时转杆**保持原地不动、不自己转回去**（<see cref="SyncCrankTrackingWhileIdle"/> 只同步基线）；
        /// 下一趟开战时 <see cref="Configure"/> 里的 <see cref="SampleCrankFromGrapple"/> 直接把姿态还原到模型原始朝向。
        /// deltaTime == 0（暂停 / EditMode 测试）或 crankSmoothTime == 0 时直接对齐。
        /// </summary>
        private void DriveCrank(float deltaTime)
        {
            if (crankPivot == null || grapple == null)
            {
                return;
            }

            float raw = grapple.CrankAngleDegrees;

            if (!hasCrankSample)
            {
                // 没走 Configure / 首帧：直接对齐到当前累计角，不产生动画
                hasCrankSample = true;
                lastRawCrankAngle = raw;
                targetCrankAngle = -raw;
                currentCrankAngle = targetCrankAngle;
                crankAngleVelocity = 0f;
            }
            else
            {
                float inputDelta = raw - lastRawCrankAngle;
                lastRawCrankAngle = raw;

                // 输入增量原样累加（不折算 ±360°）：输入转过一圈，目标也走一圈，动画逐度补上
                targetCrankAngle -= inputDelta;
            }

            if (deltaTime <= 0f || crankSmoothTime <= 0.0001f)
            {
                currentCrankAngle = targetCrankAngle;
                crankAngleVelocity = 0f;
            }
            else
            {
                currentCrankAngle = Mathf.SmoothDamp(
                    currentCrankAngle, targetCrankAngle, ref crankAngleVelocity,
                    crankSmoothTime, Mathf.Infinity, deltaTime);
            }

            ApplyCrankRotation();
        }

        /// <summary>
        /// 不驱动转杆的帧（空闲 / 飞行 / 回岛重置后）：**不写 localRotation、不推进平滑、不动位置和角度**，
        /// 转杆停在哪就是哪（2026-12-26 用户要求：不要自己转回原位）。
        /// 只把原始角基线对齐到钩爪当前值（重置归零时避免下次驱动把旧累计量当输入增量）。
        /// 目标角保留在显示位置对应的角度上，下一次输入在它上面继续累加。
        /// </summary>
        private void SyncCrankTrackingWhileIdle()
        {
            if (crankPivot == null || grapple == null)
            {
                return;
            }

            float raw = grapple.CrankAngleDegrees;

            if (!hasCrankSample)
            {
                hasCrankSample = true;
                lastRawCrankAngle = raw;
                targetCrankAngle = -raw;
                return;
            }

            // 重置/外部改值：基线对齐，目标继续沿用当前显示姿态（不拉回基准角）
            if (!Mathf.Approximately(raw, lastRawCrankAngle))
            {
                lastRawCrankAngle = raw;
                targetCrankAngle = currentCrankAngle;
                crankAngleVelocity = 0f;
            }
        }

        /// <summary>把当前显示角写到转杆枢轴上（叠加模型原始朝向）。</summary>
        private void ApplyCrankRotation()
        {
            if (crankPivot == null)
            {
                return;
            }

            crankPivot.localRotation = crankBaseRotation
                * Quaternion.AngleAxis(currentCrankAngle, crankAxisLocal);
        }

        /// <summary>按名字递归找子物体。层级不深，开销可以忽略。</summary>
        private static Transform FindDeep(Transform root, string name)
        {
            if (root == null)
            {
                return null;
            }

            Transform[] all = root.GetComponentsInChildren<Transform>(true);

            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].name == name)
                {
                    return all[i];
                }
            }

            return null;
        }
    }
}
