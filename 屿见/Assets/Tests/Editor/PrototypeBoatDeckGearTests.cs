using NUnit.Framework;
using UnityEngine;
using Yujian.Prototype;

namespace Yujian.Tests
{
    /// <summary>
    /// 转杆视觉方向（2026-12-24）：
    /// 以玩家视角（船头朝前）水平向右转 90°、正对转杆圆面时：
    ///   · 画面右方 = 世界 −Z（船尾方向），画面上方 = 世界 +Y；
    ///   · 向下滚轮回收 → CrankAngleDegrees 增加 → 转杆在画面里应**顺时针**转（手柄从上方倒向画面右方）。
    /// 用与 Test.unity 相同的层级/初始朝向复现，直接校验转杆手柄的世界坐标走向。
    /// </summary>
    public class PrototypeBoatDeckGearTests : WhiteBoxTestBase
    {
        private Transform boatRoot;
        private Transform crankPivot;
        private Transform arm;
        private PrototypeBoatDeckGear gear;

        [SetUp]
        public void BuildRig()
        {
            GameObject boat = NewGameObject("DeckGearTestBoat");
            boatRoot = boat.transform;

            GameObject launcher = NewGameObject("Launcher");
            launcher.transform.SetParent(boat.transform, false);
            launcher.transform.localPosition = new Vector3(1.045f, 0.64f, 1.72f);

            GameObject pivot = NewGameObject("CrankPivot");
            pivot.transform.SetParent(launcher.transform, false);
            pivot.transform.localPosition = new Vector3(-0.322f, 0.375f, 0f);
            pivot.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);   // 场景里的初始朝向
            crankPivot = pivot.transform;

            GameObject axle = NewGameObject("Axle");
            axle.transform.SetParent(pivot.transform, false);
            axle.transform.localRotation = new Quaternion(0.5f, 0.5f, 0.5f, 0.5f); // 场景里 Axle 的实际旋转
            axle.transform.localPosition = new Vector3(0f, -0.0516f, 0.06f);

            GameObject armObject = NewGameObject("Arm");
            armObject.transform.SetParent(pivot.transform, false);
            armObject.transform.localPosition = new Vector3(0f, 0.13f, 0f);
            arm = armObject.transform;

            GameObject stick = NewGameObject("StickPivot");
            stick.transform.SetParent(boat.transform, false);

            GameObject grappleObject = NewGameObject("DeckGearTestGrapple");
            PrototypeBoatGrapple grapple = grappleObject.AddComponent<PrototypeBoatGrapple>();
            TestReflect.Set(grapple, "crankAngleDegrees", 0f);

            gear = boat.AddComponent<PrototypeBoatDeckGear>();
            TestReflect.Set(gear, "stickPivot", stick.transform);
            TestReflect.Set(gear, "crankPivot", crankPivot);
            TestReflect.Set(gear, "crankAxle", axle.transform);
            TestReflect.Set(gear, "grapple", grapple);

            gear.Configure(boat.transform);
        }

        private Vector3 ArmOffsetFromPivot()
        {
            return arm.position - crankPivot.position;
        }

        [Test]
        public void PositiveCrankAngle_ArmMovesTowardScreenRight_WhichIsClockwise()
        {
            PrototypeBoatGrapple grapple = TestReflect.Get<PrototypeBoatGrapple>(gear, "grapple");
            TestReflect.Set(grapple, "crankAngleDegrees", 30f);   // 向下滚轮回收：角度增加

            gear.Tick(Vector2.zero, 0f, 0f);

            Vector3 offset = ArmOffsetFromPivot();

            // 玩家视角向右转 90°（朝世界 +X 看）时：画面右 = 世界 −Z，画面上 = 世界 +Y。
            // 手柄从上方向画面右方倒 = 顺时针。
            Assert.Less(offset.z, -0.01f, "回收时转杆手柄应倒向画面右方（世界 −Z），即顺时针");
            Assert.Greater(offset.y, 0.05f, "30° 时手柄应仍在枢轴上方，还没转过分界");
            Assert.Greater(offset.x, -0.02f, "手柄不应朝远离观察者的方向倒（轴应是正对圆面的那根）");
        }

