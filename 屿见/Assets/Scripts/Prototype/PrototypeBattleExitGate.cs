using System;
using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 海战的退出出口（2026-12-06）。
    ///
    /// 需求：小船开进**港口退出半径 3 米**内、连续停留 3 秒，就退出清洁系统、
    /// 带着战利品回到岛屿建筑系统。
    ///
    /// 判定中心默认**跟随港口**（场景里挂 <see cref="PrototypePortEntrance"/> 的那个物体），
    /// 所以「点港口进来」和「开回港口出去」用的是同一个位置，不会出现两个入口对不上的情况。
    ///
    /// 为什么用「停留计时」而不是「一碰就走」：
    ///   开船是有惯性的，一碰即退会让玩家在边缘反复进出系统。
    ///   停留 3 秒等于要求玩家明确做出「我要走了」的动作，也给了 HUD 显示倒计时的机会。
    ///
    /// 本组件自己每帧跑（不依赖战斗主类调），船离开半径立刻清零计时——
    /// 这样「进进出出」不会累积进度。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBattleExitGate : MonoBehaviour
    {
        [Header("判定区域")]
        [Tooltip("触发半径（米）。需求：港口退出半径 3 米")]
        [SerializeField, Min(1f)] private float radius = 3f;

        [Tooltip("判定中心跟随港口。开着就用场景里港口物体（挂 PrototypePortEntrance 的那个）的位置，" +
                 "关掉才用本物体自己的位置")]
        [SerializeField] private bool anchorToPort = true;

        [Tooltip("港口物体的引用。留空时自动在场景里找第一个 PrototypePortEntrance")]
        [SerializeField] private Transform portOverride;

        [Tooltip("要在半径内连续停留多久才触发。需求是 3 秒")]
        [SerializeField, Min(0.5f)] private float holdSeconds = 3f;

        [Tooltip("触发一次后停用，避免退出瞬间又触发一次")]
        [SerializeField] private bool oneShot = true;

        [Header("调试")]
        [SerializeField] private bool logFlow = true;

        private Transform boat;
        private Transform anchor;
        private float dwellTimer;
        private bool fired;

        /// <summary>玩家在出口里待满了。战斗主类订阅它去切区域。</summary>
        public event Action OnHeldInZone;

        /// <summary>停留进度 0~1，给 HUD 画倒计时用。</summary>
        public float Progress01 => holdSeconds <= 0.001f
            ? 0f
            : Mathf.Clamp01(dwellTimer / holdSeconds);

        /// <summary>船当前是否在半径内。HUD 用它决定要不要显示「驶离中…」。</summary>
        public bool IsBoatInside
        {
            get
            {
                if (boat == null || anchor == null)
                {
                    return false;
                }

                // 只算水平距离：港口模型的枢轴常常在桅杆或塔顶，用三维距离会永远差那几米，
                // 表现就是「船明明贴着港口，倒计时却不动」。
                Vector3 offset = boat.position - anchor.position;
                offset.y = 0f;
                return offset.magnitude <= radius;
            }
        }

        /// <summary>判定中心的世界坐标。没解析出港口时就是本物体。</summary>
        public Vector3 AnchorPosition => anchor != null ? anchor.position : transform.position;

        /// <summary>由战斗主类在进入战斗时调用。会重置计时和触发状态。</summary>
        public void Configure(Transform boatTransform)
        {
            boat = boatTransform;
            dwellTimer = 0f;
            fired = false;
            ResolveAnchor();
        }

        /// <summary>
        /// 解析判定中心：跟随港口时优先用显式引用，其次自动找场景里的港口入口。
        /// 找不到就退回本物体位置——宁可退化成「角落出口」，也不能让玩家出不去。
        /// </summary>
        private void ResolveAnchor()
        {
            if (!anchorToPort)
            {
                anchor = transform;
                return;
            }

            if (portOverride != null)
            {
                anchor = portOverride;
                return;
            }

            PrototypePortEntrance port = FindFirstObjectByType<PrototypePortEntrance>(
                FindObjectsInactive.Include);

            if (port != null)
            {
                anchor = port.transform;
                return;
            }

            anchor = transform;

            if (logFlow)
            {
                Debug.LogWarning("[ExitGate] 没找到港口（PrototypePortEntrance），判定中心退回本物体位置。" +
                                 "把 Exit Gate 摆到港口附近，或者给它指定 Port Override。", this);
            }
        }

        /// <summary>取消绑定（退出战斗时调），避免船被隐藏后还在算距离。</summary>
        public void Detach()
        {
            boat = null;
            dwellTimer = 0f;
        }

        private void Update()
        {
            if (boat == null)
            {
                return;
            }

            if (fired && oneShot)
            {
                return;
            }

            // 出海成长面板（三选一 / 工作台）打开时暂停出口计时：
            // 不累积也不清零，避免玩家在出口范围内选强化时被静默踢出系统
            // 或吃掉工作台的选择 / 零件
            if (RunBuffPanel.IsOpen || BoatWorkbenchUI.IsOpen)
            {
                return;
            }

            if (!IsBoatInside)
            {
                // 离开就清零：不能靠「累计停留」蒙混过关
                dwellTimer = 0f;
                return;
            }

            dwellTimer += Time.deltaTime;

            if (dwellTimer < holdSeconds)
            {
                return;
            }

            fired = true;

            if (logFlow)
            {
                Debug.Log($"[ExitGate] 船在出口停留满 {holdSeconds:0.#} 秒，准备退出清洁系统。", this);
            }

            OnHeldInZone?.Invoke();
        }

        /// <summary>在 Scene 视图里把判定范围画出来，方便摆位置。</summary>
        private void OnDrawGizmosSelected()
        {
            Vector3 center = ResolveGizmoCenter();

            Gizmos.color = new Color(0.3f, 1f, 0.6f, 0.6f);
            Gizmos.DrawWireSphere(center, radius);

            // 内圈画个小的，表示「船体中心大概要进到这里」
            Gizmos.color = new Color(0.3f, 1f, 0.6f, 0.25f);
            Gizmos.DrawWireSphere(center, radius * 0.5f);

            // 判定中心不在本物体上时，画一条线连过去，免得摆的时候看错位置
            if ((center - transform.position).sqrMagnitude > 0.01f)
            {
                Gizmos.color = new Color(0.3f, 1f, 0.6f, 0.35f);
                Gizmos.DrawLine(transform.position, center);
            }
        }

        private Vector3 ResolveGizmoCenter()
        {
            if (!anchorToPort)
            {
                return transform.position;
            }

            if (portOverride != null)
            {
                return portOverride.position;
            }

            PrototypePortEntrance port = FindFirstObjectByType<PrototypePortEntrance>(
                FindObjectsInactive.Include);

            return port != null ? port.transform.position : transform.position;
        }
    }
}
