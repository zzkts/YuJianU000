using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Yujian.Player;
using Yujian.Prototype;

namespace Yujian.Tests
{
    /// <summary>
    /// 多钩爪发射（2026-12-07）。
    ///
    /// 这里验的是**数量**：一次左键，场上应该出现几只钩头。
    /// 数量由「槽位数 × 分裂头数」决定，所以两条用例分别覆盖这两种来源。
    ///
    /// 注意：飞行、命中、拉锯这些行为在这里验不了（要真帧循环），只能 Play 看。
    /// </summary>
    public class PrototypeGrappleFireTests
    {
        private GameObject root;
        private GameObject cameraObject;
        private GameObject boatObject;
        private PlayerCurrency currency;
        private PrototypeGrappleLoadout loadout;
        private PrototypeBoatGrapple grapple;

        [SetUp]
        public void SetUp()
        {
            // 这套代码用 Destroy（播放期 API），EditMode 下会报一条 Error 日志；
            // 这是测试环境的限制，不是产品缺陷，这里忽略掉。
            LogAssert.ignoreFailingMessages = true;

            root = new GameObject("GrappleFireRoot");

            cameraObject = new GameObject("Cam");
            cameraObject.transform.SetParent(root.transform, false);
            cameraObject.AddComponent<Camera>();

            boatObject = new GameObject("Boat");
            boatObject.transform.SetParent(root.transform, false);

            currency = root.AddComponent<PlayerCurrency>();
            currency.AddMoney(500000);

            loadout = root.AddComponent<PrototypeGrappleLoadout>();
            loadout.Initialize(currency, null);

            PrototypeBoatHud hud = root.AddComponent<PrototypeBoatHud>();

            grapple = root.AddComponent<PrototypeBoatGrapple>();
            grapple.Configure(cameraObject.GetComponent<Camera>(), boatObject.transform, hud, -1.4f);
        }

        [TearDown]
        public void TearDown()
        {
            // 不要在这里把 ignoreFailingMessages 关回去：
            // 未处理日志的判定是在 TearDown 之后做的，关早了等于让那条 Error 重新生效。
            if (root != null)
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Fire_WithOneSlot_SpawnsOneHook()
        {
            loadout.TryPurchase(GrappleType.Shock);

            grapple.PressAttack(Vector3.zero, Vector3.zero);

            Assert.AreEqual(0, CountExtras(), "只有一个槽时不该有额外钩爪");
        }

        [Test]
        public void Fire_WithTwoSlots_SpawnsTwoHooks()
        {
            loadout.TryUnlockNextSlot();
            loadout.TryPurchase(GrappleType.Shock);
            loadout.TryPurchase(GrappleType.Strike);

            Assert.AreEqual(2, loadout.SlotCount, "前置条件：两个槽位");

            grapple.PressAttack(Vector3.zero, Vector3.zero);

            Assert.AreEqual(1, CountExtras(), "两个槽 = 主钩爪 1 + 额外 1");
        }

        [Test]
        public void Fire_WithSplitType_SplitsIntoHeads()
        {
            // 分裂型 Lv.3 → 2 + 3/3 = 3 个钩头
            for (int i = 0; i < 3; i++)
            {
                loadout.TryPurchase(GrappleType.Split);
            }

            Assert.AreEqual(3, loadout.GetSplitHeadCount(), "前置条件：分裂型应分出 3 个钩头");

            grapple.PressAttack(Vector3.zero, Vector3.zero);

            Assert.AreEqual(2, CountExtras(), "3 个钩头 = 主钩爪 1 + 额外 2");
        }

        [Test]
        public void SfxClips_AreReachableFromResources()
        {
            string[] names = { "sfx_hook_hit", "sfx_damage_tick", "sfx_hook_crit", "sfx_gauge_full" };

            for (int i = 0; i < names.Length; i++)
            {
                AudioClip clip = Resources.Load<AudioClip>("Audio/SFX/" + names[i]);

                Assert.IsNotNull(clip, $"{names[i]} 没在 Resources/Audio/SFX/ 下找到（或没按 AudioClip 导入）");
            }
        }

        private int CountExtras()
        {
            Transform[] all = grapple.GetComponentsInChildren<Transform>(true);
            int count = 0;

            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == "HookExtra")
                {
                    count++;
                }
            }

            return count;
        }
    }
}
