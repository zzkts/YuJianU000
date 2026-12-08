using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Yujian.Prototype;

namespace Yujian.Tests
{
    /// <summary>
    /// 漂流瓶介绍界面与内容库（2026-12-08）。
    ///
    /// 覆盖文档里的两条：介绍 UI 是数据驱动的（图片/标题/正文）、确认能关闭；
    /// 以及开发者面板在没有系统时不会崩。
    ///
    /// 看不到的部分（图片实际排版、按钮命中手感）只能 Play 验。
    /// </summary>
    public class PrototypeBottleIntroTests
    {
        private GameObject root;
        private PrototypeBottleIntroUI intro;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("BottleIntroRoot");
            intro = root.AddComponent<PrototypeBottleIntroUI>();
        }

        [TearDown]
        public void TearDown()
        {
            if (root != null)
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Show_DisplaysTitleAndBodyFromData()
        {
            BottleContentData data = ScriptableObject.CreateInstance<BottleContentData>();
            data.Initialize(BottleKind.Special, null, "海图残片", "只剩右下角能看清。");

            intro.Show(data);

            Assert.IsTrue(intro.IsVisible);
            Assert.AreSame(data, intro.Current);
            StringAssert.Contains("海图残片", TextOf("Title"));
            StringAssert.Contains("只剩右下角能看清", TextOf("Body"));
        }

        [Test]
        public void Confirm_ClosesPanel()
        {
            BottleContentData data = ScriptableObject.CreateInstance<BottleContentData>();
            data.Initialize(BottleKind.Normal, null, "一封信", "正文");

            intro.Show(data);
            Assert.IsTrue(intro.IsVisible);

            intro.Confirm();

            Assert.IsFalse(intro.IsVisible, "按确认后应关闭");
        }

        [Test]
        public void Show_WithoutData_UsesFallbackText()
        {
            intro.Show(null, BottleKind.Special);

            Assert.IsTrue(intro.IsVisible);
            Assert.IsNull(intro.Current);
            StringAssert.Contains("钥匙", TextOf("Title"), "特殊瓶的兜底标题应提到钥匙");
        }

        [Test]
        public void Show_AppendsRewardLineToBody()
        {
            BottleContentData data = ScriptableObject.CreateInstance<BottleContentData>();
            data.Initialize(BottleKind.Normal, null, "一封信", "纸已经泡软了。");

            intro.Show(data, BottleKind.Normal, "漂流瓶里有 120 金币");

            string body = TextOf("Body");

            StringAssert.Contains("纸已经泡软了", body, "数据里的正文要在");
            StringAssert.Contains("120 金币", body, "奖励说明要并进同一个正文区，而不是另起一层 UI");
        }

        [Test]
        public void ApplyLayout_ChangesPanelSize()
        {
            BottleIntroLayout layout = ScriptableObject.CreateInstance<BottleIntroLayout>();
            layout.panelSize = new Vector2(800f, 600f);
            layout.titleFontSize = 34;

            intro.ApplyLayout(layout);

            BottleContentData data = ScriptableObject.CreateInstance<BottleContentData>();
            data.Initialize(BottleKind.Normal, null, "标题", "正文");
            intro.Show(data);

            RectTransform panel = null;
            RectTransform[] rects = root.GetComponentsInChildren<RectTransform>(true);

            for (int i = 0; i < rects.Length; i++)
            {
                if (rects[i].name == "Panel")
                {
                    panel = rects[i];
                    break;
                }
            }

            Assert.IsNotNull(panel, "应能建出 Panel");
            Assert.AreEqual(800f, panel.sizeDelta.x, 0.01f, "面板宽度应来自版式资产");
            Assert.AreEqual(600f, panel.sizeDelta.y, 0.01f, "面板高度应来自版式资产");

            Text title = null;
            Text[] texts = root.GetComponentsInChildren<Text>(true);

            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i].name == "Title")
                {
                    title = texts[i];
                    break;
                }
            }

            Assert.IsNotNull(title);
            Assert.AreEqual(34, title.fontSize, "字号也应来自版式资产");
        }

        [Test]
        public void Data_ImageCount_CountsNonNullUpToThree()
        {
            BottleContentData data = ScriptableObject.CreateInstance<BottleContentData>();
            data.Initialize(BottleKind.Normal, null, "标题", "正文");

            Assert.AreEqual(0, data.ImageCount, "没图时应该是 0");

            Texture2D texture = new Texture2D(4, 4);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f));

            data.SetImages(new[] { sprite, sprite, sprite });

            Assert.AreEqual(3, data.ImageCount, "最多 3 张");
            Assert.AreSame(sprite, data.GetImage(2));
            Assert.IsNull(data.GetImage(3), "第 4 张不存在，应返回 null");
        }

        [Test]
        public void Intro_ThreeImages_ReportsVisibleCount()
        {
            BottleContentData data = ScriptableObject.CreateInstance<BottleContentData>();
            data.Initialize(BottleKind.Normal, null, "标题", "正文");

            Texture2D texture = new Texture2D(4, 4);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f));
            data.SetImages(new[] { sprite, sprite, sprite });

            intro.Show(data);

            Assert.AreEqual(3, intro.VisibleImageCount, "三张图应全部显示");

            data.SetImages(new[] { sprite });
            intro.Show(data);

            Assert.AreEqual(1, intro.VisibleImageCount, "只有一张时其余槽应隐藏");
        }

        [Test]
        public void Library_PrefersTagMatch_AndFallsBackToKind()
        {
            BottleContentLibrary library = ScriptableObject.CreateInstance<BottleContentLibrary>();

            BottleContentData letter = ScriptableObject.CreateInstance<BottleContentData>();
            letter.Initialize(BottleKind.Special, null, "家书", "娘亲亲启", new[] { "家书" });

            BottleContentData warning = ScriptableObject.CreateInstance<BottleContentData>();
            warning.Initialize(BottleKind.Special, null, "警告", "别去北边", new[] { "警告" });

            library.Add(letter);
            library.Add(warning);

            BottleContentData picked = library.Pick(BottleKind.Special, "家书");
            Assert.IsNotNull(picked);
            Assert.AreEqual("家书", picked.Title, "有标签时应优先取标签匹配的那条");

            BottleContentData fallback = library.Pick(BottleKind.Special, "沉船");
            Assert.IsNotNull(fallback, "标签没有匹配时应退回按种类取，而不是返回空");
        }

        [Test]
        public void ZoomImage_EnlargesThenRestores()
        {
            BottleContentData data = ScriptableObject.CreateInstance<BottleContentData>();
            data.Initialize(BottleKind.Normal, null, "标题", "正文");

            Texture2D texture = new Texture2D(4, 4);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f));
            data.SetImages(new[] { sprite, sprite, sprite });

            intro.Show(data);

            Image[] images = root.GetComponentsInChildren<Image>(true);
            Image first = null;

            for (int i = 0; i < images.Length; i++)
            {
                if (images[i].name == "Image1")
                {
                    first = images[i];
                    break;
                }
            }

            Assert.IsNotNull(first, "应能找到 Image1");

            Vector2 before = first.rectTransform.sizeDelta;

            Assert.IsTrue(intro.ZoomImage(0), "有图的槽应该能放大");
            Assert.IsTrue(intro.IsZoomed);
            Assert.Greater(first.rectTransform.sizeDelta.x, before.x, "放大后应该更宽");

            intro.Unzoom();

            Assert.IsFalse(intro.IsZoomed, "复原后不应还处于放大态");
            Assert.AreEqual(before.x, first.rectTransform.sizeDelta.x, 0.01f, "尺寸要还原");
            Assert.AreEqual(before.y, first.rectTransform.sizeDelta.y, 0.01f);
        }

        [Test]
        public void ZoomTargetSize_IsConfigurable_AndHasFloor()
        {
            intro.ZoomTargetSize = new Vector2(900f, 600f);
            Assert.AreEqual(900f, intro.ZoomTargetSize.x, 0.0001f, "应能设置统一放大尺寸");
            Assert.AreEqual(600f, intro.ZoomTargetSize.y, 0.0001f);

            intro.ZoomTargetSize = new Vector2(1f, 1f);
            Assert.GreaterOrEqual(intro.ZoomTargetSize.x, 64f, "过小的值应被抬到下限");
        }

        [Test]
        public void ZoomImage_UsesUnifiedTargetSize_RegardlessOfOriginalSize()
        {
            BottleContentData data = ScriptableObject.CreateInstance<BottleContentData>();
            data.Initialize(BottleKind.Normal, null, "标题", "正文");

            Texture2D texture = new Texture2D(4, 4);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f));
            data.SetImages(new[] { sprite, sprite });

            intro.Show(data);

            intro.ZoomTargetSize = new Vector2(500f, 300f);

            // 两张图原本一样大，放大后也应该是同一个尺寸
            Assert.IsTrue(intro.ZoomImage(0));
            Vector2 first = GetImage("Image1").rectTransform.sizeDelta;
            intro.Unzoom();

            Assert.IsTrue(intro.ZoomImage(1));
            Vector2 second = GetImage("Image2").rectTransform.sizeDelta;

            Assert.AreEqual(500f, first.x, 0.01f, "统一尺寸应来自脚本设置");
            Assert.AreEqual(first, second, "两张图放大后尺寸必须一致");
        }

        [Test]
        public void ZoomImage_InvalidIndex_IsRejected()
        {
            Assert.IsFalse(intro.ZoomImage(9), "越界索引不该生效");
            Assert.IsFalse(intro.IsZoomed);
        }

        [Test]
        public void Library_Pick_OnlyReturnsMatchingKind()
        {
            BottleContentLibrary library = ScriptableObject.CreateInstance<BottleContentLibrary>();

            BottleContentData normal = ScriptableObject.CreateInstance<BottleContentData>();
            normal.Initialize(BottleKind.Normal, null, "普通", "普通正文");

            BottleContentData special = ScriptableObject.CreateInstance<BottleContentData>();
            special.Initialize(BottleKind.Special, null, "特殊", "特殊正文");

            library.Add(normal);
            library.Add(special);

            Assert.AreEqual(1, library.CountOf(BottleKind.Normal));
            Assert.AreEqual(1, library.CountOf(BottleKind.Special));

            BottleContentData picked = library.Pick(BottleKind.Special);
            Assert.IsNotNull(picked);
            Assert.AreEqual(BottleKind.Special, picked.Kind, "挑出来的必须是请求的那种");

            // 没有该种类时返回 null，由调用方退兜底文案
            BottleContentLibrary empty = ScriptableObject.CreateInstance<BottleContentLibrary>();
            Assert.IsNull(empty.Pick(BottleKind.Normal));
        }

        [Test]
        public void DevPanel_WithoutSystem_ReportsFailureInsteadOfThrowing()
        {
            GameObject panelRoot = new GameObject("DevPanelRoot");
            PrototypeBottleDevPanel panel = panelRoot.AddComponent<PrototypeBottleDevPanel>();

            Assert.IsFalse(panel.Spawn(BottleKind.Normal), "没有系统时应返回 false 而不是抛异常");

            panel.Toggle();
            Assert.IsTrue(panel.IsVisible, "面板本身仍应能打开");

            Object.DestroyImmediate(panelRoot);
        }

        private Image GetImage(string name)
        {
            Image[] images = root.GetComponentsInChildren<Image>(true);

            for (int i = 0; i < images.Length; i++)
            {
                if (images[i].name == name)
                {
                    return images[i];
                }
            }

            return null;
        }

        private string TextOf(string name)
        {
            Text[] texts = root.GetComponentsInChildren<Text>(true);

            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i].name == name)
                {
                    return texts[i].text;
                }
            }

            return string.Empty;
        }
    }
}
