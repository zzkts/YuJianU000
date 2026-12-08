using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Yujian.Building;
using Yujian.Core;
using Yujian.Island;
using Yujian.Levels;
using Yujian.Mining;
using Yujian.Player;
using Yujian.UI;

namespace Yujian.Prototype
{
    /// <summary>
    /// 漂流瓶原型（2026-11-30）。
    ///
    /// 只验证一件事：**玩家会不会为「一件不请自来的事」高兴？**
    ///
    /// 两种瓶子（2026-12-01 起）：
    ///   · 特殊事件瓶 —— 玩家升级时出现，奖励 = 解锁一座特殊建筑（青蓝色）；
    ///   · 普通瓶     —— 通关时出现，奖励 = 一大笔金币，约等于该关产出 × 1.5（金色）。
    ///   两种的颜色必须一眼分得开：混在一起玩家只会觉得「同一个东西有时给钱有时给钥匙」。
    ///
    /// 刻意砍掉的东西：
    ///   · 不做「大后期资源输出口」——不设升级、不设产出速率；
    ///   · 不进存档——未拾取的瓶子是一次性事件，读档不该复活；
    ///   · 不做随机奖励池——两种瓶子的奖励固定，玩家要能预判捡到什么。
    ///
    /// 状态机：
    ///   Idle → Drifting（漂向岛心）→ Beached（停岸）→ Consumed / Expired
    ///   漂移中也可以点，点中就开——「必须等它靠岸才能点」只会让玩家等，不会让他更开心。
    ///   Expired（停岸超时淡出）**只发生在普通瓶上**；特殊事件瓶停岸后永不消失（2026-12-03：
    ///   它装的是解锁钥匙，过期 = 建筑永久锁死 = 玩家等级与关卡解锁整条链断裂）。
    ///
    /// 关闭方式：删掉挂本组件的 GameObject（或菜单「屿见/原型/漂流瓶/② 关闭并还原」）。
    /// 本类不写任何静态状态，删掉即完全还原。
    /// </summary>
    /// <summary>
    /// 漂流瓶的种类（2026-12-01）。
    /// 两种瓶子的触发源、外观、奖励完全不同——不区分的话，玩家只会觉得「同一个东西有时给钱有时给钥匙」。
    /// </summary>
    public enum BottleKind
    {
        /// <summary>特殊事件瓶：玩家升级时出现，奖励是解锁一座特殊建筑。</summary>
        Special = 0,

        /// <summary>普通瓶：通关时出现，奖励是大量金币（量级 = 该关产出 × 系数）。</summary>
        Normal = 1,
    }

    [DisallowMultipleComponent]
    public class PrototypeBottleSystem : MonoBehaviour
    {
        /// <summary>一个在场的瓶子。字段少到不需要单独文件。</summary>
        private class Bottle
        {
            public PrototypeBottleView View;
            public BottleKind Kind;
            public bool Beached;

            /// <summary>故事标签。空 = 只按种类挑内容。</summary>
            public string Tag;
            public float DwellSeconds;
        }

        [Header("介绍内容（数据驱动）")]
        [Tooltip("按种类随机取一份介绍内容。留空则用内置兜底文案")]
        [SerializeField] private BottleContentLibrary contentLibrary;

        [Tooltip("介绍界面的版式（面板尺寸 / 配图大小 / 字号 / 颜色）。留空用内置默认值")]
        [SerializeField] private BottleIntroLayout introLayout;

        [Header("依赖（留空自动查找）")]
        [SerializeField] private GameAreaController areas;
        [SerializeField] private LevelManager levels;
        [SerializeField] private PlayerCurrency currency;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private IslandDefinition island;
        [SerializeField] private PlayerLevel playerLevel;

        [Header("空间")]
        [Tooltip("停岸半径。0 = 自动取「可建区域半尺寸 × 1.15」。用 Scene 里的黄色 Gizmo 对齐海岸线后再手填")]
        [SerializeField, Min(0f)] private float beachRadiusOverride = 0f;

        [Tooltip("生成半径相对停岸半径的倍数。1.4 表示从岸外约 0.4 个半径处漂进来")]
        [SerializeField, Min(1.05f)] private float spawnRadiusMultiplier = 1.4f;

        [Tooltip("漂移速度（世界单位/秒）。0.8 大约 25 秒靠岸：够看见，又不至于让人盯着等")]
        [SerializeField, Min(0.05f)] private float driftSpeed = 0.8f;

        [Header("节奏")]
        [Tooltip("同屏最多几个未拾取的瓶子。超过 2 个就不再是「意外」，是「刷怪」")]
        [SerializeField, Min(1)] private int maxOnScreen = 2;

        [Tooltip("回到岛屿时是否必出一个。默认关：设计上的触发源是升级，回岛必出会把瓶子变成「每关一罐」")]
        [SerializeField] private bool spawnOnReturnToIsland = false;

