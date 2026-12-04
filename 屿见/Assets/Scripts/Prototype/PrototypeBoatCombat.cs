using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Yujian.Island;
using Yujian.Mining;

namespace Yujian.Prototype
{
    /// <summary>
    /// 开船战斗原型（2026-12-03，用于 Test.unity 试玩法）。
    ///
    /// 玩法一句话：**钩住垃圾聚合体 → 朝反方向开船 + 连点左键把攻击槽顶满 → 打出一记重击。**
    ///
    /// 这个类只干三件事：
    ///   1. 搭舞台（船、第一人称相机、HUD、三只怪）；
    ///   2. 读输入、开船（WASD 是相对船头的平移，A/D 直接左右移动，不做真实船只转向）；
    ///   3. 临时接管场景（关掉其它 Canvas / AudioListener / 点击入口），退出时全部还原。
    ///
    /// **不改任何现有脚本**：所有改动都发生在运行时的对象上，退出 Play 即消失。
    /// 场景里只多一个空物体（菜单「屿见/原型/开船战斗/① 开启」创建），删掉它即完全还原。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBoatCombat : MonoBehaviour
    {
        /// <summary>供敌人复活时取新的生成点，以及给 HUD 用。</summary>
        public static PrototypeBoatCombat Instance { get; private set; }

        [Header("船")]
        [SerializeField] private float forwardSpeed = 14f;
        [SerializeField] private float strafeSpeed = 11f;

        [Tooltip("拉锯时的移动速度倍率。让「拽着一条船」有分量，也让反方向移动变成需要控制的动作")]
        [SerializeField, Range(0.1f, 1f)] private float tensionSpeedScale = 0.6f;

        [Header("钩爪牵引")]
        [Tooltip("每米距离产生的牵引速度（世界单位/秒）。0.2 = 距离 20 米时被拉回 4 米/秒")]
        [SerializeField, Min(0f)] private float pullPerMeter = 0.2f;

        [Tooltip("牵引速度上限。留 9 比「拉锯时前进速度」8.4 略大 —— 退到几十米外时绳子会赢，" +
                 "玩家再也拉不开，这就是「别退太远」的物理来源")]
        [SerializeField, Min(0f)] private float maxPullSpeed = 9f;

        [Header("视角")]
        [SerializeField] private float mouseSensitivity = 0.12f;
        [SerializeField] private float minPitch = -25f;
        [SerializeField] private float maxPitch = 35f;
        [SerializeField] private float eyeHeight = 1.75f;

        [Header("敌人")]
        [Tooltip("启动时自动生成几只。改成 0 就只剩你在场景里手动摆放的怪")]
        [SerializeField, Min(0)] private int enemyCount = 3;
        [SerializeField] private float enemyScale = 3.4f;

        [Header("调试")]
        [SerializeField] private bool logFlow = true;

        private Transform boat;
        private Camera boatCamera;
        private PrototypeBoatGrapple grapple;
        private PrototypeBoatHud hud;

        private Vector3 waterCenter;
        private float waterY = -1.4f;
        private float boatYaw;
        private float cameraPitch;
        private bool cursorLocked = true;
        private float rollPhase;

        private readonly List<Canvas> suppressedCanvases = new List<Canvas>();
        private readonly List<AudioListener> suppressedListeners = new List<AudioListener>();
        private readonly List<Behaviour> suppressedBehaviours = new List<Behaviour>();

        private void Awake()
        {
            Instance = this;
            ResolveWater();
            SuppressSceneSystems();
            BuildBoat();
            BuildHud();
            BuildCamera();   // 相机要在 HUD 之后：钩爪构造时要拿到 hud 引用
            BuildEnemies();

            LockCursor(true);
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            RestoreSceneSystems();
            LockCursor(false);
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

        /// <summary>
        /// 临时接管场景：UI 会盖住第一人称画面，点击入口会和钩爪抢同一次左键，
        /// 两个 AudioListener 会互相报警告。全部记下来，退出时逐个还原。
        /// </summary>
        private void SuppressSceneSystems()
        {
            Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            for (int i = 0; i < canvases.Length; i++)
            {
                // 只关显示，不 SetActive(false)：UI 脚本继续跑，避免空引用刷屏
                if (canvases[i].enabled)
                {
                    canvases[i].enabled = false;
                    suppressedCanvases.Add(canvases[i]);
                }
            }

            AudioListener[] listeners = FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            for (int i = 0; i < listeners.Length; i++)
            {
                if (listeners[i].enabled)
                {
                    listeners[i].enabled = false;
                    suppressedListeners.Add(listeners[i]);
                }
            }

            // 左键是钩爪的，不能再触发「点入口进关卡」
            MiningEntranceRouter[] routers = FindObjectsByType<MiningEntranceRouter>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            for (int i = 0; i < routers.Length; i++)
            {
                if (routers[i].enabled)
                {
                    routers[i].enabled = false;
                    suppressedBehaviours.Add(routers[i]);
                }
            }

            // 进关卡时 MiningInput 会用同一次左键挖矿，一并停掉
            MiningInput[] miningInputs = FindObjectsByType<MiningInput>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            for (int i = 0; i < miningInputs.Length; i++)
            {
                if (miningInputs[i].enabled)
                {
                    miningInputs[i].enabled = false;
                    suppressedBehaviours.Add(miningInputs[i]);
                }
            }

            if (logFlow)
            {
                Debug.Log($"[Boat] 已接管场景：隐藏 {suppressedCanvases.Count} 个 Canvas、" +
                          $"停用 {suppressedListeners.Count} 个 AudioListener、" +
                          $"{suppressedBehaviours.Count} 个抢左键的组件。退出 Play 自动还原。", this);
            }
        }

        private void RestoreSceneSystems()
        {
            for (int i = 0; i < suppressedCanvases.Count; i++)
            {
                if (suppressedCanvases[i] != null)
                {
                    suppressedCanvases[i].enabled = true;
                }
            }

            for (int i = 0; i < suppressedListeners.Count; i++)
            {
                if (suppressedListeners[i] != null)
                {
                    suppressedListeners[i].enabled = true;
                }
            }

            for (int i = 0; i < suppressedBehaviours.Count; i++)
            {
                if (suppressedBehaviours[i] != null)
                {
                    suppressedBehaviours[i].enabled = true;
                }
            }

            suppressedCanvases.Clear();
            suppressedListeners.Clear();
            suppressedBehaviours.Clear();
        }

        private void BuildBoat()
        {
            GameObject boatObject = new GameObject("Boat");
            boatObject.transform.SetParent(transform, false);
            boat = boatObject.transform;

            Vector3 start = waterCenter + new Vector3(0f, 0f, -120f);
            start.y = waterY + 0.55f;
            boat.position = start;
            boat.rotation = Quaternion.Euler(0f, 0f, 0f); // 面朝 +Z，也就是朝岛

            Color hullColor = new Color(0.34f, 0.23f, 0.16f);
            Color deckColor = new Color(0.58f, 0.44f, 0.29f);

            CreateBoatPart("Hull", new Vector3(0f, 0f, 0.4f), new Vector3(2.6f, 1.1f, 6.6f), hullColor, Vector3.zero);
            CreateBoatPart("Deck", new Vector3(0f, 0.58f, 0.4f), new Vector3(2.3f, 0.12f, 6.0f), deckColor, Vector3.zero);
            CreateBoatPart("Bow", new Vector3(0f, 0.1f, 3.7f), new Vector3(1.9f, 0.9f, 1.9f), hullColor,
                new Vector3(0f, 45f, 0f));
            CreateBoatPart("Stern", new Vector3(0f, 0.35f, -3.0f), new Vector3(2.2f, 0.8f, 0.9f), deckColor, Vector3.zero);
        }

        private void CreateBoatPart(string name, Vector3 localPosition, Vector3 localScale, Color color, Vector3 euler)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(boat, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;
            part.transform.localRotation = Quaternion.Euler(euler);

            // 船自己的碰撞体会挡住钩爪射线，全部删掉
            Collider collider = part.GetComponent<Collider>();

            if (collider != null)
            {
                Destroy(collider);
            }

            MeshRenderer renderer = part.GetComponent<MeshRenderer>();

            if (renderer != null)
            {
                renderer.sharedMaterial = CreateLitMaterial(color);
            }
        }

        private void BuildCamera()
        {
            GameObject cameraObject = new GameObject("BoatCamera");
            cameraObject.transform.SetParent(boat, false);
            cameraObject.transform.localPosition = new Vector3(0f, eyeHeight, -0.6f);
            cameraObject.transform.localRotation = Quaternion.identity;

            boatCamera = cameraObject.AddComponent<Camera>();
            boatCamera.depth = 100;                       // 盖住场景里原本的相机
            boatCamera.clearFlags = CameraClearFlags.SolidColor;
            boatCamera.backgroundColor = new Color(0.42f, 0.62f, 0.74f);
            boatCamera.fieldOfView = 62f;
            boatCamera.nearClipPlane = 0.05f;
            boatCamera.farClipPlane = 600f;
            boatCamera.cullingMask = ~0;

            cameraObject.AddComponent<AudioListener>();

            grapple = gameObject.AddComponent<PrototypeBoatGrapple>();
            grapple.Configure(boatCamera, boat, hud);
        }

        private void BuildHud()
        {
            hud = PrototypeBoatHud.Create();
            hud.transform.SetParent(transform, false);
            hud.SetPrompt("左键发射钩爪，钩住垃圾聚合体");
            hud.SetState("空闲");
        }

        private void BuildEnemies()
        {
            for (int i = 0; i < enemyCount; i++)
            {
                Vector3 position = PickEnemySpawnPosition(boat.position);
                CreateEnemy(position);
            }
        }

        private void CreateEnemy(Vector3 position)
        {
            GameObject enemyObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            enemyObject.name = "BoatEnemy";
            enemyObject.transform.SetParent(transform, false);
            enemyObject.transform.position = position;
            enemyObject.transform.localScale = new Vector3(enemyScale, enemyScale * 0.82f, enemyScale);

            // 换成关卡里同款垃圾团块网格（只替换仍在用内置 Cube 的 MeshFilter，美术资源不会被覆盖）
            GarbageShapeMeshes.TryApplyBlob(enemyObject);

            // 材质交给 PrototypeBoatEnemy 自己克隆并上色，这里不再塞一份，免得每次生成都漏一个材质实例
            enemyObject.AddComponent<PrototypeBoatEnemy>();
        }

        /// <summary>在船前方随机挑一个生成点。敌人复活时也调它。</summary>
        public Vector3 PickEnemySpawnPosition(Vector3 fallback)
        {
            if (boat == null)
            {
                return fallback;
            }

            Vector3 forward = boat.forward;
            Vector3 right = boat.right;

            // 18~27 是刻意压在钩爪射程（30）以内的：出生就够得着，
            // 玩家不用先学会「靠近」，第一发就能命中，原型才好验证。
            Vector3 position = boat.position
                               + forward * Random.Range(18f, 27f)
                               + right * Random.Range(-20f, 20f);

            // 浮得比水面高一点：相机在 1.75 米，怪物全沉在水里的话要低头 10 度才打得中
            position.y = waterY + 0.15f;
            return position;
        }

        private static Material CreateLitMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");

            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }

            Material material = new Material(shader) { name = "BoatPrototypeRuntime" };

            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }

