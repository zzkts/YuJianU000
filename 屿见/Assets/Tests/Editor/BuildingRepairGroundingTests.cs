using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Yujian.BuildingRepair;

namespace Yujian.Tests
{
    /// <summary>
    /// 2026-12-26：修复完成的建筑要按实际渲染包围盒贴地并对中。
    ///
    /// 回归背景：展示 prefab 里「模型」的抬升写在 localPosition.y（旋转前坐标），
    /// 实例化时整棵 prefab 又被 ModelRotation（X-90、Z180）旋转 → 抬升变成水平偏移，
    /// 模型轴心留在 y=0 → 修好后的八卦楼半截沉进地里（-4.35m）且横向偏移 4.35m。
    /// </summary>
    public class BuildingRepairGroundingTests
    {
        private GameObject site;
        private GameObject instance;
        private GameObject model;
        private BuildingRepairSite component;

        [SetUp]
        public void SetUp()
        {
            LogAssert.ignoreFailingMessages = true;

            // 与 Test/GameScene 的 BuildingRepairSite_BaguaLou 同一套 Transform：
            // 位置 (-20.93,1.1,-2.9)、缩放 (3,2.2,3) → 底面 y = 1.1 - 2.2/2 = 0
            site = new GameObject("BuildingRepairSite_Test");
            site.transform.position = new Vector3(-20.93f, 1.1f, -2.9f);
            site.transform.localScale = new Vector3(3f, 2.2f, 3f);
            component = site.AddComponent<BuildingRepairSite>();

            // 模拟修好后实例：2×2×2 方块被顶到 +5（底面 4，离地 4 米），xz 也偏 0.5
            instance = new GameObject("RepairedInstance");
            model = GameObject.CreatePrimitive(PrimitiveType.Cube);
            model.transform.SetParent(instance.transform, false);
            model.transform.localPosition = new Vector3(0.5f, 5f, 0.5f);
            model.transform.localScale = new Vector3(2f, 2f, 2f);
        }

        [TearDown]
        public void TearDown()
        {
            if (instance != null)
            {
                Object.DestroyImmediate(instance);
            }

            if (site != null)
            {
                Object.DestroyImmediate(site);
            }
        }

        [Test]
        public void GroundToSite_PutsBoundsBottomOnGround_AndCentersOnSite()
        {
            MethodInfo method = typeof(BuildingRepairSite).GetMethod("GroundToSite",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(method, "找不到 GroundToSite（改名了要同步测试）");

            method.Invoke(component, new object[] { instance });

            Renderer renderer = model.GetComponent<Renderer>();
            Bounds bounds = renderer.bounds;

            Assert.AreEqual(0f, bounds.min.y, 0.001f, "包围盒底面应贴在遗址底面（y=0，地面）上，不能再沉下去");
            Assert.AreEqual(-20.93f, bounds.center.x, 0.001f, "包围盒 x 应以遗址中心对中");
            Assert.AreEqual(-2.9f, bounds.center.z, 0.001f, "包围盒 z 应以遗址中心对中");
        }

        [Test]
        public void AutoGroundToSite_DefaultsOn_AndCanBeDisabled()
        {
            FieldInfo flag = typeof(BuildingRepairSite).GetField("autoGroundToSite",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(flag, "autoGroundToSite 字段不存在");
            Assert.IsTrue((bool)flag.GetValue(component), "默认应开启自动贴地对中");

            flag.SetValue(component, false);

            MethodInfo method = typeof(BuildingRepairSite).GetMethod("GroundToSite",
                BindingFlags.NonPublic | BindingFlags.Instance);
            method.Invoke(component, new object[] { instance });

            Vector3 before = model.transform.position;
            Assert.AreEqual(0.5f, before.x, 0.001f, "关掉开关后应回到旧行为（不平移、不贴地）");
            Assert.AreEqual(5f, before.y, 0.001f);
            Assert.AreEqual(0.5f, before.z, 0.001f);
        }
    }
}
