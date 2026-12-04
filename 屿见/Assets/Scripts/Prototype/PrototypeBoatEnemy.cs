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
        [Tooltip("最大生命值。按「两次成功钩爪打死」标定：单次成功 = 45% 上限，钩中额外 8%")]
        [SerializeField] private float maxHealth = 1000f;

        [Tooltip("钩爪命中瞬间的伤害（占总血量比例），给玩家一个「钩住了」的即时反馈")]
        [SerializeField, Range(0f, 0.5f)] private float hookDamageRatio = 0.08f;

        [Tooltip("攻击槽充满后的大额伤害（占总血量比例）")]
        [SerializeField, Range(0f, 1f)] private float smashDamageRatio = 0.45f;

        [Header("复活")]
        [Tooltip("死亡后多久重新出现（位置由 PrototypeBoatCombat 在船前方挑）")]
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

        private MeshRenderer meshRenderer;
        private Material material;
        private Collider hitCollider;
        private Vector3 spawnPosition;
        private float currentHealth;
        private float bobPhase;
        private float respawnTimer;
        private bool dead;
        private float flashTimer;

        /// <summary>是否还能被钩住。钩爪发射前会问它。</summary>
        public bool IsAlive => !dead && currentHealth > 0f;

        /// <summary>当前血量比例，供 HUD 显示。</summary>
        public float HealthRatio => maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;

        /// <summary>钩爪命中时的一次性伤害。</summary>
        public float HookDamage => maxHealth * hookDamageRatio;

        /// <summary>攻击槽充满后的大额伤害。</summary>
        public float SmashDamage => maxHealth * smashDamageRatio;

        private void Awake()
        {
            spawnPosition = transform.position;
            currentHealth = maxHealth;
            bobPhase = Random.Range(0f, Mathf.PI * 2f);
            BuildVisual();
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
                // 用实例化材质，避免把共享材质改花（原型里几只怪共用同一个 Shader）
                material = new Material(meshRenderer.sharedMaterial)
                {
                    name = "BoatEnemyRuntime",
                };

                if (material.HasProperty("_BaseColor"))
                {
                    material.SetColor("_BaseColor", bodyColor);
                }

                if (material.HasProperty("_Color"))
                {
                    material.SetColor("_Color", bodyColor);
                }

                meshRenderer.sharedMaterial = material;
            }
        }

        private void Update()
        {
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

            if (meshRenderer != null)
            {
                meshRenderer.enabled = false;
            }

            if (hitCollider != null)
            {
                hitCollider.enabled = false;
            }
        }

        private void Respawn()
        {
            dead = false;
            currentHealth = maxHealth;
            spawnPosition = PrototypeBoatCombat.Instance != null
                ? PrototypeBoatCombat.Instance.PickEnemySpawnPosition(spawnPosition)
                : spawnPosition;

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
