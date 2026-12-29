using System;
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
    [RequireComponent(typeof(PrototypeBoatHealth))]
    public class PrototypeBoatCombat : MonoBehaviour
    {
        /// <summary>供敌人复活时取新的生成点。</summary>
        public static PrototypeBoatCombat Instance { get; private set; }

        /// <summary>当前是否处于清洁（海战）阶段。升级面板用它决定能不能花钱。</summary>
        public bool IsBattleActive => battleActive;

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

        [Header("敌人耐力（生成时注入给每个敌人）")]
        [Tooltip("耐力上限。涨满即吃重击，掉光即脱钩。\n\n" +
                 "敌人是运行时生成的，组件上配了也看不到，所以统一在这里调")]
        [SerializeField, Min(1f)] private float enemyStaminaMax = 100f;

        [Tooltip("每秒自动衰减。耐力越低越容易脱钩，这是拉锯的张力来源")]
        [SerializeField, Min(0f)] private float enemyStaminaDecay = 35f;

        [Tooltip("玩家每结算一次逆时针转动涨多少耐力")]
        [SerializeField, Min(0f)] private float enemyStaminaGain = 5f;

        [Tooltip("玩家转错方向每结算一次扣多少")]
        [SerializeField, Min(0f)] private float enemyStaminaLoss = 8f;

        [Tooltip("被钩住瞬间的起始比例")]
        [SerializeField, Range(0f, 0.6f)] private float enemyStaminaStartRatio = 0.25f;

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

        [Header("系统进出")]
        [Tooltip("由 GameArea 驱动进出：只有处于「清洁」区域时才启动海战，" +
                 "离开（点建筑/观察）时结算垃圾并退回岛屿系统。\n\n" +
                 "关掉则维持旧行为：一进 Play 立刻接管场景，方便单独调战斗手感")]
        [SerializeField] private bool drivenByGameArea = true;

        [Tooltip("退出战斗时把捡到的垃圾存入岛屿存储（PlayerGarbage），" +
                 "这样海战里收的垃圾在建筑系统里能直接用")]
        [SerializeField] private bool depositLootOnExit = true;

        [Tooltip("海战出口（海岛角落，5 米 / 3 秒）。留空时自动在场景里找。\n" +
                 "找不到就没有出口，只能靠点「建筑」页签手动退出")]
        [SerializeField] private PrototypeBattleExitGate exitGate;

        private readonly PrototypeSceneTakeover takeover = new PrototypeSceneTakeover();

        private Yujian.Core.GameAreaController areaController;
        private bool battleActive;
        private bool warnedMissingRefs;

        private Transform boat;
        private Camera boatCamera;

        /// <summary>战斗用的那台相机（运行时创建，depth 100）。特效要推近的必须是它。</summary>
        public Camera BoatCamera => boatCamera;

        /// <summary>当前战斗里的船体 Transform（出海成长系统判断是否靠近工作台用）。</summary>
        public Transform BoatTransform => boat;

        /// <summary>场上聚合体列表（2026-12-19 模型② 自动武器选目标用；含场景里摆的与运行时生成的）。</summary>
        public IReadOnlyList<PrototypeBoatEnemy> Enemies => enemies;
        private PrototypeBoatMotor motor;
        private PrototypeBoatGrapple grapple;
        private PrototypeBoatNet net;
        private PrototypeBoatLoot loot;
        private PrototypeBoatHud hud;
        private PrototypeBoatHealth health;
        private bool returningHome;
        private ParticleSystem killBurst;
        private PrototypeGrappleFinisher finisher;

        [Header("击杀强反馈")]
        [Tooltip("勾上后，**任何击杀**都会播慢放处决镜头（原来只有槽满重击才播）。关掉就回到旧行为")]
        [SerializeField] private bool killCamOnEveryKill = true;

        [Header("击杀反馈")]
        [Tooltip("敌人被打碎时喷出的碎屑数量。0 = 不喷")]
        [SerializeField, Range(0, 120)] private int killParticleCount = 34;

        [SerializeField, Min(0.01f)] private float killParticleLifetime = 0.6f;
        [SerializeField, Min(0f)] private float killParticleSpeed = 4.2f;
        [SerializeField, Min(0.01f)] private float killParticleSize = 0.18f;
        [SerializeField] private Color killParticleColor = new Color(0.82f, 0.86f, 0.9f, 1f);
        private PrototypeBoatDeckGear deckGear;

        private readonly List<PrototypeBoatEnemy> enemies = new List<PrototypeBoatEnemy>();

        private Vector3 waterCenter;
        private float waterY = -1.4f;

        private void Awake()
        {
            Instance = this;

            // 垃圾被收走 → 记数。用事件而不是让 Trash 反过来调本类，
            // 这样 Trash 不依赖 Combat 也能单独存在。
            PrototypeBoatTrash.Collected -= AddTrashCollected;
            PrototypeBoatTrash.Collected += AddTrashCollected;
            ResolveWater();

            // 钩爪养成组件：和钩爪同物体，钩爪在 Tick 里 GetComponent 找它。
            // 保证一定存在，避免「没挂就整条升级线静默失效」。
            if (GetComponent<PrototypeGrappleLoadout>() == null)
            {
                gameObject.AddComponent<PrototypeGrappleLoadout>();
            }

            // 强化界面只有工作间那一套（旧的 Tab 面板已移除，避免两个入口各有一套键位）

            // 音效：钩爪的四个触发点通过 GetComponent 找它
            if (GetComponent<PrototypeBoatAudio>() == null)
            {
                gameObject.AddComponent<PrototypeBoatAudio>();
            }

            // 选择窗口：升级面板只管买和升级，装备全靠它
            if (GetComponent<PrototypeGrappleSelectWindow>() == null)
            {
                gameObject.AddComponent<PrototypeGrappleSelectWindow>();
            }

            // 不按区域驱动（调试模式）：保持旧行为，立刻接管场景
            if (!drivenByGameArea)
            {
                EnterBattle();
                return;
            }

            areaController = FindFirstObjectByType<Yujian.Core.GameAreaController>(
                FindObjectsInactive.Include);

            if (areaController == null)
            {
                Debug.LogWarning("[Boat] 场景里没有 GameAreaController，" +
                                 "无法跟随「清洁」区域进出，改为直接启动战斗。", this);
                EnterBattle();
                return;
            }

            areaController.OnAreaChanged += OnAreaChanged;
        }

        private void Start()
        {
            // 进入场景时可能已经停在清洁区域（比如从存档恢复），这时不启动就没有入口
            if (!drivenByGameArea || areaController == null || battleActive)
            {
                return;
            }

            if (areaController.CurrentArea == Yujian.Core.GameArea.Mining)
            {
                EnterBattle();
            }
        }

        private void OnAreaChanged(Yujian.Core.GameArea area)
        {
            bool wantActive = area == Yujian.Core.GameArea.Mining;

            if (wantActive && !battleActive)
            {
                EnterBattle();
            }
            else if (!wantActive && battleActive)
            {
                ExitBattle();
            }
        }

        /// <summary>
        /// 进入清洁系统（海战）。第一次进入时完整搭建；之后只把战斗自己的东西重新打开，
        /// 不再重复 new —— 否则每进出一次就叠一艘船、一台相机。
        /// </summary>
        public void EnterBattle()
        {
            if (battleActive)
            {
                return;
            }

            battleActive = true;
            warnedMissingRefs = false;
            returningHome = false;

            // 2026-12-24：每趟出海重置特殊道具增益（定潮木牌等）
            PrototypeBoatRelicBuffs.ResetRun();

            // 2026-12-26：清空「本趟拾取的图鉴物品」（右侧图标栏，每趟重新记录）
            Yujian.Codex.CodexRunPickups.Reset();

            // **先解析 HUD 再接管**。这里踩过一个坑：
            //   PrototypeBoatHud.Awake 在启动时就建好了 Canvas（只是 SetActive(false)），
            //   而 hud 字段要到 BuildHud 才赋值。如果按「Suppress → BuildHud」的顺序，
            //   传进去的 exclude 是 null，HUD 就被扫进接管列表 ——
            //   随后 EnforceSuppressed 每帧把它压住，玩家永远看不到准星和提示。
            if (hud == null)
            {
                hud = Resolve<PrototypeBoatHud>();
            }

            Canvas hudCanvas = hud != null ? hud.GetCanvas() : null;
            takeover.Suppress(this, logFlow, hudCanvas);

            // 每次进入都完整重建。退出时战斗对象已经销毁（见 DestroyBattleObjects），
            // 不保留「复用」路径 —— 那条路要逐个重置钩爪/渔网/战利品的内部状态，
            // 漏一个就会带进下一轮（比如海面上残留上一轮的落点杆）。
            BuildBoat();
            BuildDeckGear();
            BuildHud();

            enemies.Clear();
            PrototypeBoatEnemy[] sceneEnemies = FindObjectsByType<PrototypeBoatEnemy>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            for (int i = 0; i < sceneEnemies.Length; i++)
            {
                // 场景里的敌人跨轮次复用：先解绑再绑定，避免多次 EnterBattle 后
                // 一次击杀触发多个 SpawnLootForEnemy（战利品和击碎计数翻倍）
                sceneEnemies[i].Died -= SpawnLootForEnemy;
                sceneEnemies[i].Died += SpawnLootForEnemy;
                sceneEnemies[i].RespawnPositionProvider = PickEnemySpawnPosition;
            }

            enemies.AddRange(sceneEnemies);

            BuildCamera();
            BuildEnemies();
            BuildWorkbenchIfMissing();

            // 出口：每次进入都重新绑定船并重置计时（上一轮可能已经触发过）
            if (exitGate == null)
            {
                exitGate = FindFirstObjectByType<PrototypeBattleExitGate>(
                    FindObjectsInactive.Include);
            }

            // 兜底：场景里没摆出口就自动生成一个，否则玩家会被困在清洁系统里出不来。
            // 位置跟菜单⑤一样按岛的角落推，只是这里是运行时的临时物体。
            if (exitGate == null)
            {
                GameObject gateObject = new GameObject("BattleExitGate(Auto)");
                gateObject.transform.SetParent(transform, false);

                // 优先落在港口上：出口的判定中心由出口组件自己跟随港口（Anchor To Port），
                // 这里给一个合理的位置，摆得对不对都不会影响判定范围。
                PrototypePortEntrance port = FindFirstObjectByType<PrototypePortEntrance>(
                    FindObjectsInactive.Include);

                gateObject.transform.position = port != null
                    ? port.transform.position
                    : waterCenter + new Vector3(52f, 0f, -52f) + Vector3.up * waterY;

                exitGate = gateObject.AddComponent<PrototypeBattleExitGate>();

                if (logFlow)
                {
                    Debug.LogWarning(port != null
                        ? "[Boat] 场景里没有出口，已在港口处自动生成一个临时出口（半径 3 米 / 停留 3 秒）。"
                        : "[Boat] 场景里没有出口也没有港口，已在岛角落自动生成一个临时出口。" +
                          "想自己摆位置请用菜单「⑤ 创建海战出口」。", exitGate);
                }
            }

            if (exitGate != null && boat != null)
            {
                exitGate.Configure(boat);
                exitGate.OnHeldInZone -= OnExitGateReached;
                exitGate.OnHeldInZone += OnExitGateReached;
            }

            if (logFlow)
            {
                Debug.Log($"[Boat] 进入清洁系统。boat={(boat != null ? "OK" : "NULL")}, " +
                          $"camera={(boatCamera != null ? "OK" : "NULL")}, " +
                          $"motor={(motor != null ? "OK" : "NULL")}, " +
                          $"hud={(hud != null ? "OK" : "NULL")}", this);
            }

            PrototypeGrowthFlow.OnRunStarted(this);
        }

        /// <summary>
        /// 退出清洁系统（回岛屿）。**先把垃圾结算掉再还原场景**：
        /// Restore 之后战斗对象可能已被隐藏，那时再读 loot 就不保险了。
        /// </summary>
        public void ExitBattle()
        {
            if (!battleActive)
            {
                return;
            }

            battleActive = false;

            // 任何一步抛异常（拾取物 / 场景还原 / 销毁）都必须让成长流程收尾，
            // 否则 ActiveMode 会卡在 A/B，下一轮出海和三选一都会错乱。
            // 正常路径上 OnRunEnded 仍是最后一步（保持原有顺序）；
            // ended 在调用前置 true，所以无论哪条路径它都只执行一次。
            bool ended = false;

            try
            {
                // 先解绑出口：Restore 之后船会被隐藏，继续算距离毫无意义
                if (exitGate != null)
                {
                    exitGate.OnHeldInZone -= OnExitGateReached;
                    exitGate.Detach();
                }

                // DepositLoot 会把 Collected 清零，先把本趟带回数交给成长结算
                PrototypeGrowthFlow.OnRunEnding(loot != null ? loot.Collected : 0);
                DepositLoot();
                takeover.Restore();

                DestroyBattleObjects();

                if (hud != null)
                {
                    hud.SetCanvasEnabled(false);
                }

                if (motor != null)
                {
                    motor.SetCursorLocked(false);
                }

                if (logFlow)
                {
                    Debug.Log("[Boat] 退出清洁系统，回到岛屿。", this);
                }

                ended = true;
                PrototypeGrowthFlow.OnRunEnded();
            }
            finally
            {
                if (!ended)
                {
                    PrototypeGrowthFlow.OnRunEnded();
                }
            }
        }

        /// <summary>
        /// 销毁战斗期间创建的东西，给下一轮一个干净的起点。
        ///
        /// 船（含相机、甲板设备模型）和自己生成的敌人一起销毁；
        /// 场景里手动摆放的敌人不归这里管，留着。
        /// 钩爪/渔网/战利品挂在同一个物体上、不会被销毁，所以显式调它们的 ResetForBattle。
        /// </summary>
        private void DestroyBattleObjects()
        {
            if (boat != null)
            {
                // 场景里手摆的实体船（boatOverride）只能隐藏，**不能销毁**——
                // 它是存进 .unity 的资产，销毁了下次进战斗就没船可用，而且退出 Play 才恢复。
                if (boat == boatOverride)
                {
                    boat.gameObject.SetActive(false);
                }
                else
                {
                    Destroy(boat.gameObject);
                }
            }

            boat = null;
            boatCamera = null;

            for (int i = 0; i < enemies.Count; i++)
            {
                PrototypeBoatEnemy enemy = enemies[i];

                if (enemy == null)
                {
                    continue;
                }

                // 只销毁自己生成的（挂在战斗物体下）；手动摆的不动
                if (enemy.transform.parent == transform)
                {
                    Destroy(enemy.gameObject);
                }
            }

            enemies.Clear();

            if (grapple != null)
            {
                grapple.ResetForBattle();
            }

            if (net != null)
            {
                net.ResetForBattle();
            }

            if (loot != null)
            {
                loot.ResetForBattle();
            }

            if (health != null)
            {
                health.ResetForBattle();
            }

            // 2026-12-24：回岛清空特殊道具增益
            PrototypeBoatRelicBuffs.ResetRun();
        }

        /// <summary>
        /// 出口停满了。切回建筑区域——切区域会连锁触发 ExitBattle（走 OnAreaChanged），
        /// 所以这里不直接调 ExitBattle，避免结算跑两遍。
        /// </summary>
        private void OnExitGateReached()
        {
            if (areaController != null)
            {
                areaController.SetArea(Yujian.Core.GameArea.Building);
                return;
            }

            // 没有区域控制器（调试模式）：直接退出
            ExitBattle();
        }

        /// <summary>
        /// 把战斗里捡到的垃圾并入岛屿存储。
        /// PlayerGarbage 是岛屿系统唯一认的垃圾来源，写进它就等于两个系统共用同一份资源。
        /// </summary>
        private void DepositLoot()
        {
            if (!depositLootOnExit || loot == null)
            {
                return;
            }

            // 取走并清零：战利品组件跨轮次复用，直接读 Collected 会把历史累计重复存入
            int count = loot.TakeCollected();

            if (count <= 0)
            {
                return;
            }

            Yujian.Player.PlayerGarbage playerGarbage = FindFirstObjectByType<Yujian.Player.PlayerGarbage>(
                FindObjectsInactive.Include);

            if (playerGarbage == null)
            {
                Debug.LogWarning($"[Boat] 战斗捡了 {count} 块垃圾，但场景里没有 PlayerGarbage，" +
                                 "这批垃圾会丢失。", this);
                return;
            }

            playerGarbage.AddGarbage(count);

            if (logFlow)
            {
                Debug.Log($"[Boat] 带回 {count} 块可回收垃圾，已并入岛屿存储" +
                          $"（当前 {playerGarbage.CurrentGarbage}）。", this);
            }
        }

        private void OnDestroy()
        {
            PrototypeBoatTrash.Collected -= AddTrashCollected;

            if (areaController != null)
            {
                areaController.OnAreaChanged -= OnAreaChanged;
            }

            if (Instance == this)
            {
                Instance = null;
            }

            takeover.Restore();

            if (motor != null)
            {
                motor.SetCursorLocked(false);
            }

            // 战斗中途被销毁（切场景 / 退出 Play / 强制删物体）：不弹结算界面，
            // 只把成长流程状态收掉。正常 ExitBattle 已经调过 OnRunEnded 把模式和状态复位，
            // 这里条件为假，不会重复处理。
            if (battleActive
                || PrototypeGrowthFlow.ActiveMode != PrototypeGrowthModifiers.Mode.Off
                || PrototypeGrowthModel.ActiveModel != PrototypeGrowthModel.Model.Off)
            {
                PrototypeGrowthFlow.HandleCombatDestroyed();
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
                // 退出战斗时它只是被隐藏（不能销毁），所以这里要先打开。
                boat = boatOverride;

                if (!boat.gameObject.activeSelf)
                {
                    boat.gameObject.SetActive(true);
                }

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

            // HUD 默认是隐藏的（它属于开船阶段），进战斗时显式打开
            hud.SetCanvasEnabled(true);

            Canvas hudCanvas = hud.GetCanvas();

            Debug.Log($"[Boat] HUD 就绪：Canvas={(hudCanvas != null ? "有" : "NULL")}, " +
                      $"激活={(hudCanvas != null && hudCanvas.gameObject.activeInHierarchy)}, " +
                      $"sortingOrder={(hudCanvas != null ? hudCanvas.sortingOrder : -1)}", this);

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

            // 浮动伤害数字要按这台相机算屏幕坐标：它没有 MainCamera 标签
            if (hud != null)
            {
                hud.SetViewCamera(boatCamera);
            }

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
            motor.Initialize(boat, boatCamera, grapple,
                hud != null ? new Action<string>(hud.SetPrompt) : null, waterY, enemies);

            // 2026-12-24 船体生命：撞上聚合体扣血（扣血事件来自 Motor.HullCollided）
            health = Resolve<PrototypeBoatHealth>();
            health.Initialize(hud);
            motor.HullCollided -= OnMotorHullCollided;
            motor.HullCollided += OnMotorHullCollided;
        }

        /// <summary>Motor 每帧把撞上的聚合体送过来（同一帧只可能有一只；连续撞由生命组件的无敌帧挡住）。</summary>
        private void OnMotorHullCollided(PrototypeBoatEnemy enemy)
        {
            if (health != null)
            {
                health.OnHullCollision(enemy);
            }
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

        /// <summary>
        /// 场景里没有工作间就在港口旁生成一个临时实体。
        /// 为什么要兜底：工作间是「配置钩爪」的唯一入口，没有它整条成长线点不开，
        /// 而玩家不会知道是缺了个物体。想摆自己的位置请用菜单「⑧ 创建工作间」。
        /// </summary>
        private void BuildWorkbenchIfMissing()
        {
            PrototypeGrappleWorkbench existing = FindFirstObjectByType<PrototypeGrappleWorkbench>(
                FindObjectsInactive.Include);

            if (existing != null)
            {
                return;
            }

            PrototypePortEntrance port = FindFirstObjectByType<PrototypePortEntrance>(
                FindObjectsInactive.Include);

            Vector3 position = port != null
                ? port.transform.position + new Vector3(6f, 0f, 6f)
                : waterCenter + new Vector3(40f, 0f, -40f);

            position.y = waterY + 1.2f;

            GameObject workbench = GameObject.CreatePrimitive(PrimitiveType.Cube);
            workbench.name = "工作间(自动)";
            workbench.transform.SetParent(transform, false);
            workbench.transform.position = position;
            workbench.transform.localScale = new Vector3(2.4f, 2.4f, 2.4f);

            MeshRenderer renderer = workbench.GetComponent<MeshRenderer>();

            if (renderer != null)
            {
                renderer.sharedMaterial = PrototypeBoatMaterials.CreateLit(new Color(0.55f, 0.42f, 0.28f), "WorkbenchAuto");
            }

            workbench.AddComponent<PrototypeGrappleWorkbench>();

            if (logFlow)
            {
                Debug.LogWarning("[Boat] 场景里没有工作间，已在港口旁自动生成一个临时物体。" +
                                 "想自己摆位置请用菜单「屿见/原型/开船战斗/⑧ 创建工作间」。", workbench);
            }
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
            PrototypeBoatEnemy enemy = enemyObject.AddComponent<PrototypeBoatEnemy>();

            // 耐力参数由这里注入：敌人在运行时才创建，组件上的字段没有 Inspector 可调
            enemy.ConfigureStamina(enemyStaminaMax, enemyStaminaDecay, enemyStaminaGain,
                enemyStaminaLoss, enemyStaminaStartRatio);

            // 敌人只抛事件、只接受一个「重生点怎么选」的函数，不再 import 本类
            // 和场景敌人保持同样的写法：先解绑再绑定，杜绝重复订阅
            enemy.Died -= SpawnLootForEnemy;
            enemy.Died += SpawnLootForEnemy;
            enemy.RespawnPositionProvider = PickEnemySpawnPosition;

            enemies.Add(enemy);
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
                               + boat.forward * UnityEngine.Random.Range(enemySpawnDistance.x, enemySpawnDistance.y)
                               + boat.right * UnityEngine.Random.Range(-enemySideSpread, enemySideSpread);

            // 浮得比水面高一点：相机在 1.75 米，怪物全沉在水里的话要低头 10 度才打得中
            position.y = waterY + enemyFloatHeight;
            return position;
        }

        // ---------------- 每帧 ----------------

        private void Update()
        {
            // 不在清洁系统里：确保岛屿阶段是「能操作」的。
            //
            // 这里做两件事，都是自愈，不是正常流程：
            //   · 鼠标被锁着 → 玩家点不了任何东西、镜头也不跟手，看起来像游戏坏了；
            //   · 场景还处于被压制状态 → 岛屿的 Canvas 和相机脚本都是关的，
            //     界面空白、镜头不动。任何原因（异常中断、中途退出、脚本顺序）
            //     造成的残留都在这里解掉，比让玩家重启 Play 好。
            if (!battleActive)
            {
                if (Cursor.lockState != CursorLockMode.None)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }

                if (takeover.SuppressedCount > 0)
                {
                    takeover.Restore();

                    Debug.LogWarning("[Boat] 检测到「不在清洁系统却仍压制着岛屿场景」，" +
                                     "已自动还原。如果反复出现，请检查是否有异常中断了退出流程。", this);
                }

                return;
            }

            if (boat == null || boatCamera == null || motor == null)
            {
                // 关键引用缺失 → 船不动、视角不跟，但屏幕上不会有任何报错。
                // 这种「静默失效」最容易被当成「开场动画坏了」或「控制没接上」，
                // 所以这里明确喊一次，把三个引用各自的状态打出来。
                if (!warnedMissingRefs)
                {
                    warnedMissingRefs = true;
                    Debug.LogError($"[Boat] 战斗已启动，但关键引用缺失：" +
                                   $"boat={(boat != null ? "OK" : "NULL")}, " +
                                   $"camera={(boatCamera != null ? "OK" : "NULL")}, " +
                                   $"motor={(motor != null ? "OK" : "NULL")}。" +
                                   "船不会移动、视角不会跟随。", this);
                }

                return;
            }

            // 2026-12-21：强化选择面板（RunBuffPanel）或工作间面板打开时暂停战斗世界
            // （船、钩爪、渔网、倒计时全部停更；面板自身和 HUD 照常）。敌人 Update 同样早退。
            if (RunBuffPanel.IsOpen || BoatWorkbenchUI.IsOpen)
            {
                return;
            }

            // 每帧强制关闭岛屿 UI：Suppress 是一次性的，
            // 某个 UI 的 Update 如果把 Canvas 又打开，界面就会漏到海战里。
            takeover.EnforceSuppressed();

            // 2026-12-17：钩爪回收改由鼠标滚轮驱动（向下=回收，向上=相反方向），
            // 鼠标位移只留给船体视角转向，不再参与画圈判定。
            Vector2 wheelScroll = Mouse.current != null
                ? Mouse.current.scroll.ReadValue()
                : Vector2.zero;

            // 子弹时间里把船的步长压下去。
            // 为什么要「补差」而不是直接乘：Time.timeScale 本来就会让 Time.deltaTime 变小，
            // 如果它已经生效，再乘一次就会慢过头。这里按「目标倍率 ÷ 当前 timeScale」补足差额，
            // 无论 timeScale 起不起作用，船最终都落在同一个速度上。
            float boatScale = 1f;

            if (grapple != null && grapple.IsInBulletTime)
            {
                boatScale = Mathf.Clamp(grapple.BulletTimeMoveScale / Mathf.Max(0.01f, Time.timeScale), 0f, 1f);
            }

            motor.Tick(Time.deltaTime * boatScale, out Vector3 velocity, out Vector3 inputVelocity,
                out float speed01);

            // 2026-12-24：特殊道具「定潮木牌」看的是「本帧方向键有没有输入」
            // （MoveInput 在 motor.Tick 里刚更新过；没有 WASD / 摇杆输入 = 停船）
            PrototypeBoatRelicBuffs.SetStill(motor.MoveInput.sqrMagnitude <= 0.0001f);

            loot.CollectNearby(boat.position);

            // 2026-12-24 船体生命：推进无敌/返航计时；归零且延迟到了就强制返航
            if (health != null)
            {
                health.Tick(Time.deltaTime);

                if (health.ReturnReady && !returningHome)
                {
                    returningHome = true;
                    Debug.Log("[Boat] 船体生命归零，强制返航回岛。", this);
                    OnExitGateReached();
                    return;
                }
            }

            // 甲板设备（摇杆 / 转杆）自己每帧读输入驱动，这里不再调 Tick。
            // 之前从这里调，只要上面任何一步提前 return，转杆就整帧不动且不报错。

            if (grapple == null)
            {
                return;
            }

            grapple.Tick(Time.deltaTime, velocity, inputVelocity);

            // 鼠标被解锁（Esc 菜单）时不收滚轮：那是留给界面滚动的
            if (motor.CursorLocked)
            {
                grapple.ApplyWheelScroll(wheelScroll);
            }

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
                // 2026-12-21：双点（三角）模式已删除，只保留单点圆网，原来 I 键的切换入口一并移除。

                // 2026-12-18：按住右键显示轨迹 + 落点范围，**松开右键才抛网**。
                // 按下 → PressNet()（只进瞄准）；抬起 → ReleaseNet()（真正抛）。
                // 按住期间如果鼠标被解锁（Esc），取消瞄准不抛。
                if (canAct && Mouse.current.rightButton.wasPressedThisFrame)
                {
                    net.PressNet();
                }

                if (net.IsAiming && (!canAct || Mouse.current == null || Mouse.current.rightButton.wasReleasedThisFrame))
                {
                    if (canAct)
                    {
                        net.ReleaseNet();
                    }
                    else
                    {
                        net.CancelAim();
                    }
                }

                net.Tick(Time.deltaTime);
            }

            if (logFlow && speed01 > 0.01f && UnityEngine.Random.value < 0.002f)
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

            Transform focus = grapple.LookFocus;
            bool shouldLock = grapple.IsTensioning && focus != null;

            if (shouldLock)
            {
                motor.LockLookOn(focus);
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
            PrototypeGrowthFlow.NotifyEnemySmashed(position);

            if (loot != null)
            {
                loot.SpawnForEnemy(position);
            }

            // 2026-12-10：以前打碎只有掉落、没有反馈，聚合体等于「凭空消失」
            PlayKillFeedback(position);

            PlayKillCam(position);
        }

        /// <summary>
        /// 击杀强反馈：慢放 + 推近 + 粒子。
        /// 原来这套只挂在槽满重击的 <c>Released</c> 上，普通打死永远看不到——这里补上「任何击杀都播」。
        /// </summary>
        private void PlayKillCam(Vector3 position)
        {
            if (!killCamOnEveryKill)
            {
                return;
            }

            if (finisher == null)
            {
                finisher = GetComponent<PrototypeGrappleFinisher>();
            }

            if (finisher == null)
            {
                return;
            }

            // 正在播也照样调：击杀必须走击杀那一档。
            // 以前这里「在播就跳过」，结果击杀砸在普通反馈的尾巴上时被降级成普通强度——
            // 普通分支永远不会被跳过，只有击杀会被，这就是两条分支唯一的功能不对称。
            // Finisher 内部会把在播的那一段就地升级（不重播、不跳镜头），同一帧的重复上报也会被它吞掉。
            finisher.Trigger(position + Vector3.up * 0.4f, true);
        }

        /// <summary>击杀反馈：一次碎屑爆发 + HUD 提示。慢放走 <see cref="PlayKillCam"/>。</summary>
        private void PlayKillFeedback(Vector3 position)
        {
            EnsureKillBurst();

            if (killBurst != null && killParticleCount > 0)
            {
                ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams
                {
                    position = position,
                    applyShapeToPosition = false,
                };

                killBurst.Emit(emit, killParticleCount);
            }

            if (hud != null)
            {
                // 和伤害数字统一：都挂在世界坐标上，不在屏幕中央刷同一行
                hud.ShowFloatingDamage(position + Vector3.up, "击碎！", true);
            }
        }

        private void EnsureKillBurst()
        {
            if (killBurst != null)
            {
                return;
            }

            GameObject go = new GameObject("KillBurst");
            go.transform.SetParent(transform, false);

            // 先失活再挂组件：AddComponent<ParticleSystem> 会立刻自播放
            go.SetActive(false);
            killBurst = go.AddComponent<ParticleSystem>();

            ParticleSystem.MainModule main = killBurst.main;
            main.duration = 1f;
            // 常驻循环播放（发射率为 0，不产生粒子）：这样每次击杀时 Emit 都能立刻模拟。
            // 用 false 的话系统播完就停，之后再 Emit 的粒子不会动，表现为「看不到碎屑」。
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0.7f;
            main.startSpeed = killParticleSpeed;
            main.startSize = killParticleSize;
            main.startLifetime = killParticleLifetime;
            main.startColor = killParticleColor;
            main.maxParticles = 256;

            ParticleSystem.EmissionModule emission = killBurst.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = killBurst.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.4f;

            ParticleSystemRenderer particleRenderer = go.GetComponent<ParticleSystemRenderer>();

            if (particleRenderer != null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");

                if (shader == null)
                {
                    shader = Shader.Find("Sprites/Default");
                }

                if (shader != null)
                {
                    particleRenderer.material = new Material(shader) { color = killParticleColor };
                }

                particleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            go.SetActive(true);

            // 必须先 Play：没播放过的系统 Emit 出来的粒子不参与模拟，表现为「看不到碎屑」
            killBurst.Play();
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
