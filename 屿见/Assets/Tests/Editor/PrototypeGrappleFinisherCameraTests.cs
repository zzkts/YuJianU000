using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Yujian.Prototype;

namespace Yujian.Tests
{
    /// <summary>
    /// 处决演出的相机绑定（2026-12-14）。
    ///
    /// 真实 bug：Finisher.Awake 跑在 BuildCamera 之前，那时 BoatCamera 还不存在，
    /// 「取 depth 最大」的兜底把 viewCamera 锁成岛屿相机；而解析只在 viewCamera == null 时进行，
    /// 从此永远错下去 —— 慢放照播、镜头一动不动。
    /// 这条用例锁死修复后的规则：只要战斗相机存在，解析就必须校正到它。
    /// </summary>
    public class PrototypeGrappleFinisherCameraTests
    {
        private GameObject root;
        private PrototypeGrappleFinisher finisher;
        private GameObject islandObject;
        private GameObject boatObject;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("FinisherRoot");
            finisher = root.AddComponent<PrototypeGrappleFinisher>();
        }

        [TearDown]
        public void TearDown()
        {
            if (root != null)
            {
                Object.DestroyImmediate(root);
            }

            if (islandObject != null)
            {
                Object.DestroyImmediate(islandObject);
            }

            if (boatObject != null)
            {
                Object.DestroyImmediate(boatObject);
            }

            Time.timeScale = 1f;
            PrototypeBoatGrapple.SuppressMouseTurn = false;
        }

        [Test]
        public void ResolveReferences_CorrectsToBoatCamera_EvenWhenAlreadyLatchedToOther()
        {
            // 岛屿相机：depth 低，是 Awake 阶段会被误锁的那台
            islandObject = new GameObject("IslandCam");
            Camera islandCamera = islandObject.AddComponent<Camera>();
            islandCamera.depth = -1;

            // 战斗相机：运行时由 BuildCamera 建出，depth 100
            boatObject = new GameObject("BoatCam");
            Camera boatCamera = boatObject.AddComponent<Camera>();
            boatCamera.depth = 100;

            // 复现 Awake 后的错误状态：已经锁在岛屿相机上
            SetPrivateField(finisher, "viewCamera", islandCamera);
            Assert.AreSame(islandCamera, GetCamera(finisher, "viewCamera"), "前置条件：先锁到岛屿相机");

            // 战斗相机出现后（模拟 BuildCamera 跑过）
            SetInternalField(finisher, "BoatCameraForTest", boatCamera);

            InvokeResolveReferences(finisher);

            Assert.AreSame(boatCamera, GetCamera(finisher, "viewCamera"),
                "战斗相机存在时必须校正过去，否则镜头写在没人看的那台相机上");
        }

        [Test]
        public void ResolveReferences_KeepsDepthFallback_WhenNoBoatCamera()
        {
            islandObject = new GameObject("DepthCam");
            Camera depthCamera = islandObject.AddComponent<Camera>();
            depthCamera.depth = 50;

            // 没有战斗相机：仍应走 depth 兜底，不能把 viewCamera 清空
            InvokeResolveReferences(finisher);

            Assert.IsNotNull(GetCamera(finisher, "viewCamera"), "没有战斗相机时应保留兜底结果");
        }

        [Test]
        public void RestoreAll_RestoresCameraRotation_SoNextZoomIsNotTilted()
        {
            // 船是一个旋转过的父节点：相机是它的子物体，演出结束后局部旋转必须回到 0。
            // 不回 0 的话，下一次推近会从歪的基准开始 —— 表现就是「斜着放大」，而且逐次累加。
            GameObject boat = new GameObject("Boat");
            boat.transform.rotation = Quaternion.Euler(0f, 37f, 6f);

            GameObject camObject = new GameObject("Cam");
            camObject.transform.SetParent(boat.transform, false);
            Camera cam = camObject.AddComponent<Camera>();
            cam.depth = 100;

            SetPrivateField(finisher, "viewCamera", cam);

            // 本用例专门验「旋转被还原」这条分支：临时关掉「只放大不转镜头」，
            // 让演出真的去改旋转，才能验出 RestoreAll 是否把它还原回来。
            SetPrivateField(finisher, "zoomInPlaceOnly", false);

            finisher.Trigger(cam.transform.position + cam.transform.forward * 6f, true);

            // EditMode 不跑生命周期：手动推进 LateUpdate，让相机被拧向焦点
            InvokePrivate(finisher, "LateUpdate");
            finisher.Tick(0.3f);
            InvokePrivate(finisher, "LateUpdate");

            float tilted = Quaternion.Angle(cam.transform.localRotation, Quaternion.identity);
            Assert.Greater(tilted, 1f, "前置条件：演出中相机应被拧离自然朝向");

            finisher.Tick(2f);   // 走满时长 → RestoreAll

            float after = Quaternion.Angle(cam.transform.localRotation, Quaternion.identity);
            Assert.Less(after, 1f, "演出结束后必须还原旋转，否则下一次推近是斜的");

            Object.DestroyImmediate(boat);
        }

        private static void InvokePrivate(object subject, string methodName)
        {
            MethodInfo method = subject.GetType().GetMethod(methodName,
                BindingFlags.NonPublic | BindingFlags.Instance);

            Assert.IsNotNull(method, "方法不存在：" + methodName);
            method.Invoke(subject, null);
        }

        private static void InvokeResolveReferences(PrototypeGrappleFinisher subject)
        {
            MethodInfo method = typeof(PrototypeGrappleFinisher).GetMethod(
                "ResolveReferences", BindingFlags.NonPublic | BindingFlags.Instance);

            Assert.IsNotNull(method, "找不到 ResolveReferences，测试需要跟着改名");
            method.Invoke(subject, null);
        }

        private static void SetPrivateField(object subject, string name, object value)
        {
            FieldInfo field = subject.GetType().GetField(name,
                BindingFlags.NonPublic | BindingFlags.Instance);

            Assert.IsNotNull(field, "字段不存在：" + name);
            field.SetValue(subject, value);
        }

        private static void SetInternalField(object subject, string name, object value)
        {
            SetPrivateField(subject, name, value);
        }

        private static Camera GetCamera(object subject, string name)
        {
            FieldInfo field = subject.GetType().GetField(name,
                BindingFlags.NonPublic | BindingFlags.Instance);

            Assert.IsNotNull(field, "字段不存在：" + name);
            return field.GetValue(subject) as Camera;
        }
    }
}
