using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 原型用的运行时材质工厂（2026-12-04 架构整理）。
    ///
    /// 整理前，「找 Shader → new Material → 设 _BaseColor / _Color」这段在 5 个文件里各写了一遍，
    /// 而且每处的 fallback 顺序都不一样：有的先找 URP/Unlit，有的先找 Sprites/Default，
    /// 有的在 Unlit 找不到时直接 new Material(null)。改一处很容易漏掉另外四处。
    ///
    /// 全部集中在这里之后，原型里不会再出现裸的 <c>new Material(...)</c>。
    /// </summary>
    public static class PrototypeBoatMaterials
    {
        /// <summary>不受光的材质：线、标记、钩头这类只需要颜色的东西。</summary>
        public static Material CreateUnlit(Color color, string name = "PrototypeRuntime")
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");

            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            return Build(shader, null, color, name, 0f);
        }

        /// <summary>受光材质：船体、怪物这类需要体积感的方块。</summary>
        public static Material CreateLit(Color color, string name = "PrototypeRuntime")
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");

            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }

            return Build(shader, null, color, name, 0.25f);
        }

        /// <summary>
        /// 克隆一份现有材质再上色。
        /// 用于怪物和战利品：它们必须各自一份，否则改一个的颜色会把全部一起改掉。
        /// </summary>
        public static Material Tint(Material source, Color color, string name = "PrototypeRuntime")
        {
            return Build(source != null ? source.shader : null, source, color, name, 0f);
        }

        private static Material Build(Shader shader, Material source, Color color, string name, float smoothness)
        {
            Material material;

            if (source != null)
            {
                material = new Material(source);
            }
            else if (shader != null)
            {
                material = new Material(shader);
            }
            else
            {
                // 两个 Shader 都找不到时宁可不建，也不要 new Material(null) 直接抛异常
                Debug.LogWarning($"[Boat] 找不到可用的 Shader，材质「{name}」没建出来。");
                return null;
            }

            material.name = name;

            // URP 用 _BaseColor，内置管线用 _Color，两个都试一遍
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }

            if (material.HasProperty("_Color"))
            {
                material.SetColor("_Color", color);
            }

            if (smoothness > 0f && material.HasProperty("_Smoothness"))
            {
                material.SetFloat("_Smoothness", smoothness);
            }

            return material;
        }
    }
}
