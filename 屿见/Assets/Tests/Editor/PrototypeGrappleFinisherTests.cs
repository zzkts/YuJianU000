using NUnit.Framework;
using UnityEngine;
using Yujian.Prototype;

namespace Yujian.Tests
{
    /// <summary>
    /// 强反馈的时间包络（2026-12-10）。
    ///
    /// 只验纯计算：权重曲线必须 0 → 1 → 0，并且中段保持满值。
    /// 真正的「手感」（推近多快、0.5× 慢放够不够不晕）只能 Play 验。
    /// </summary>
    public class PrototypeGrappleFinisherTests
    {
        private GameObject root;
        private PrototypeGrappleFinisher finisher;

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

            // 这个组件会动全局状态，测试结束必须复位，否则会影响其它用例
            Time.timeScale = 1f;
            PrototypeBoatGrapple.SuppressMouseTurn = false;
        }

        [Test]
        public void Weight_StartsAtZero_PeaksInMiddle_EndsAtZero()
        {
            // 默认 duration 1s、ramp 0.25s：0.5s 处应正好满权重
            Assert.AreEqual(0f, finisher.Weight(0f), 0.01f, "开头应为 0");
            Assert.AreEqual(1f, finisher.Weight(0.5f), 0.01f, "中点应满权重");
            Assert.AreEqual(0f, finisher.Weight(1f), 0.01f, "结尾应回到 0");
        }

        [Test]
        public void Trigger_ThenTick_DropsTimeScale_AndRestores()
        {
            GameObject cameraObject = new GameObject("FinisherCam");
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.depth = 100;

            // 用 SetUp 里那个：组件标了 DisallowMultipleComponent，再加会返回 null
            PrototypeGrappleFinisher subject = finisher;

            subject.Trigger(camera.transform.position + camera.transform.forward * 6f);

            Assert.IsTrue(subject.IsPlaying, "触发后应该进入播放状态");

            // 走到满权重段（0.25s 之后）
            subject.Tick(0.3f);

            Assert.AreEqual(0.3f, Time.timeScale, 0.02f, "慢放必须真的落到 timeScale 上");

            // 再走完剩下的时长 → 收尾
            subject.Tick(0.75f);

            Assert.IsFalse(subject.IsPlaying, "走满时长后应结束");
            Assert.AreEqual(1f, Time.timeScale, 0.02f, "结束后必须恢复 1.0");
            Assert.IsFalse(PrototypeBoatGrapple.SuppressMouseTurn, "鼠标转向抑制也要解除");

            Object.DestroyImmediate(cameraObject);
        }

        [Test]
        public void Trigger_WhilePlaying_RestartsInsteadOfBeingSwallowed()
        {
            GameObject cameraObject = new GameObject("FinisherCam2");
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.depth = 100;

            PrototypeGrappleFinisher subject = finisher;

            subject.Trigger(camera.transform.position + camera.transform.forward * 6f);
            subject.Tick(0.9f);

            // 上一次还没结束就再来一次：必须重播，而不是被吞掉
            subject.Trigger(camera.transform.position + camera.transform.forward * 6f);

            Assert.IsTrue(subject.IsPlaying, "第二次触发应重新开始");

            subject.Tick(0.3f);
            Assert.AreEqual(0.3f, Time.timeScale, 0.05f, "重播后仍要能降速");

            subject.Tick(0.75f);
            Assert.AreEqual(1f, Time.timeScale, 0.02f);

            Object.DestroyImmediate(cameraObject);
        }

        [Test]
        public void Weight_HoldsFullValue_InTheMiddlePlateau()
        {
            // 0.25~0.75 之间都是 1：这段就是「保持慢放 0.5 秒」
            Assert.AreEqual(1f, finisher.Weight(0.3f), 0.001f);
            Assert.AreEqual(1f, finisher.Weight(0.5f), 0.001f);
            Assert.AreEqual(1f, finisher.Weight(0.7f), 0.001f);
        }

        [Test]
        public void Weight_RisesMonotonically_ThenFalls()
        {
            float previous = -1f;

            for (float t = 0f; t <= 0.25f; t += 0.05f)
            {
                float value = finisher.Weight(t);
                Assert.GreaterOrEqual(value, previous, "缓入段应单调不减");
                previous = value;
            }

            previous = 2f;

            for (float t = 0.75f; t <= 1f; t += 0.05f)
            {
                float value = finisher.Weight(t);
                Assert.LessOrEqual(value, previous, "缓出段应单调不增");
                previous = value;
            }
        }
    }
}