        [Tooltip("调试用：第一次进入观察区立刻给一个，免得「想验收得先去升一级」。" +
                 "正式验收时可以关掉，看纯升级触发的手感")]
        [SerializeField] private bool spawnOnFirstObservation = true;

        [Tooltip("玩家等级提升时必出一个（特殊事件瓶：解锁建筑）。" +
                 "注意：现有等级表 0/2/4/6/8/10 座 → Lv1~6，整局最多只有 5 次机会")]
        [SerializeField] private bool spawnOnLevelUp = true;

        [Tooltip("通关（净化某一关）后回到岛屿时出一个普通瓶（大量金币）。每关只给一次，避免反复刷")]
        [SerializeField] private bool spawnOnLevelClear = true;

        [Tooltip("空闲掷骰间隔（秒）。只在观察区计时。150 秒太慢，原型期压到 120")]
        [SerializeField, Min(5f)] private float idleRollSeconds = 120f;

        [Tooltip("每次掷骰出瓶子的概率")]
        [SerializeField, Range(0f, 1f)] private float idleRollChance = 0.3f;

        [Tooltip("生成位置朝镜头方向偏置的角度范围（度）。0 = 360° 全随机。" +
                 "留 120 是因为全随机时约 1/3 的瓶子会停在岛背面，从相机根本看不见——那不是随机，是白做")]
        [SerializeField, Range(0f, 180f)] private float cameraBiasDegrees = 120f;

        [Tooltip("停岸后停留多少秒无人点击就淡出。**只对普通瓶（金币）生效**——" +
                 "特殊事件瓶永不过期：它装的是解锁钥匙，消失 = 建筑永久锁死 = 关卡解锁跟着卡住")]
        [SerializeField, Min(5f)] private float dwellSeconds = 90f;

        [Header("奖励：解锁特殊建筑")]
        [Tooltip("每拾取一个漂流瓶，按这里的顺序解锁一座。留空 = 自动取场景里 MilestoneProgress 的里程碑建筑")]
        [SerializeField] private BuildingData[] unlockTargets = new BuildingData[0];

        [Tooltip("锁表全部解锁完之后，是否退回「故事 / 金币」。关掉会开出空瓶，只适合测极端情况")]
        [SerializeField] private bool fallbackRewardWhenAllUnlocked = true;

        [Header("奖励：普通瓶（金币）")]
        [Tooltip("普通瓶金币 = 刚打完那一关的金币产出 × 这个系数。" +
                 "1.5 = 比该关本身多拿半层，符合「量级接近或更高一层」")]
        [SerializeField, Min(1f)] private float normalBottleCoinMultiplier = 1.5f;

        [Header("奖励：兜底")]
        [Tooltip("出金币的概率，其余出文化故事")]
        [SerializeField, Range(0f, 1f)] private float coinRewardChance = 0.4f;

        [Tooltip("第一个瓶子是否必出故事。true 时玩家 30 秒内就能明白「这玩意儿有用」")]
        [SerializeField] private bool firstBottleAlwaysStory = true;

        [Tooltip("金币奖励 = 上一关 BOSS 奖励 × 这个系数，取整到 5。" +
                 "0.25 的来历：实测单关总垃圾 ≈ BOSS 奖励 × 6，折金币再取 20% → 6 ÷ 5 × 0.2 ≈ 0.24")]
        [SerializeField, Min(0f)] private float coinPerBossReward = 0.25f;

        [Header("外观")]
        [Tooltip("特殊事件瓶的颜色（升级掉落，装的是钥匙）")]
        [SerializeField] private Color bottleColor = new Color(0.42f, 0.92f, 0.95f);

        [Tooltip("普通瓶的颜色（通关掉落，装的是金币）。要和特殊瓶一眼分得开")]
        [SerializeField] private Color normalBottleColor = new Color(0.98f, 0.78f, 0.35f);

        [SerializeField, Min(0.5f)] private float bottleScale = 3f;

        [Header("调试")]
        [SerializeField] private bool logFlow = true;

        private readonly List<Bottle> bottles = new List<Bottle>();

        /// <summary>开瓶后弹的介绍界面。</summary>
        private PrototypeBottleIntroUI intro;
        private InputAction clickAction;
        private GameArea lastArea;
        private bool hasLastArea;
        private bool pendingReturnSpawn;
        private bool pendingLevelUpSpawn;
        private bool pendingNormalSpawn;
        private bool hasSpawnedOnce;
        private bool levelSubscribed;
        private float idleTimer;

