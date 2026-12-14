using UnityEditor;
using UnityEngine;
using Yujian.Prototype;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 在场景里直接预览「11 + 22 两张图」的漂流瓶介绍（2026-12-08，原型用）。
    ///
    /// 为什么单独做一个：F1 开发者面板依赖「漂流瓶系统已经在场景里跑起来」，
    /// 而且只有 Play 时才有 F1。这个菜单**编辑期就能显示**，不用 Play，也不依赖瓶子系统。
    ///
    /// 注意：图片是运行时 `Sprite.Create` 出来的，**不会被存进场景**。
    /// 重新打开工程/重新导入后图片会消失，再点一次菜单即可。
    /// 正式内容请走 `BottleContentData` 资产（把图片导入类型设为 Sprite 后拖进去）。
    /// </summary>
    public static class BottleIntroDemoMenu
    {
        [MenuItem("屿见/原型/漂流瓶/⑫ 预览 1/2/3 三图", false, 572)]
        public static void PreviewThreePictures()
        {
            // 只找现成的，不创建、不改场景。
            // 场景里有你自己排好的界面就直接用；没有才提示去建，避免脚本偷偷往场景塞东西。
            PrototypeBottleIntroUI intro = Object.FindFirstObjectByType<PrototypeBottleIntroUI>(
                FindObjectsInactive.Include);

            if (intro == null)
            {
                Debug.LogWarning("[BottleDemo] 场景里没有介绍界面。先点菜单「⑩ 生成可编辑的介绍界面」建一份，" +
                                 "再回来预览。本菜单不会替你改场景。");
                return;
            }

            GameObject runner = new GameObject("BottleDemoRunner");
            PrototypeBottleDevPanel panel = runner.AddComponent<PrototypeBottleDevPanel>();

            panel.ShowPictureDemo();

            Object.DestroyImmediate(runner);

            Debug.Log("[BottleDemo] 已在场景里显示 1 / 2 / 3 三图预览（编辑期可见，不用 Play）。\n" +
                      "· 图是运行时生成的，重开工程会丢，再点一次菜单即可；\n" +
                      "· 想删掉就删 BottleIntroCanvas。", intro);
        }
    }
}
