using UnityEngine;

namespace Yujian.UI
{
    /// <summary>
    /// 运行时生成的圆角九宫格底图，替代 Unity 5~2019 的内置资源 <c>UI/Skin/UISprite.psd</c>（2026-12-04）。
    ///
    /// 为什么需要这个：
    ///   Unity 6（6000.x）已经不再提供 UI/Skin/UISprite.psd，
    ///   <c>Resources.GetBuiltinResource&lt;Sprite&gt;("UI/Skin/UISprite.psd")</c> 会返回 null，
    ///   并连续刷两条错误：
    ///     Failed to find UI/Skin/UISprite.psd
    ///     The resource UI/Skin/UISprite.psd could not be loaded from the resource file!
    ///   后果不只是日志脏：Image 没有 sprite 时 <c>Image.Type.Sliced</c> 失效，
    ///   面板变成生硬的纯色矩形，圆角全丢。
    ///
    /// 现在改成程序画一张：32x32 纯白 + 6px 圆角，border 8px。
    /// 生成一次就缓存，贴图 <c>hideFlags = DontSave</c>，既不进包也不写进场景。
    /// </summary>
    public static class RuntimeUISprite
    {
        private const int Size = 32;
        private const int CornerRadius = 6;
        private const int Border = 8;

        private static Sprite cached;

        /// <summary>圆角面板底图。给 <c>Image</c> 配 <c>Image.Type.Sliced</c> 用。</summary>
        public static Sprite RoundedPanel
        {
            get
            {
                if (cached != null)
                {
                    return cached;
                }

                cached = Build();
                return cached;
            }
        }

        private static Sprite Build()
        {
            Texture2D texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                name = "RuntimeUISprite",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                // DontSave：不参与存档、不被打包进资源，避免运行期生成的贴图泄漏到资产里
                hideFlags = HideFlags.DontSave,
            };

            Color32[] pixels = new Color32[Size * Size];

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    pixels[y * Size + x] = IsInsideRoundedRect(x, y)
                        ? new Color32(255, 255, 255, 255)
                        : new Color32(255, 255, 255, 0);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, false);

            return Sprite.Create(
                texture,
                new Rect(0f, 0f, Size, Size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(Border, Border, Border, Border));
        }

        /// <summary>四角按半径裁掉，其余区域实心。只处理四个角落，中间直边不需要判定。</summary>
        private static bool IsInsideRoundedRect(int x, int y)
        {
            int centerX = -1;
            int centerY = -1;

            if (x < CornerRadius)
            {
                centerX = CornerRadius;
            }
            else if (x >= Size - CornerRadius)
            {
                centerX = Size - 1 - CornerRadius;
            }

            if (y < CornerRadius)
            {
                centerY = CornerRadius;
            }
            else if (y >= Size - CornerRadius)
            {
                centerY = Size - 1 - CornerRadius;
            }

            // 不在角落区域：实心
            if (centerX < 0 || centerY < 0)
            {
                return true;
            }

            int dx = x - centerX;
            int dy = y - centerY;

            // +0.5 做一点边缘软化，减少锯齿感
            return dx * dx + dy * dy <= (CornerRadius + 0.5f) * (CornerRadius + 0.5f);
        }
    }
}
