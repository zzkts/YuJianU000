using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Yujian.Prototype;

namespace Yujian.Tests
{
    /// <summary>
    /// 2026-12-17：渔网新增第二种操作模式「圆形绽放网」，按 I 在三角网 / 圆网间切换。
    /// 这里锁死两件事：I 切换确实能来回切；圆形落水判定只收半径内的垃圾（边界含等号）。
    /// </summary>
    public class PrototypeBoatNetCircleTests
    {
        private GameObject root;
        private PrototypeBoatNet net;
        private readonly System.Collections.Generic.List<GameObject> spawned = new System.Collections.Generic.List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            PrototypeGrowthModifiers.SetMode(PrototypeGrowthModifiers.Mode.Off);
            LogAssert.ignoreFailingMessages = true;
            root = new GameObject("NetTestRoot");
            net = root.AddComponent<PrototypeBoatNet>();
        }

        [TearDown]
        public void TearDown()
        {
            PrototypeGrowthModifiers.SetMode(PrototypeGrowthModifiers.Mode.Off);

            for (int i = 0; i < spawned.Count; i++)
            {
                if (spawned[i] != null)
                {
                    Object.DestroyImmediate(spawned[i]);
                }
            }

            spawned.Clear();

            if (root != null)
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void DefaultMode_IsTriangle_AndToggleSwitchesBackAndForth()
        {
            Assert.AreEqual(PrototypeBoatNet.NetMode.Triangle, net.Mode, "默认保持旧的三角网模式");

            net.ToggleMode();
            Assert.AreEqual(PrototypeBoatNet.NetMode.CircleBloom, net.Mode, "按一次 I 应切到圆形绽放网");

            net.ToggleMode();
            Assert.AreEqual(PrototypeBoatNet.NetMode.Triangle, net.Mode, "再按一次应切回三角网");
        }

        [Test]
        public void CircleCollect_TakesTrashInsideRadius_AndSkipsOutside()
        {
            GameObject inside = MakeTrash(new Vector3(3f, 0f, 4f));      // 距离正好 5（边界）
            GameObject outside = MakeTrash(new Vector3(4f, 0f, 4f));     // 距离约 5.66
            GameObject near = MakeTrash(new Vector3(-1f, 0f, 0f));       // 距离 1

            int collected = InvokeCircleCollect(net, new Vector3(0f, -1.4f, 0f), 5f);

            Assert.AreEqual(2, collected, "半径 5 的圆只该收边界内 + 边界上的 2 块");
            // 被收走的垃圾在 EditMode 下会被立刻销毁，所以「已收」= 对象已不存在；
            // 圆外那块还活着，IsCollected 必须为 false。
            Assert.IsTrue(inside == null, "正好压在边界上的垃圾也算在网内（应被收走并销毁）");
            Assert.IsTrue(near == null, "圆内的垃圾应被收走并销毁");
            Assert.IsTrue(outside != null, "圆外的垃圾不能被收走（对象应还在）");
            Assert.IsFalse(outside.GetComponent<PrototypeBoatTrash>().IsCollected, "圆外的垃圾 IsCollected 必须为 false");
        }

        [Test]
        public void CircleRadius_DefaultIsFiveMeters()
        {
            FieldInfo field = typeof(PrototypeBoatNet).GetField("circleRadius",
                BindingFlags.NonPublic | BindingFlags.Instance);

            Assert.IsNotNull(field, "circleRadius 字段不存在");
            Assert.AreEqual(5f, (float)field.GetValue(net), 0.001f, "需求指定张开半径 5 米");
        }

        private GameObject MakeTrash(Vector3 position)
        {
            GameObject go = new GameObject("Trash");
            go.transform.position = position;
            go.AddComponent<PrototypeBoatTrash>();
            spawned.Add(go);
            return go;
        }

        private static int InvokeCircleCollect(PrototypeBoatNet subject, Vector3 center, float radius)
        {
            MethodInfo method = typeof(PrototypeBoatNet).GetMethod("CollectTrashInsideCircle",
                BindingFlags.NonPublic | BindingFlags.Instance);

            Assert.IsNotNull(method, "找不到 CollectTrashInsideCircle（改名了要同步测试）");
            return (int)method.Invoke(subject, new object[] { center, radius });
        }
    }
}
