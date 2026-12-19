using System;
using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 可回收垃圾（2026-12-04）。
    ///
    /// 聚合体被击碎时散落在海面上的战利品。**它才是「可回收」的那一类**——
    /// 聚合体本身不可回收，只能被打碎，碎掉之后掉出这些小东西。
    ///
    /// 两种收法：
    ///   · 开船压过去（近，不用瞄准，但要跑过去）；
    ///   · 用渔网罩住（远，一次收一片，但有冷却）。
    /// 两条并存是故意的：让「收垃圾」既能顺手做，也能专门做。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBoatTrash : MonoBehaviour
    {
        [Header("表现")]
        [SerializeField] private Color bodyColor = new Color(0.82f, 0.72f, 0.40f);
        [SerializeField] private float bobAmplitude = 0.18f;
        [SerializeField] private float bobFrequency = 0.6f;
        [SerializeField] private float spinSpeed = 40f;

        [Header("漂移")]
        [Tooltip("随水流缓慢漂移的速度（米/秒）。0 = 原地浮着")]
        [SerializeField, Min(0f)] private float driftSpeed = 0.35f;

        private Material material;
        private MeshRenderer meshRenderer;
        private Vector3 anchor;
        private float bobPhase;
        private float driftPhase;
        private bool collected;

        /// <summary>已经被收走了。避免同一帧被「船碰到」和「渔网罩住」重复结算。</summary>
        public bool IsCollected => collected;

        /// <summary>
        /// 任意一块垃圾被收走。用静态事件是因为垃圾由战利品组件在运行时成批创建，
        /// 逐个注入回调反而要在两个文件之间绕一圈；订阅方负责在销毁时退订。
        /// </summary>
        public static event Action Collected;

        private void Awake()
        {
            anchor = transform.position;
            bobPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            driftPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);

            meshRenderer = GetComponentInChildren<MeshRenderer>(true);

            if (meshRenderer != null)
            {
                material = PrototypeBoatMaterials.Tint(meshRenderer.sharedMaterial, bodyColor, "BoatTrashRuntime");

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

            // 缓慢绕圈漂移：停着不动会像掉在地上，绕一点才有「泡在水里」的感觉
            float drift = Time.time * driftSpeed;
            Vector3 offset = new Vector3(
                Mathf.Cos(drift + driftPhase) * 0.6f,
                0f,
                Mathf.Sin(drift + driftPhase) * 0.6f);

            float bob = Mathf.Sin(Time.time * Mathf.PI * 2f * bobFrequency + bobPhase) * bobAmplitude;
            transform.position = anchor + offset + new Vector3(0f, bob, 0f);
            transform.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.World);
        }

        /// <summary>被收走。返回 false 表示已经被别人收过了。</summary>
        public bool Collect()
        {
            if (collected)
            {
                return false;
            }

            collected = true;
            Collected?.Invoke();

            if (meshRenderer != null)
            {
                meshRenderer.enabled = false;
            }

            Collider selfCollider = GetComponent<Collider>();

            if (selfCollider != null)
            {
                selfCollider.enabled = false;
            }

            // EditMode 测试里没有帧循环：Destroy(obj, delay) 会抛「Destroy may not be called from edit mode」
            // 并留下泄漏；编辑器下直接 DestroyImmediate（玩家点击/运行时仍是延迟销毁，保证动画来得及播完）。
            if (Application.isPlaying)
            {
                Destroy(gameObject, 0.15f);
            }
            else
            {
                DestroyImmediate(gameObject);
            }

            return true;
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
