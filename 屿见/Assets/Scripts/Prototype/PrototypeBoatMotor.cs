using System.Collections.Generic;
using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Yujian.Prototype
{
    /// <summary>
    /// 开船：读输入、算位移、算牵引、转视角（2026-12-04 从战斗主类拆出）。
    ///
    /// 拆出来的理由：这些是「船怎么动」，和「船怎么搭」「怪怎么刷」「网怎么抛」没有半点关系。
    /// 原来它们挤在一个 630 行的类里，改一个手感参数要在几十行不相关的代码中间找。
    /// 现在它是一个独立组件，Inspector 里也是独立一组参数。
    ///
    /// 这里刻意不做真实船只物理：A/D 直接左右平移（需求如此），
    /// 唯一带「力」的是钩爪牵引——那个是为了让「别退太远」成为力学事实而不是提示文字。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBoatMotor : MonoBehaviour
    {
        [Header("航行（坦克式）")]
        [Tooltip("前进速度（米/秒）")]
        [SerializeField] private float forwardSpeed = 14f;

        [Tooltip("转向速度（度/秒）。90 = 4 秒转一整圈。\n\n" +
                 "2026-12-05 改成坦克式：A/D 不再横向平移，只改变船头朝向")]
        [SerializeField, Min(10f)] private float turnSpeedDegrees = 90f;

        [Tooltip("倒车速度倍率。S 往后开的极限速度是前进的这个比例")]
        [SerializeField, Range(0.05f, 1f)] private float reverseSpeedScale = 0.55f;

        [Tooltip("拉锯时的移动速度倍率。让「拽着一条船」有分量")]
        [SerializeField, Range(0.1f, 1f)] private float tensionSpeedScale = 0.6f;

        [Header("钩爪牵引")]
        [Tooltip("每米距离产生的牵引速度（世界单位/秒）。0.2 = 距离 20 米时被拉回 4 米/秒")]
        [SerializeField, Min(0f)] private float pullPerMeter = 0.2f;

        [Header("视角")]
        [SerializeField] private float mouseSensitivity = 0.12f;

        [Tooltip("自由视角的俯仰下限（负 = 往下看）。船头 2 米外就是甲板，-55 足够看到摇杆和发射器")]
        [SerializeField] private float minPitch = -55f;

        [Tooltip("自由视角的俯仰上限（正 = 往上看）")]
        [SerializeField] private float maxPitch = 55f;

        [Header("锁定视角（钩爪咬住时）")]
        [Tooltip("锁定后相机转向目标的平滑速度。越大越快，6 约 0.3 秒转到位")]
        [SerializeField, Min(0.5f)] private float lockTurnSpeed = 6f;

        [Tooltip("锁定后俯仰只允许在这个范围内微调（度）。需求要求「只跟上下、不跟左右」")]
        [SerializeField, Min(1f)] private float lockPitchRange = 15f;

        [Tooltip("锁定时的视角灵敏度倍率。\n\n" +
                 "为什么不锁上下时还需要它：可用范围只有 ±lockPitchRange，" +
                 "用和自由视角一样的灵敏度，转两下就顶到边界不动")]
        [SerializeField, Range(0.5f, 4f)] private float lockSensitivityScale = 1.8f;

        [Tooltip("锁定时连**上下**也一起锁定，相机完全盯着聚合体（2026-12-05 用户要求）。\n\n" +
                 "打开：钩住瞬间相机自动俯仰对准目标，鼠标上下也不响应——真正「锁死」。\n" +
                 "关掉：保留 ±lockPitchRange 的手动微调。")]
        [SerializeField] private bool lockPitchToTarget = true;

        [Header("碰撞")]
        [Tooltip("船体碰撞半径（米）。船宽 2.6，取 1.3")]
        [SerializeField, Min(0.1f)] private float hullRadius = 1.3f;

        [Tooltip("船体半长（米）。船长 6.6，取 2.8")]
        [SerializeField, Min(0.1f)] private float hullHalfLength = 2.8f;

        [Header("水面")]
        [Tooltip("船体浮出水面的高度")]
        [SerializeField] private float boatHeight = 0.55f;

        [Tooltip("上下起伏幅度。0 = 完全平稳。幅度小到不影响瞄准，只为了让第一人称有「在水上」的感觉")]
        [SerializeField, Min(0f)] private float bobAmplitude = 0.06f;

        [SerializeField, Min(0f)] private float bobFrequency = 1.6f;

        private Transform boat;
        private Transform cameraTransform;
        private PrototypeBoatGrapple grapple;
        /// <summary>
        /// 提示语出口。原来直接持有 <see cref="PrototypeBoatHud"/>，等于操控层认识表现层；
        /// 改成委托后，谁知道怎么显示谁去接。
        /// </summary>
        private Action<string> onPrompt;
        private float waterLevel = -1.4f;
        private IReadOnlyList<PrototypeBoatEnemy> obstacles;

        /// <summary>
        /// 相机的世界偏航。**和船的朝向完全独立**（2026-12-05 解绑）。
        /// 船头固定，相机可以自己转一圈看四周；W 永远朝船头、A/D 永远朝船侧平移。
        /// </summary>
        private float lookYaw;

        /// <summary>船头的世界偏航。只有 A/D 能改它，鼠标改不了（2026-12-05 坦克式）。</summary>
        private float boatYaw;

        private float pitch;
        private float bobPhase;
        private bool cursorLocked = true;
        private Transform lookLockTarget;

        /// <summary>鼠标是否锁定。输入层发左键/右键前会问它。</summary>
        public bool CursorLocked => cursorLocked;

        /// <summary>
        /// 船体被垃圾聚合体挡住（相撞）时抛出，参数是撞上的那只聚合体。
        /// 2026-12-24：由战斗主类转给 <see cref="PrototypeBoatHealth"/> 扣血。
        /// </summary>
        public event Action<PrototypeBoatEnemy> HullCollided;

        /// <summary>由 <see cref="PrototypeBoatCombat"/> 注入依赖。</summary>
        public void Initialize(Transform boatTransform, Camera camera, PrototypeBoatGrapple grappleRef,
            Action<string> promptHandler, float waterY, IReadOnlyList<PrototypeBoatEnemy> enemyList)
        {
            boat = boatTransform;
            obstacles = enemyList;
            cameraTransform = camera != null ? camera.transform : null;
            grapple = grappleRef;
            onPrompt = promptHandler;
            waterLevel = waterY;

            // 相机的初始朝向对齐船头，之后两者各转各的
            lookYaw = boatTransform != null ? boatTransform.eulerAngles.y : 0f;
            boatYaw = lookYaw;

            SetCursorLocked(true);
        }

        /// <summary>
        /// 每帧推进一次：视角 → 输入位移 → 牵引 → 落位。
        /// 同时输出「实际位移」和「按键意图」两个速度，钩爪要靠前者判「是不是真的在退」。
        /// </summary>
        public void Tick(float deltaTime, out Vector3 netVelocity, out Vector3 inputVelocity, out float speed01)
        {
            if (boat == null)
            {
                netVelocity = Vector3.zero;
                inputVelocity = Vector3.zero;
                speed01 = 0f;
                return;
            }

            float forwardInput;
            float turnInput;
            ReadInputs(out forwardInput, out turnInput, out speed01);

            // 转向先算，因为相机要跟着吃同一个增量：
            // 坦克式下 A/D 改变船头，如果相机不跟，玩家在第一人称里根本看不见「船转了」，
            // 只会觉得按 W 之后莫名其妙走到别处去了。
            // 船体转向吃出海成长加成（「转向 +20%」）；相机 lookYaw 仍按原速跟船，避免画面灵敏度被放大
            float turnDelta = turnInput * turnSpeedDegrees * deltaTime;

            // 2026-12-22：局内成长「小船转向速度 +15%/层」；与旧的出海成长倍率相乘（旧方案在模型启用时为 1）
            boatYaw += turnDelta * PrototypeGrowthModifiers.BoatTurnScale
                       * (1f + PrototypeGrowthModelFlow.BoatTurnBonus);

            // 锁定视角时相机自己盯着目标，不跟船头转（否则会一边转一边追，画面打摆）
            if (lookLockTarget == null)
            {
                lookYaw += turnDelta;
            }

            ReadLook(deltaTime);

            boat.rotation = Quaternion.Euler(0f, boatYaw, 0f);

            float scale = grapple != null && grapple.IsTensioning ? tensionSpeedScale : 1f;
            float reverseScale = forwardInput < 0f ? reverseSpeedScale : 1f;

            // 坦克式：只有沿船头的前进/后退，没有横向平移
            // 2026-12-22：局内成长「小船移动速度 +10%/层」（加法累计 → 乘在基础航速上；旧方案倍率在模型启用时为 1）
            inputVelocity = boat.forward * (forwardInput * forwardSpeed * PrototypeGrowthModifiers.BoatSpeedScale
                                            * (1f + PrototypeGrowthModelFlow.BoatSpeedBonus)
                                            * reverseScale * scale);

            netVelocity = inputVelocity + ComputePullVelocity();

            bobPhase += deltaTime;
            Vector3 position = boat.position + netVelocity * deltaTime;

            // 挡船：船是直接改 transform 的，物理引擎不会拦它，所以自己推开
            // 2026-12-24：同时取出「这一帧撞上了谁」，抛给船体生命扣血
            position = PrototypeBoatCollision.Resolve(position, boat.forward, hullHalfLength, hullRadius, obstacles,
                out PrototypeBoatEnemy collidedEnemy);

            position.y = waterLevel + boatHeight + Mathf.Sin(bobPhase * bobFrequency) * bobAmplitude;
            boat.position = position;

            if (collidedEnemy != null)
            {
                HullCollided?.Invoke(collidedEnemy);
            }
        }

        /// <summary>
        /// 重新进入战斗时把船摆回起点、视角扶正。
        ///
        /// 只改 boat.position 不够：本组件缓存的 <see cref="boatYaw"/> / <see cref="lookYaw"/> / pitch
        /// 还是上一轮的值，下次读视角会从旧朝向接着算，表现为「一进场画面就歪着」。
        /// </summary>
        public void ResetPose(Vector3 position, float yawDegrees)
        {
            boatYaw = yawDegrees;
            lookYaw = yawDegrees;
            pitch = 0f;

            if (boat != null)
            {
                boat.position = position;
                boat.rotation = Quaternion.Euler(0f, yawDegrees, 0f);
            }

            if (cameraTransform != null)
            {
                cameraTransform.rotation = Quaternion.Euler(0f, yawDegrees, 0f);
            }
        }

        /// <summary>
        /// 读视角。**船头与相机彻底解绑**（2026-12-05）：
        ///   · 船头永远朝它被放下的方向，鼠标横向不再转动船体；
        ///   · 相机用世界偏航自由环顾，可以转一整圈看四周的聚合体；
        ///   · W/S/A/D 的方向基准仍然是船头与船侧——所以「转视角」和「开船方向」互不干扰。
        ///
        /// 锁定时（钩爪咬住聚合体）相机平滑转向目标，只允许上下微调；
        /// 解锁后相机保持玩家自己的朝向，不会弹回船头。
        /// </summary>
        private void ReadLook(float deltaTime)
        {
            // 出海成长的三选一 / 工作台面板打开时，鼠标属于界面：
            // 不响应 Esc 切光标锁，也不读鼠标位移转视角（否则点面板时画面会跟着甩）
            if (RunBuffPanel.IsOpen || BoatWorkbenchUI.IsOpen)
            {
                return;
            }

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                SetCursorLocked(!cursorLocked);
            }

            if (!cursorLocked || Mouse.current == null)
            {
                return;
            }

            Vector2 delta = Mouse.current.delta.ReadValue() * mouseSensitivity;

            if (lookLockTarget != null)
            {
                Vector3 toTarget = lookLockTarget.position - boat.position;
                Vector3 flat = new Vector3(toTarget.x, 0f, toTarget.z);
                float flatDistance = flat.magnitude;

                if (flatDistance > 0.0001f)
                {
                    float targetYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                    lookYaw = Mathf.LerpAngle(
                        lookYaw, targetYaw, Mathf.Clamp01(deltaTime * lockTurnSpeed));
                }

                if (lockPitchToTarget)
                {
                    // 连上下一起锁：按高度差算俯角，相机平滑对到聚合体身上。
                    // 相机 1.75 米、聚合体贴着水面，距离 20 米时俯角约 5°——
                    // 角度小但必须算准，否则准星会浮在聚合体上方，玩家会觉得「没瞄准」。
                    float targetPitch = -Mathf.Atan2(toTarget.y, Mathf.Max(0.0001f, flatDistance))
                                        * Mathf.Rad2Deg;

                    pitch = Mathf.Lerp(pitch, targetPitch,
                        Mathf.Clamp01(deltaTime * lockTurnSpeed));
                }
                else
                {
                    // 兼容旧行为：保留 ±lockPitchRange 的手动微调
                    pitch = Mathf.Clamp(pitch - delta.y * lockSensitivityScale,
                        -lockPitchRange, lockPitchRange);
                }
            }
            else
            {
                lookYaw += delta.x;
                pitch = Mathf.Clamp(pitch - delta.y, minPitch, maxPitch);
            }

            // 只转相机，不碰 boat.rotation —— 这就是「解绑」的那一刀。
            // 用世界旋转而不是 localRotation：船本身不转，两种写法结果一致，
            // 但世界旋转的意图更明确（相机朝哪，和船朝哪没有关系）。
            if (cameraTransform != null)
            {
                cameraTransform.rotation = Quaternion.Euler(pitch, lookYaw, 0f);
            }
        }

        /// <summary>把视角锁到某个目标上（钩爪咬住敌人时由操控层调用）。传 null 即解锁。</summary>
        public void LockLookOn(Transform target)
        {
            if (lookLockTarget == target)
            {
                return;
            }

            lookLockTarget = target;

            if (target != null)
            {
                onPrompt?.Invoke("钩住了 —— 向下滚轮回收");
            }
        }

        /// <summary>解除视角锁定。相机水平偏移会平滑回正。</summary>
        public void UnlockLook()
        {
            LockLookOn(null);
        }

        /// <summary>当前是否处于视角锁定状态。</summary>
        public bool IsLookLocked => lookLockTarget != null;

        /// <summary>
        /// 当前 WASD 输入向量（归一化，x = AD 左右，y = WS 前后）。
        /// 甲板摇杆要按这个方向倒，所以从渲染层读它，而不是各自再读一遍键盘。
        /// </summary>
        public Vector2 MoveInput { get; private set; }

        /// <summary>
        /// 读输入，拆成「前进量」和「转向量」两个独立轴（2026-12-05 坦克式）。
        ///
        ///   · 前进：W / S，或手柄左摇杆的 Y；
        ///   · 转向：A / D，或手柄左摇杆的 X。
        ///
        /// A/D 从「横向平移」改成「改变船头」之后，两个轴就不再是同一个向量了，
        /// 但它们仍然合成 <see cref="MoveInput"/> 供甲板摇杆做倾斜——
        /// 摇杆往右下倒 = 边右转边前进，视觉语义仍然成立。
        /// </summary>
        private void ReadInputs(out float forwardInput, out float turnInput, out float speed01)
        {
            // 出海成长的三选一 / 工作台面板打开时冻结驾驶输入：
            // 玩家在点选项，WASD / 手柄不能同时把船开走
            if (RunBuffPanel.IsOpen || BoatWorkbenchUI.IsOpen)
            {
                forwardInput = 0f;
                turnInput = 0f;
                MoveInput = Vector2.zero;
                speed01 = 0f;
                return;
            }

            float forward = 0f;
            float turn = 0f;

            Keyboard keyboard = Keyboard.current;

            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed) forward += 1f;
                if (keyboard.sKey.isPressed) forward -= 1f;
                if (keyboard.dKey.isPressed) turn += 1f;
                if (keyboard.aKey.isPressed) turn -= 1f;
            }

            // 手柄优先：摇杆是模拟量，转向和油门都能给中间值，比键盘的开关量细腻。
            // 死区 0.15：轻推或回弹漂移不该让船自己慢慢转。
            Gamepad gamepad = Gamepad.current;

            if (gamepad != null)
            {
                Vector2 stick = gamepad.leftStick.ReadValue();

                if (stick.magnitude >= 0.15f)
                {
                    forward = stick.y;
                    turn = stick.x;
                }
            }

            forwardInput = Mathf.Clamp(forward, -1f, 1f);
            turnInput = Mathf.Clamp(turn, -1f, 1f);

            MoveInput = new Vector2(turnInput, forwardInput);
            speed01 = Mathf.Abs(forwardInput);
        }

        /// <summary>
        /// 拉锯时绳子把小船往聚合体方向拽。**力随距离线性增大，不设上限**（2026-12-04 按需求确认）。
        ///
        /// 后果要清楚：牵引一旦超过拉锯时的前进速度（14 × 0.6 = 8.4 m/s），玩家就再也拉不开，
        /// 距离会一路收缩到平衡点。按当前系数 0.2，平衡点在 42 米；超过它就会被越拽越快。
        /// 这是需求要的手感，不是 bug——想做硬边界请调 `Pull Per Meter`。
        /// </summary>
        private Vector3 ComputePullVelocity()
        {
            if (grapple == null || !grapple.IsTensioning || grapple.Target == null)
            {
                return Vector3.zero;
            }

            Vector3 toTarget = grapple.Target.transform.position - boat.position;
            toTarget.y = 0f;

            float distance = toTarget.magnitude;

            if (distance <= 0.01f)
            {
                return Vector3.zero;
            }

            return toTarget / distance * (pullPerMeter * distance);
        }

        /// <summary>锁定/解锁鼠标。解锁时屏幕提示会跟着换，因为这时点左键是没反应的。</summary>
        public void SetCursorLocked(bool locked)
        {
            cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;

            onPrompt?.Invoke(locked ? "左键发射钩爪，钩住垃圾聚合体" : "鼠标已解锁 —— 按 Esc 重新锁定");
        }
    }
}
