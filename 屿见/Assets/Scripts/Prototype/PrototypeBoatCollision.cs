using System.Collections.Generic;
using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 船与聚合体的碰撞（2026-12-04）。
    ///
    /// 为什么不用物理引擎解决：小船是靠 `transform.position` 直接驱动的（没有刚体、没有惯性），
    /// 而 Unity 里运动学刚体**不会**被静态碰撞体挡住——加了 Collider 也照样穿过去。
    /// 所以碰撞体负责「别人能打到我」，挡船这件事在这里手算。
    ///
    /// 形状用「胶囊 vs 圆」：船是 6.6 米长、2.6 米宽的长条，用一个圆近似会让船头深深插进怪里；
    /// 沿船头方向取一条线段加半径，才贴得住。
    /// </summary>
    public static class PrototypeBoatCollision
    {
        /// <summary>
        /// 把船从聚合体里推出来。返回修正后的位置（只改 XZ，高度原样保留）。
        /// 只推船不推怪：怪是钉在水面上的靶子，被撞开会让「它的位置」变得不可预期。
        /// </summary>
        public static Vector3 Resolve(Vector3 position, Vector3 forward, float halfLength, float radius,
            IReadOnlyList<PrototypeBoatEnemy> enemies)
        {
            return Resolve(position, forward, halfLength, radius, enemies, out _);
        }

        /// <summary>
        /// 同上；<paramref name="hitEnemy"/> 返回这一帧被船壳顶到的第一只聚合体（没撞到为 null）。
        /// 2026-12-24 船体生命用：船不是物理刚体，不走 OnCollisionEnter，碰撞判定本来就在这里算。
        /// </summary>
        public static Vector3 Resolve(Vector3 position, Vector3 forward, float halfLength, float radius,
            IReadOnlyList<PrototypeBoatEnemy> enemies, out PrototypeBoatEnemy hitEnemy)
        {
            hitEnemy = null;

            if (enemies == null || enemies.Count == 0)
            {
                return position;
            }

            forward.y = 0f;

            if (forward.sqrMagnitude < 0.0001f)
            {
                forward = Vector3.forward;
            }

            forward.Normalize();

            Vector3 flat = new Vector3(position.x, 0f, position.z);
            Vector3 head = flat + forward * halfLength;
            Vector3 tail = flat - forward * halfLength;

            for (int i = 0; i < enemies.Count; i++)
            {
                PrototypeBoatEnemy enemy = enemies[i];

                if (enemy == null || !enemy.IsAlive)
                {
                    continue;
                }

                Vector3 enemyFlat = new Vector3(enemy.transform.position.x, 0f, enemy.transform.position.z);
                float minDistance = radius + enemy.BodyRadius;

                Vector3 nearest = NearestPointOnSegment(head, tail, enemyFlat);

                // 法线方向：从怪指向船轴上离它最近的点。船要沿这个方向被推开。
                Vector3 push = nearest - enemyFlat;
                float distance = push.magnitude;

                // 怪正好压在轴线上的极端情况：没有法线可用，就沿船心方向硬推
                if (distance < 0.0001f)
                {
                    push = flat - enemyFlat;

                    if (push.sqrMagnitude < 0.0001f)
                    {
                        push = -forward;
                    }

                    distance = push.magnitude;
                }

                if (distance >= minDistance)
                {
                    continue;
                }

                if (hitEnemy == null)
                {
                    hitEnemy = enemy;
                }

                float overlap = minDistance - distance;
                Vector3 direction = push / Mathf.Max(distance, 0.0001f);

                flat += direction * overlap;
                head += direction * overlap;
                tail += direction * overlap;
            }

            position.x = flat.x;
            position.z = flat.z;
            return position;
        }

        /// <summary>线段上离点最近的位置。</summary>
        private static Vector3 NearestPointOnSegment(Vector3 a, Vector3 b, Vector3 point)
        {
            Vector3 ab = b - a;
            float lengthSquared = ab.sqrMagnitude;

            if (lengthSquared < 0.0001f)
            {
                return a;
            }

            float t = Vector3.Dot(point - a, ab) / lengthSquared;
            return a + ab * Mathf.Clamp01(t);
        }
    }
}
