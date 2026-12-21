using System;
using System.Collections;
using UnityEngine;
using Yujian.Mining;

namespace Yujian.Prototype
{
    /// <summary>
    /// 开船战斗原型的敌人：一只「垃圾聚合体」靶子（2026-12-03）。
    ///
    /// **它不会追人，也不会打人**——只刷新在海面上原地浮着，等着被钩。
    /// 这不是偷懒：这个原型要验证的是「钩爪 + 攻击槽」这一个循环，
    /// 加一个会追会咬的怪，玩家就没法安静地判断「该不该继续拉」，
    /// 到时候调数值会分不清是机制不好玩还是怪太凶。
    ///
    /// 它**不挂** <see cref="Ore"/>，因为 Ore 绑定矿区的波次 / 奖励 / 暴击点，
    /// 拉进来会把关卡系统一起拖下水。
    ///
    /// 外观：Cube 占位 → <see cref="GarbageShapeMeshes.TryApplyBlob"/> 换成垃圾团块网格，
    /// 和关卡里的聚合体同一套形状，测试的人一眼认得出它是「垃圾」。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBoatEnemy : MonoBehaviour
    {
        [Header("数值")]
        [Tooltip("最大生命值。一轮拉锯 ≈ 钩中 80 + 转动伤害（每圈 50）+ 暴击 160 ≈ 300，" +
                 "1000 血约 3 轮。暴击跟着钩爪伤害走，不在这里调")]
        [SerializeField] private float maxHealth = 1000f;

        [Header("死亡表现")]
        [Tooltip("死亡后模型保留多久再隐藏（**真实时间**，不受子弹时间影响）。" +
                 "0 = 立刻消失。留一段时间，击杀镜头才有一个主体可看")]
        [SerializeField, Min(0f)] private float hideDelaySeconds = 0.6f;

        [Header("耐力（钩爪拉锯时的攻击槽）")]
        [Tooltip("耐力上限。涨满 = 吃一记重击；掉光 = 钩爪脱开。\n\n" +
                 "2026-12-06 从玩家搬到敌人身上：它本质是「这个敌人能扛住多久拉扯」，" +
                 "放在这里每个敌人可以有不同长度和恢复速度，而不是全用一种手感")]
        [SerializeField, Min(1f)] private float maxStamina = 100f;

        [Tooltip("每秒自动衰减。耐力越低越容易脱钩，这是拉锯的张力来源")]
        [SerializeField, Min(0f)] private float staminaDecayPerSecond = 35f;

        [Tooltip("玩家每结算一次「逆时针转动」涨多少耐力")]
        [SerializeField, Min(0f)] private float staminaGainPerStep = 5f;

        [Tooltip("玩家转错方向（顺时针）每结算一次扣多少")]
        [SerializeField, Min(0f)] private float staminaLossPerStep = 8f;

        [Tooltip("被钩住的瞬间给的比例（0~1）。用比例，改上限时不用重调")]
        [SerializeField, Range(0f, 0.6f)] private float staminaStartRatio = 0.25f;

        [Header("复活")]
        [Tooltip("死亡后多久重新出现（重生点由外部注入的 RespawnPositionProvider 挑）")]
        [SerializeField, Min(0f)] private float respawnSeconds = 2.5f;

        [Header("表现")]
        [SerializeField] private Color bodyColor = new Color(0.36f, 0.30f, 0.24f);
        [SerializeField] private Color hitColor = new Color(1f, 0.55f, 0.35f);

        [Tooltip("上下起伏幅度。0 = 完全静止")]
        [SerializeField, Min(0f)] private float bobAmplitude = 0.25f;

        [SerializeField, Min(0.05f)] private float bobFrequency = 0.35f;

        [Tooltip("是否缓慢自转。默认关：它应该在水面上「不动」，只是被水托着轻轻起伏")]
        [SerializeField] private bool idleSpin = false;

        [SerializeField, Min(0f)] private float idleSpinSpeed = 6f;

        [Header("受击脉冲")]
        [Tooltip("每转完一圈时整体放大的倍率，1.12 = 放大 12% 再回弹。\n\n" +
                 "这是「这一圈打实了」的即时反馈——比只有伤害数字更容易被眼睛捕捉")]
        [SerializeField, Min(1f)] private float revolutionPulseScale = 1.12f;

        [Tooltip("缩放脉冲持续多久（秒）")]
        [SerializeField, Min(0.05f)] private float revolutionPulseSeconds = 0.18f;

        private MeshRenderer meshRenderer;
        private Material material;
        private Collider hitCollider;
        private Vector3 spawnPosition;
        private float currentHealth;
        private float stamina;
        private float bobPhase;
        private float respawnTimer;
        private bool dead;
        private float flashTimer;

        /// <summary>缩放脉冲剩余时间。大于 0 时每帧按正弦回弹。</summary>
        private float pulseTimer;

        /// <summary>原始缩放。脉冲是「叠加在它之上」，不能拿当前值乘，否则会越缩越大。</summary>
        private Vector3 baseScale = Vector3.one;

        /// <summary>死亡时抛出，参数是掉落点（世界坐标）。谁关心战利品谁订阅。</summary>
        public event Action<Vector3> Died;

        /// <summary>
        /// 重生点的提供者。由战斗主类注入——敌人自己不该知道「船在哪、前方多远算好位置」，
        /// 那样它就成了只能在 Combat 存在时才能工作的组件。
        /// </summary>
        public Func<Vector3, Vector3> RespawnPositionProvider { get; set; }

        /// <summary>是否还能被钩住。钩爪发射前会问它。</summary>
        public bool IsAlive => !dead && currentHealth > 0f;

        /// <summary>最大生命值。外部读取用（调试 / 显示）；伤害一律是绝对值，不再按它算比例。</summary>
        public float MaxHealth => maxHealth;

        /// <summary>当前血量。重击前要用它判断「这一下会不会打死」。</summary>
        public float CurrentHealth => currentHealth;

        /// <summary>
        /// 水平半径，供船体碰撞用。
        /// 取碰撞盒宽度的一半再乘 0.9：方形盒的外接圆（×1.41）太胖，
        /// 用内切圆又会让船头插进去一点，0.9 是两者之间手感较好的值。
        /// </summary>
        public float BodyRadius =>
            Mathf.Max(Mathf.Abs(transform.localScale.x), Mathf.Abs(transform.localScale.z)) * 0.5f * 0.9f;

        /// <summary>当前血量比例，供 HUD 显示。</summary>
        public float HealthRatio => maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;

        /// <summary>
        /// 由 <see cref="PrototypeBoatCombat"/> 在生成敌人时注入耐力参数。
        ///
        /// 为什么不让 Inspector 直接配：敌人是**运行时**创建的，场景里没有实例，
        /// 组件上的 SerializeField 根本不会出现在任何 Inspector 里。
        /// 所以默认值配在生成它们的 Combat 上，创建时传进来——运行时每个敌人仍然是独立的。
        /// </summary>
        public void ConfigureStamina(float max, float decayPerSecond, float gainPerStep,
            float lossPerStep, float startRatio)
        {
            maxStamina = Mathf.Max(1f, max);
            staminaDecayPerSecond = Mathf.Max(0f, decayPerSecond);
            staminaGainPerStep = Mathf.Max(0f, gainPerStep);
            staminaLossPerStep = Mathf.Max(0f, lossPerStep);
            staminaStartRatio = Mathf.Clamp01(startRatio);
            stamina = 0f;
        }

        /// <summary>
        /// 重新进入战斗时把这只敌人恢复成「全新」状态。
        ///
        /// 为什么需要：退出战斗只是把敌人 SetActive(false)，它们的血量和位置都停在上一轮。
        /// 不加这个，第二次进清洁系统会看到一只残血、位置还在出口附近的怪。
        /// </summary>
        public void ResetForBattle(Vector3 position)
        {
            dead = false;
            currentHealth = maxHealth;
            stamina = 0f;
            respawnTimer = 0f;
            flashTimer = 0f;
            pulseTimer = 0f;

            spawnPosition = position;
            transform.position = position;
            transform.localScale = baseScale;

            if (meshRenderer != null)
            {
                meshRenderer.enabled = true;
            }

            if (hitCollider != null)
            {
                hitCollider.enabled = true;
            }

            ApplyColor(bodyColor);
        }

        /// <summary>缩放脉冲：放大一下再回弹。每转完一圈由钩爪触发。</summary>
        public void PulseScale()
        {
            if (revolutionPulseScale <= 1f || revolutionPulseSeconds <= 0.001f)
            {
                return;
            }

            pulseTimer = revolutionPulseSeconds;
        }

        /// <summary>耐力 0~1。HUD 那条攻击槽直接显示它的值。</summary>
        public float Stamina01 => Mathf.Clamp01(stamina / Mathf.Max(1f, maxStamina));

        /// <summary>耐力是否已经涨满——该吃重击了。</summary>
        public bool IsStaminaFull => stamina >= maxStamina;

        /// <summary>玩家每结算一次逆时针转动能涨多少。钩爪读它，不用自己存一份。</summary>
        public float StaminaGainPerStep => staminaGainPerStep;

        /// <summary>玩家转错方向每结算一次扣多少。</summary>
        public float StaminaLossPerStep => staminaLossPerStep;

        /// <summary>被钩住：给一个起始耐力，免得玩家一钩上就来不及反应。</summary>
        public void BeginStamina()
        {
            stamina = maxStamina * Mathf.Clamp01(staminaStartRatio);
        }

        /// <summary>涨耐力。由钩爪在逆时针结算时调用。</summary>
        public void AddStamina(float amount)
        {
            stamina = Mathf.Min(maxStamina, stamina + Mathf.Max(0f, amount));
        }

        /// <summary>扣耐力。由钩爪在顺时针结算时调用——转错方向是有代价的。</summary>
        public void DrainStamina(float amount)
        {
            stamina = Mathf.Max(0f, stamina - Mathf.Max(0f, amount));
        }

        /// <summary>
        /// 每帧自然衰减。只有被钩住（拉锯）时由钩爪驱动；
        /// 平时不衰减，因为没被钩的敌人不该「自己掉耐力」。
        /// </summary>
        public void DecayStamina(float deltaTime)
        {
            stamina = Mathf.Max(0f, stamina - staminaDecayPerSecond * deltaTime);
        }

        private void Awake()
        {
            // 层由组件自己保证，不依赖生成它的代码记得设：
            // 钩爪靠图层判定目标，漏设一次就变成「看得见却钩不到」，排查起来很费时间。
            gameObject.layer = PrototypeBoatLayers.Enemy;

            spawnPosition = transform.position;
            // 记原始尺寸：生成器先把 Scale 设好再 AddComponent，这里拿到的是最终值
            baseScale = transform.localScale;
            currentHealth = maxHealth;
            // 没被钩住时耐力条不显示也不衰减，所以从 0 开始
            stamina = 0f;
            bobPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            BuildVisual();
        }

        /// <summary>编辑期也把层纠正过来，省得场景里遗留一批 Default 层的怪。</summary>
        private void OnValidate()
        {
            if (!Application.isPlaying)
            {
                gameObject.layer = PrototypeBoatLayers.Enemy;
            }
        }

        private void BuildVisual()
        {
            // 场景里手动摆放的怪在编辑态是个占位 Cube（程序化网格存不进场景），
            // 这里在运行时换成和关卡里一样的垃圾团块。已经换过的不受影响（找不到 Cube 就跳过）。
            GarbageShapeMeshes.TryApplyBlob(gameObject);

            meshRenderer = GetComponentInChildren<MeshRenderer>(true);
            hitCollider = GetComponentInChildren<Collider>(true);

            if (meshRenderer != null)
            {
                // 每只怪各自一份材质：改一只的颜色不会把全部一起改掉
                material = PrototypeBoatMaterials.Tint(meshRenderer.sharedMaterial, bodyColor, "BoatEnemyRuntime");

                if (material != null)
                {
                    meshRenderer.sharedMaterial = material;
                }
            }
        }

        private void Update()
        {
            // 2026-12-21：强化选择 / 工作间面板打开时暂停世界（与 PrototypeBoatCombat.Update 同一口径）
            if (RunBuffPanel.IsOpen || BoatWorkbenchUI.IsOpen)
            {
                return;
            }

            if (dead)
            {
                respawnTimer -= Time.deltaTime;

                if (respawnTimer <= 0f)
                {
                    Respawn();
                }

                return;
            }

            // 只在原地上下浮动：没有追击、没有位移，位置永远围绕出生点
            float bob = Mathf.Sin(Time.time * Mathf.PI * 2f * bobFrequency + bobPhase) * bobAmplitude;
            transform.position = spawnPosition + new Vector3(0f, bob, 0f);

            if (idleSpin)
            {
                transform.Rotate(Vector3.up, idleSpinSpeed * Time.deltaTime, Space.World);
            }

            // 缩放脉冲：正弦曲线 0→1→0，冲突时直接重置到原始尺寸
            if (pulseTimer > 0f)
            {
                pulseTimer -= Time.deltaTime;

                float t = Mathf.Clamp01(pulseTimer / Mathf.Max(0.01f, revolutionPulseSeconds));
                float curve = Mathf.Sin(t * Mathf.PI);

                transform.localScale = baseScale * Mathf.Lerp(1f, revolutionPulseScale, curve);
            }
            else if (transform.localScale != baseScale)
            {
                // 回正。不靠插值收敛，避免浮点误差让物体慢慢变大
                transform.localScale = baseScale;
            }

            if (flashTimer > 0f)
            {
                flashTimer -= Time.deltaTime;

                if (flashTimer <= 0f && material != null)
                {
                    ApplyColor(bodyColor);
                }
            }
        }

        /// <summary>挨一下。参数是实际扣的血量，返回是否被打死。</summary>
        public bool TakeDamage(float amount)
        {
            if (!IsAlive || amount <= 0f)
            {
                return false;
            }

            currentHealth = Mathf.Max(0f, currentHealth - amount);
            flashTimer = 0.12f;
            ApplyColor(hitColor);

            if (currentHealth > 0f)
            {
                return false;
            }

            Die();
            return true;
        }

        /// <summary>
        /// 被渔网打破：这是「伤害」不是「回收」。
        /// **聚合体本身不可回收**，只能被打碎；碎掉之后掉出来的可回收垃圾才是渔网该收的东西。
        /// 所以这里转调 <see cref="TakeDamage"/>，和其他伤害走同一条死亡路径。
        /// </summary>
        public bool BreakByNet(float amount)
        {
            return TakeDamage(amount);
        }

        private void ApplyColor(Color color)
        {
            if (material == null)
            {
                return;
            }

            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }

            if (material.HasProperty("_Color"))
            {
                material.SetColor("_Color", color);
            }
        }

