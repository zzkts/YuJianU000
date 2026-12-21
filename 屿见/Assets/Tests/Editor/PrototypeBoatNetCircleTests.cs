using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Yujian.Prototype;

namespace Yujian.Tests
{
    /// <summary>
    /// 2026-12-21：渔网从「三角网 + 圆网双模式」改成「单点圆网 + 落水锁定 + 逐块慢回收 + 多网结构」。
    /// 旧的三角网 / I 键切换已删除，这里锁死新行为的五件事：
    ///   1. 圆形判定只收半径内的垃圾（边界含等号）；
    ///   2. 默认同时只能抛一张网（maxActiveNets = 1，玩家一开始只有一个渔网点）；
    ///   3. 落水只锁定名单，不瞬间收完；按收网速度算出的间隔逐块回收（慢慢收）；
    ///   4. 收完后圆环残留 flashSeconds 再移除；
    ///   5. 两张网重叠时同一块垃圾只归先落水的那张（不重复计数）。
    /// </summary>
    public class PrototypeBoatNetCircleTests
    {
        private GameObject root;
        private GameObject boatObject;
        private PrototypeBoatNet net;
        private readonly System.Collections.Generic.List<GameObject> spawned = new System.Collections.Generic.List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            PrototypeGrowthModifiers.SetMode(PrototypeGrowthModifiers.Mode.Off);
            LogAssert.ignoreFailingMessages = true;

            root = new GameObject("NetTestRoot");

            GameObject cameraObject = new GameObject("Cam");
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

        [Test]
        public void MaxActiveNets_DefaultsToOne_AndBlocksSecondThrow()
        {
            FieldInfo field = typeof(PrototypeBoatNet).GetField("maxActiveNets",
                BindingFlags.NonPublic | BindingFlags.Instance);

            Assert.IsNotNull(field, "maxActiveNets 字段不存在");
            Assert.AreEqual(1, (int)field.GetValue(net), "默认玩家一开始只有一个渔网点（一次只能抛一张）");

            net.PressNetImmediate();
            Assert.AreEqual(1, CountFlying(), "第一张网应该抛出去了");

            net.PressNetImmediate();
            Assert.AreEqual(1, CountFlying(), "上限 1 时第二发不抛");
        }

        [Test]
        public void Landing_LocksInsideTrash_AndRecyclesOverTime()
        {
            // 船在 (0,0,-14)、落水点 (0,-1.4,0)：距离 14 米
            // 收网速度 v = 10 × (1 + 0.9 × 2) = 28 m/s → 每块间隔 = 14 / 28 = 0.5 秒
            boatObject.transform.position = new Vector3(0f, 0f, -14f);

            GameObject a = MakeTrash(new Vector3(0f, 0f, 0f));
            GameObject b = MakeTrash(new Vector3(1f, 0f, 1f));

            LandAt(new Vector3(0f, -1.4f, 0f));

            Assert.AreEqual(1, CountActiveNets(), "落水后应有一张网在回收");
            Assert.IsTrue(a != null && b != null, "刚落水只锁定名单，不该瞬间把垃圾收走");
            Assert.AreEqual(0, net.LastCollected, "还没到结算点");

            net.Tick(0.01f);
            Assert.IsTrue(a != null && b != null, "间隔没到之前不应该收走");

            net.Tick(0.6f);
            Assert.AreEqual(1, AliveCount(a, b), "0.5 秒后应只收掉 1 块（逐块慢收，不是一次全收）");

            net.Tick(0.6f);
            Assert.AreEqual(0, AliveCount(a, b), "再过 0.5 秒第二块也收掉");

            Assert.AreEqual(2, net.LastCollected, "本次共回收 2 块");
            Assert.AreEqual(2, net.TotalCollected, "累计回收 2 块");

            // 收完后圆环闪 0.7 秒再移除
            net.Tick(0.8f);
            Assert.AreEqual(0, CountActiveNets(), "闪光残留结束后网应移除");
        }

        [Test]
        public void TwoNetsOverlap_TrashBelongsToFirstNetOnly()
        {
            FieldInfo field = typeof(PrototypeBoatNet).GetField("maxActiveNets",
                BindingFlags.NonPublic | BindingFlags.Instance);
            field.SetValue(net, 2);

            boatObject.transform.position = new Vector3(0f, 0f, -14f);

            MakeTrash(new Vector3(0f, 0f, 0f));
            MakeTrash(new Vector3(1f, 0f, 0f));

            LandAt(new Vector3(0f, -1.4f, 0f));   // 第一张：锁 2 块
            LandAt(new Vector3(0f, -1.4f, 0f));   // 第二张：重叠 → 锁 0 块，立刻空网结算

            Assert.AreEqual(2, CountActiveNets(), "两张网都在（第二张处于闪光残留）");

            net.Tick(0.6f);
            net.Tick(0.6f);

            Assert.AreEqual(2, net.TotalCollected, "重叠区同一块垃圾只能算一次，总数应为 2");

            net.Tick(0.8f);
            Assert.AreEqual(0, CountActiveNets(), "残留结束后两张网都应移除");
        }

        private GameObject MakeTrash(Vector3 position)
        {
            GameObject go = new GameObject("Trash");
            go.transform.position = position;
            go.AddComponent<PrototypeBoatTrash>();
            spawned.Add(go);
            return go;
        }

        private static int AliveCount(GameObject a, GameObject b)
        {
            int alive = 0;

            if (a != null)
            {
                alive++;
            }

            if (b != null)
            {
                alive++;
            }

            return alive;
        }

        private void LandAt(Vector3 point)
        {
            MethodInfo method = typeof(PrototypeBoatNet).GetMethod("LandCircle",
                BindingFlags.NonPublic | BindingFlags.Instance);

            Assert.IsNotNull(method, "找不到 LandCircle（改名了要同步测试）");
            method.Invoke(net, new object[] { point, null });
        }

        private int CountFlying()
        {
            FieldInfo field = typeof(PrototypeBoatNet).GetField("flying",
                BindingFlags.NonPublic | BindingFlags.Instance);
            IList list = field != null ? field.GetValue(net) as IList : null;
            return list != null ? list.Count : -1;
        }

        private int CountActiveNets()
        {
            FieldInfo field = typeof(PrototypeBoatNet).GetField("activeNets",
                BindingFlags.NonPublic | BindingFlags.Instance);
            IList list = field != null ? field.GetValue(net) as IList : null;
            return list != null ? list.Count : -1;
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
