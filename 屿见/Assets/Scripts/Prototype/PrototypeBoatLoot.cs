using System.Collections.Generic;
using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 战利品：可回收垃圾的散落、拾取与计数（2026-12-04 从战斗主类拆出）。
    ///
    /// 「聚合体碎了掉垃圾」和「船开过去收垃圾」是同一件事的两半，
    /// 放在战斗主类里会让那个类同时管舞台、操控、敌人、战利品四摊。
    /// 拆出来之后，想改散落数量或拾取半径只需要看这一个文件。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBoatLoot : MonoBehaviour
    {
        [Tooltip("聚合体被打碎时散落几块可回收垃圾")]
        [SerializeField, Min(0)] private int lootPerEnemy = 4;

        [Tooltip("散落半径（米）。太大会让玩家到处捡，太小会叠在一起")]
        [SerializeField, Min(0f)] private float scatterRadius = 3.5f;

        [Tooltip("开船压到多近就自动收走")]
        [SerializeField, Min(0.5f)] private float pickupRadius = 3.5f;

        [Tooltip("场上最多留几块，超了先清最老的，防止刷满海面")]
        [SerializeField, Min(1)] private int maxLoose = 60;

        [Tooltip("垃圾方块的尺寸范围（米）")]
        [SerializeField] private Vector2 pieceScaleRange = new Vector2(0.42f, 0.6f);

        private readonly List<PrototypeBoatTrash> loose = new List<PrototypeBoatTrash>();
        private PrototypeBoatHud hud;
        private PrototypeGrappleLoadout loadout;
        private float waterLevel = -1.4f;

        /// <summary>
        /// 退出战斗时清掉海面上还没被捡走的垃圾，并把累计数归零。
        ///
        /// 垃圾物体挂在战斗物体下、不会随船销毁，不清的话下次进战斗会在
        /// 上一轮的旧位置看到散落物，而船已经回到起点，等于凭空多了一堆垃圾。
        /// </summary>
        public void ResetForBattle()
        {
            for (int i = 0; i < loose.Count; i++)
            {
                if (loose[i] != null)
                {
                    Destroy(loose[i].gameObject);
                }
            }

            loose.Clear();
            Collected = 0;
        }

        /// <summary>累计回收数量。</summary>
        public int Collected { get; private set; }

        /// <summary>
        /// 取走本轮累计数并清零。
        ///
        /// 退出战斗结算垃圾时必须用这个而不是直接读 <see cref="Collected"/>：
        /// 战利品组件是跨轮次复用的，不清零的话第二轮退出会把「第一轮 + 第二轮」
        /// 一起再存一遍，玩家凭空多拿第一轮的垃圾。
        /// </summary>
        public int TakeCollected()
        {
            int value = Collected;
            Collected = 0;
            return value;
        }

        /// <summary>场上还没收走的数量。调试用。</summary>
        public int LooseCount => loose.Count;

        /// <summary>由 <see cref="PrototypeBoatCombat"/> 注入依赖。</summary>
        public void Initialize(PrototypeBoatHud hudRef, float waterY)
        {
            hud = hudRef;
            waterLevel = waterY;

            // 同物体上的养成组件：垃圾量强化从这里读
            if (loadout == null)
            {
                loadout = GetComponent<PrototypeGrappleLoadout>();
            }
        }

        /// <summary>
        /// 聚合体被打碎时调用：在它周围散落几块可回收垃圾。
        /// 散开用极坐标随机（半径开方保证均匀），高度固定在水面上，
        /// 不用完全随机 XYZ——那会让一部分掉进水里看不见。
        /// </summary>
        public void SpawnForEnemy(Vector3 position)
        {
            int count = lootPerEnemy + (loadout != null ? loadout.GetLootBonus() : 0);

            if (count <= 0)
            {
                return;
            }

            for (int i = 0; i < count; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float radius = scatterRadius * Mathf.Sqrt(Random.value);

                Vector3 point = position + new Vector3(
                    Mathf.Cos(angle) * radius,
                    0f,
                    Mathf.Sin(angle) * radius);

                point.y = waterLevel + 0.15f;

                GameObject pieceObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pieceObject.name = "BoatTrash";
                pieceObject.transform.SetParent(transform, false);
                pieceObject.transform.position = point;
                pieceObject.transform.localScale =
                    Vector3.one * Random.Range(pieceScaleRange.x, pieceScaleRange.y);
                pieceObject.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

                Collider pieceCollider = pieceObject.GetComponent<Collider>();

                if (pieceCollider != null)
                {
                    Destroy(pieceCollider);
                }

                loose.Add(pieceObject.AddComponent<PrototypeBoatTrash>());
            }

            Trim();
        }

        /// <summary>场上太多就清最老的，防止玩家只杀不收把海面铺满。</summary>
        private void Trim()
        {
            while (loose.Count > maxLoose)
            {
                PrototypeBoatTrash oldest = loose[0];
                loose.RemoveAt(0);

                if (oldest != null)
                {
                    Destroy(oldest.gameObject);
                }
            }
        }

        /// <summary>开船压过去就收。收走的从列表里摘掉，已销毁的一并清掉。</summary>
        public void CollectNearby(Vector3 boatPosition)
        {
            if (loose.Count == 0)
            {
                return;
            }

            float radiusSquared = pickupRadius * pickupRadius;

            for (int i = loose.Count - 1; i >= 0; i--)
            {
                PrototypeBoatTrash piece = loose[i];

                if (piece == null || piece.IsCollected)
                {
                    loose.RemoveAt(i);
                    continue;
                }

                Vector3 offset = piece.transform.position - boatPosition;
                offset.y = 0f;

                if (offset.sqrMagnitude > radiusSquared)
                {
                    continue;
                }

                if (piece.Collect())
                {
                    loose.RemoveAt(i);
                }
            }
        }

        /// <summary>每收到一块就 +1，由 <see cref="PrototypeBoatTrash.Collect"/> 回调。</summary>
        [Header("产出")]
        [Tooltip("每个垃圾碎块折算成多少单位垃圾（含）。2026-12-06 经济调整：40~60 随机")]
        [SerializeField, Min(1)] private int unitsPerPieceMin = 40;

        [Tooltip("每个垃圾碎块折算成多少单位垃圾（含上限）")]
        [SerializeField, Min(1)] private int unitsPerPieceMax = 60;

        /// <summary>
        /// 回收一个碎块。按 40~60 随机折算成单位数。
        ///
        /// 为什么不是 +1：升级花费是按「单位」定的（一级 500 起），
        /// 如果一碎块只算 1 单位，一局 30 个单位连一级都买不起。
        /// 改成 40~60 之后一局约 1200~1800 单位，正好对上升级曲线。
        /// </summary>
        public void AddCollected()
        {
            int min = Mathf.Max(1, unitsPerPieceMin);
            int max = Mathf.Max(min, unitsPerPieceMax);

            Collected += Random.Range(min, max + 1);

            if (hud != null)
            {
                hud.SetTrashCount(Collected);
            }
        }
    }
}
