using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 聚合体里掉出来的特殊道具拾取物（2026-12-24）。
    ///
    /// 与垃圾碎块分开：不吃载重上限、不折算垃圾数值，船开近自动拾取，
    /// 拾取后由 <see cref="PrototypeBoatLoot"/> 发增益 + 解锁图鉴 + HUD 提示。
    /// 表现是水面上一颗会上下浮动、缓慢自转的小球（颜色与垃圾区分）。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBoatRelicPickup : MonoBehaviour
    {
        [Header("表现")]
        [SerializeField] private Color bodyColor = new Color(0.35f, 0.86f, 0.82f, 1f);
        [SerializeField] private float bobAmplitude = 0.14f;
        [SerializeField] private float bobFrequency = 0.7f;
        [SerializeField] private float spinSpeed = 90f;

        private MeshRenderer meshRenderer;
        private Material material;
        private Vector3 anchor;
        private float bobPhase;
        private bool collected;

        /// <summary>道具稳定 ID（如 relic_still_tide）。</summary>
        public string RelicId { get; private set; } = string.Empty;

        public bool IsCollected => collected;

        /// <summary>生成时调用：定 id、记锚点、上色。</summary>
        public void Configure(string relicId)
        {
            RelicId = relicId ?? string.Empty;
            anchor = transform.position;
            bobPhase = Random.Range(0f, Mathf.PI * 2f);

            meshRenderer = GetComponentInChildren<MeshRenderer>(true);

            if (meshRenderer != null)
            {
                material = PrototypeBoatMaterials.Tint(meshRenderer.sharedMaterial, bodyColor, "BoatRelicRuntime");

                if (material != null)
                {
                    meshRenderer.sharedMaterial = material;
                }
            }
        }

        private void Update()
        {
            if (collected)
            {
                return;
            }

            float bob = Mathf.Sin(Time.time * Mathf.PI * 2f * bobFrequency + bobPhase) * bobAmplitude;
            transform.position = anchor + new Vector3(0f, bob, 0f);
            transform.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.World);
        }

        /// <summary>被拾取。返回道具 id；已经收过返回 null。</summary>
        public string Collect()
        {
            if (collected)
            {
                return null;
            }

            collected = true;

            if (meshRenderer != null)
            {
                meshRenderer.enabled = false;
            }

            Collider selfCollider = GetComponent<Collider>();

            if (selfCollider != null)
            {
                selfCollider.enabled = false;
            }

            if (Application.isPlaying)
            {
                Destroy(gameObject, 0.15f);
            }
            else
            {
                DestroyImmediate(gameObject);
            }

            return RelicId;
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
