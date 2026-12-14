using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>一帧飞行推进的结果。调用方只处理自己关心的分支。</summary>
    public enum HookFlightResult
    {
        /// <summary>这一帧什么都没碰到，继续飞。</summary>
        Flying = 0,

        /// <summary>撞到活着的聚合体（hit 有效）。</summary>
        HitEnemy = 1,

        /// <summary>撞到地面或其它碰撞体（hit 有效）。</summary>
        HitOther = 2,

        /// <summary>穿过海面。stopPosition 是穿过水面的那个点。</summary>
        Water = 3,

        /// <summary>位移几乎为 0（异常），调用方应当收绳。</summary>
        Stalled = 4,
    }

    /// <summary>
    /// 钩爪飞行的一帧（2026-12-07）。
    ///
    /// 为什么单独抽出来：主钩爪和附加钩爪原来**各写了一份**重力积分、线段射线、水面判定，
    /// 参数一改就分叉（第九节那次「落水判定顺序」的坑就是这么来的）。
    /// 现在两条路径共用这一个 Step，物理行为按构造一致。
    ///
    /// 判定顺序：**水面优先于碰撞体**。聚合体的碰撞盒有一截泡在水下，
    /// 先判射线的话，瞄着水面打会钩住水下那截。
    /// </summary>
    public static class PrototypeHookFlight
    {
        private const float MinStepLength = 0.0001f;

        /// <summary>推进一帧。会修改 <paramref name="velocity"/>（加重力）。</summary>
        public static HookFlightResult Step(Transform head, ref Vector3 velocity, float gravity,
            float deltaTime, float waterLevel, out RaycastHit hit, out Vector3 stopPosition)
        {
            hit = default;

            Vector3 position = head.position;

            velocity += Vector3.down * (gravity * deltaTime);
            Vector3 next = position + velocity * deltaTime;
            float stepLength = Vector3.Distance(position, next);

            if (stepLength <= MinStepLength)
            {
                stopPosition = position;
                return HookFlightResult.Stalled;
            }

            Vector3 direction = (next - position) / stepLength;

            bool hasHit = Physics.Raycast(position, direction, out hit, stepLength,
                PrototypeBoatLayers.HookMask, QueryTriggerInteraction.Ignore);

            float toWater = PrototypeBoatBallistics.WaterContactDistance(position, next, waterLevel);

            if (toWater >= 0f && (!hasHit || toWater < hit.distance))
            {
                stopPosition = position + direction * toWater;
                return HookFlightResult.Water;
            }

            if (hasHit)
            {
                stopPosition = hit.point;

                PrototypeBoatEnemy enemy = hit.collider.GetComponentInParent<PrototypeBoatEnemy>();

                if (PrototypeBoatLayers.IsEnemyLayer(hit.collider.gameObject.layer)
                    && enemy != null && enemy.IsAlive)
                {
                    return HookFlightResult.HitEnemy;
                }

                return HookFlightResult.HitOther;
            }

            stopPosition = next;
            return HookFlightResult.Flying;
        }
    }
}