        /// <summary>已经发过普通瓶的关卡号。每关只发一次，否则反复进出已净化的关卡就能刷金币。</summary>
        private readonly HashSet<int> normalBottleGivenForLevel = new HashSet<int>();
        private bool grantedStory;
        private Vector3 islandCenter = Vector3.zero;
        private float beachRadius = 50f;
        private float waterY = -1.4f;

        /// <summary>这次运行一共开过几个瓶子，供调试面板读。</summary>
        /// <summary>屏幕上还在漂的瓶子数量（开发者面板显示用）。</summary>
        public int AliveCount => bottles.Count;

        public int OpenedCount { get; private set; }

        /// <summary>这次运行一共错过几个（停岸超时）。A/B 两个失败信号里，B 靠它判断。</summary>
        public int ExpiredCount { get; private set; }

        private void Awake()
        {
            ResolveDependencies();
            RefreshSpace();

            // 介绍界面：**优先用场景里摆好的模板**（菜单「⑩ 生成可编辑的介绍界面」），
            // 那样策划能直接在 Scene 视图里拖控件；场景里没有才在自身上补一个运行时自建的。
            intro = FindFirstObjectByType<PrototypeBottleIntroUI>(FindObjectsInactive.Include);

            if (intro == null)
            {
                intro = gameObject.AddComponent<PrototypeBottleIntroUI>();
            }

            if (GetComponent<PrototypeBottleDevPanel>() == null)
            {
                gameObject.AddComponent<PrototypeBottleDevPanel>();
            }

            if (intro != null)
            {
                intro.ApplyLayout(introLayout);

                // 模板在场景里是可见的（方便编辑），运行时先关掉，等开瓶再弹
                intro.HideImmediate();
            }

            // 静态账本可能在上一次运行里留了东西（关闭域重载时尤其明显），先清再灌。
            PrototypeBottleUnlock.ResetAll();
            PrototypeBottleUnlock.Configure(ResolveUnlockTargets());

            // 这一行是给「开了菜单但没看见瓶子」的人用的：
            // Console 里没有它 = 组件根本不在场景里（菜单没点成），有它 = 组件在，问题在触发或位置。
            Debug.Log($"[Bottle] 漂流瓶原型已加载：停岸半径 {beachRadius:0.0}，生成半径 " +
                      $"{beachRadius * spawnRadiusMultiplier:0.0}，水面高度 {waterY:0.00}，" +
                      $"待解锁建筑 {PrototypeBottleUnlock.TargetCount} 座。" +
                      "若在观察区仍看不到瓶子，看这条后面的日志。", this);
        }

        /// <summary>
        /// 解锁名单：Inspector 填了就用填的；没填就自动取里程碑建筑。
        /// 为什么默认取里程碑而不是「所有 specialGroup」：specialGroup 目前圈的是回收站与风琴博物馆，
        /// 而回收站是开局唯一的免费建筑（0 金币的启动入口），锁它等于把新档堵死。
        /// </summary>
        private IReadOnlyList<BuildingData> ResolveUnlockTargets()
        {
            if (unlockTargets != null && unlockTargets.Length > 0)
            {
                return unlockTargets;
            }

            MilestoneProgress milestones = FindFirstObjectByType<MilestoneProgress>(FindObjectsInactive.Include);

            if (milestones != null && milestones.Milestones != null && milestones.Milestones.Count > 0)
            {
                Debug.Log($"[Bottle] 未配置解锁名单，自动取里程碑建筑 {milestones.Milestones.Count} 座。", this);
                return milestones.Milestones;
            }

            Debug.LogWarning("[Bottle] 既没有配置解锁名单，场景里也没有 MilestoneProgress。" +
                             "这次运行不会解锁任何建筑，奖励会退回故事/金币。", this);
            return null;
        }

        private void OnEnable()
        {
            // 和 MiningEntranceRouter 一样，用一个独立的点击动作。
            // 不能借用 MiningInput 的：离开清洁区时它会被 Disable，共用会让瓶子在观察模式下一并失灵。
            clickAction = new InputAction("PrototypeBottleClick", InputActionType.Button, "<Pointer>/press");
            clickAction.performed += HandleClick;
            clickAction.Enable();

            ResolveDependencies();

            // 挂上解锁闸门：建筑栏的 Evaluate 会把锁表里的建筑判成 Locked，
            // 提示语是「尚未解锁 · 拾取漂流瓶解锁」。
            BuildingUnlockGate.LockReason = PrototypeBottleUnlock.GetLockReason;
            PrototypeBottleUnlock.RequestBarRefresh();
        }

        private void OnDisable()
        {
            // 摘掉闸门：本组件被禁用或删掉时，建筑应当立刻恢复「全部可建」，不留半截限制。
            BuildingUnlockGate.LockReason = null;
            PrototypeBottleUnlock.RequestBarRefresh();

            if (playerLevel != null && levelSubscribed)
            {
                playerLevel.OnLevelChanged -= HandleLevelChanged;
            }

            levelSubscribed = false;

            if (clickAction == null)
            {
                return;
            }

            clickAction.performed -= HandleClick;
            clickAction.Disable();
            clickAction.Dispose();
            clickAction = null;
        }

