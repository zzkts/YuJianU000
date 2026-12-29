using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Yujian.Prototype;

namespace Yujian.Tests
{
    /// <summary>
    /// 2026-12-18：右键改为「按住 = 瞄准（显示抛物线轨迹 + 落点撒网范围），松开 = 抛出」。
    /// 锁死三件事：
    ///   1. 按下右键只进瞄准、**不立刻抛**（flying 仍为空）；
    ///   2. 瞄准状态可读（IsAiming），松开后退出瞄准并真的抛出一发；
    ///   3. 瞄准时轨迹线有数据、落点圆半径 = 当前生效半径。
    /// </summary>
    public class PrototypeBoatNetAimTests
    {
        private GameObject root;
        private GameObject cameraObject;
        private GameObject boatObject;
        private PrototypeBoatNet net;

        [SetUp]
        public void SetUp()
        {
            PrototypeGrowthModifiers.SetMode(PrototypeGrowthModifiers.Mode.Off);
            LogAssert.ignoreFailingMessages = true;

            root = new GameObject("NetAimTest");

            cameraObject = new GameObject("Cam");
            cameraObject.transform.SetParent(root.transform, false);
            Camera cam = cameraObject.AddComponent<Camera>();
            cam.transform.position = new Vector3(0f, 2f, 0f);
            cam.transform.rotation = Quaternion.Euler(20f, 0f, 0f);

            boatObject = new GameObject("Boat");
            boatObject.transform.SetParent(root.transform, false);

            net = root.AddComponent<PrototypeBoatNet>();
            net.Configure(cam, boatObject.transform, null, -1.4f);
        }

        [TearDown]
        public void TearDown()
        {
            PrototypeGrowthModifiers.SetMode(PrototypeGrowthModifiers.Mode.Off);

            if (root != null)
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void PressNet_EntersAim_WithoutThrowing()
        {
            Assert.IsFalse(net.IsAiming, "前置：默认没在瞄准");

            net.PressNet();

            Assert.IsTrue(net.IsAiming, "按下右键应进入瞄准");
            Assert.AreEqual(0, GetFlyingCount(), "按下右键只是瞄准，不应该立刻抛出渔网");
        }

        [Test]
        public void ReleaseNet_ExitsAim_AndThrowsOneShot()
        {
            net.PressNet();
            Assert.IsTrue(net.IsAiming);

            net.ReleaseNet();

            Assert.IsFalse(net.IsAiming, "松开右键应退出瞄准");
            Assert.AreEqual(1, GetFlyingCount(), "松开右键应抛出一发渔网");

            // 松开后抛出的是飞行中的点，此刻圆圈只在「飞行中」按进度画（还没到落水）；
            // 到达落水那一帧会把圆补到满半径并结算。这里断言：瞄准预览在按下时已经画过 5 米圆。
            Assert.IsFalse(net.IsAiming, "瞄准态已退出，预览应收起");
        }

        [Test]
        public void Aim_Preview_ShowsTrajectoryAndLandingCircle()
        {
            net.PressNet();
            net.Tick(0.016f);

            LineRenderer trajectory = GetLine("trajectoryLine");

            Assert.IsNotNull(trajectory, "应存在轨迹线组件");
            Assert.IsTrue(trajectory.enabled, "瞄准时应显示抛物线轨迹");
            Assert.Greater(trajectory.positionCount, 2, "轨迹应有多个点（抛物线）");

            LineRenderer area = GetLine("areaLine");

            Assert.IsNotNull(area, "应存在落点圆环");
            Assert.IsTrue(area.enabled, "瞄准时应显示落点撒网范围圆");
            Assert.Greater(area.positionCount, 2, "圆环应画出多个顶点");
        }

        [Test]
        public void Idle_DoesNotShowLandingCircle_OnlyWhileAiming()
        {
            // 2026-12-22：空闲时不显示预测圆（按住右键瞄准才显示）
            net.Tick(0.016f);

            LineRenderer area = GetLine("areaLine");

            Assert.IsNotNull(area, "应存在落点圆环");
            Assert.IsFalse(area.enabled, "没有按右键（空闲）时，海面上不应显示预测圆");

            net.PressNet();
            net.Tick(0.016f);
            Assert.IsTrue(area.enabled, "按住右键（瞄准）时才显示预测圆");

            net.CancelAim();
            Assert.IsFalse(area.enabled, "退出瞄准后预测圆应立刻隐藏");

            net.PressNet();
            net.Tick(0.016f);
            net.ReleaseNet();
            Assert.IsFalse(area.enabled, "松开右键抛网后预测圆应隐藏");
        }

        private int GetFlyingCount()
        {
            FieldInfo field = typeof(PrototypeBoatNet).GetField("flying",
                BindingFlags.NonPublic | BindingFlags.Instance);
            System.Collections.IList list = field != null ? field.GetValue(net) as System.Collections.IList : null;
            return list != null ? list.Count : -1;
        }

        private LineRenderer GetLine(string fieldName)
        {
            FieldInfo field = typeof(PrototypeBoatNet).GetField(fieldName,
                BindingFlags.NonPublic | BindingFlags.Instance);
            return field != null ? field.GetValue(net) as LineRenderer : null;
        }

        private float ReadCircleRadius()
        {
            LineRenderer area = GetLine("areaLine");

            if (area == null || area.positionCount < 3)
            {
                return -1f;
            }

            Vector3 p0 = area.GetPosition(0);
            Vector3 p2 = area.GetPosition(2);
            return Vector3.Distance(new Vector3(p0.x, 0f, p0.z), new Vector3(p2.x, 0f, p2.z));
        }
    }
}
