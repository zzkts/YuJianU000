using System.Collections.Generic;
using UnityEngine;

namespace Yujian.Codex
{
    /// <summary>
    /// 图鉴物品的占位图标。策划案 2026-12-13：先做占位，重点是配置表。
    ///
    /// 运行时按类型画一个简单图形（配方=烧瓶、蓝图=方形环、文物=菱形环），
    /// 不依赖任何美术资源，进 Play 就能看。接真实 icon 时把 Sprite 拖到
    /// <see cref="CodexEntry.icon"/> 即可，这里不会被调用。
    ///
    /// 图形画成白色，颜色由 UI 的 Image.color 决定：
    /// 已解锁染条目颜色，未解锁染成近似黑色，就是策划案要的「黑色剪影」。
    /// </summary>
    public static class CodexIconFactory
    {
        private const int Resolution = 128;
        private const int SamplesPerAxis = 3;

        private static readonly Color ShapeColor = Color.white;
        private static readonly Color Clear = new Color(0f, 0f, 0f, 0f);

        private static readonly Dictionary<CodexCategory, Sprite> cache =
            new Dictionary<CodexCategory, Sprite>();

        /// <summary>取某个类型的占位图标（首次生成后缓存）。</summary>
        public static Sprite Get(CodexCategory category)
        {
            if (cache.TryGetValue(category, out Sprite cached) && cached != null)
            {
                return cached;
            }

            Sprite sprite = Create(category);
            cache[category] = sprite;
            return sprite;
        }

        private static Sprite Create(CodexCategory category)
        {
            Color[] pixels = new Color[Resolution * Resolution];
            int sampleCount = SamplesPerAxis * SamplesPerAxis;

            for (int y = 0; y < Resolution; y++)
            {
                for (int x = 0; x < Resolution; x++)
                {
                    float r = 0f;
                    float g = 0f;
                    float b = 0f;
                    float a = 0f;

                    for (int sy = 0; sy < SamplesPerAxis; sy++)
                    {
                        for (int sx = 0; sx < SamplesPerAxis; sx++)
                        {
                            float u = (x + (sx + 0.5f) / SamplesPerAxis) / Resolution;
                            float v = 1f - (y + (sy + 0.5f) / SamplesPerAxis) / Resolution;
                            Color sample = Sample(category, u, v);

                            r += sample.r * sample.a;
                            g += sample.g * sample.a;
                            b += sample.b * sample.a;
                            a += sample.a;
                        }
                    }

                    a /= sampleCount;

                    if (a <= 0.0001f)
                    {
                        pixels[y * Resolution + x] = Clear;
                        continue;
                    }

                    pixels[y * Resolution + x] = new Color(
                        r / (a * sampleCount),
                        g / (a * sampleCount),
                        b / (a * sampleCount),
                        a);
                }
            }

            Texture2D texture = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false)
            {
                name = $"CodexIcon_{category}",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            texture.SetPixels(pixels);
            texture.Apply(false, true);

            Sprite sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, Resolution, Resolution),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect);
            sprite.name = $"CodexIcon_{category}";
            return sprite;
        }

        /// <summary>在 0~1 的局部坐标里采样：命中图形返回白色，否则透明。</summary>
        private static Color Sample(CodexCategory category, float x, float y)
        {
            switch (category)
            {
                case CodexCategory.Recipe:
                    return RecipeShape(x, y) ? ShapeColor : Clear;

                case CodexCategory.Blueprint:
                    return BlueprintShape(x, y) ? ShapeColor : Clear;

                case CodexCategory.Relic:
                    return RelicShape(x, y) ? ShapeColor : Clear;

                default:
                    return Circle(x, y, 0.5f, 0.5f, 0.30f) ? ShapeColor : Clear;
            }
        }

        /// <summary>烧瓶：圆底 + 细颈 + 瓶口。</summary>
        private static bool RecipeShape(float x, float y)
        {
            if (Circle(x, y, 0.5f, 0.40f, 0.30f))
            {
                return true;
            }

            if (x >= 0.41f && x <= 0.59f && y >= 0.58f && y <= 0.80f)
            {
                return true;
            }

            return x >= 0.36f && x <= 0.64f && y >= 0.78f && y <= 0.87f;
        }

        /// <summary>蓝图：圆角方环。</summary>
        private static bool BlueprintShape(float x, float y)
        {
            if (!RoundedRect(x, y, 0.13f, 0.13f, 0.87f, 0.87f, 0.10f))
            {
                return false;
            }

            return !RoundedRect(x, y, 0.28f, 0.28f, 0.72f, 0.72f, 0.05f);
        }

        /// <summary>文物：菱形环。</summary>
        private static bool RelicShape(float x, float y)
        {
            float dx = Mathf.Abs(x - 0.5f);
            float dy = Mathf.Abs(y - 0.5f);

            if (dx + dy > 0.34f)
            {
                return false;
            }

            return dx + dy > 0.16f;
        }

        private static bool Circle(float x, float y, float cx, float cy, float radius)
        {
            float dx = x - cx;
            float dy = y - cy;
            return dx * dx + dy * dy <= radius * radius;
        }

        private static bool RoundedRect(float x, float y,
            float x0, float y0, float x1, float y1, float radius)
        {
            if (x < x0 || x > x1 || y < y0 || y > y1)
            {
                return false;
            }

            float cx = Mathf.Clamp(x, x0 + radius, x1 - radius);
            float cy = Mathf.Clamp(y, y0 + radius, y1 - radius);
            float dx = x - cx;
            float dy = y - cy;
            return dx * dx + dy * dy <= radius * radius;
        }
    }
}