        private void Update()
        {
            ResolveDependencies();

            if (areas == null)
            {
                return;
            }

            TrackAreaChange();

            // 只在观察区走逻辑：进关卡、进建筑区、进商店都暂停计时。
            // 否则玩家打一关回来会发现岸边堆了两个瓶子，那就不叫「意外」了。
            if (areas.CurrentArea != GameArea.Observation)
            {
                return;
            }

            TrySpawnByRhythm();
            HandlePendingSpawns();
            AdvanceBottles();
            UpdateHover();
        }

        /// <summary>玩家升级。策划案原本就是这条触发源——整局只有 5 次，所以它只是「加一个」，不是「唯一来源」。</summary>
        private void HandleLevelChanged(int level)
        {
            if (!spawnOnLevelUp)
            {
                return;
            }

            pendingLevelUpSpawn = true;

            if (logFlow)
            {
                Debug.Log($"[Bottle] 玩家升到 {level} 级，排队生成一个漂流瓶（回到观察区时出现）。", this);
            }
        }

        /// <summary>把「必出」类触发花掉。都在观察区才会执行——在关卡里出现的瓶子玩家根本看不见。</summary>
        private void HandlePendingSpawns()
        {
            if (!hasSpawnedOnce)
            {
                hasSpawnedOnce = true;

                if (spawnOnFirstObservation)
                {
                    TrySpawn("首次进入观察区", BottleKind.Special);
                }
            }

            // 同屏满了就先留着，下一帧再试：「必出」的瓶子不该因为一时拥挤被吞掉
            if (pendingNormalSpawn && TrySpawn("通关", BottleKind.Normal))
            {
                pendingNormalSpawn = false;
            }

            if (pendingLevelUpSpawn && TrySpawn("玩家升级", BottleKind.Special))
            {
                pendingLevelUpSpawn = false;
            }
        }

        private void TrackAreaChange()
        {
            GameArea current = areas.CurrentArea;

            if (hasLastArea && current != lastArea && lastArea == GameArea.Mining &&
                current == GameArea.Observation)
            {
                HandleLeftLevel();

                if (spawnOnReturnToIsland)
                {
                    pendingReturnSpawn = true;
                }
            }

            lastArea = current;
            hasLastArea = true;
        }

        /// <summary>
        /// 刚离开清洁区：判断这一关是不是「打完了」。
        /// 打完才排普通瓶——中途退出、被赶出来都不算。
        /// </summary>
        private void HandleLeftLevel()
        {
            if (!spawnOnLevelClear || levels == null)
            {
                return;
            }

            LevelEntrance finished = levels.LastEnteredLevel;

            if (finished == null || !levels.IsLevelCleared(finished))
            {
                return;
            }

            // 每关只给一次：否则反复进出已净化的关卡就能刷金币
            if (!normalBottleGivenForLevel.Add(finished.LevelNumber))
            {
                return;
            }

            pendingNormalSpawn = true;

            if (logFlow)
            {
                Debug.Log($"[Bottle] 第 {finished.LevelNumber} 关已通关，排队生成一个普通瓶。", this);
            }
        }

        private void TrySpawnByRhythm()
        {
            if (pendingReturnSpawn)
            {
                pendingReturnSpawn = false;
                TrySpawn("回到岛屿");
            }

            idleTimer += Time.deltaTime;

            if (idleTimer < idleRollSeconds)
            {
                return;
            }

            idleTimer = 0f;

            if (Random.value < idleRollChance)
            {
                TrySpawn("空闲掷骰");
            }
        }

        /// <summary>按当前在场数量与半径生成一个瓶子。返回是否真的生成了。</summary>
        /// <summary>
        /// 弹开瓶介绍——**这是开瓶时唯一的界面**。
        /// 内容库里没有对应项时退回内置文案；连弹窗组件都没有时才退回 Toast（保底不静默）。
        /// </summary>
        private void ShowIntro(BottleKind kind, string tag, string rewardLine)
        {
            if (intro != null)
            {
                BottleContentData content = contentLibrary != null ? contentLibrary.Pick(kind, tag) : null;
                intro.Show(content, kind, rewardLine);
                return;
            }

            if (!string.IsNullOrEmpty(rewardLine))
            {
                ToastUI.Show(rewardLine, 2.0f);
            }
        }

        /// <summary>清掉屏幕上所有瓶子（开发者面板「3」用）。</summary>
        public void ClearAll(string reason)
        {
            for (int i = bottles.Count - 1; i >= 0; i--)
            {
                Bottle bottle = bottles[i];

                if (bottle.View != null)
                {
                    Destroy(bottle.View.gameObject);
                }
            }

            bottles.Clear();

            if (logFlow)
            {
                Debug.Log($"[Bottle] 清空全部瓶子（{reason}）。", this);
            }
        }

