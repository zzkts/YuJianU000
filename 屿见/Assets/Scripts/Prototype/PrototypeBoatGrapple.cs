using System;
using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 开船战斗原型的钩爪 + 攻击槽（2026-12-03）。
    ///
    /// 核心循环（0–8 秒的一次交锋）：
    ///   左键发射钩爪 → 命中立刻掉一小截血（告诉玩家「钩住了」）
    ///   → 进入拉锯：**朝反方向开船 + 连点左键**才能把攻击槽顶上去
    ///   → 攻击槽自己持续掉，掉到 0 就脱钩；充满则给对方一记重击
    ///
    /// 为什么「朝反方向移动」是必须的而不是加分项：
    ///   不移动时每点一次只加 2，而每秒掉 35 —— 要每秒点 17.5 下才勉强持平，人类做不到。
    ///   所以不反方向开船就一定失败。这条规则靠数值成立，不靠提示文字。
    ///
    /// 绳子会把船往聚合体方向拽，距离越远拉力越大（见 <c>PrototypeBoatCombat.ComputePullVelocity</c>）。
    /// 因此这里判定的是**实际位移**而不是按键：退到四十米外时即使按住 S 也会被拽回来，
    /// 那一刻点左键只加 2。玩家会自己学到「别退太远」——这是力学，不是提示。
    ///
    /// 两个失败条件：槽掉到 0（松脱）、绳子超过最大长度（崩断）。
    /// 第二个存在的意义：让「反方向移动」从一次性动作变成需要控制的量，而不是按住 S 就完事。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBoatGrapple : MonoBehaviour
    {
        private enum State
        {
            Idle = 0,
            Tension = 1,
        }

        [Header("钩爪")]
        [Tooltip("最大发射距离。同时也是「钩中那一刻绳子最长」的上限")]
        [SerializeField, Min(1f)] private float hookRange = 30f;

        [Tooltip("绳子最大长度。超过就崩断——这是第二个失败条件，防止玩家按住 S 一路倒退")]
        [SerializeField, Min(2f)] private float maxRopeLength = 48f;

        [Header("攻击槽")]
        [Tooltip("每秒衰减速度")]
        [SerializeField, Min(1f)] private float decayPerSecond = 35f;

        [Tooltip("朝反方向移动时，每次点击加多少")]
        [SerializeField, Min(0f)] private float gainMovingAway = 12f;

        [Tooltip("没有朝反方向移动时，每次点击加多少。" +
                 "必须低到「靠狂点也顶不满」：衰减 35/秒，这里 2 → 要每秒点 17.5 下才持平，人类做不到")]
        [SerializeField, Min(0f)] private float gainNotMoving = 2f;

        [Tooltip("钩中瞬间给个起始值，免得玩家一钩上就来不及反应")]
        [SerializeField, Range(0f, 60f)] private float gaugeOnHook = 25f;

        [Tooltip("判定「正在朝反方向移动」所需的最小速度（世界单位/秒）")]
        [SerializeField, Min(0f)] private float awaySpeedThreshold = 0.6f;

        private Camera viewCamera;
        private Transform boat;
        private PrototypeBoatHud hud;
        private LineRenderer rope;

        private State state = State.Idle;
        private PrototypeBoatEnemy target;
        private float gauge;
        private float successFovKick;

        /// <summary>成功打出重击时触发，参数是伤害值。用来做镜头震动等表现。</summary>
        public event Action<float> OnSmash;

        /// <summary>是否正在拉锯。移动速度会因此打折，交给操控层读。</summary>
        public bool IsTensioning => state == State.Tension;

        /// <summary>当前锁定的目标，没有则为空。</summary>
        public PrototypeBoatEnemy Target => target;

        /// <summary>攻击槽 0~1。</summary>
        public float Gauge01 => Mathf.Clamp01(gauge / 100f);

        /// <summary>由 <see cref="PrototypeBoatCombat"/> 在创建时注入依赖。</summary>
        public void Configure(Camera camera, Transform boatTransform, PrototypeBoatHud boatHud)
        {
            viewCamera = camera;
            boat = boatTransform;
            hud = boatHud;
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

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");

            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            Material material = new Material(shader) { name = "RopeRuntime" };
            rope.material = material;
            rope.enabled = false;
        }

        /// <summary>
        /// 左键按下：空闲时发射，拉锯时给攻击槽加一格。
        /// </summary>
        /// <param name="netVelocity">船的实际位移速度（含绳子牵引）。加不加槽看它——被拽回去就不算「退」。</param>
        /// <param name="inputVelocity">玩家按键想去的方向。只用来区分「没按」和「按了但被拽回来」。</param>
        public void PressAttack(Vector3 netVelocity, Vector3 inputVelocity)
        {
            if (state == State.Idle)
            {
                TryFire();
                return;
            }

            AddGauge(netVelocity, inputVelocity);
        }

        private void TryFire()
        {
            if (viewCamera == null)
            {
                return;
            }

            Ray ray = new Ray(viewCamera.transform.position, viewCamera.transform.forward);

            if (!Physics.Raycast(ray, out RaycastHit hit, hookRange, ~0, QueryTriggerInteraction.Ignore))
            {
                hud.SetPrompt("没钩到东西 —— 准星对准垃圾聚合体");
                return;
            }

            PrototypeBoatEnemy enemy = hit.collider.GetComponentInParent<PrototypeBoatEnemy>();

            if (enemy == null || !enemy.IsAlive)
            {
                hud.SetPrompt("没钩到东西 —— 准星对准垃圾聚合体");
                return;
            }

            target = enemy;
            state = State.Tension;
            gauge = gaugeOnHook;

            enemy.TakeDamage(enemy.HookDamage);
            hud.SetPrompt("钩住了！朝反方向开船 + 连点左键");
            hud.SetState("拉锯中");

            if (rope != null)
            {
                rope.enabled = true;
            }
        }

        private void AddGauge(Vector3 netVelocity, Vector3 inputVelocity)
        {
            bool movingAway = IsMovingAway(netVelocity);
            gauge += movingAway ? gainMovingAway : gainNotMoving;

            if (movingAway)
            {
                hud.SetPrompt("很好，保持住 —— 继续点！");
            }
            else if (IsMovingAway(inputVelocity))
            {
                // 按了反方向却被拽回来：这不是玩家操作错，是退太远了，必须说清楚
                hud.SetPrompt("被绳子拽回来了 —— 退太远，往回靠一点");
            }
            else
            {
                hud.SetPrompt("要先朝反方向开船，光点没用");
            }

            if (gauge >= 100f)
            {
                gauge = 100f;
                Smash();
            }
        }

        private bool IsMovingAway(Vector3 boatVelocity)
        {
            if (target == null || boat == null)
            {
                return false;
            }

            if (boatVelocity.magnitude < awaySpeedThreshold)
            {
                return false;
            }

            Vector3 toEnemy = target.transform.position - boat.position;
            toEnemy.y = 0f;

            return Vector3.Dot(boatVelocity.normalized, toEnemy.normalized) < -0.35f;
        }

        /// <summary>每帧由操控层驱动：衰减、断绳判定、绳子绘制、HUD 刷新。</summary>
        public void Tick(float deltaTime, Vector3 netVelocity, Vector3 inputVelocity)
        {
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
                Finish(false, "攻击槽耗尽 —— 钩爪松脱");
                return;
            }

            float distance = Vector3.Distance(boat.position, target.transform.position);

            if (distance > maxRopeLength)
            {
                Finish(false, "绳子绷断了 —— 别退太远");
                return;
            }

            DrawRope();

            if (hud != null)
            {
                hud.SetGauge(Gauge01, ResolveGaugeColor(netVelocity, inputVelocity));
                hud.SetRopeInfo(distance, maxRopeLength);
            }
        }

        /// <summary>
        /// 攻击槽的颜色就是「现在点有没有用」的即时答案：
        /// 绿 = 正在退（加得多）、红 = 按了反方向但被绳子拽回来（加得少）、橙 = 没在退。
        /// 比让玩家读文字快得多。
        /// </summary>
        private Color ResolveGaugeColor(Vector3 netVelocity, Vector3 inputVelocity)
        {
            if (IsMovingAway(netVelocity))
            {
                return new Color(0.4f, 1f, 0.55f);
            }

            if (IsMovingAway(inputVelocity))
            {
                return new Color(1f, 0.42f, 0.38f);
            }

            return new Color(1f, 0.72f, 0.3f);
        }

        private void DrawRope()
        {
            if (rope == null || viewCamera == null || target == null)
            {
                return;
            }

            Vector3 muzzle = viewCamera.transform.position + viewCamera.transform.forward * 0.6f;
            rope.SetPosition(0, muzzle);
            rope.SetPosition(1, target.transform.position);

            // 越接近崩断越红：给玩家一个「别再退」的可读信号
            float danger = Mathf.Clamp01((Vector3.Distance(boat.position, target.transform.position) - maxRopeLength * 0.7f) /
                                         Mathf.Max(0.01f, maxRopeLength * 0.3f));

            if (rope.material != null && rope.material.HasProperty("_BaseColor"))
            {
                rope.material.SetColor("_BaseColor", Color.Lerp(Color.white, new Color(1f, 0.35f, 0.3f), danger));
            }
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

            if (rope != null)
            {
                rope.enabled = false;
            }

            if (hud != null)
            {
                hud.SetGauge(0f, Color.white);
                hud.SetRopeInfo(0f, maxRopeLength);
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
