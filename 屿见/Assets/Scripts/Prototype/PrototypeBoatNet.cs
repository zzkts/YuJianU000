using System.Collections.Generic;
using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 渔网（2026-12-04，第三版：抛出的实体落点）。
    ///
    /// 玩法：右键抛出「渔网点」，一共可以抛两个。点带重力，飞出去是抛物线，落进海里留下落点。
    /// **玩家位置 + 两个落点**围出的三角形里的**可回收垃圾**被收走。
    ///
    /// **渔网不伤聚合体**。聚合体是不可回收的壳，只有钩爪能打碎它；
    /// 打碎之后散落出来的可回收垃圾，才是渔网该收的东西。这条分工是刻意的：
    /// 如果渔网也能打碎，钩爪那 4~6 秒的拉锯就没有存在意义了。
    ///
    /// 和上一版的区别：上一版是「准星射线直接和海面求交」，点一下就出现在交点，
    /// 没有飞行时间也没有抛物线。这一版是**真的扔出去**——落点由初速、仰角、重力算出来，
    /// 玩家得预判，两个点也可以先后落地。
    ///
    /// 抛射方向 = 相机偏航 +（相机俯仰 + <see cref="launchLiftDegrees"/>）的仰角。
    /// 为什么要加这个抬升：第一人称低头看水面是常态，纯按相机方向抛会直接砸在船头几米处，
    /// 抛物线根本看不出来。加 18° 之后，低头瞄水面也能抛出十几二十米。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBoatNet : MonoBehaviour
    {
        /// <summary>渔网操作模式（2026-12-17）。按 I 在两种之间切换。</summary>
        public enum NetMode
        {
            /// <summary>旧：抛两个点，船 + 两点围成三角形。</summary>
            Triangle = 0,

            /// <summary>新：抛一个点，空中绽开圆形网（半径 0→5），落水瞬间按圆收集垃圾。</summary>
            CircleBloom = 1,
        }

        private class InFlight
        {
            public GameObject Body;
            public LineRenderer Trail;
            public List<Vector3> TrailPoints;
            public Vector3 Position;
            public Vector3 Velocity;
            public float Elapsed;

            /// <summary>这一发是按哪种模式抛的（飞行中可能被切模式，落点判定跟这一发走）。</summary>
            public NetMode Mode;

            /// <summary>预测飞行时间：圆形网按它把半径从 0 平滑长到最大，落水时正好最大。</summary>
            public float ExpectedFlightTime;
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

        [Header("圆形绽放网（2026-12-17 第二种模式）")]
        [Tooltip("圆形网最终半径（米）。半径在整个飞行过程里从 0 平滑长到这个值，落水那一刻最大")]
        [SerializeField, Min(0.5f)] private float circleRadius = 5f;

        [Header("回收")]
        [Tooltip("三角形最小面积（平方米）。低于它说明两个落点几乎重合，收不到东西")]
        [SerializeField, Min(0f)] private float minArea = 0.5f;

        [Header("收网")]
        [Tooltip("调节指数（默认 0.9）。收回速度 = 基础力度 × (1 + 调节指数 × 网到的垃圾数)。" +
                 "2026-12-05 从「0.9 的垃圾数次方」改成线性，指数会让垃圾一多就永远收不回")]
        [SerializeField, Min(0f)] private float retractIndex = 0.9f;

        [Tooltip("基础力度（默认 10）")]
        [SerializeField, Min(0f)] private float retractBaseSpeed = 10f;

        [Tooltip("收网完成后网面残留多久（纯表现）")]
        [SerializeField, Min(0f)] private float flashSeconds = 0.7f;

        [Header("调试")]
        [Tooltip("每次结算打一行日志：收了几块垃圾、三角形面积多大。" +
                 "「网里没东西」和「根本没触发结算」靠这行区分")]
        [SerializeField] private bool debugLog = true;

        [Header("表现")]
        [SerializeField] private Color previewColor = new Color(0.45f, 0.95f, 1f, 0.85f);
        [SerializeField] private Color flashColor = new Color(1f, 0.95f, 0.6f, 1f);
        [SerializeField] private Color markerColor = new Color(0.45f, 0.95f, 1f, 1f);
        [SerializeField, Min(0.1f)] private float markerRadius = 0.9f;
        [SerializeField, Min(0.1f)] private float projectileScale = 0.45f;

        private Camera viewCamera;
        private Transform boat;
        private PrototypeBoatHud hud;
        private float waterLevel = -1.4f;

        private LineRenderer areaLine;
        private LineRenderer trajectoryLine;
        private Material trajectoryMaterial;
        private Material areaMaterial;
        private Material markerMaterial;
        private Material projectileMaterial;

        private readonly List<InFlight> flying = new List<InFlight>();
        private readonly List<Vector3> landedPoints = new List<Vector3>();
        private readonly List<GameObject> markers = new List<GameObject>();

        private NetMode mode = NetMode.Triangle;

        /// <summary>右键按住中（2026-12-18）：显示抛物线轨迹 + 落点圆；抬起右键才真正抛网。</summary>
        private bool aiming;

        private float flashTimer;
        private bool retracting;
        private float retractSpeed;
        private int retractTrashCount;

        /// <summary>
        /// 退出战斗时清掉落点、标记和在飞的网。
        ///
        /// 落点标记是**持久存在**的（第一次抛网定下边，第二次成网才清），
        /// 不清的话下次进战斗会看到海面上留着上一轮的两根杆子，
        /// 而且第一网会直接当成「第二条边」结算。
        /// </summary>
        public void ResetForBattle()
        {
            for (int i = 0; i < markers.Count; i++)
            {
                if (markers[i] != null)
                {
                    Destroy(markers[i]);
                }
            }

            markers.Clear();
            landedPoints.Clear();
            flying.Clear();

            flashTimer = 0f;
            retracting = false;
            aiming = false;
            retractSpeed = 0f;
            retractTrashCount = 0;
            HideArea();
            HidePreview();
        }

        /// <summary>本次回收了几块可回收垃圾。</summary>
        public int LastCollected { get; private set; }

        /// <summary>累计回收数量。</summary>
        public int TotalCollected { get; private set; }

        /// <summary>已经落地的点数（0~2）。</summary>
        public int LandedCount => landedPoints.Count;

        /// <summary>当前渔网操作模式。</summary>
        public NetMode Mode => mode;

        /// <summary>当前生效的圆网半径 = 基础圆网半径 + 出海成长加成（方案 A/B/关闭 都安全）。</summary>
        private float EffectiveCircleRadius => circleRadius + PrototypeGrowthModifiers.NetRadiusBonus;

        /// <summary>
        /// I 键：在「三角网」和「圆形绽放网」之间切换。
        /// 正在收网时忽略（收网是上一次抛网的尾巴，等它收完再切）；切换时清掉还没结算的抛射物与落点。
        /// </summary>
        public void ToggleMode()
        {
            if (retracting)
            {
                return;
            }

            mode = mode == NetMode.Triangle ? NetMode.CircleBloom : NetMode.Triangle;
            CancelPendingShots();

            if (debugLog)
            {
                Debug.Log("[Net] 切换操作模式：" +
                          (mode == NetMode.CircleBloom ? "圆形绽放网（单点，落水瞬间按圆收集）" : "三角网（两点）"), this);
            }

            UpdateHud();
        }

        private void CancelPendingShots()
        {
            for (int i = 0; i < flying.Count; i++)
            {
                DestroyShot(flying[i]);
            }

            flying.Clear();
            landedPoints.Clear();
            ClearMarkers();
            HideArea();
            flashTimer = 0f;
        }

        /// <summary>由 <see cref="PrototypeBoatCombat"/> 注入依赖。</summary>
        public void Configure(Camera camera, Transform boatTransform, PrototypeBoatHud boatHud, float waterY)
        {
            viewCamera = camera;
            boat = boatTransform;
            hud = boatHud;
            waterLevel = waterY;

            BuildAreaLine();
            BuildTrajectoryLine();
            markerMaterial = PrototypeBoatMaterials.CreateUnlit(markerColor, "NetMarkerRuntime");
            projectileMaterial = PrototypeBoatMaterials.CreateUnlit(new Color(0.85f, 0.98f, 1f, 1f), "NetPointRuntime");

            UpdateHud();
        }

        private void BuildAreaLine()
        {
            GameObject lineObject = new GameObject("NetArea");
            lineObject.transform.SetParent(transform, false);

            areaLine = lineObject.AddComponent<LineRenderer>();
            areaLine.useWorldSpace = true;
            areaLine.loop = false;
            areaLine.startWidth = 0.22f;
            areaLine.endWidth = 0.22f;
            areaLine.numCapVertices = 3;
            areaLine.alignment = LineAlignment.View;
            areaLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            areaLine.receiveShadows = false;
            areaLine.positionCount = 0;

            areaMaterial = PrototypeBoatMaterials.CreateUnlit(previewColor, "NetAreaRuntime");
            areaLine.material = areaMaterial;
            areaLine.enabled = false;
        }

        private void BuildTrajectoryLine()
        {
            GameObject lineObject = new GameObject("NetTrajectory");
            lineObject.transform.SetParent(transform, false);

            trajectoryLine = lineObject.AddComponent<LineRenderer>();
            trajectoryLine.useWorldSpace = true;
            trajectoryLine.loop = false;
            trajectoryLine.startWidth = 0.10f;
            trajectoryLine.endWidth = 0.04f;
            trajectoryLine.numCapVertices = 2;
            trajectoryLine.alignment = LineAlignment.View;
            trajectoryLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trajectoryLine.receiveShadows = false;
            trajectoryLine.positionCount = 0;

            trajectoryMaterial = PrototypeBoatMaterials.CreateUnlit(previewColor, "NetTrajectoryRuntime");
            trajectoryLine.material = trajectoryMaterial;
            trajectoryLine.enabled = false;
        }

        /// <summary>是否正在按住右键瞄准（HUD 与测试可读）。</summary>
        public bool IsAiming => aiming;

        /// <summary>
        /// 右键按下（2026-12-18）：只是进入瞄准，**不抛**。
        /// 按住期间 Tick 每帧按当前相机姿态重画「抛物线 + 落点圆」，让玩家看到会落在哪、能罩多大。
        /// </summary>
        public void PressNet()
        {
            aiming = true;
            UpdateAimPreview();
            UpdateHud();
        }

        /// <summary>
        /// 右键抬起：才真正抛网。传 false = 抬起时无权抛（比如已退出瞄准），保持不抛。
        /// 抛完退出瞄准并收起预览。
        /// </summary>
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

            if (retracting)
            {
                return;
            }

            if (mode == NetMode.CircleBloom)
            {
                // 圆形网一次只抛一张：在飞的还没落水就先不叠第二张
                if (flying.Count > 0)
                {
                    UpdateHud();
                    return;
                }
            }
            else if (landedPoints.Count + flying.Count >= 2)
            {
                UpdateHud();
                return;
            }

            ThrowPoint();
            UpdateHud();
        }

        /// <summary>取消瞄准（例如进入收网、退出战斗）：不抛、不留预览。</summary>
        public void CancelAim()
        {
            aiming = false;
            HidePreview();
        }

        /// <summary>旧入口保留：直接抛一个渔网点（不经过按住-松开）。测试与外部脚本用。</summary>
        public void PressNetImmediate()
        {
            if (boat == null || viewCamera == null)
            {
                return;
            }

            if (retracting)
            {
                return;
            }

            if (mode == NetMode.CircleBloom)
            {
                // 圆形网一次只抛一张：在飞的还没落水就先不叠第二张
                if (flying.Count > 0)
                {
                    return;
                }
            }
            else if (landedPoints.Count + flying.Count >= 2)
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
                Mode = mode,
                ExpectedFlightTime = mode == NetMode.CircleBloom
                    ? EstimateFlightTime(launchPoint, launchVelocity)
                    : 0f,
            });
        }

        private static LineRenderer BuildTrail(Transform parent)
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

            trail.material = PrototypeBoatMaterials.CreateUnlit(Color.white, "NetTrailRuntime");
            return trail;
        }

        /// <summary>
        /// 每帧推进：抛射物飞行、冷却、预览。
        /// **只由 <see cref="PrototypeBoatCombat"/> 调用**，本类不写 Update——
        /// 两处都调会让抛物线以两倍速下落，这是最容易写出来又最难看出来的一种 bug。
        /// </summary>
        public void Tick(float deltaTime)
        {
            AdvanceProjectiles(deltaTime);

            if (aiming)
            {
                UpdateAimPreview();
            }

            if (flashTimer > 0f)
            {
                flashTimer -= deltaTime;

                if (flashTimer <= 0f)
                {
                    HideArea();
                }
            }

            if (retracting)
            {
                AdvanceRetract(deltaTime);
            }

            DrawPreviewIfReady();
        }

        /// <summary>
        /// 收网：两个标记以 <see cref="retractSpeed"/> 向船移动，线框同步收拢。
        /// 速度公式（需求指定）：`v = 调节指数 × 垃圾数量 × 基础力度`，默认 1.2 × n × 10。
        /// 垃圾越多收回越慢（0.9^n），空网最快（10 m/s）。
        /// </summary>
        private void AdvanceRetract(float deltaTime)
        {
            if (markers.Count == 0 || boat == null)
            {
                EndRetract();
                return;
            }

            Vector3 home = boat.position;
            home.y = waterLevel + 0.05f;
            float step = retractSpeed * deltaTime;
            bool allHome = true;

            for (int i = 0; i < markers.Count; i++)
            {
                GameObject marker = markers[i];

                if (marker == null)
                {
                    continue;
                }

                marker.transform.position = Vector3.MoveTowards(marker.transform.position, home, step);

                if (Vector3.Distance(marker.transform.position, home) > 0.5f)
                {
                    allHome = false;
                }
            }

            if (markers.Count >= 2 && markers[0] != null && markers[1] != null)
            {
                DrawArea(markers[0].transform.position, markers[1].transform.position, flashColor);
            }

            if (allHome)
            {
                EndRetract();
            }
        }

        private void EndRetract()
        {
            aiming = false;
            retracting = false;
            retractSpeed = 0f;
            retractTrashCount = 0;
            landedPoints.Clear();
            ClearMarkers();
            HideArea();
            UpdateHud();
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

                if (shot.Mode == NetMode.CircleBloom)
                {
                    // 圆形网在空中绽放：半径按飞行进度从 0 平滑长到 EffectiveCircleRadius（落水时正好最大）
                    float progress = Mathf.Clamp01(shot.Elapsed / Mathf.Max(0.05f, shot.ExpectedFlightTime));
                    float radius = EffectiveCircleRadius * Mathf.SmoothStep(0f, 1f, progress);

                    DrawCircle(new Vector3(shot.Position.x, waterLevel + 0.08f, shot.Position.z),
                        radius, previewColor);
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
                DestroyShot(shot);

                if (shot.Mode == NetMode.CircleBloom)
                {
                    // 落水前的最后一帧：把绽放环补到满半径（落点处），否则结算前一帧还停在 1.56 米，
                    // 下一帧直接换成满圆闪现，中间少了一截。
                    DrawCircle(new Vector3(landing.x, waterLevel + 0.08f, landing.z), EffectiveCircleRadius, flashColor);
                    LandCircle(landing);
                }
                else
                {
                    Land(landing);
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
            if (shot.Trail != null)
            {
                if (shot.Trail.material != null)
                {
                    Destroy(shot.Trail.material);
                }

                Destroy(shot.Trail.gameObject);
            }

            if (shot.Body != null)
            {
                Destroy(shot.Body);
            }
        }

        /// <summary>按当前重力/水面模拟飞行时间，用来把圆形网的半径在整个飞行过程里 0→最大 平滑长开。</summary>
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

        /// <summary>一个点落水：留标记、记账；两个都落地就结算。</summary>
        private void Land(Vector3 point)
        {
            landedPoints.Add(point);
            markers.Add(CreateMarker(point));

            if (hud != null)
            {
                hud.SetNetStatus(landedPoints.Count < 2
                    ? "渔网 第一个点已落水 —— 抛第二个"
                    : "渔网 成型", true);
            }

            if (landedPoints.Count >= 2)
            {
                Cast();
            }
        }

        private GameObject CreateMarker(Vector3 point)
        {
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            marker.name = "NetMarker";
            marker.transform.SetParent(transform, false);
            marker.transform.position = new Vector3(point.x, waterLevel + 0.05f, point.z);
            marker.transform.localScale = new Vector3(markerRadius * 2f, 0.03f, markerRadius * 2f);

            Collider markerCollider = marker.GetComponent<Collider>();

            if (markerCollider != null)
            {
                Destroy(markerCollider);
            }

            MeshRenderer renderer = marker.GetComponent<MeshRenderer>();

            if (renderer != null)
            {
                renderer.sharedMaterial = markerMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            return marker;
        }

        /// <summary>
        /// 圆形网落水：判定边界就是这一刻 —— 以落水点为中心、circleRadius 为半径圈一次垃圾。
        /// 不按飞行途中经过的位置算（途中垃圾可能漂移/被别的系统收走）。
        /// </summary>
        private void LandCircle(Vector3 point)
        {
            LastCollected = CollectTrashInsideCircle(point, EffectiveCircleRadius);
            TotalCollected += LastCollected;
            PrototypeGrowthFlow.NotifyNetCatch(LastCollected);

            if (debugLog)
            {
                Debug.Log($"[Net] 圆形网结算（落水瞬间）：可回收垃圾 {LastCollected} 块，" +
                          $"半径 {EffectiveCircleRadius:0.0} 米。", this);
            }

            markers.Add(CreateMarker(point));
            DrawCircle(new Vector3(point.x, waterLevel + 0.08f, point.z), EffectiveCircleRadius, flashColor);

            flashTimer = flashSeconds;
            retracting = true;
            retractTrashCount = LastCollected;
            retractSpeed = retractBaseSpeed * Mathf.Pow(retractIndex, retractTrashCount) * PrototypeGrowthModifiers.NetRetractSpeedScale;

            if (hud != null)
            {
                hud.FlashDamage(LastCollected > 0
                    ? $"圆网回收 {LastCollected} 块垃圾"
                    : "圆网空了 —— 网里没可回收垃圾");
            }

            UpdateHud();
        }

        /// <summary>圆形网里的可回收垃圾（俯视距离 ≤ 半径）。</summary>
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

                if (piece.Collect())
                {
                    count++;
                }
            }

            return count;
        }

        private void Cast()
        {
            Vector3 first = landedPoints[0];
            Vector3 second = landedPoints[1];

            DrawArea(first, second, flashColor);

            LastCollected = CollectTrashInside(first, second);
            TotalCollected += LastCollected;
            PrototypeGrowthFlow.NotifyNetCatch(LastCollected);

            if (debugLog)
            {
                Debug.Log($"[Net] 结算：可回收垃圾 {LastCollected} 块，" +
                          $"三角面积 {TriangleArea(first, second):0.0} ㎡。" +
                          "（渔网不伤聚合体，打碎只能靠钩爪）", this);
            }

            flashTimer = flashSeconds;

            // 无冷却：结算完直接进收网，收完立刻能再抛
            retracting = true;
            retractTrashCount = LastCollected;
            // 2026-12-05 用户拍板的新公式（B 方案）：
            //   v = 基础力度 × (1 + 调节指数 × 垃圾数)
            //   N=0 → 10，N=5 → 55，N=10 → 100 m/s。
            // 旧的指数形式 10 × 0.9^N 在 N=30 时只剩 0.42 m/s，网基本回不来。
            // 规格公式：v = 调节指数 ^ 垃圾数量 × 基础力度
            // 垃圾越多收回越慢（网越沉），和「回收量越大越吃力」一致
            retractSpeed = retractBaseSpeed * Mathf.Pow(retractIndex, retractTrashCount) * PrototypeGrowthModifiers.NetRetractSpeedScale;

            landedPoints.Clear();

            if (hud != null)
            {
                hud.FlashDamage(BuildCastMessage());
            }

            UpdateHud();
        }

        private string BuildCastMessage()
        {
            return LastCollected > 0
                ? $"渔网回收 {LastCollected} 块垃圾"
                : "渔网空了 —— 网里没可回收垃圾";
        }

        /// <summary>网里的可回收垃圾：这才是渔网真正「收」的东西。</summary>
        private int CollectTrashInside(Vector3 pointA, Vector3 pointB)
        {
            if (boat == null || TriangleArea(pointA, pointB) < minArea)
            {
                return 0;
            }

            Vector2 a = PrototypeBoatGeometry.ToFlat(boat.position);
            Vector2 b = PrototypeBoatGeometry.ToFlat(pointA);
            Vector2 c = PrototypeBoatGeometry.ToFlat(pointB);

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

                if (!PrototypeBoatGeometry.IsInsideTriangle(PrototypeBoatGeometry.ToFlat(piece.transform.position), a, b, c))
                {
                    continue;
                }

                if (piece.Collect())
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>船与两个落点围出的俯视面积。几何细节在 <see cref="PrototypeBoatGeometry"/>。</summary>
        private float TriangleArea(Vector3 pointA, Vector3 pointB)
        {
            return PrototypeBoatGeometry.TriangleArea(
                PrototypeBoatGeometry.ToFlat(boat.position),
                PrototypeBoatGeometry.ToFlat(pointA),
                PrototypeBoatGeometry.ToFlat(pointB));
        }

        /// <summary>只有一个落点时，实时画出「现在再抛一下会围成多大一片」。</summary>
        private void DrawPreviewIfReady()
        {
            // 瞄准中由 UpdateAimPreview 负责画轨迹 + 落点圆，这里不要再画一遍
            if (retracting || aiming)
            {
                return;
            }

            if (mode == NetMode.CircleBloom)
            {
                // 圆网模式下用同样半径画一圈落点预览（飞行中不画，免得盖住绽放动画）
                if (flying.Count == 0 && PredictLanding(out Vector3 circleLanding))
                {
                    DrawCircle(new Vector3(circleLanding.x, waterLevel + 0.08f, circleLanding.z),
                        EffectiveCircleRadius, previewColor);
                }

                return;
            }

            if (landedPoints.Count != 1 || flying.Count > 0)
            {
                return;
            }

            if (PredictLanding(out Vector3 predicted))
            {
                DrawArea(landedPoints[0], predicted, previewColor);
            }
        }

        /// <summary>
        /// 右键按住时的预览（2026-12-18）：
        ///   1. 抛物线轨迹（与真实抛射同一套参数）；
        ///   2. 落点处的「撒网面积」圆（圆网模式下半径 = EffectiveCircleRadius）。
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

            // 落点处的撒网范围：圆网用当前生效半径（含成长加成）
            if (landed)
            {
                DrawCircle(new Vector3(landing.x, waterLevel + 0.08f, landing.z), EffectiveCircleRadius, previewColor);
            }
        }

        private void HidePreview()
        {
            if (trajectoryLine != null)
            {
                trajectoryLine.positionCount = 0;
                trajectoryLine.enabled = false;
            }

            // 瞄准开始前水面可能还留着旧闪环 —— 收掉
            if (areaLine != null && !retracting)
            {
                HideArea();
            }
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

            if (retracting)
            {
                hud.SetNetStatus($"收网中 {retractSpeed:0} m/s（垃圾 {retractTrashCount} 块）", false);
                return;
            }

            if (aiming)
            {
                hud.SetNetStatus("渔网 瞄准中… 松开右键抛出", true);
                return;
            }

            if (mode == NetMode.CircleBloom)
            {
                hud.SetNetStatus(flying.Count > 0
                    ? "渔网·圆网 抛射中…"
                    : "渔网·圆网 就绪（右键抛出）· I 切换", true);
                return;
            }

            switch (landedPoints.Count)
            {
                case 0:
                    hud.SetNetStatus("渔网·三角 就绪（右键抛点）· I 切换", true);
                    break;

                case 1:
                    hud.SetNetStatus("渔网·三角 第一个点已落水 —— 抛第二个", true);
                    break;

                default:
                    hud.SetNetStatus("渔网·三角 成型", true);
                    break;
            }
        }

        private void ClearMarkers()
        {
            for (int i = 0; i < markers.Count; i++)
            {
                if (markers[i] != null)
                {
                    Destroy(markers[i]);
                }
            }

            markers.Clear();
        }

        private void HideArea()
        {
            if (areaLine != null)
            {
                areaLine.positionCount = 0;
                areaLine.enabled = false;
            }
        }

        /// <summary>在水面上画一个圆环（圆形网的绽放/落点/预览共用）。40 段足够顺滑，不额外建对象。</summary>
        private void DrawCircle(Vector3 center, float radius, Color color)
        {
            if (areaLine == null)
            {
                return;
            }

            areaLine.enabled = true;

            if (areaMaterial != null && areaMaterial.HasProperty("_BaseColor"))
            {
                areaMaterial.SetColor("_BaseColor", color);
            }

            const int segments = 40;
            Vector3 origin = new Vector3(center.x, waterLevel + 0.08f, center.z);

            areaLine.positionCount = segments + 1;

            for (int i = 0; i <= segments; i++)
            {
                float angle = i / (float)segments * Mathf.PI * 2f;
                Vector3 p = origin + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                areaLine.SetPosition(i, p);
            }
        }

        /// <summary>画「船 → 落点1 → 落点2 → 船」这一圈。</summary>
        private void DrawArea(Vector3 pointA, Vector3 pointB, Color color)
        {
            if (areaLine == null || boat == null)
            {
                return;
            }

            areaLine.enabled = true;

            if (areaMaterial != null && areaMaterial.HasProperty("_BaseColor"))
            {
                areaMaterial.SetColor("_BaseColor", color);
            }

            Vector3 origin = boat.position;
            origin.y = waterLevel + 0.08f;

            Vector3 a = new Vector3(pointA.x, origin.y, pointA.z);
            Vector3 b = new Vector3(pointB.x, origin.y, pointB.z);

            if ((a - b).sqrMagnitude < 0.01f)
            {
                areaLine.positionCount = 2;
                areaLine.SetPosition(0, origin);
                areaLine.SetPosition(1, a);
                return;
            }

            areaLine.positionCount = 4;
            areaLine.SetPosition(0, origin);
            areaLine.SetPosition(1, a);
            areaLine.SetPosition(2, b);
            areaLine.SetPosition(3, origin);
        }

        private void OnDestroy()
        {
            for (int i = 0; i < flying.Count; i++)
            {
                DestroyShot(flying[i]);
            }

            flying.Clear();
            ClearMarkers();

            if (areaMaterial != null)
            {
                Destroy(areaMaterial);
            }

            if (trajectoryMaterial != null)
            {
                Destroy(trajectoryMaterial);
            }

            if (markerMaterial != null)
            {
                Destroy(markerMaterial);
            }

            if (projectileMaterial != null)
            {
                Destroy(projectileMaterial);
            }
        }
    }
}