        public bool TrySpawn(string reason, BottleKind kind = BottleKind.Special, string tag = null)
        {
            if (bottles.Count >= maxOnScreen)
            {
                return false;
            }

            hasSpawnedOnce = true;

            Vector3 position = PickSpawnPosition();
            bool isNormal = kind == BottleKind.Normal;

            GameObject root = new GameObject(isNormal ? "Bottle_Normal" : "Bottle_Special");
            root.transform.SetParent(transform, false);
            root.transform.position = position;

            PrototypeBottleView view = root.AddComponent<PrototypeBottleView>();
            view.Configure(isNormal ? normalBottleColor : bottleColor, bottleScale);
            view.SetWaterLine(waterY);

            Bottle bottle = new Bottle { View = view, Kind = kind, Tag = tag };
            bottles.Add(bottle);

            if (logFlow)
            {
                Camera camera = viewCamera != null ? viewCamera : Camera.main;
                string onScreen = "无相机";

                if (camera != null)
                {
                    Vector3 viewport = camera.WorldToViewportPoint(position);
                    bool visible = viewport.z > 0f && viewport.x > 0f && viewport.x < 1f &&
                                   viewport.y > 0f && viewport.y < 1f;
                    onScreen = visible
                        ? "在画面内"
                        : $"在画面外（viewport {viewport.x:0.00},{viewport.y:0.00}），会自己漂进来";
                }

                Debug.Log($"[Bottle] 生成{(isNormal ? "普通瓶" : "特殊事件瓶")}（{reason}），距岛心 " +
                          $"{Vector2.Distance(new Vector2(position.x, position.z), new Vector2(islandCenter.x, islandCenter.z)):0.0}，" +
                          $"{onScreen}，当前 {bottles.Count}/{maxOnScreen}。", this);
            }

            return true;
        }

        private Vector3 PickSpawnPosition()
        {
            float spawnRadius = beachRadius * spawnRadiusMultiplier;
            float angle = Random.Range(0f, Mathf.PI * 2f);

            // 朝镜头这一侧偏置。瓶子生在画面外时，玩家看不到「它漂进来」的过程，
            // 只会在岸边凭空发现一个东西——「漂」这个设计就白做了。
            Camera camera = viewCamera != null ? viewCamera : Camera.main;

            if (camera != null && cameraBiasDegrees > 0f)
            {
                Vector3 toCamera = camera.transform.position - islandCenter;
                toCamera.y = 0f;

                if (toCamera.sqrMagnitude > 0.01f)
                {
                    float baseAngle = Mathf.Atan2(toCamera.z, toCamera.x);
                    float bias = cameraBiasDegrees * Mathf.Deg2Rad;
                    angle = baseAngle + Random.Range(-bias, bias);
                }
            }

            return new Vector3(
                islandCenter.x + Mathf.Cos(angle) * spawnRadius,
                waterY,
                islandCenter.z + Mathf.Sin(angle) * spawnRadius);
        }

        private void AdvanceBottles()
        {
            for (int i = bottles.Count - 1; i >= 0; i--)
            {
                Bottle bottle = bottles[i];

                if (bottle.View == null)
                {
                    bottles.RemoveAt(i);
                    continue;
                }

                Vector3 position = bottle.View.transform.position;
                Vector2 flat = new Vector2(position.x - islandCenter.x, position.z - islandCenter.z);
                float distance = flat.magnitude;

                if (!bottle.Beached && distance <= beachRadius)
                {
                    bottle.Beached = true;
                    idleTimer = 0f;

                    if (logFlow)
                    {
                        if (bottle.Kind == BottleKind.Normal)
                        {
                            Debug.Log($"[Bottle] 普通瓶靠岸，开始 {dwellSeconds:0} 秒停留计时。", this);
                        }
                        else
                        {
                            Debug.Log("[Bottle] 特殊事件瓶靠岸，会一直停在岸边直到被拾取（解锁钥匙不消失）。", this);
                        }
                    }
                }

                if (bottle.Beached)
                {
                    // 2026-12-03 修复：特殊事件瓶（BottleKind.Special）永不参与过期计时。
                    // 原版两种瓶子共用 dwellSeconds，钥匙瓶 90 秒淡出后建筑永久锁死，
                    // 连带玩家等级（按建筑数算）上不去、后面的关卡进不去——整条解锁链断裂。
                    // 停留计时只保留给普通瓶：错过金币瓶不伤进度，留着一点「错过感」。
                    if (bottle.Kind == BottleKind.Normal)
                    {
                        bottle.DwellSeconds += Time.deltaTime;

                        if (bottle.DwellSeconds >= dwellSeconds)
                        {
                            Expire(bottle, i);
                            continue;
                        }
                    }
                }
                else if (distance > 0.01f)
                {
                    Vector3 toCenter = new Vector3(
                        (islandCenter.x - position.x) / distance, 0f,
                        (islandCenter.z - position.z) / distance);

                    position += toCenter * (driftSpeed * Time.deltaTime);
                    position.y = waterY;
                    bottle.View.transform.position = position;
                }

                bottle.View.Tick(Time.time);
            }
        }

