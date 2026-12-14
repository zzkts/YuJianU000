using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 漂流瓶的介绍内容（2026-12-08）。
    ///
    /// 需求原文：「各个的介绍UI需要能够直接修改配置，做成数据的形式，能够存储图片、标题、正文内容」。
    /// 所以这里做成 ScriptableObject：策划在 Project 里右键新建、填图填字即可，
    /// 不需要改代码，也不需要碰场景。
    ///
    /// 一份资产 = 一个瓶子看到的内容。同一个 <see cref="kind"/> 可以有多份，运行时随机挑一份。
    /// </summary>
    [CreateAssetMenu(fileName = "BottleContent", menuName = "屿见/漂流瓶/介绍内容", order = 10)]
    public class BottleContentData : ScriptableObject
    {
        [Header("归类")]
        [Tooltip("普通瓶 / 特殊瓶。内容库按这个字段筛")]
        [SerializeField] private BottleKind kind = BottleKind.Normal;

        [Header("标签")]
        [Tooltip("故事标签：沉船 / 家书 / 警告 / 航海日志……内容库按标签筛")]
        [SerializeField] private string[] tags = new string[0];

        [Header("内容")]
        [Tooltip("最多 3 张配图，留空的位置不占版面")]
        [SerializeField] private Sprite[] images = new Sprite[3];

        [Tooltip("标题")]
        [SerializeField] private string title = "漂流瓶";

        [Tooltip("正文，支持多行")]
        [SerializeField, TextArea(4, 12)] private string body = string.Empty;

        public BottleKind Kind => kind;

        /// <summary>第一张图（兼容旧调用）。</summary>
        public Sprite Image => GetImage(0);

        public string[] Tags => tags != null ? tags : new string[0];

        /// <summary>实际有几张图（0~3）。空槽不计。</summary>
        public int ImageCount
        {
            get
            {
                if (images == null)
                {
                    return 0;
                }

                int count = 0;

                for (int i = 0; i < images.Length && i < 3; i++)
                {
                    if (images[i] != null)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public Sprite GetImage(int index)
        {
            if (images == null || index < 0 || index >= images.Length)
            {
                return null;
            }

            return images[index];
        }

        public bool HasTag(string tag)
        {
            if (string.IsNullOrEmpty(tag))
            {
                return false;
            }

            for (int i = 0; i < Tags.Length; i++)
            {
                if (Tags[i] == tag)
                {
                    return true;
                }
            }

            return false;
        }

        public string Title => string.IsNullOrEmpty(title) ? "漂流瓶" : title;

        public string Body => body;

        /// <summary>工具/测试用：一次性填好。策划仍建议在 Inspector 里改。</summary>
        public void Initialize(BottleKind contentKind, Sprite contentImage, string contentTitle, string contentBody,
            string[] contentTags = null)
        {
            kind = contentKind;
            images = new Sprite[3];
            images[0] = contentImage;
            title = contentTitle;
            body = contentBody;
            tags = contentTags ?? new string[0];
        }

        /// <summary>工具/测试用：一次填多张图。</summary>
        public void SetImages(Sprite[] source)
        {
            images = new Sprite[3];

            if (source == null)
            {
                return;
            }

            for (int i = 0; i < images.Length && i < source.Length; i++)
            {
                images[i] = source[i];
            }
        }
    }
}
