using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Yujian.Island;
using Yujian.Mining;

namespace Yujian.Prototype
{
    /// <summary>
    /// 开船战斗原型的装配器（2026-12-03 创建，12-04 按职责拆分）。
    ///
    /// 玩法一句话：**钩住垃圾聚合体 → 朝反方向开船 + 连点左键把攻击槽顶满 → 打出一记重击。**
    ///
    /// 这个类现在只做装配，不做业务：
    ///   · <see cref="PrototypeBoatMotor"/>   —— 船怎么动（输入、牵引、视角）
    ///   · <see cref="PrototypeBoatGrapple"/> —— 钩爪与攻击槽
    ///   · <see cref="PrototypeBoatNet"/>     —— 抛网、落点、收网
    ///   · <see cref="PrototypeBoatLoot"/>    —— 战利品散落与拾取
    ///   · <see cref="PrototypeSceneTakeover"/> —— 临时接管场景并保证能还原
    ///
    /// 拆分前这些全挤在这里（630 行）。拆开不是为了好看：调手感参数时不用在无关代码里翻，
    /// 而且每个组件在 Inspector 里是独立一组参数，测试的人能直接找到要改的那个。
    ///
    /// **不改任何现有脚本**：所有改动都发生在运行时的对象上，退出 Play 即消失。
    /// 场景里只多一个空物体（菜单「屿见/原型/开船战斗/① 开启」创建），删掉它即完全还原。
    /// </summary>
    /// <summary>
    /// 组件在**编辑期**就挂在同一个物体上（靠 <see cref="RequireComponent"/> 自动补齐），
    /// 所以在 Hierarchy 里选中 `PrototypeBoatCombat` 就能在 Inspector 里直接改全部数值。
    /// 运行时只负责把相机、船、HUD 注入给它们，不再 AddComponent。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PrototypeBoatMotor))]
    [RequireComponent(typeof(PrototypeBoatGrapple))]
    [RequireComponent(typeof(PrototypeBoatNet))]
    [RequireComponent(typeof(PrototypeBoatLoot))]
    [RequireComponent(typeof(PrototypeBoatHud))]
    [RequireComponent(typeof(PrototypeBoatDeckGear))]
    public class PrototypeBoatCombat : MonoBehaviour
    {
        /// <summary>供敌人复活时取新的生成点。</summary>
        public static PrototypeBoatCombat Instance { get; private set; }

        [Header("舞台")]
        [Tooltip("第一人称眼高")]
        [SerializeField] private float eyeHeight = 1.75f;

        [Tooltip("相机相对船中心的纵向偏移。负数 = 偏船尾，视野里才看得见甲板上的摇杆和发射器")]
        [SerializeField] private float eyeLocalZ = -0.6f;

        [Tooltip("启动时自动生成几只。改成 0 就只剩你在场景里手动摆放的怪")]
        [SerializeField, Min(0)] private int enemyCount = 3;

        [SerializeField] private float enemyScale = 3.4f;

        [Tooltip("敌人生成距离范围（沿船头方向，米）。压在钩爪射程内，第一发就能命中")]
        [SerializeField] private Vector2 enemySpawnDistance = new Vector2(18f, 27f);

        [Tooltip("敌人生成的左右散布（米）")]
        [SerializeField, Min(0f)] private float enemySideSpread = 20f;

        [Tooltip("敌人浮出水面的高度（米）")]
        [SerializeField] private float enemyFloatHeight = 0.15f;

        [Header("船体外观")]
        [SerializeField] private Color hullColor = new Color(0.34f, 0.23f, 0.16f);
        [SerializeField] private Color deckColor = new Color(0.58f, 0.44f, 0.29f);

        [Tooltip("整船缩放。同时影响船体尺寸和甲板设备的位置")]
        [SerializeField, Min(0.2f)] private float boatScale = 1f;

        [Header("船体来源")]
        [Tooltip("场景里已有的实体船（菜单「③ 生成小船模型」建的）。\n\n" +
                 "留空 = 运行时程序化建一个：那条路径的模型退出 Play 就消失，" +
                 "Inspector 里也看不到，只适合临时试玩")]
        [SerializeField] private Transform boatOverride;

        [Tooltip("用实体船时，是否把它摆到固定起点。关掉就保留你在场景里手动摆的位置")]
        [SerializeField] private bool resetBoatPoseOnStart = true;

        [Header("镜头")]
        [Tooltip("自由视角时的视野角")]
        [SerializeField, Min(20f)] private float defaultFov = 62f;