        private void Expire(Bottle bottle, int index)
        {
            bottles.RemoveAt(index);
            ExpiredCount++;

            if (logFlow)
            {
                Debug.Log($"[Bottle] 停岸超过 {dwellSeconds:0} 秒没人点，淡出。累计错过 {ExpiredCount} 个。", this);
            }

            if (bottle.View != null)
            {
                Destroy(bottle.View.gameObject);
            }
        }

        /// <summary>鼠标指到瓶子时给它加自发光。不用 OnMouseEnter：本工程禁旧 Input，且它要求挂 Collider。</summary>
        private void UpdateHover()
        {
            PrototypeBottleView hovered = RaycastBottle();

            for (int i = 0; i < bottles.Count; i++)
            {
                Bottle bottle = bottles[i];

                if (bottle.View != null)
                {
                    bottle.View.SetHighlight(bottle.View == hovered);
                }
            }
        }

        private void HandleClick(InputAction.CallbackContext context)
        {
            if (areas == null || areas.CurrentArea != GameArea.Observation)
            {
                return;
            }

            PrototypeBottleView view = RaycastBottle();

            if (view == null)
            {
                return;
            }

            for (int i = 0; i < bottles.Count; i++)
            {
                if (bottles[i].View == view)
                {
                    Open(bottles[i], i);
                    return;
                }
            }
        }

        private PrototypeBottleView RaycastBottle()
        {
            Camera camera = viewCamera != null ? viewCamera : Camera.main;

            if (camera == null || Pointer.current == null || bottles.Count == 0)
            {
                return null;
            }

            Vector2 screenPosition = Pointer.current.position.ReadValue();

            if (PointerOverUI.IsOver(screenPosition))
            {
                return null;
            }

            Ray ray = camera.ScreenPointToRay(screenPosition);

            // QueryTriggerInteraction.Collide：瓶子的点击区是触发器，默认的 Ignore 会直接穿过去
            if (!Physics.Raycast(ray, out RaycastHit hit, 500f, ~0, QueryTriggerInteraction.Collide))
            {
                return null;
            }

            return hit.collider.GetComponentInParent<PrototypeBottleView>();
        }

        private void Open(Bottle bottle, int index)
        {
            bottles.RemoveAt(index);
            OpenedCount++;

            Vector3 position = bottle.View != null ? bottle.View.transform.position : islandCenter;

            if (bottle.View != null)
            {
                bottle.View.SetHighlight(false);
                bottle.View.PlayOpen();
                Destroy(bottle.View.gameObject, 0.5f);
            }

            // 先结算，拿到「这一瓶给了什么」的一句话，再一次性展示。
            // 以前是「结算时各自弹 Toast」，弹窗一加就变成两层 UI——这里收成一层。
            string rewardLine = ResolveReward(bottle, position);
            ShowIntro(bottle.Kind, bottle.Tag, rewardLine);
        }

        /// <summary>结算奖励并返回一行说明。副作用（加钱/解锁/给故事）都在这里发生。</summary>
        private string ResolveReward(Bottle bottle, Vector3 position)
        {
            // 普通瓶：只给金币，永远不解锁建筑。
            // 两种瓶子的奖励不能串味，否则玩家会开始「挑瓶子」——而他应该两个都想捡。
            if (bottle.Kind == BottleKind.Normal)
            {
                return GrantNormalCoins();
            }

            // 特殊事件瓶：先解锁特殊建筑，锁表空了才退回故事 / 金币。
            // 一瓶子只解锁一次——不做「随机解锁一座」，因为玩家看不出进度，也不知道自己该期待什么。
            if (PrototypeBottleUnlock.TryUnlockNext(out BuildingData unlockedBuilding))
            {
                if (logFlow)
                {
                    Debug.Log($"[Bottle] 解锁建筑「{unlockedBuilding.BuildingName}」，" +
                              $"还剩 {PrototypeBottleUnlock.RemainingCount} 座。", unlockedBuilding);
                }

                return $"漂流瓶里是一把钥匙：「{unlockedBuilding.BuildingName}」已解锁";
            }

            if (!fallbackRewardWhenAllUnlocked)
            {
                return "漂流瓶是空的（建筑已全部解锁）";
            }

            bool story = firstBottleAlwaysStory && !grantedStory;

            if (!story)
            {
                story = Random.value > coinRewardChance;
            }

            if (story)
            {
                grantedStory = true;
                CulturalFragmentDropper.GrantAt(position + Vector3.up * 2.5f);

                if (logFlow)
                {
                    Debug.Log($"[Bottle] 开瓶：文化故事。累计开过 {OpenedCount} 个，错过 {ExpiredCount} 个。", this);
                }

                return "漂流瓶里是一张写着故事的纸条";
            }

            int coins = ComputeCoinReward();

            if (currency == null)
            {
                Debug.LogWarning("[Bottle] 找不到 PlayerCurrency，金币奖励没有发出去。", this);
                return "漂流瓶里什么都没有";
            }

            currency.AddMoney(coins);

            if (logFlow)
            {
                Debug.Log($"[Bottle] 开瓶：金币 +{coins}。累计开过 {OpenedCount} 个，错过 {ExpiredCount} 个。", this);
            }

            return $"漂流瓶里有 {coins} 金币";
        }

