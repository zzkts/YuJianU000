using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 开船原型用到的图层约定（2026-12-04）。
    ///
    /// 钩爪打中什么，**由图层决定，不由「身上挂没挂某个组件」决定**。
    /// 之前是在命中的碰撞体上 `GetComponentInParent&lt;PrototypeBoatEnemy&gt;()`，
    /// 那是「先打中再说」，射线必须把整片场景都扫一遍；改成图层之后：
    ///   · 射线只扫该扫的层（<see cref="HookMask"/>）；
    ///   · 判定只看 `collider.gameObject.layer`，一眼能读出「打到了什么类别」；
    ///   · 以后加密林/礁石/护盾，只要挂到对应层上就行，不用改钩爪代码。
    ///
    /// 用的是工程里**已有**的层，不新增：`Ore`(6) 装垃圾聚合体、`Water`(4)、`Ground`(8)。
    /// `Ignore Raycast`(2) 给船体——那个层不会被任何射线打到。
    /// </summary>
    public static class PrototypeBoatLayers
    {
        public const string EnemyLayerName = "Ore";
        public const string WaterLayerName = "Water";
        public const string GroundLayerName = "Ground";

        private static int enemy = -1;
        private static int water = -1;
        private static int ground = -1;

        /// <summary>垃圾聚合体所在的层。工程里没有该层时退回 Default，并报警。</summary>
        public static int Enemy
        {
            get
            {
                if (enemy < 0)
                {
                    enemy = Resolve(EnemyLayerName, 0);
                }

                return enemy;
            }
        }

        /// <summary>海面所在的层。用于「碰到海面就收回」的图层判定。</summary>
        public static int Water
        {
            get
            {
                if (water < 0)
                {
                    water = Resolve(WaterLayerName, 4);
                }

                return water;
            }
        }

        /// <summary>地面/岛体所在的层。</summary>
        public static int Ground
        {
            get
            {
                if (ground < 0)
                {
                    ground = Resolve(GroundLayerName, 8);
                }

                return ground;
            }
        }

        /// <summary>
        /// 钩爪射线扫哪些层：默认全部射线层，去掉 UI。
        /// 船体在 `Ignore Raycast` 层，本来就不在 DefaultRaycastLayers 里，不需要额外排除。
        /// </summary>
        public static int HookMask
        {
            get
            {
                int ui = LayerMask.NameToLayer("UI");

                if (ui < 0)
                {
                    ui = 5;
                }

                return Physics.DefaultRaycastLayers & ~(1 << ui);
            }
        }

        /// <summary>这个层算不算「可以钩住的目标」。</summary>
        public static bool IsEnemyLayer(int layer)
        {
            // 层名解析失败时会退回 0（Default），那样整片场景都会被当成敌人，
            // 所以这种情况一律不认，交给上层回退到组件判定。
            return Enemy != 0 && layer == Enemy;
        }

        /// <summary>这个层算不算海面。</summary>
        public static bool IsWaterLayer(int layer)
        {
            return layer == Water;
        }

        private static int Resolve(string layerName, int fallback)
        {
            int layer = LayerMask.NameToLayer(layerName);

            if (layer < 0)
            {
                Debug.LogWarning($"[Boat] 工程里没有图层「{layerName}」，退回 {fallback}。" +
                                 "钩爪的图层判定会因此退化，请检查 Project Settings > Tags and Layers。");
                return fallback;
            }

            return layer;
        }
    }
}