        [Tooltip("钩爪咬住目标时视野收窄的倍率。0.9 = 放大 10%，制造「专注」的压迫感")]
        [SerializeField, Range(0.5f, 1f)] private float lockFovScale = 0.9f;

        [Header("调试")]
        [SerializeField] private bool logFlow = true;

        private readonly PrototypeSceneTakeover takeover = new PrototypeSceneTakeover();

        private Transform boat;
        private Camera boatCamera;
        private PrototypeBoatMotor motor;
        private PrototypeBoatGrapple grapple;
        private PrototypeBoatNet net;
        private PrototypeBoatLoot loot;
        private PrototypeBoatHud hud;
        private PrototypeBoatDeckGear deckGear;

        private readonly List<PrototypeBoatEnemy> enemies = new List<PrototypeBoatEnemy>();

        private Vector3 waterCenter;
        private float waterY = -1.4f;

        private void Awake()
        {
            Instance = this;
            ResolveWater();

            // 接管必须在建 HUD 之前：否则会把自己刚建的 Canvas 也关掉
            takeover.Suppress(this, logFlow);

            BuildBoat();
            BuildDeckGear();
            BuildHud();

            // 场景里手动摆放的怪（菜单 ④）也要参与碰撞，所以先把现成的收一遍
            enemies.AddRange(FindObjectsByType<PrototypeBoatEnemy>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None));

            BuildCamera();   // 相机要在 HUD 之后：钩爪与渔网构造时要拿到 hud 引用
            BuildEnemies();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            takeover.Restore();

            if (motor != null)
            {
                motor.SetCursorLocked(false);
            }
        }

        // ---------------- 舞台 ----------------

        private void ResolveWater()
        {
            IslandDefinition island = FindFirstObjectByType<IslandDefinition>(FindObjectsInactive.Include);

            if (island != null)
            {
                waterCenter = island.BuildableCenter;
                waterY = island.WaterLevel;
            }
        }

        private void BuildBoat()
        {
            Vector3 start = waterCenter + new Vector3(0f, 0f, -120f);
            start.y = waterY + 0.55f;

            if (boatOverride != null)
            {
                // 场景里已经有实体船：直接用它，不重建。
                // 这条路径的船体、摇杆、发射器都是存进 .unity 的真实物体，
                // 位置/尺寸/材质都能在编辑期直接改。
                boat = boatOverride;

                if (resetBoatPoseOnStart)
                {
                    boat.position = start;
                    boat.rotation = Quaternion.identity;
                }

                if (logFlow)
                {
                    Debug.Log($"[Boat] 使用场景里的实体小船「{boat.name}」（{boat.childCount} 个子物体）。", boat);
                }

                return;
            }

            // 没有实体船：运行时建一个。这条路径保留给「只想快速试玩」的场景，
            // 缺点是模型退出 Play 就没了，也不能在 Inspector 里调。
            GameObject boatObject = new GameObject("Boat");
            boatObject.transform.SetParent(transform, false);
            boat = boatObject.transform;

            boat.position = start;
            boat.rotation = Quaternion.identity; // 面朝 +Z，也就是朝岛

            Color hull = hullColor;
            Color deck = deckColor;

            CreateBoatPart("Hull", new Vector3(0f, 0f, 0.4f), new Vector3(2.6f, 1.1f, 6.6f), hull, Vector3.zero);
            CreateBoatPart("Deck", new Vector3(0f, 0.58f, 0.4f), new Vector3(2.3f, 0.12f, 6.0f), deck, Vector3.zero);
            CreateBoatPart("Bow", new Vector3(0f, 0.1f, 3.7f), new Vector3(1.9f, 0.9f, 1.9f), hull,
                new Vector3(0f, 45f, 0f));
            CreateBoatPart("Stern", new Vector3(0f, 0.35f, -3.0f), new Vector3(2.2f, 0.8f, 0.9f), deck, Vector3.zero);
        }

        private void CreateBoatPart(string name, Vector3 localPosition, Vector3 localScale, Color color, Vector3 euler)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(boat, false);
            part.transform.localPosition = localPosition * boatScale;
            part.transform.localScale = localScale * boatScale;
            part.transform.localRotation = Quaternion.Euler(euler);

            // 保留碰撞体（船要是个实体），但放到内置的 Ignore Raycast 层：
            // 钩爪射线用的是 Physics.DefaultRaycastLayers，天然跳过这一层，不会打到自己。
            part.layer = LayerMask.NameToLayer("Ignore Raycast");

