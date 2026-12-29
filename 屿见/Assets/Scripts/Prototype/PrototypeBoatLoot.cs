using System.Collections.Generic;
using UnityEngine;
using Yujian.Codex;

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

        [Header("满载提示（船体载重来自 PrototypeBoatCapacity）")]
        [Tooltip("满载后靠近垃圾时「已满」提示的最短间隔（秒），防止每帧刷屏")]
        [SerializeField, Min(0f)] private float fullNoticeInterval = 1.5f;

        [Header("聚合体随机掉落：特殊道具（2026-12-24）")]
        [Tooltip("击碎聚合体时掉落一个特殊道具的概率 [PLACEHOLDER]。本趟已拥有该道具后不再掉")]
        [SerializeField, Range(0f, 1f)] private float relicDropChance = 0.15f;

        private readonly List<PrototypeBoatTrash> loose = new List<PrototypeBoatTrash>();
        private readonly List<PrototypeBoatRelicPickup> relics = new List<PrototypeBoatRelicPickup>();
        private PrototypeBoatHud hud;
        private PrototypeGrappleLoadout loadout;
        private float waterLevel = -1.4f;
        private float lastFullNoticeTime = -999f;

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

            for (int i = 0; i < relics.Count; i++)
            {
                if (relics[i] != null)
                {
                    Destroy(relics[i].gameObject);
                }
            }

            relics.Clear();
            loose.Clear();
            Collected = 0;
            lastFullNoticeTime = -999f;
        }

        /// <summary>累计回收数量。</summary>
        public int Collected { get; private set; }

        /// <summary>本趟载重上限（= 船只等级当前载重，局外永久）。</summary>
        public int Capacity => PrototypeBoatCapacity.Capacity;

        /// <summary>本趟是否已装满（达到载重上限，不能再拾取）。</summary>
        public bool IsFull => Collected >= Capacity;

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
            // 2026-12-24：先掷一次特殊道具掉落（和垃圾块数独立）
            TrySpawnRelic(position);

            // 2026-12-19：模型② 通用强化「击碎多掉 1 块垃圾/层」也加在这里（非模型②时为 0）
            int count = lootPerEnemy
                        + (loadout != null ? loadout.GetLootBonus() : 0)
                        + PrototypeGrowthModelFlow.GetExtraLootPerKill();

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
                    if (Application.isPlaying)
                    {
                        Destroy(pieceCollider);
                    }
                    else
                    {
                        DestroyImmediate(pieceCollider);
                    }
                }

                loose.Add(pieceObject.AddComponent<PrototypeBoatTrash>());
            }

            Trim();
        }

        /// <summary>
        /// 掷一次「特殊道具」掉落：按 relicDropChance 掉一个拾取物；本趟已经拥有该道具就不再掉。
        /// 位置在聚合体原位置附近、浮在水面略高处。 [PLACEHOLDER]
        /// </summary>
        private void TrySpawnRelic(Vector3 position)
        {
            if (relicDropChance <= 0f)
            {
                return;
            }

            if (PrototypeBoatRelicBuffs.HasStillTide)
            {
                return;
            }

            if (Random.value > relicDropChance)
            {
                return;
            }

            float angle = Random.Range(0f, Mathf.PI * 2f);
            float radius = 1.2f * Mathf.Sqrt(Random.value);

            Vector3 point = position + new Vector3(
                Mathf.Cos(angle) * radius,
                0f,
                Mathf.Sin(angle) * radius);

            point.y = waterLevel + 0.55f;

            GameObject relicObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            relicObject.name = "BoatRelic";
            relicObject.transform.SetParent(transform, false);
            relicObject.transform.position = point;
            relicObject.transform.localScale = Vector3.one * 0.5f;

            Collider relicCollider = relicObject.GetComponent<Collider>();

            if (relicCollider != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(relicCollider);
                }
                else
                {
                    DestroyImmediate(relicCollider);
                }
            }

            PrototypeBoatRelicPickup pickup = relicObject.AddComponent<PrototypeBoatRelicPickup>();
            pickup.Configure(PrototypeBoatRelicCatalog.StillTideId);
            relics.Add(pickup);
        }

        /// <summary>
        /// 收走一个特殊道具：获得本趟增益、解锁图鉴、HUD 提示。
        /// </summary>
        private void CollectRelic(PrototypeBoatRelicPickup relic)
        {
            if (relic == null)
            {
                return;
            }

            string id = relic.Collect();

            if (string.IsNullOrEmpty(id))
            {
                return;
            }

            if (id == PrototypeBoatRelicCatalog.StillTideId)
            {
                PrototypeBoatRelicBuffs.GrantStillTide();
            }

            CodexCollection collection = CodexCollection.Instance;

            if (collection != null)
            {
                collection.Unlock(id);
            }

            // 2026-12-26：右侧「本趟拾取」图标栏——已解锁过的物品再次拾取也要记（Unlock 第二次返回 false 不记）
            CodexRunPickups.Record(id);

            if (hud != null)
            {
                hud.FlashWarning($"拾到「{PrototypeBoatRelicCatalog.DisplayNameOf(id)}」：" +
                                 $"{PrototypeBoatRelicCatalog.EffectTextOf(id)}（本趟有效）");
            }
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
            if (loose.Count == 0 && relics.Count == 0)
            {
                return;
            }

            // 2026-12-22 通用项「拾取范围 +0.5m/层」
            float radius = pickupRadius + PrototypeGrowthModelFlow.PickupRangeBonus;
            float radiusSquared = radius * radius;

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

                if (TryCollectPiece(piece))
                {
                    loose.RemoveAt(i);
                }
            }

            // 2026-12-24：特殊道具同样按「船开近就收」判定（不吃载重，所以放在满载判断之外）
            for (int i = relics.Count - 1; i >= 0; i--)
            {
                PrototypeBoatRelicPickup relic = relics[i];

                if (relic == null || relic.IsCollected)
                {
                    relics.RemoveAt(i);
                    continue;
                }

                Vector3 offset = relic.transform.position - boatPosition;
                offset.y = 0f;

                if (offset.sqrMagnitude > radiusSquared)
                {
                    continue;
                }

                CollectRelic(relic);
                relics.RemoveAt(i);
            }
        }

        /// <summary>
        /// 尝试收走一块垃圾（船压过去 / 渔网都走这里）：
        ///   · 已满载 → 不收，HUD 提示「垃圾背包已满，无法再承载」（节流）；
        ///   · 否则标记收走并触发 Collected 事件 → <see cref="AddCollected"/>。
        /// </summary>
        public bool TryCollectPiece(PrototypeBoatTrash piece)
        {
            if (piece == null || piece.IsCollected)
            {
                return false;
            }

            if (IsFull)
            {
                NotifyFull();
                return false;
            }

            return piece.Collect();
        }

        /// <summary>满载提示（带节流）。</summary>
        public void NotifyFull()
        {
            float now = Time.time;

            if (now >= lastFullNoticeTime && now - lastFullNoticeTime < fullNoticeInterval)
            {
                return;
            }

            lastFullNoticeTime = now;

            if (hud != null)
            {
                hud.FlashWarning($"垃圾背包已满，无法再承载（{Collected:N0}/{Capacity:N0}）· 回岛卸货或升级船只");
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
            int capacity = Capacity;

            // 已满载：不增加、不涨讨海条，只做提示
            if (Collected >= capacity)
            {
                NotifyFull();
                return;
            }

            int min = Mathf.Max(1, unitsPerPieceMin);
            int max = Mathf.Max(min, unitsPerPieceMax);

            int baseUnits = Random.Range(min, max + 1);

            // 2026-12-22：局内成长「拾取垃圾量 +5%/层」——按块折算出的垃圾数值同比例提高
            // （讨海等级进度、结算、载重计数都吃这个数）
            int units = Mathf.Max(1, Mathf.RoundToInt(
                baseUnits * (1f + PrototypeGrowthModelFlow.GarbagePickupBonus)));
            int remaining = capacity - Collected;

            // 最后一块装不下全部时只装到满载为止（不会超过载重上限）
            if (units > remaining)
            {
                units = remaining;
            }

            Collected += units;

            // 2026-12-21：局内成长（两模型共用）的触发 = 垃圾累积条；这里就是唯一的「拾取垃圾」入口
            PrototypeGrowthModelFlow.NotifyGarbageCollected(units);

            if (hud != null)
            {
                hud.SetTrashCount(Collected);
            }

            if (Collected >= capacity)
            {
                NotifyFull();
            }
        }
    }
}