        [Test]
        public void NegativeCrankAngle_ArmMovesTowardScreenLeft_WhichIsCounterClockwise()
        {
            PrototypeBoatGrapple grapple = TestReflect.Get<PrototypeBoatGrapple>(gear, "grapple");
            TestReflect.Set(grapple, "crankAngleDegrees", -30f);  // 向上滚轮放绳：角度回退

            gear.Tick(Vector2.zero, 0f, 0f);

            Vector3 offset = ArmOffsetFromPivot();

            Assert.Greater(offset.z, 0.01f, "放绳时转杆手柄应倒向画面左方（世界 +Z），即逆时针");
            Assert.Greater(offset.y, 0.05f, "30° 时手柄应仍在枢轴上方");
        }

        [Test]
        public void CrankAngle_IsSmoothed_NotTeleported()
        {
            // 2026-12-24：滚一格 30° 的阶跃不再一帧跳到位，而是带平滑追上去
            PrototypeBoatGrapple grapple = TestReflect.Get<PrototypeBoatGrapple>(gear, "grapple");
            TestReflect.Set(grapple, "crankAngleDegrees", 30f);

            // 第一帧：应已经朝目标（显示角 = -30°）动起来，但远没到
            gear.Tick(Vector2.zero, 0f, 0.016f);
            float first = TestReflect.Get<float>(gear, "currentCrankAngle");
            Assert.Less(first, -0.01f, "第一帧应向目标方向动起来");
            Assert.Greater(first, -29f, "第一帧不应直接瞬移到目标角度");

            // 连续推进约 1 秒：平滑结束后应精确停在目标
            for (int i = 0; i < 60; i++)
            {
                gear.Tick(Vector2.zero, 0f, 0.016f);
            }

            float settled = TestReflect.Get<float>(gear, "currentCrankAngle");
            Assert.AreEqual(-30f, settled, 0.5f, "平滑结束后应停在目标角（-CrankAngleDegrees）");

            // deltaTime = 0（测试/暂停）：直接对齐，不卡在中间态
            TestReflect.Set(grapple, "crankAngleDegrees", 90f);
            gear.Tick(Vector2.zero, 0f, 0f);
            Assert.AreEqual(-90f, TestReflect.Get<float>(gear, "currentCrankAngle"), 0.01f,
                "deltaTime = 0 时应直接对齐目标");
        }

        // ---------------- 2026-12-26：输入转过整圈也要逐度补上，不跳过 ----------------

        [Test]
        public void InputOverOneFullTurn_TargetKeepsWholeTurn_AndAnimationTraversesIt()
        {
            PrototypeBoatGrapple grapple = TestReflect.Get<PrototypeBoatGrapple>(gear, "grapple");

            // 先到 -30°（输入 +30°）
            TestReflect.Set(grapple, "crankAngleDegrees", 30f);
            gear.Tick(Vector2.zero, 0f, 0f);
            Assert.AreEqual(-30f, TestReflect.Get<float>(gear, "currentCrankAngle"), 0.01f);

            // 下一次输入又转了整整一圈（累计到 390°）：旧实现会把目标折算回最近的等价角、把这一圈抹掉；
            // 新实现要求目标走到 -390°（多走 360°）。
            TestReflect.Set(grapple, "crankAngleDegrees", 390f);
            gear.Tick(Vector2.zero, 0f, 0.016f);

            Assert.AreEqual(-390f, TestReflect.Get<float>(gear, "targetCrankAngle"), 0.01f,
                "输入转过一圈，目标必须累计到 -390°，不能折算回 -30°");

            float previous = TestReflect.Get<float>(gear, "currentCrankAngle");
            bool crossedHalfTurn = false;

            for (int i = 0; i < 180; i++)
            {
                gear.Tick(Vector2.zero, 0f, 0.016f);
                float now = TestReflect.Get<float>(gear, "currentCrankAngle");

                Assert.LessOrEqual(now, previous + 0.001f, "显示角应一路朝目标方向转，不来回跳");
                if (now <= -200f)
                {
                    crossedHalfTurn = true;
                }

                previous = now;
            }

            Assert.IsTrue(crossedHalfTurn, "那一圈应逐度经过（含转过半圈 -200° 的位置），而不是直接跳过");
            Assert.AreEqual(-390f, previous, 0.5f, "平滑结束后应停在累计目标 -390°");
        }

