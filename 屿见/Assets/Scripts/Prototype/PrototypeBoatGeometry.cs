using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 俯视平面上的几何工具（2026-12-04 架构整理）。
    ///
    /// 渔网要判「怪在不在两个落点围出的三角形里」，而怪、船、落点全都漂在同一个水平面上，
    /// 所以全部压到 XZ 二维算。这几条本来散在渔网文件末尾，抽出来是为了：
    ///   · 以后别的机制（比如圆弧网、矩形网）要判包含关系时不必再抄一遍；
    ///   · 这类代码写错一个符号很难在编译期发现，集中一处更容易盯着。
    /// </summary>
    public static class PrototypeBoatGeometry
    {
        /// <summary>三维点压到俯视平面。</summary>
        public static Vector2 ToFlat(Vector3 position)
        {
            return new Vector2(position.x, position.z);
        }

        /// <summary>三角形面积（平方米）。三点共线时接近 0。</summary>
        public static float TriangleArea(Vector2 a, Vector2 b, Vector2 c)
        {
            return Mathf.Abs((b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y)) * 0.5f;
        }

        /// <summary>
        /// 点是否在三角形内（含边界）。
        /// 三次叉积同号即在内——比重心坐标省一半运算，也不需要考虑除零。
        /// </summary>
        public static bool IsInsideTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(p, a, b);
            float d2 = Cross(p, b, c);
            float d3 = Cross(p, c, a);

            bool hasNegative = d1 < 0f || d2 < 0f || d3 < 0f;
            bool hasPositive = d1 > 0f || d2 > 0f || d3 > 0f;

            return !(hasNegative && hasPositive);
        }

        /// <summary>点是否在圆内（含边界）。圆形渔网的捕获判定用。</summary>
        public static bool IsInsideCircle(Vector2 p, Vector2 center, float radius)
        {
            return (p - center).sqrMagnitude <= radius * radius;
        }

        private static float Cross(Vector2 p1, Vector2 p2, Vector2 p3)
        {
            return (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
        }
    }
}