        private void Die()
        {
            dead = true;
            respawnTimer = respawnSeconds;

            // 碎了就把可回收垃圾散出来。聚合体本身不可回收，它只是「壳」。
            // 这里只抛事件，谁负责拾取散落由订阅方决定。
            Died?.Invoke(transform.position);

            // 碰撞立刻关：死了就不能再被钩到
            if (hitCollider != null)
            {
                hitCollider.enabled = false;
            }

            if (meshRenderer != null)
            {
                if (hideDelaySeconds <= 0.01f)
                {
                    meshRenderer.enabled = false;
                }
                else
                {
                    // 留一段可见时间给击杀镜头。用 RealTime：慢放是 0.18 倍，
                    // 用缩放时间会拖成三四秒，敌人会一直杵在画面里。
                    StartCoroutine(HideAfterDelay());
                }
            }
        }

        private IEnumerator HideAfterDelay()
        {
            yield return new WaitForSecondsRealtime(hideDelaySeconds);

            // 期间可能已经复活了：只隐藏仍然是死的这一只
            if (dead && meshRenderer != null)
            {
                meshRenderer.enabled = false;
            }
        }

        private void Respawn()
        {
            dead = false;
            currentHealth = maxHealth;
            // 复活即满血，耐力清零：上一轮残留的耐力不该带进新一轮拉锯
            stamina = 0f;
            if (RespawnPositionProvider != null)
            {
                spawnPosition = RespawnPositionProvider(spawnPosition);
            }

            transform.position = spawnPosition;

            if (meshRenderer != null)
            {
                meshRenderer.enabled = true;
            }

            if (hitCollider != null)
            {
                hitCollider.enabled = true;
            }

            ApplyColor(bodyColor);
        }

        private void OnDestroy()
        {
            if (material != null)
            {
                Destroy(material);
            }
        }
    }
}
