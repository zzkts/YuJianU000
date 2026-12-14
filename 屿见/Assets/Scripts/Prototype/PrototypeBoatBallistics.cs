using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 抛射物的出手计算（2026-12-04）。
    ///
    /// 钩爪和渔网点现在是同一种东西：**带重力的抛射物**。
    /// 出手点、出手方向、以及「这一帧有没有碰到水面」三段计算原本在两个文件里各写一遍，
    /// 抽出来之后两边共用，改抛射手感只需要改一处。
    ///
    /// 仰角为什么要在相机俯仰上加一个抬升：第一人称低头看水面是常态，
    /// 纯按相机方向抛会直接砸在船头几米处，抛物线根本看不出来。
    /// </summary>
    public static class PrototypeBoatBallistics
    {
        /// <summary>出手点：相机前方半米，避免抛射物从镜头里凭空出现。</summary>
        public static Vector3 LaunchPoint(Camera camera)
        {
            return camera.transform.position + camera.transform.forward * 0.6f;
        }

        /// <summary>
        /// 出手速度：偏航照相机，仰角 = 相机俯仰 + 抬升，再夹到 [min, max]。
        /// 夹取是必要的——仰角 0 就是平推，看不出抛物线；接近 90 就是原地起落。
        /// </summary>
        public static Vector3 LaunchVelocity(Camera camera, float speed, float liftDegrees,
            float minElevation, float maxElevation)
        {
            Vector3 forward = camera.transform.forward;

            float yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            float elevation = Mathf.Clamp(pitch + liftDegrees, minElevation, maxElevation);

            float yawRad = yaw * Mathf.Deg2Rad;
            float elevationRad = elevation * Mathf.Deg2Rad;

            return new Vector3(
                Mathf.Sin(yawRad) * Mathf.Cos(elevationRad),
                Mathf.Sin(elevationRad),
                Mathf.Cos(yawRad) * Mathf.Cos(elevationRad)) * speed;
        }

        /// <summary>
        /// 线段 from → to 是否碰到水面。
        /// 返回沿这条线段要走多远才碰到（0 表示起点已经在水下），没碰到返回 -1。
        ///
        /// 用高度线性插值而不是物理射线：海面不一定有碰撞体，而且聚合体的碰撞盒有一截泡在水下，
        /// 只靠射线会判成「钩住了水下的那截」。水面必须优先于任何碰撞体。
        /// </summary>
        public static float WaterContactDistance(Vector3 from, Vector3 to, float waterLevel)
        {
            if (from.y <= waterLevel)
            {
                return 0f;
            }

            if (to.y > waterLevel)
            {
                return -1f;
            }

            float totalDrop = from.y - to.y;
            float fraction = (from.y - waterLevel) / totalDrop;

            return fraction * Vector3.Distance(from, to);
        }
    }
}
