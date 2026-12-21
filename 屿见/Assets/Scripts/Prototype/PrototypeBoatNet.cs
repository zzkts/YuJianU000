using System.Collections.Generic;
using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 渔网（2026-12-21 第四版：单点撒网 + 逐块慢回收 + 多网结构）。
    ///
    /// 玩法：右键**按住** = 瞄准（抛物线轨迹 + 落点圆），**松开右键** = 抛出一张网。
    /// 网飞到海面落水后散开成一个圆（半径 <see cref="circleRadius"/>，含成长加成），
    /// 把圆内的可回收垃圾**锁定成名册**，再按收网速度**一块一块慢慢收走**。
    ///
    /// 旧的「两个点 + 玩家围成三角形」模式已按用户要求（2026-12-21）删除，只保留单点圆形网。
    ///
    /// **渔网不伤聚合体**：聚合体是不可回收的壳，只有钩爪能打碎它；
    /// 打碎之后散落出来的可回收垃圾，才是渔网该收的东西。
    ///
    /// **回收节奏**（用户拍板：沿用原本的收网速度公式）：
    ///   · 收网速度沿用 12-05 拍板的 B 方案（线性，修正回被回退的旧版）：
    ///       v = 基础力度 × (1 + 调节指数 × N) × 成长倍率，N = 落水时锁定的垃圾总数；
    ///   · 每块的回收间隔 = 落水点到船的水平距离 ÷ v（落水那一刻算定）。
    ///     即「每收一块 = 网从落点收回船跑一趟的时间」：垃圾越多收得越快（B 公式），
    ///     网撒得越远单块越慢；总回收时长约为 锁定数 × 距离 ÷ v。
    ///
    /// **多网结构**：每张已落水的网是独立的 <see cref="NetInstance"/>（各自的圆环、名单、计时）。
    /// 同时能存在几张由 <see cref="maxActiveNets"/> 控制（默认 1；以后调大即可同时抛多张）。
    /// 两张网重叠时，同一块垃圾只归先落水的那张（先到先得，第二张不重复锁、不重复计数）。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBoatNet : MonoBehaviour
    {
        /// <summary>飞行中的一发网（抛物线 + 拖尾 + 空中绽放的圆环）。</summary>
        private class InFlight
        {
            public GameObject Body;
            public LineRenderer Trail;
            public List<Vector3> TrailPoints;
            public LineRenderer Bloom;
            public Vector3 Position;
            public Vector3 Velocity;
            public float Elapsed;
            public float ExpectedFlightTime;
        }

        /// <summary>一张已经落水的网：落点、半径、锁定的垃圾名单、逐块回收的计时。</summary>
        private class NetInstance
        {
            public Vector3 Center;
            public float Radius;
            public LineRenderer Circle;
            public readonly List<PrototypeBoatTrash> Targets = new List<PrototypeBoatTrash>();
            public int NextIndex;
            public float Interval;
            public float Timer;
            public float Speed;
            public int Collected;
            public float Linger;
            public bool Settled;
        }

        [Header("抛射")]
        [Tooltip("出手初速（米/秒）")]
        [SerializeField, Min(5f)] private float throwSpeed = 26f;

        [Tooltip("重力加速度。比真实 9.81 大，抛物线更短促，落点更好预判")]
        [SerializeField, Min(1f)] private float gravity = 28f;

        [Tooltip("在相机俯仰角上额外抬高的角度。低头看水面时靠它把网抛出去，而不是砸在船头")]
        [SerializeField, Range(0f, 45f)] private float launchLiftDegrees = 18f;

        [Tooltip("仰角下限。再低就成了平推，抛物线不明显")]
        [SerializeField, Range(0f, 80f)] private float minElevationDegrees = 4f;

        [Tooltip("仰角上限。太高会变成垂直抛，落点就在脚边")]
        [SerializeField, Range(10f, 89f)] private float maxElevationDegrees = 60f;

        [Tooltip("飞行超时（秒）。超时按落水处理，防止极端参数下永远不落地")]
        [SerializeField, Min(0.5f)] private float maxFlightSeconds = 4f;

        [Header("撒网")]
        [Tooltip("渔网落水后散开的圆半径（米）。含渔网半径成长加成后为实际生效半径")]
        [SerializeField, Min(0.5f)] private float circleRadius = 5f;

        [Tooltip("同时最多存在几张网（飞行中 + 未收完的）。默认 1；调大即可同时抛多张")]
        [SerializeField, Min(1)] private int maxActiveNets = 1;

        [Header("回收")]
        [Tooltip("调节指数（默认 0.9）。收网速度 = 基础力度 × (1 + 调节指数 × 锁定垃圾数) × 成长倍率。" +
                 "2026-12-05 拍板的 B 方案（线性）；2026-12-21 修正回被回退的旧指数版")]
        [SerializeField, Min(0f)] private float retractIndex = 0.9f;

        [Tooltip("基础力度（默认 10）")]
        [SerializeField, Min(0.01f)] private float retractBaseSpeed = 10f;

        [Tooltip("收网完成后圆环残留多久（纯表现）")]
        [SerializeField, Min(0f)] private float flashSeconds = 0.7f;

        [Header("调试")]
        [Tooltip("落水、收网完成时各打一行日志")]
        [SerializeField] private bool debugLog = true;

        [Header("表现")]
        [SerializeField] private Color previewColor = new Color(0.45f, 0.95f, 1f, 0.85f);
        [SerializeField] private Color flashColor = new Color(1f, 0.95f, 0.6f, 1f);
        [SerializeField, Min(0.1f)] private float projectileScale = 0.45f;

        private Camera viewCamera;
        private Transform boat;
        private PrototypeBoatHud hud;
        private PrototypeBoatLoot loot;
        private float waterLevel = -1.4f;

        private LineRenderer areaLine;
        private LineRenderer trajectoryLine;
        private Material areaMaterial;
        private Material areaFlashMaterial;
        private Material trajectoryMaterial;
        private Material projectileMaterial;
        private Material trailMaterial;

        private readonly List<InFlight> flying = new List<InFlight>();
        private readonly List<NetInstance> activeNets = new List<NetInstance>();

        /// <summary>右键按住中：显示抛物线轨迹 + 落点圆；抬起右键才真正抛网。</summary>
        private bool aiming;

        /// <summary>是否正在按住右键瞄准（HUD 与测试可读）。</summary>
        public bool IsAiming => aiming;

        /// <summary>最近一张收完的网实际回收了几块。</summary>
        public int LastCollected { get; private set; }

        /// <summary>累计回收数量（所有网合计）。</summary>
        public int TotalCollected { get; private set; }

        /// <summary>同时最多存在几张网。</summary>
        public int MaxActiveNets => maxActiveNets;

        /// <summary>还没收完的网数量（已结算、只剩圆环淡出的不算）。</summary>
        public int ActiveNetCount
        {
            get
            {
                int count = 0;

                for (int i = 0; i < activeNets.Count; i++)
                {
                    if (!activeNets[i].Settled)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>当前是否还能再抛一张（飞行中 + 未收完的网 < 上限）。</summary>
        private bool CanThrow => flying.Count + ActiveNetCount < maxActiveNets;

        /// <summary>当前生效的圆网半径 = 基础半径 + 渔网半径成长加成。</summary>
        private float EffectiveCircleRadius => circleRadius + PrototypeGrowthModifiers.NetRadiusBonus;

        /// <summary>
        /// 退出战斗 / 重进战斗时清干净：在飞的网、已落水的网、圆环、预览全部销毁。
        /// 不清的话下次进战斗海面上会留着上一轮的圆环，垃圾也不再刷新。
        /// </summary>
        public void ResetForBattle()
        {
            for (int i = 0; i < flying.Count; i++)
            {
                DestroyShot(flying[i]);
            }

            flying.Clear();

            for (int i = 0; i < activeNets.Count; i++)
            {
                DestroyCircle(activeNets[i].Circle);
            }

            activeNets.Clear();

            aiming = false;
            LastCollected = 0;

            HideArea();
            HidePreview();
            UpdateHud();
        }

        /// <summary>由 <see cref="PrototypeBoatCombat"/> 注入依赖。</summary>
        public void Configure(Camera camera, Transform boatTransform, PrototypeBoatHud boatHud, float waterY)
        {
            viewCamera = camera;
            boat = boatTransform;
            hud = boatHud;
            waterLevel = waterY;

            // 2026-12-21：满载判定（船体载重）在同物体的战利品组件上；没有就直接收（测试/旧场景兼容）
            if (loot == null)
            {
                loot = GetComponent<PrototypeBoatLoot>();
            }

            areaMaterial = PrototypeBoatMaterials.CreateUnlit(previewColor, "NetAreaRuntime");
            areaFlashMaterial = PrototypeBoatMaterials.CreateUnlit(flashColor, "NetAreaFlashRuntime");
            trajectoryMaterial = PrototypeBoatMaterials.CreateUnlit(previewColor, "NetTrajectoryRuntime");
            projectileMaterial = PrototypeBoatMaterials.CreateUnlit(new Color(0.85f, 0.98f, 1f, 1f), "NetPointRuntime");
            trailMaterial = PrototypeBoatMaterials.CreateUnlit(Color.white, "NetTrailRuntime");

            areaLine = BuildCircleLine("NetArea");
            trajectoryLine = BuildTrajectoryLine();

            UpdateHud();
        }

        /// <summary>圆环线（落点预览 / 网上绽放环 / 已落水网的圈）。每张网各一条，互不覆盖。</summary>
        private LineRenderer BuildCircleLine(string objectName)
        {
            GameObject lineObject = new GameObject(objectName);
            lineObject.transform.SetParent(transform, false);

            LineRenderer line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = false;
            line.startWidth = 0.22f;
            line.endWidth = 0.22f;
            line.numCapVertices = 3;
            line.alignment = LineAlignment.View;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            line.sharedMaterial = areaMaterial;
            return line;
        }

        private LineRenderer BuildTrajectoryLine()
        {
            GameObject lineObject = new GameObject("NetTrajectory");
            lineObject.transform.SetParent(transform, false);

            LineRenderer line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = false;
            line.startWidth = 0.10f;
            line.endWidth = 0.04f;
            line.numCapVertices = 2;
            line.alignment = LineAlignment.View;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            line.sharedMaterial = trajectoryMaterial;
            line.enabled = false;
            return line;
        }

        /// <summary>
        /// 右键按下：只是进入瞄准，**不抛**。
        /// 按住期间 Tick 每帧按当前相机姿态重画「抛物线 + 落点圆」，让玩家看到会落在哪、能罩多大。
        /// </summary>
        public void PressNet()
        {
            aiming = true;
            UpdateAimPreview();
            UpdateHud();
        }

        /// <summary>右键抬起：才真正抛网。抛完退出瞄准并收起预览。</summary>
        public void ReleaseNet()
        {
            if (!aiming)
            {
                return;
            }

            aiming = false;
            HidePreview();

            if (boat == null || viewCamera == null)
            {
                return;
            }

            if (!CanThrow)
            {
                UpdateHud();
                return;
            }

            ThrowPoint();
            UpdateHud();
        }

        /// <summary>取消瞄准（例如鼠标被解锁 / 退出战斗）：不抛、不留预览。</summary>
        public void CancelAim()
        {
            aiming = false;
            HidePreview();
            UpdateHud();
        }

        /// <summary>旧入口保留：直接抛一张渔网（不经过按住-松开）。测试与外部脚本用。</summary>
        public void PressNetImmediate()
        {
            if (boat == null || viewCamera == null)
            {
                return;
            }

            if (!CanThrow)
            {
                return;
            }

            ThrowPoint();
            UpdateHud();
        }

        private void ThrowPoint()
        {
            // 出手点与出手速度交给共享工具：钩爪用的是同一套，两边不会各算各的
            Vector3 launchPoint = PrototypeBoatBallistics.LaunchPoint(viewCamera);
            Vector3 launchVelocity = PrototypeBoatBallistics.LaunchVelocity(
                viewCamera, throwSpeed, launchLiftDegrees, minElevationDegrees, maxElevationDegrees);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            body.name = "NetPoint";
            body.transform.SetParent(transform, false);
            body.transform.position = launchPoint;
            body.transform.localScale = Vector3.one * projectileScale;

            Collider bodyCollider = body.GetComponent<Collider>();

            if (bodyCollider != null)
            {
                // EditMode 测试里 Destroy 会报错；编辑器下用 DestroyImmediate，运行时仍走 Destroy
                if (Application.isPlaying)
                {
                    Destroy(bodyCollider);
                }
                else
                {
                    DestroyImmediate(bodyCollider);
                }
            }

            MeshRenderer renderer = body.GetComponent<MeshRenderer>();

            if (renderer != null)
            {
                renderer.sharedMaterial = projectileMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            flying.Add(new InFlight
            {
                Body = body,
                Position = body.transform.position,
                Velocity = launchVelocity,
                TrailPoints = new List<Vector3>(),
                Trail = BuildTrail(body.transform),
                Bloom = BuildCircleLine("NetBloom"),
                ExpectedFlightTime = EstimateFlightTime(launchPoint, launchVelocity),
            });
        }

        private LineRenderer BuildTrail(Transform parent)
        {
            GameObject trailObject = new GameObject("Trail");
            trailObject.transform.SetParent(parent, false);

            LineRenderer trail = trailObject.AddComponent<LineRenderer>();
            trail.useWorldSpace = true;
            trail.startWidth = 0.07f;
            trail.endWidth = 0.02f;
            trail.numCapVertices = 2;
            trail.alignment = LineAlignment.View;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.positionCount = 0;
            trail.sharedMaterial = trailMaterial;
            return trail;
        }

        /// <summary>
        /// 每帧推进：抛射物飞行、已落水网的逐块回收、瞄准预览。
        /// **只由 <see cref="PrototypeBoatCombat"/> 调用**，本类不写 Update——
        /// 两处都调会让抛物线以两倍速下落，这是最容易写出来又最难看出来的一种 bug。
        /// </summary>
        public void Tick(float deltaTime)
        {
            AdvanceProjectiles(deltaTime);
            AdvanceNets(deltaTime);

            if (aiming)
            {
                UpdateAimPreview();
            }

            DrawPreviewIfReady();
        }

        private void AdvanceProjectiles(float deltaTime)
        {
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                InFlight shot = flying[i];

                shot.Elapsed += deltaTime;
                shot.Velocity += Vector3.down * (gravity * deltaTime);
                shot.Position += shot.Velocity * deltaTime;
                shot.TrailPoints.Add(shot.Position);

                if (shot.Body != null)
                {
                    shot.Body.transform.position = shot.Position;
                }

                UpdateTrail(shot);

                // 空中绽放：半径按飞行进度从 0 平滑长到满半径，落水那一刻正好最大
                if (shot.Bloom != null)
                {
                    float progress = Mathf.Clamp01(shot.Elapsed / Mathf.Max(0.05f, shot.ExpectedFlightTime));
                    float radius = EffectiveCircleRadius * Mathf.SmoothStep(0f, 1f, progress);
                    DrawCircleOn(shot.Bloom, shot.Position, radius);
                }

                bool hitWater = shot.Position.y <= waterLevel;
                bool timeout = shot.Elapsed >= maxFlightSeconds;

                if (!hitWater && !timeout)
                {
                    continue;
                }

                Vector3 landing = shot.Position;
                landing.y = waterLevel;

                flying.RemoveAt(i);

                // 绽放环转交给落水后的网继续用（不再另建一条），其它飞行残骸销毁
                LineRenderer circle = shot.Bloom;
                shot.Bloom = null;
                DestroyShot(shot);

                LandCircle(landing, circle);
            }
        }

        /// <summary>
        /// 每帧推进已落水的网：
        ///   · 未结算：按 Interval 逐块回收（while 追帧，低帧率也不丢块）；
        ///   · 已结算：圆环淡出 Linger 秒后移除。
        /// </summary>
        private void AdvanceNets(float deltaTime)
        {
            for (int i = activeNets.Count - 1; i >= 0; i--)
            {
                NetInstance net = activeNets[i];

                if (!net.Settled)
                {
                    net.Timer -= deltaTime;

                    while (net.Timer <= 0f && net.NextIndex < net.Targets.Count)
                    {
                        PrototypeBoatTrash piece = net.Targets[net.NextIndex];
                        net.NextIndex++;
                        net.Timer += net.Interval;

                        // 可能已被船吸走 / 被别的系统收走：Collect() 幂等，返回 false 就不计数
                        // 满载时 TryCollectPiece 返回 false（并 HUD 提示），垃圾留在海面
                        if (CollectPiece(piece))
                        {
                            net.Collected++;
                        }
                    }

                    if (net.NextIndex >= net.Targets.Count)
                    {
                        SettleNet(net);
                    }

                    continue;
                }

                net.Linger -= deltaTime;

                if (net.Linger <= 0f)
                {
                    RemoveNet(i);
                }
            }
        }

        private static void UpdateTrail(InFlight shot)
        {
            if (shot.Trail == null)
            {
                return;
            }

            const int maxPoints = 40;
            int start = Mathf.Max(0, shot.TrailPoints.Count - maxPoints);
            int count = shot.TrailPoints.Count - start;

            shot.Trail.positionCount = count;

            for (int i = 0; i < count; i++)
            {
                shot.Trail.SetPosition(i, shot.TrailPoints[start + i]);
            }
        }

        private void DestroyShot(InFlight shot)
        {
            if (shot == null)
            {
                return;
            }

            if (shot.Trail != null)
            {
                DestroyObject(shot.Trail.gameObject);
            }

            if (shot.Bloom != null)
            {
                DestroyObject(shot.Bloom.gameObject);
            }

            if (shot.Body != null)
            {
                DestroyObject(shot.Body);
            }
        }

        private static void DestroyCircle(LineRenderer circle)
        {
            if (circle != null)
            {
                DestroyObject(circle.gameObject);
            }
        }

        /// <summary>运行时 Destroy、EditMode 下 DestroyImmediate（单元测试直接调 Tick 时不能报 Destroy 错）。</summary>
        private static void DestroyObject(GameObject target)
        {
            if (target == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(target);
            }
            else
            {
                Object.DestroyImmediate(target);
            }
        }

        /// <summary>按当前重力/水面模拟飞行时间，用来把绽放环半径在飞行过程里 0→最大 平滑长开。</summary>
        private float EstimateFlightTime(Vector3 position, Vector3 velocity)
        {
            const float step = 0.02f;

            for (float elapsed = step; elapsed < maxFlightSeconds; elapsed += step)
            {
                velocity += Vector3.down * (gravity * step);
                position += velocity * step;

                if (position.y <= waterLevel)
                {
                    return Mathf.Max(0.05f, elapsed);
                }
            }

            return Mathf.Max(0.05f, maxFlightSeconds);
        }

        /// <summary>
        /// 网落水：散开成圆 → 锁定圆内垃圾名单 → 进入逐块慢回收。
        /// 半径、速度、每块间隔都在这一刻算定（之后船开走也不会把网拖慢）。
        /// </summary>
        private void LandCircle(Vector3 point, LineRenderer circle)
        {
            float radius = EffectiveCircleRadius;
            List<PrototypeBoatTrash> locked = LockTrashInsideCircle(point, radius);
            int total = locked.Count;

            // 收网速度：12-05 拍板的 B 方案（线性）
            //   v = 基础力度 × (1 + 调节指数 × N) × 成长倍率
            float speed = retractBaseSpeed * (1f + retractIndex * total)
                          * PrototypeGrowthModifiers.NetRetractSpeedScale;

            float distance = boat != null
                ? Vector2.Distance(PrototypeBoatGeometry.ToFlat(boat.position), PrototypeBoatGeometry.ToFlat(point))
                : 0f;

            // 每块回收间隔 = 落水点到船的水平距离 ÷ 收网速度。
            // 「每收一块 = 网从落点收回船跑一趟的时间」。
            // 下限 0.05 秒：贴在船边抛网时避免一帧内全部收完（看不见逐块过程）。
            float interval = Mathf.Max(0.05f, distance / Mathf.Max(0.01f, speed));

            if (circle == null)
            {
                circle = BuildCircleLine("NetCircle");
            }

            circle.sharedMaterial = areaMaterial;
            DrawCircleOn(circle, point, radius);

            NetInstance instance = new NetInstance
            {
                Center = new Vector3(point.x, waterLevel, point.z),
                Radius = radius,
                Circle = circle,
                Interval = interval,
                Timer = interval,
                Speed = speed,
            };

            instance.Targets.AddRange(locked);
            activeNets.Add(instance);

            if (debugLog)
            {
                Debug.Log($"[Net] 落水：锁定 {total} 块可回收垃圾，半径 {radius:0.0} 米，" +
                          $"收网速度 {speed:0.0} m/s，每块间隔 {interval:0.00} 秒。", this);
            }

            if (total == 0)
            {
                // 空网：直接走结算（提示「网空了」+ 圆环闪一下后消失）
                SettleNet(instance);
            }

            UpdateHud();
        }

        /// <summary>一张网收完（或空网）：结算成长、提示、圆环切闪光色并开始淡出计时。</summary>
        private void SettleNet(NetInstance net)
        {
            net.Settled = true;
            net.Linger = flashSeconds;

            LastCollected = net.Collected;
            TotalCollected += net.Collected;
            PrototypeGrowthFlow.NotifyNetCatch(net.Collected);

            if (net.Circle != null)
            {
                net.Circle.sharedMaterial = areaFlashMaterial;
            }

            if (debugLog)
            {
                Debug.Log($"[Net] 收网完成：实际回收 {net.Collected} 块（锁定 {net.Targets.Count} 块）。", this);
            }

            if (hud != null)
            {
                hud.FlashDamage(net.Collected > 0
                    ? $"渔网回收 {net.Collected} 块垃圾"
                    : "渔网空了 —— 网里没可回收垃圾");
            }

            UpdateHud();
        }

        private void RemoveNet(int index)
        {
            NetInstance net = activeNets[index];
            DestroyCircle(net.Circle);
            activeNets.RemoveAt(index);
            UpdateHud();
        }

        /// <summary>
        /// 锁定圆内的可回收垃圾（落水瞬间扫一次）。
        /// 已被别的网锁定的跳过：重叠区先到先得，避免两张网抢同一块造成重复计数。
        /// </summary>
        private List<PrototypeBoatTrash> LockTrashInsideCircle(Vector3 center, float radius)
        {
            List<PrototypeBoatTrash> locked = new List<PrototypeBoatTrash>();

            if (radius <= 0f)
            {
                return locked;
            }

            Vector2 flatCenter = PrototypeBoatGeometry.ToFlat(center);

            PrototypeBoatTrash[] pieces = Object.FindObjectsByType<PrototypeBoatTrash>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            for (int i = 0; i < pieces.Length; i++)
            {
                PrototypeBoatTrash piece = pieces[i];

                if (piece == null || piece.IsCollected)
                {
                    continue;
                }

                if (!PrototypeBoatGeometry.IsInsideCircle(
                        PrototypeBoatGeometry.ToFlat(piece.transform.position), flatCenter, radius))
                {
                    continue;
                }

                if (IsLockedByOtherNet(piece))
                {
                    continue;
                }

                locked.Add(piece);
            }

            return locked;
        }

        /// <summary>这块垃圾是否已被另一张没收完的网锁定。</summary>
        private bool IsLockedByOtherNet(PrototypeBoatTrash piece)
        {
            for (int i = 0; i < activeNets.Count; i++)
            {
                NetInstance other = activeNets[i];

                if (other.Settled)
                {
                    continue;
                }

                for (int j = other.NextIndex; j < other.Targets.Count; j++)
                {
                    if (other.Targets[j] == piece)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 立即收走圆内的可回收垃圾（**不走慢回收**）。
        /// 保留给旧单元测试与外部工具；正常游玩流程走 <see cref="LandCircle"/> → <see cref="AdvanceNets"/>。
        /// </summary>
        private int CollectTrashInsideCircle(Vector3 center, float radius)
        {
            if (radius <= 0f)
            {
                return 0;
            }

            Vector2 flatCenter = PrototypeBoatGeometry.ToFlat(center);

            PrototypeBoatTrash[] pieces = Object.FindObjectsByType<PrototypeBoatTrash>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            int count = 0;

            for (int i = 0; i < pieces.Length; i++)
            {
                PrototypeBoatTrash piece = pieces[i];

                if (piece == null || piece.IsCollected)
                {
                    continue;
                }

                if (!PrototypeBoatGeometry.IsInsideCircle(
                        PrototypeBoatGeometry.ToFlat(piece.transform.position), flatCenter, radius))
                {
                    continue;
                }

                if (CollectPiece(piece))
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>收走一块垃圾：有战利品组件时走载重判定（满载拒收 + 提示）。</summary>
        private bool CollectPiece(PrototypeBoatTrash piece)
        {
            if (piece == null || piece.IsCollected)
            {
                return false;
            }

            return loot != null ? loot.TryCollectPiece(piece) : piece.Collect();
        }

        /// <summary>没有网也没有瞄准时，在落点画一圈「这一网会罩多大」的预览。</summary>
        private void DrawPreviewIfReady()
        {
            if (aiming || flying.Count > 0 || activeNets.Count > 0)
            {
                return;
            }

            if (PredictLanding(out Vector3 landing))
            {
                DrawCircleOn(areaLine, new Vector3(landing.x, waterLevel, landing.z), EffectiveCircleRadius);
            }
        }

        /// <summary>
        /// 右键按住时的预览：
        ///   1. 抛物线轨迹（与真实抛射同一套参数）；
        ///   2. 落点处的撒网范围圆（半径 = 当前生效半径）。
        /// 每帧按当前相机姿态重算，玩家转头/移动时预览跟着变。
        /// </summary>
        private void UpdateAimPreview()
        {
            if (trajectoryLine == null || viewCamera == null)
            {
                return;
            }

            Vector3 position = PrototypeBoatBallistics.LaunchPoint(viewCamera);
            Vector3 velocity = PrototypeBoatBallistics.LaunchVelocity(
                viewCamera, throwSpeed, launchLiftDegrees, minElevationDegrees, maxElevationDegrees);

            const int maxPoints = 60;
            const float step = 0.02f;

            trajectoryLine.enabled = true;
            int count = 0;
            bool landed = false;
            Vector3 landing = Vector3.zero;

            for (int i = 0; i < maxPoints; i++)
            {
                velocity += Vector3.down * (gravity * step);
                Vector3 next = position + velocity * step;

                float toWater = PrototypeBoatBallistics.WaterContactDistance(position, next, waterLevel);

                if (toWater >= 0f)
                {
                    next = position + (next - position).normalized * toWater;
                    landing = new Vector3(next.x, waterLevel, next.z);
                    landed = true;
                }

                // 先扩容再写：Unity 的 LineRenderer 在 positionCount 还是 0 时 SetPosition 会报越界
                count++;
                trajectoryLine.positionCount = count;
                trajectoryLine.SetPosition(count - 1, next);
                position = next;

                if (landed || i == maxPoints - 1)
                {
                    if (i == maxPoints - 1 && !landed)
                    {
                        landing = new Vector3(next.x, waterLevel, next.z);
                        landed = true;
                    }

                    break;
                }
            }

            if (landed)
            {
                DrawCircleOn(areaLine, new Vector3(landing.x, waterLevel, landing.z), EffectiveCircleRadius);
            }
        }

        private void HidePreview()
        {
            if (trajectoryLine != null)
            {
                trajectoryLine.positionCount = 0;
                trajectoryLine.enabled = false;
            }

            HideArea();
        }

        /// <summary>按当前姿态模拟一次抛射，用来画预览。参数与真实抛射完全一致。</summary>
        private bool PredictLanding(out Vector3 landing)
        {
            landing = Vector3.zero;

            if (viewCamera == null)
            {
                return false;
            }

            Vector3 position = PrototypeBoatBallistics.LaunchPoint(viewCamera);
            Vector3 velocity = PrototypeBoatBallistics.LaunchVelocity(
                viewCamera, throwSpeed, launchLiftDegrees, minElevationDegrees, maxElevationDegrees);

            const float step = 0.02f;

            for (float elapsed = 0f; elapsed < maxFlightSeconds; elapsed += step)
            {
                velocity += Vector3.down * (gravity * step);
                position += velocity * step;

                if (position.y <= waterLevel)
                {
                    landing = new Vector3(position.x, waterLevel, position.z);
                    return true;
                }
            }

            return false;
        }

        private void UpdateHud()
        {
            if (hud == null)
            {
                return;
            }

            if (aiming)
            {
                hud.SetNetStatus("渔网 瞄准中… 松开右键抛出", true);
                return;
            }

            if (flying.Count > 0)
            {
                hud.SetNetStatus(flying.Count > 1 ? $"渔网 抛射中 ×{flying.Count}…" : "渔网 抛射中…", false);
                return;
            }

            int recycling = 0;
            int remain = 0;

            for (int i = 0; i < activeNets.Count; i++)
            {
                NetInstance net = activeNets[i];

                if (net.Settled)
                {
                    continue;
                }

                recycling++;
                remain += net.Targets.Count - net.NextIndex;
            }

            if (recycling > 0)
            {
                hud.SetNetStatus($"渔网 回收中 ×{recycling}（剩 {remain} 块）", false);
                return;
            }

            hud.SetNetStatus(maxActiveNets > 1
                ? $"渔网 就绪（右键抛出，最多 {maxActiveNets} 张）"
                : "渔网 就绪（右键抛出）", true);
        }

        private void HideArea()
        {
            if (areaLine != null)
            {
                areaLine.positionCount = 0;
                areaLine.enabled = false;
            }
        }

        /// <summary>在水面上画一个圆环（预览 / 绽放 / 落水网共用）。40 段足够顺滑，不额外建对象。</summary>
        private void DrawCircleOn(LineRenderer line, Vector3 center, float radius)
        {
            if (line == null)
            {
                return;
            }

            line.enabled = true;

            const int segments = 40;
            float y = waterLevel + 0.08f;
            Vector3 origin = new Vector3(center.x, y, center.z);

            line.positionCount = segments + 1;

            for (int i = 0; i <= segments; i++)
            {
                float angle = i / (float)segments * Mathf.PI * 2f;
                Vector3 p = origin + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                line.SetPosition(i, p);
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < flying.Count; i++)
            {
                DestroyShot(flying[i]);
            }

            flying.Clear();

            for (int i = 0; i < activeNets.Count; i++)
            {
                DestroyCircle(activeNets[i].Circle);
            }

            activeNets.Clear();

            if (areaMaterial != null)
            {
                Destroy(areaMaterial);
            }

            if (areaFlashMaterial != null)
            {
                Destroy(areaFlashMaterial);
            }

            if (trajectoryMaterial != null)
            {
                Destroy(trajectoryMaterial);
            }

            if (projectileMaterial != null)
            {
                Destroy(projectileMaterial);
            }

            if (trailMaterial != null)
            {
                Destroy(trailMaterial);
            }
        }
    }
}