        [Test]
        public void InputTwoFullTurns_TargetAccumulatesBothTurns()
        {
            PrototypeBoatGrapple grapple = TestReflect.Get<PrototypeBoatGrapple>(gear, "grapple");
            TestReflect.Set(grapple, "crankAngleDegrees", 0f);
            gear.Tick(Vector2.zero, 0f, 0f);

            // 连续输入 +720°（两圈）
            TestReflect.Set(grapple, "crankAngleDegrees", 720f);
            gear.Tick(Vector2.zero, 0f, 0.016f);

            Assert.AreEqual(-720f, TestReflect.Get<float>(gear, "targetCrankAngle"), 0.01f,
                "两圈输入都应累计进目标（-720°），不能被折算掉");

            for (int i = 0; i < 240; i++)
            {
                gear.Tick(Vector2.zero, 0f, 0.016f);
            }

            Assert.AreEqual(-720f, TestReflect.Get<float>(gear, "currentCrankAngle"), 0.5f,
                "两圈都应被平滑走完，最终停在 -720°");
        }

        [Test]
        public void IdleAfterReset_DoesNotRotateByItself_AndNextInputContinuesFromFrozenPose()
        {
            PrototypeBoatGrapple grapple = TestReflect.Get<PrototypeBoatGrapple>(gear, "grapple");

            // 上一趟转到了 -390°
            TestReflect.Set(grapple, "crankAngleDegrees", 390f);
            gear.Tick(Vector2.zero, 0f, 0f);
            Assert.AreEqual(-390f, TestReflect.Get<float>(gear, "currentCrankAngle"), 0.01f);
            Quaternion poseBefore = crankPivot.localRotation;

            // 回岛 / 新一趟：钩爪把累计角归零；空闲帧里转杆应保持原地不动（不自己转回去）
            TestReflect.Set(grapple, "crankAngleDegrees", 0f);

            for (int i = 0; i < 120; i++)
            {
                TestReflect.Invoke(gear, "SyncCrankTrackingWhileIdle");
            }

            Assert.AreEqual(-390f, TestReflect.Get<float>(gear, "currentCrankAngle"), 0.01f,
                "不驱动时转杆不应自己转回基准角（停在哪就是哪）");
            Assert.AreEqual(poseBefore, crankPivot.localRotation,
                "不驱动时不应改写转杆朝向（位置/角度都保持原样）");

            // 下一次输入（+30°）：在冻结姿态上继续累计，不会因为基线重置而跳回 0 附近
            TestReflect.Set(grapple, "crankAngleDegrees", 30f);
            gear.Tick(Vector2.zero, 0f, 0f);

            Assert.AreEqual(-420f, TestReflect.Get<float>(gear, "currentCrankAngle"), 0.01f,
                "重置后的基线应静默对齐，下一格输入从冻结姿态续上（-390° - 30°）");
        }

        [Test]
        public void Configure_OnNextBattle_RestoresOriginalPose_NotContaminatedBase()
        {
            PrototypeBoatGrapple grapple = TestReflect.Get<PrototypeBoatGrapple>(gear, "grapple");
            Quaternion originalPose = crankPivot.localRotation;

            // 第一场把转杆绕到 -390°（停在非整圈角度）
            TestReflect.Set(grapple, "crankAngleDegrees", 390f);
            gear.Tick(Vector2.zero, 0f, 0f);
            Assert.Greater(Quaternion.Angle(originalPose, crankPivot.localRotation), 5f,
                "驱动后转杆应确实转过了");

            // 第二场开战：钩爪累计角归零 + Configure 再次调用
            TestReflect.Set(grapple, "crankAngleDegrees", 0f);
            gear.Configure(boatRoot);

            Assert.AreEqual(0f, TestReflect.Get<float>(gear, "currentCrankAngle"), 0.01f,
                "新一场开战应回到基准角 0");
            Assert.Less(Quaternion.Angle(originalPose, crankPivot.localRotation), 0.05f,
                "新一场开战的姿态应还原为模型原始朝向，不能被上一场停下的角度污染基准");

            // 再走一格：从原始朝向重新顺时针 30°
            TestReflect.Set(grapple, "crankAngleDegrees", 30f);
            gear.Tick(Vector2.zero, 0f, 0f);
            Vector3 offset = ArmOffsetFromPivot();
            Assert.Less(offset.z, -0.01f, "新一场第一格仍应倒向画面右方（顺时针）");
        }
    }
}