        /// <summary>
        /// 金币奖励按「上一关 BOSS 奖励」折算。
        /// 为什么不写死：第 1 关和第 4 关的单关收入差 200 倍，固定值必然两头不对。
        /// 为什么用 BOSS 奖励当基准：它和单关产出同比例（实测 5.6~7.2 倍），
        /// 而且是 LevelEntrance 上已经配好的数，不用再引一张表。
        /// </summary>
        private int ComputeCoinReward()
        {
            int bossReward = 120;

            if (levels != null && levels.LastEnteredLevel != null)
            {
                bossReward = levels.LastEnteredLevel.BossReward;
            }

            int raw = Mathf.RoundToInt(bossReward * coinPerBossReward);

            return Mathf.Max(10, Mathf.RoundToInt(raw / 5f) * 5);
        }

        /// <summary>
        /// 普通瓶：直接发一大笔金币。
        /// 不做额外演出——奖励越重，越不需要特效，玩家看到数字就够了。
        /// </summary>
        private string GrantNormalCoins()
        {
            int coins = ComputeNormalCoinReward();

            if (currency == null)
            {
                Debug.LogWarning("[Bottle] 找不到 PlayerCurrency，普通瓶的金币没发出去。", this);
                return "漂流瓶里什么都没有";
            }

            currency.AddMoney(coins);

            if (logFlow)
            {
                Debug.Log($"[Bottle] 开瓶：普通瓶，+{coins} 金币（当前 {currency.CurrentMoney}）。", this);
            }

            return $"漂流瓶里是 {coins} 金币";
        }

        /// <summary>
        /// 普通瓶金币 = 刚打完那一关的金币产出 × 系数。
        ///
        /// 关卡金币 ≈ BOSS 奖励 × 1.2：实测 173/120、1124/1000、6636/5280、36180/32400，
        /// 比值 1.12~1.44，取 1.2 贴着四个样本的中位。
        /// 系数 1.5 ≈ 「比刚打完那一关多拿半层」，对应需求里的「接近或更高一层」。
        /// </summary>
        private int ComputeNormalCoinReward()
        {
            int bossReward = 120;

            if (levels != null && levels.LastEnteredLevel != null)
            {
                bossReward = levels.LastEnteredLevel.BossReward;
            }

            int levelCoins = Mathf.RoundToInt(bossReward * 1.2f);
            int raw = Mathf.RoundToInt(levelCoins * normalBottleCoinMultiplier);

            // 到后期金额是五位数，取整到 10 就够；取整到 5 只会让数字更难记
            return Mathf.Max(10, Mathf.RoundToInt(raw / 10f) * 10);
        }

        private void ResolveDependencies()
        {
            if (areas == null)
            {
                areas = FindFirstObjectByType<GameAreaController>(FindObjectsInactive.Include);
            }

            if (levels == null)
            {
                levels = FindFirstObjectByType<LevelManager>(FindObjectsInactive.Include);
            }

            if (currency == null)
            {
                currency = FindFirstObjectByType<PlayerCurrency>(FindObjectsInactive.Include);
            }

            if (viewCamera == null)
            {
                viewCamera = Camera.main;
            }

            if (island == null)
            {
                island = FindFirstObjectByType<IslandDefinition>(FindObjectsInactive.Include);
            }

            if (playerLevel == null)
            {
                playerLevel = FindFirstObjectByType<PlayerLevel>(FindObjectsInactive.Include);
            }

            // 订阅放在这里而不是 OnEnable：OnEnable 时玩家可能还没初始化完，
            // 找不到就永远订阅不上，而「升级必出」这条会静默失效——这个项目已经因为「少接一根线」翻车过两次。
            if (playerLevel != null && !levelSubscribed && isActiveAndEnabled)
            {
                playerLevel.OnLevelChanged += HandleLevelChanged;
                levelSubscribed = true;
            }
        }

