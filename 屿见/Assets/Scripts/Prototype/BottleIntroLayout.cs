using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 漂流瓶介绍界面的**版式**数据（2026-12-08）。
    ///
    /// 之前只有「内容」是数据（<see cref="BottleContentData"/>），版式（面板多大、图片多大、字号）
    /// 全写死在 <see cref="PrototypeBottleIntroUI.Build"/> 里——想挪一下按钮就得改代码。
    /// 把版式也提成 ScriptableObject 之后，调整 UI = 在 Inspector 里改数字。
    ///
    /// 用法：Project 右键 → 创建 → 屿见/漂流瓶/界面版式；把资产拖到
    /// <see cref="PrototypeBottleIntroUI"/> 的 Layout 槽；改数值后在 Play 里直接看到结果。
    /// 不建资产也能跑：组件里的默认值与这里完全一致。
    /// </summary>
    [CreateAssetMenu(fileName = "BottleIntroLayout", menuName = "屿见/漂流瓶/界面版式", order = 12)]
    public class BottleIntroLayout : ScriptableObject
    {
        [Header("面板")]
        public Vector2 panelSize = new Vector2(640f, 480f);

        [Tooltip("左右内边距")]
        public float padding = 32f;

        [Header("标题")]
        public float titleHeight = 54f;
        public float titleTop = 26f;
        public int titleFontSize = 28;

        [Header("配图")]
        public Vector2 imageSize = new Vector2(320f, 180f);

        [Tooltip("图片顶边离面板顶部的距离")]
        public float imageTop = 96f;

        [Header("正文")]
        public int bodyFontSize = 19;

        [Tooltip("有配图时，正文区顶边离面板顶部的距离")]
        public float bodyTopWithImage = 300f;

        [Tooltip("没有配图时，正文往上顶到的位置")]
        public float bodyTopWithoutImage = 150f;

        [Tooltip("正文区底边距面板底部的距离")]
        public float bodyBottom = 90f;

        [Header("确认按钮")]
        public Vector2 buttonSize = new Vector2(200f, 52f);

        [Tooltip("按钮底边离面板底部的距离")]
        public float buttonBottom = 24f;

        public int buttonFontSize = 20;

        [Header("颜色")]
        public Color panelColor = new Color(0.07f, 0.08f, 0.11f, 0.96f);
        public Color accentColor = new Color(1f, 0.86f, 0.55f);
        public Color bodyColor = new Color(0.86f, 0.88f, 0.92f);
    }
}