            MeshRenderer renderer = part.GetComponent<MeshRenderer>();

            if (renderer != null)
            {
                renderer.sharedMaterial = PrototypeBoatMaterials.CreateLit(color, $"Boat{name}");
            }
        }

        /// <summary>
        /// HUD 在编辑期就挂在同一个物体上（RequireComponent），所有样式参数都能在 Inspector 调。
        /// 不再走 Create() 运行时建组件——那样建出来的实例在 Inspector 里不存在，参数等于写死。
        /// </summary>
        private void BuildHud()
        {
            hud = Resolve<PrototypeBoatHud>();
            hud.EnsureBuilt();
            hud.SetPrompt("左键发射钩爪，钩住垃圾聚合体");
            hud.SetState("空闲");
            hud.SetTrashCount(0);
        }

        /// <summary>甲板设备：左摇杆 + 右发射器。组件在编辑期挂在同物体上，模型挂到船下跟船走。</summary>
        private void BuildDeckGear()
        {
            deckGear = Resolve<PrototypeBoatDeckGear>();
            deckGear.Configure(boat);
        }

        private void BuildCamera()
        {
            GameObject cameraObject = new GameObject("BoatCamera");
            cameraObject.transform.SetParent(boat, false);
            cameraObject.transform.localPosition = new Vector3(0f, eyeHeight, eyeLocalZ);
            cameraObject.transform.localRotation = Quaternion.identity;

            boatCamera = cameraObject.AddComponent<Camera>();
            boatCamera.depth = 100;                       // 盖住场景里原本的相机
            boatCamera.clearFlags = CameraClearFlags.SolidColor;
            boatCamera.backgroundColor = new Color(0.42f, 0.62f, 0.74f);
            boatCamera.fieldOfView = defaultFov;
            boatCamera.nearClipPlane = 0.05f;
            boatCamera.farClipPlane = 600f;
            boatCamera.cullingMask = ~0;

            cameraObject.AddComponent<AudioListener>();

            // 这四个组件在编辑期就挂在物体上（RequireComponent 自动补齐），
            // 所以 Hierarchy 选中本物体 → Inspector 里就能直接改它们的数值。
            grapple = Resolve<PrototypeBoatGrapple>();
            grapple.Configure(boatCamera, boat, hud, waterY);

            // 绳子从发射器机头出，而不是从相机镜头出——第一人称能看见船上有台机器在射
            if (deckGear != null && deckGear.MuzzleTransform != null)
            {
                grapple.SetRopeOrigin(deckGear.MuzzleTransform);
            }

            net = Resolve<PrototypeBoatNet>();
            net.Configure(boatCamera, boat, hud, waterY);

            loot = Resolve<PrototypeBoatLoot>();
            loot.Initialize(hud, waterY);

            motor = Resolve<PrototypeBoatMotor>();
            motor.Initialize(boat, boatCamera, grapple, hud, waterY, enemies);
        }

        /// <summary>
        /// 取组件；缺了就运行时补一个。
        /// 兜底只是为了让「有人只手动加了战斗组件」时还能跑，
        /// 补出来的组件没有在 Inspector 里出现过，数值只能靠默认值——所以要警告。
        /// </summary>
        private T Resolve<T>() where T : Component
        {
            T component = GetComponent<T>();

            if (component != null)
            {
                return component;
            }

            Debug.LogWarning($"[Boat] 物体上缺 {typeof(T).Name}，已运行时补上。" +
                             "想改它的数值请用菜单「屿见/原型/开船战斗/① 开启」重新创建，" +
                             "否则这个组件不会出现在 Inspector 里。", this);

            return gameObject.AddComponent<T>();
        }

        private void BuildEnemies()
        {
            for (int i = 0; i < enemyCount; i++)
            {
                CreateEnemy(PickEnemySpawnPosition(boat.position));
            }
        }

        private void CreateEnemy(Vector3 position)
        {
            GameObject enemyObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            enemyObject.name = "BoatEnemy";
            enemyObject.transform.SetParent(transform, false);
            enemyObject.transform.position = position;
            enemyObject.transform.localScale = new Vector3(enemyScale, enemyScale * 0.82f, enemyScale);

            // 钩爪靠图层判定「打到了什么」，所以聚合体必须待在 Enemy 层（工程里的 Ore 层）
            enemyObject.layer = PrototypeBoatLayers.Enemy;

            // 换成关卡里同款垃圾团块网格（只替换仍在用内置 Cube 的 MeshFilter，美术资源不会被覆盖）
            GarbageShapeMeshes.TryApplyBlob(enemyObject);

            // 材质交给 PrototypeBoatEnemy 自己克隆并上色，这里不再塞一份，免得每次生成都漏一个材质实例
            enemies.Add(enemyObject.AddComponent<PrototypeBoatEnemy>());
        }

        /// <summary>在船前方随机挑一个生成点。敌人复活时也调它。</summary>
        public Vector3 PickEnemySpawnPosition(Vector3 fallback)
        {
            if (boat == null)
            {
                return fallback;
            }

            // 出生就够得着：距离压在钩爪射程以内，玩家不用先学会「靠近」，第一发就能命中
            Vector3 position = boat.position
                               + boat.forward * Random.Range(enemySpawnDistance.x, enemySpawnDistance.y)
                               + boat.right * Random.Range(-enemySideSpread, enemySideSpread);

            // 浮得比水面高一点：相机在 1.75 米，怪物全沉在水里的话要低头 10 度才打得中
            position.y = waterY + enemyFloatHeight;
            return position;
        }

        // ---------------- 每帧 ----------------

        private void Update()
        {
            if (boat == null || boatCamera == null || motor == null)
            {
                return;
            }

            // 鼠标位移**向量**（不是只有横向）：钩爪要用相邻两帧的方向变化判断
            // 「玩家是不是真的在画圈」，只看横向分量的旧做法会把纯左拖误判成旋转。
            Vector2 mouseDelta = Mouse.current != null
                ? Mouse.current.delta.ReadValue()
                : Vector2.zero;

            motor.Tick(Time.deltaTime, out Vector3 velocity, out Vector3 inputVelocity, out float speed01);
            loot.CollectNearby(boat.position);

            // 甲板设备（摇杆 / 转杆）自己每帧读输入驱动，这里不再调 Tick。
            // 之前从这里调，只要上面任何一步提前 return，转杆就整帧不动且不报错。

            if (grapple == null)
            {
                return;
            }

            grapple.Tick(Time.deltaTime, velocity, inputVelocity);
            grapple.ApplyMouseTurn(mouseDelta, Time.deltaTime);

            UpdateLookLock();

            // 重击时的视野冲击 + 锁定时的轻微放大
            float kick = grapple.ConsumeFovKick(Time.deltaTime);
            float targetFov = motor.IsLookLocked ? defaultFov * lockFovScale : defaultFov;
            boatCamera.fieldOfView = Mathf.Lerp(boatCamera.fieldOfView, targetFov + kick,
                Time.deltaTime * 12f);

            bool canAct = motor.CursorLocked && Mouse.current != null;

            if (canAct && Mouse.current.leftButton.wasPressedThisFrame)
            {
                grapple.PressAttack(velocity, inputVelocity);
            }

            if (net != null)
            {
                if (canAct && Mouse.current.rightButton.wasPressedThisFrame)
                {
                    net.PressNet();
                }

                net.Tick(Time.deltaTime);
            }

            if (logFlow && speed01 > 0.01f && Random.value < 0.002f)
            {
                Debug.Log($"[Boat] 航速 {velocity.magnitude:0.0}，拉锯 {(grapple.IsTensioning ? "中" : "否")}，" +
                          $"攻击槽 {grapple.Gauge01 * 100f:0}%。", this);
            }
        }

        /// <summary>
        /// 视角锁定：钩爪咬住时把相机锁到聚合体上，脱钩 / 击碎 / 槽耗尽后立刻解。
        /// 锁定时相机平滑转向目标、只允许上下微调、视野轻微收窄——三者合起来就是「专注」。
        /// 解锁后相机偏移平滑回正，不会瞬间弹回船头。
        /// </summary>
        private void UpdateLookLock()
        {
            if (motor == null || grapple == null)
            {
                return;
            }

            bool shouldLock = grapple.IsTensioning && grapple.Target != null;

            if (shouldLock)
            {
                motor.LockLookOn(grapple.Target.transform);
            }
            else if (motor.IsLookLocked)
            {
                motor.UnlockLook();
            }
        }

        // ---------------- 供其它原型组件回调 ----------------

        /// <summary>聚合体被打碎时调它散落战利品。</summary>
        public void SpawnLootForEnemy(Vector3 position)
        {
            if (loot != null)
            {
                loot.SpawnForEnemy(position);
            }
        }

        /// <summary>每收到一块可回收垃圾 +1。</summary>
        public void AddTrashCollected()
        {
            if (loot != null)
            {
                loot.AddCollected();
            }
        }
    }
}