        private void RefreshSpace()
        {
            if (island != null)
            {
                islandCenter = island.BuildableCenter;
                waterY = island.WaterLevel;

                if (beachRadiusOverride > 0f)
                {
                    beachRadius = beachRadiusOverride;
                }
                else
                {
                    Vector2 half = island.BuildableHalfExtents;
                    beachRadius = Mathf.Max(half.x, half.y) * 1.15f;
                }
            }
            else if (beachRadiusOverride > 0f)
            {
                beachRadius = beachRadiusOverride;
            }
        }

        private void OnValidate()
        {
            if (Application.isPlaying)
            {
                RefreshSpace();
            }
        }

        private void OnDrawGizmosSelected()
        {
            IslandDefinition reference = island != null
                ? island
                : FindFirstObjectByType<IslandDefinition>(FindObjectsInactive.Include);

            Vector3 center = reference != null ? reference.BuildableCenter : Vector3.zero;
            float radius;

            if (beachRadiusOverride > 0f)
            {
                radius = beachRadiusOverride;
            }
            else if (reference != null)
            {
                Vector2 half = reference.BuildableHalfExtents;
                radius = Mathf.Max(half.x, half.y) * 1.15f;
            }
            else
            {
                radius = 50f;
            }

            Gizmos.color = new Color(1f, 0.82f, 0.3f, 0.9f);
            DrawCircle(center, radius);

            Gizmos.color = new Color(0.4f, 0.9f, 1f, 0.7f);
            DrawCircle(center, radius * spawnRadiusMultiplier);
        }

        private static void DrawCircle(Vector3 center, float radius, int segments = 64)
        {
            Vector3 previous = center + new Vector3(radius, 0f, 0f);

            for (int i = 1; i <= segments; i++)
            {
                float angle = i / (float)segments * Mathf.PI * 2f;
                Vector3 next = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }

        [ContextMenu("测试：立刻生成一个")]
        private void DebugSpawn()
        {
            ResolveDependencies();
            RefreshSpace();

            // 介绍界面：**优先用场景里摆好的模板**（菜单「⑩ 生成可编辑的介绍界面」），
            // 那样策划能直接在 Scene 视图里拖控件；场景里没有才在自身上补一个运行时自建的。
            intro = FindFirstObjectByType<PrototypeBottleIntroUI>(FindObjectsInactive.Include);

            if (intro == null)
            {
                intro = gameObject.AddComponent<PrototypeBottleIntroUI>();
            }

            if (GetComponent<PrototypeBottleDevPanel>() == null)
            {
                gameObject.AddComponent<PrototypeBottleDevPanel>();
            }

            if (intro != null)
            {
                intro.ApplyLayout(introLayout);

                // 模板在场景里是可见的（方便编辑），运行时先关掉，等开瓶再弹
                intro.HideImmediate();
            }
            TrySpawn("手动测试");
        }

        [ContextMenu("测试：立刻生成一个普通瓶")]
        private void DebugSpawnNormal()
        {
            ResolveDependencies();
            RefreshSpace();

            // 介绍界面：**优先用场景里摆好的模板**（菜单「⑩ 生成可编辑的介绍界面」），
            // 那样策划能直接在 Scene 视图里拖控件；场景里没有才在自身上补一个运行时自建的。
            intro = FindFirstObjectByType<PrototypeBottleIntroUI>(FindObjectsInactive.Include);

            if (intro == null)
            {
                intro = gameObject.AddComponent<PrototypeBottleIntroUI>();
            }

            if (GetComponent<PrototypeBottleDevPanel>() == null)
            {
                gameObject.AddComponent<PrototypeBottleDevPanel>();
            }

            if (intro != null)
            {
                intro.ApplyLayout(introLayout);

                // 模板在场景里是可见的（方便编辑），运行时先关掉，等开瓶再弹
                intro.HideImmediate();
            }
            TrySpawn("手动测试（普通瓶）", BottleKind.Normal);
        }

        [ContextMenu("测试：立刻开掉最靠岸的一个")]
        private void DebugOpenNearest()
        {
            if (bottles.Count == 0)
            {
                Debug.Log("[Bottle] 场上没有瓶子。", this);
                return;
            }

            int nearest = 0;
            float best = float.MaxValue;

            for (int i = 0; i < bottles.Count; i++)
            {
                if (bottles[i].View == null)
                {
                    continue;
                }

                float distance = Vector3.Distance(bottles[i].View.transform.position, islandCenter);

                if (distance < best)
                {
                    best = distance;
                    nearest = i;
                }
            }

            Open(bottles[nearest], nearest);
        }
    }
}
