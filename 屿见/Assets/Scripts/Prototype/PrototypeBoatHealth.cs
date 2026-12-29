using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 船体生命值（2026-12-24）。
    ///
    /// 船是 transform 直接驱动的（没有刚体、不走物理碰撞事件），「撞上垃圾聚合体」的判定
    /// 本来就由 <see cref="PrototypeBoatCollision.Resolve"/> 在算：Motor 每帧把被船壳顶到的那只
    /// 聚合体通过 <see cref="PrototypeBoatMotor.HullCollided"/> 事件送过来，本组件负责
    /// 扣血 / 无敌帧 / 归零返航倒计时 / 刷新 HUD。
    ///
    /// 规则（全部 [PLACEHOLDER]）：
    ///   · 默认 3 点生命；每撞上一次扣 1 点；
    ///   · 受击后无敌 1 秒（不无敌的话贴着聚合体每帧都算撞，一帧就扣完 3 点）；
    ///   · 生命归零后停 1 秒（让警告能被看见）再置 <see cref="ReturnReady"/>，战斗主类看到就强制返航；
    ///   · 每趟出海重置为满血（ResetForBattle）。
    ///
    /// 叙事口径：聚合体没有意志、不会攻击——是船一头撞上去；所以文案是「撞上」「船体损毁」，
    /// 不写「被怪打」。归零后果暂定「被迫返航（现有结算照常带回本趟垃圾）」，待拍板。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBoatHealth : MonoBehaviour
    {
        [Header("船体生命 [PLACEHOLDER]")]
        [Tooltip("船体最大生命值。默认 3 点")]
        [SerializeField, Min(1)] private int maxHealth = 3;

        [Tooltip("每次撞上垃圾聚合体扣几点")]
        [SerializeField, Min(1)] private int damagePerHit = 1;

        [Tooltip("受击后的无敌时间（秒）。防止贴着聚合体连续每帧扣血")]
        [SerializeField, Min(0f)] private float invulnerabilitySeconds = 1f;

        [Tooltip("生命归零后延迟多久才强制返航（秒）。给警告文案留出可见时间")]
        [SerializeField, Min(0f)] private float sunkReturnDelaySeconds = 1f;

        private int currentHealth;
        private float invulnerabilityTimer;
        private float sunkTimer;
        private PrototypeBoatHud hud;
        private bool initialized;
        private bool returnReady;

        /// <summary>最大生命值（至少 1）。</summary>
        public int MaxHealth => Mathf.Max(1, maxHealth);

        /// <summary>当前生命值。未初始化时按满血返回。</summary>
        public int CurrentHealth => initialized ? currentHealth : MaxHealth;

        /// <summary>是否已经沉船（生命归零）。</summary>
        public bool IsSunk => initialized && currentHealth <= 0;

        /// <summary>是否处于受击无敌时间。</summary>
        public bool IsInvulnerable => invulnerabilityTimer > 0f;

        /// <summary>生命归零且返航延迟已过：战斗主类看到就强制返航。</summary>
        public bool ReturnReady => returnReady;

        /// <summary>注入 HUD 并复位（每次进战斗由战斗主类调用一次）。</summary>
        public void Initialize(PrototypeBoatHud boatHud)
        {
            hud = boatHud;
            ResetForBattle();
        }

        /// <summary>每趟出海重置：满血、清掉无敌与返航计时、刷新 HUD。</summary>
        public void ResetForBattle()
        {
            initialized = true;
            currentHealth = MaxHealth;
            invulnerabilityTimer = 0f;
            sunkTimer = 0f;
            returnReady = false;
            PushHud();
        }

        /// <summary>每帧推进计时（无敌帧倒计时、归零后的返航倒计时）。</summary>
        public void Tick(float deltaTime)
        {
            float dt = Mathf.Max(0f, deltaTime);

            if (invulnerabilityTimer > 0f)
            {
                invulnerabilityTimer = Mathf.Max(0f, invulnerabilityTimer - dt);
            }

            if (!IsSunk || returnReady)
            {
                return;
            }

            sunkTimer -= dt;

            if (sunkTimer <= 0f)
            {
                returnReady = true;
            }
        }

        /// <summary>
        /// 船体撞上垃圾聚合体（由 Motor 的 HullCollided 转来）。
        /// 返回这次是否真的扣了血：目标为空/已死、无敌中、已经沉船都返回 false。
        /// </summary>
        public bool OnHullCollision(PrototypeBoatEnemy enemy)
        {
            if (!initialized)
            {
                // 没走 Initialize（例如测试里直接 AddComponent）时给一个满血起点
                currentHealth = MaxHealth;
                initialized = true;
            }

            if (enemy == null || !enemy.IsAlive || IsSunk || invulnerabilityTimer > 0f)
            {
                return false;
            }

            currentHealth = Mathf.Max(0, currentHealth - Mathf.Max(1, damagePerHit));
            invulnerabilityTimer = invulnerabilitySeconds;

            if (IsSunk)
            {
                sunkTimer = sunkReturnDelaySeconds;
            }

            PushHud();

            if (hud != null)
            {
                hud.FlashWarning(IsSunk
                    ? "船体损毁！正在返回岛屿"
                    : $"撞上垃圾聚合体！船体 -{damagePerHit}（剩余 {currentHealth}/{MaxHealth}）");
            }

            return true;
        }

        private void PushHud()
        {
            if (hud != null)
            {
                hud.SetHullHealth(currentHealth, MaxHealth);
            }
        }
    }
}
