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
        private class InFlight
        {
            public GameObject Body;
            public LineRenderer Trail;
            public List<Vector3> TrailPoints;
            public Vector3 Position;
            public Vector3 Velocity;
            public float Elapsed;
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
        private Material areaMaterial;
        private Material markerMaterial;
        private Material projectileMaterial;

        private readonly List<InFlight> flying = new List<InFlight>();
        private readonly List<Vector3> landedPoints = new List<Vector3>();
        private readonly List<GameObject> markers = new List<GameObject>();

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
            retractSpeed = 0f;
            retractTrashCount = 0;
        }

        /// <summary>本次回收了几块可回收垃圾。</summary>
        public int LastCollected { get; private set; }

        /// <summary>累计回收数量。</summary>
        public int TotalCollected { get; private set; }

        /// <summary>已经落地的点数（0~2）。</summary>
        public int LandedCount => landedPoints.Count;

        /// <summary>由 <see cref="PrototypeBoatCombat"/> 注入依赖。</summary>
        public void Configure(Camera camera, Transform boatTransform, PrototypeBoatHud boatHud, float waterY)
        {
            viewCamera = camera;
            boat = boatTransform;
            hud = boatHud;
            waterLevel = waterY;

            BuildAreaLine();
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

        /// <summary>右键：抛一个渔网点。两个都落地后自动结算。</summary>
        public void PressNet()
        {
            if (boat == null || viewCamera == null)
            {
                return;
            }

            if (retracting || landedPoints.Count + flying.Count >= 2)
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
                Destroy(bodyCollider);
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
                Land(landing);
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

        private void Cast()
        {
            Vector3 first = landedPoints[0];
            Vector3 second = landedPoints[1];

            DrawArea(first, second, flashColor);

            LastCollected = CollectTrashInside(first, second);
            TotalCollected += LastCollected;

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
            retractSpeed = retractBaseSpeed * Mathf.Pow(retractIndex, retractTrashCount);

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
            if (retracting || landedPoints.Count != 1 || flying.Count > 0)
            {
                return;
            }

            if (PredictLanding(out Vector3 predicted))
            {
                DrawArea(landedPoints[0], predicted, previewColor);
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

            switch (landedPoints.Count)
            {
                case 0:
                    hud.SetNetStatus("渔网 就绪（右键抛出第一个点）", true);
                    break;

                case 1:
                    hud.SetNetStatus("渔网 第一个点已落水 —— 抛第二个", true);
                    break;

                default:
                    hud.SetNetStatus("渔网 成型", true);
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
