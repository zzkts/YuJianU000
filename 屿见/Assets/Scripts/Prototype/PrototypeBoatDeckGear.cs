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
        /// 转杆的旋转轴，已换算到 CrankPivot 的局部空间。
        ///
        /// 取的是 Axle 的世界 Y 轴（Cylinder 的轴线）再转进枢轴空间，
        /// 所以不管 Axle 在场景里被摆成什么朝向，转杆永远是绕它自己的轴转——
        /// 不会出现「轴横着但把手在另一个平面上转」的错位。
        /// </summary>
        private Vector3 crankAxisLocal = Vector3.left;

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
                return;
            }

            DriveCrank();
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
                crankBaseRotation = crankPivot.localRotation;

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
            }
        }

        /// <summary>
        /// 外部接管驱动（<see cref="selfDriven"/> 关掉时才用）。
        /// 注意 <paramref name="mouseDeltaX"/> 这里已经没用了——转杆角度改为从钩爪读，
        /// 保留参数只是为了不破坏旧调用点。
        /// </summary>
        public void Tick(Vector2 moveInput, float mouseDeltaX, float deltaTime)
        {
            DriveStick(moveInput, deltaTime);
            DriveCrank();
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
        /// 转杆视觉旋转。角度直接取 <see cref="PrototypeBoatGrapple.CrankAngleDegrees"/>，
        /// 旋转轴取 <see cref="crankAxisLocal"/>——那是 Axle 圆柱轴线的方向，不是猜的 X 或 Z。
        ///
        /// 所以：鼠标逆时针画圈 → 角度增加 → 转杆绕自己的轴正向转；
        /// 顺时针画圈反之。轴手永远同一根，不依赖摄像机朝哪。
        ///
        /// 想整体反向：把 <see cref="crankAxisLocal"/> 取负即可（一处）。
        /// </summary>
        private void DriveCrank()
        {
            if (crankPivot == null || grapple == null)
            {
                return;
            }

            crankPivot.localRotation = crankBaseRotation
                * Quaternion.AngleAxis(grapple.CrankAngleDegrees, crankAxisLocal);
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