            if (material.HasProperty("_Color"))
            {
                material.SetColor("_Color", color);
            }

            if (material.HasProperty("_Smoothness"))
            {
                material.SetFloat("_Smoothness", 0.25f);
            }

            return material;
        }

        // ---------------- 每帧 ----------------

        private void Update()
        {
            if (boat == null || boatCamera == null)
            {
                return;
            }

            ReadMouseLook();
            Vector3 velocity = MoveBoat(out float speed01, out Vector3 inputVelocity);

            if (grapple == null)
            {
                return;
            }

            grapple.Tick(Time.deltaTime, velocity, inputVelocity);

            // 重击时的视野冲击
            float kick = grapple.ConsumeFovKick(Time.deltaTime);
            boatCamera.fieldOfView = Mathf.Lerp(boatCamera.fieldOfView, 62f + kick, Time.deltaTime * 12f);

            if (cursorLocked && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                grapple.PressAttack(velocity, inputVelocity);
            }

            if (logFlow && speed01 > 0.01f && Random.value < 0.002f)
            {
                Debug.Log($"[Boat] 航速 {velocity.magnitude:0.0}，拉锯 {(grapple.IsTensioning ? "中" : "否")}，" +
                          $"攻击槽 {grapple.Gauge01 * 100f:0}%。", this);
            }
        }

        private void ReadMouseLook()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                LockCursor(!cursorLocked);
            }

            if (!cursorLocked || Mouse.current == null)
            {
                return;
            }

            Vector2 delta = Mouse.current.delta.ReadValue() * mouseSensitivity;

            boatYaw += delta.x;
            cameraPitch = Mathf.Clamp(cameraPitch - delta.y, minPitch, maxPitch);

            boat.rotation = Quaternion.Euler(0f, boatYaw, 0f);
            boatCamera.transform.localRotation = Quaternion.Euler(cameraPitch, 0f, 0f);
        }

        private Vector3 MoveBoat(out float speed01, out Vector3 inputVelocity)
        {
            Keyboard keyboard = Keyboard.current;
            Vector2 input = Vector2.zero;

            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed) input.y += 1f;
                if (keyboard.sKey.isPressed) input.y -= 1f;
                // A/D 直接左右平移：不做真实船只转向，按需求「AD 能够直接左右移动」
                if (keyboard.dKey.isPressed) input.x += 1f;
                if (keyboard.aKey.isPressed) input.x -= 1f;
            }

            if (input.sqrMagnitude > 1f)
            {
                input.Normalize();
            }

            speed01 = input.magnitude;

            float scale = grapple != null && grapple.IsTensioning ? tensionSpeedScale : 1f;

            inputVelocity = boat.forward * (input.y * forwardSpeed * scale)
                            + boat.right * (input.x * strafeSpeed * scale);

            Vector3 velocity = inputVelocity + ComputePullVelocity();

            Vector3 position = boat.position + velocity * Time.deltaTime;

            // 轻微起伏：让第一人称有「在水上」的感觉，但幅度小到不影响瞄准
            rollPhase += Time.deltaTime;
            float bob = Mathf.Sin(rollPhase * 1.6f) * 0.06f;
            position.y = waterY + 0.55f + bob;

            boat.position = position;

            return velocity;
        }

        /// <summary>
        /// 拉锯时绳子把小船往聚合体方向拽。**力随距离线性增大**——这是需求本身。
        ///
        /// 为什么必须有上限：没有上限的话，退得越远拉力越大，最后一帧就能把船拽穿模型。
        /// 为什么上限取 9、而拉锯时的前进速度是 14 × 0.6 = 8.4：让「退到四十米外就再也拉不开」成立，
        /// 而不是嘴上说说——玩家会真的被拽回去，然后学会别退太远。
        /// </summary>
        private Vector3 ComputePullVelocity()
        {
            if (grapple == null || !grapple.IsTensioning || grapple.Target == null)
            {
                return Vector3.zero;
            }

            Vector3 toTarget = grapple.Target.transform.position - boat.position;
            toTarget.y = 0f;

            float distance = toTarget.magnitude;

            if (distance <= 0.01f)
            {
                return Vector3.zero;
            }

            float pullSpeed = Mathf.Min(maxPullSpeed, pullPerMeter * distance);
            return toTarget / distance * pullSpeed;
        }

        private void LockCursor(bool locked)
        {
            cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;

            if (hud != null)
            {
                hud.SetPrompt(locked ? "左键发射钩爪，钩住垃圾聚合体" : "鼠标已解锁 —— 按 Esc 重新锁定");
            }
        }
    }
}
