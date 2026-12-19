using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 按现实尺寸生成建筑比例对比场景。
    /// 菜单：Tools/屿见/生成建筑真实比例对比场景
    /// 命令行：Unity.exe -batchmode -quit -projectPath ... -executeMethod Yujian.EditorTools.BuildingScaleComparison.BuildFromCommandLine
    /// 目标尺寸单位为米，顺序为 宽(X) × 高(Y) × 深(Z)。场景中按渲染器包围盒逐轴匹配目标尺寸。
    /// </summary>
    public static class BuildingScaleComparison
    {
        private const string ModelsRoot = "Assets/Models/Buildings";
        private const string ScenePath = "Assets/Scenes/BuildingScaleComparison.unity";
        private const string MatFolder = "Assets/Materials/ScaleCompare";
        private const string ShotsFolder = "Docs/比例对比";
        private const string DocPath = "Docs/建筑现实尺寸与Unity比例对照.md";

        private class Item
        {
            public string name;
            public string label;
            public string folder;
            public float width;
            public float height;
            public float depth;
            public string basis;
            public string note;

            public Item(string name, string label, string folder, float width, float height, float depth, string basis, string note)
            {
                this.name = name;
                this.label = label;
                this.folder = folder;
                this.width = width;
                this.height = height;
                this.depth = depth;
                this.basis = basis;
                this.note = note;
            }
        }

        // 目标尺寸：宽 X × 高 Y × 深 Z，单位米。
        private static readonly Item[] Items = new Item[]
        {
            new Item("Fengqing", "FENGQING  Bagua Lou / Organ Museum", "Fengqing", 53.5f, 26.6f, 33.0f, "官方数据", "八卦楼（风琴博物馆）：面宽53.5m、进深33m、高26.6m；另有2024年报道面宽53.3m、主楼建筑面积约6300㎡。"),
            new Item("Haitian", "HAITIAN  Haitian Tang Gou main villa", "Haitian", 30.3f, 18.0f, 23.1f, "面积推算+高度估算", "海天堂构中楼：两层，建筑面积1400㎡，矩形平面，据模型长宽比推算首层占地约700㎡ → 约30.3×23.1m；高度约18m为估算。"),
            new Item("Shuzhuang_06", "SHUZHUANG_06  Meishou Hall", "Shuzhuang_06", 24.0f, 7.4f, 6.1f, "估算", "眉寿堂：园林宴客厅堂，按约五至七开间厅堂估宽约24m、深约6.1m、高约7.4m（公开资料未见实测长宽）。"),
            new Item("Shuzhuang_05", "SHUZHUANG_05  Twelve Caves rockery", "Shuzhuang_05", 30.3f, 7.9f, 9.9f, "面积推算+高度估算", "十二洞天：公开资料占地约300㎡；按模型长宽比3.06:1推算约30.3×9.9m，高度约7.9m。"),
            new Item("Shuzhuang_07", "SHUZHUANG_07  Renqiu Pavilion", "Shuzhuang_07", 12.5f, 8.2f, 8.5f, "估算", "壬秋阁：重檐歇山顶临水阁，按约12.5×8.5m、高约8.2m估算（公开资料未见实测长宽）。"),
            new Item("Shuzhuang_01", "SHUZHUANG_01  Bridge + Zhenliu Rock", "Shuzhuang_01", 11.5f, 6.0f, 16.0f, "估算", "四十四桥·枕流石段（石桥置石）：四十四桥全长100余米、44跨；本模型是含大石的约6跨桥段，按约16m长、6m高、11.5m宽估算。"),
            new Item("Shuzhuang_04", "SHUZHUANG_04  Duyue Pavilion", "Shuzhuang_04", 9.0f, 5.1f, 6.1f, "估算", "渡月亭：半月形廊亭，按宽约9m、深约6.1m、高约5.1m估算。"),
            new Item("Shuzhuang_08", "SHUZHUANG_08  Zhaoliang Fan Pavilion", "Shuzhuang_08", 7.6f, 4.2f, 8.1f, "估算", "招凉亭：约120°折扇形亭，按宽约7.6m、深约8.1m、高约4.2m估算。"),
            new Item("Shuzhuang_03", "SHUZHUANG_03  Zhenluo Pavilion", "Shuzhuang_03", 5.0f, 5.2f, 5.0f, "估算", "真率亭：菱形状亭，按对角宽约5.0m、高约5.2m估算。"),
            new Item("Shuzhuang_02", "SHUZHUANG_02  Qianbo Pavilion", "Shuzhuang_02", 4.5f, 3.7f, 4.54f, "估算", "千波亭：四角方亭，按边长约4.5m、高约3.7m估算。")
        };

        private static readonly List<TextMesh> Labels = new List<TextMesh>();
        private static readonly List<GameObject> RowRoots = new List<GameObject>();

        private static Font GetLabelFont()
        {
            Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (f == null) f = Resources.GetBuiltinResource<Font>("Arial.ttf");
            return f;
        }

        private static Bounds GetBounds(GameObject root)
        {
            Renderer[] rs = root.GetComponentsInChildren<Renderer>(false);
            bool has = false;
            Bounds b = new Bounds(root.transform.position, Vector3.zero);
            foreach (Renderer r in rs)
            {
                if (r == null) continue;
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }
            if (!has) b = new Bounds(root.transform.position, Vector3.one);
            return b;
        }

        private static Bounds GetBounds(IEnumerable<GameObject> roots)
        {
            bool has = false;
            Bounds b = new Bounds(Vector3.zero, Vector3.zero);
            foreach (GameObject root in roots)
            {
                if (root == null || !root.activeInHierarchy) continue;
                Renderer[] rs = root.GetComponentsInChildren<Renderer>(false);
                foreach (Renderer r in rs)
                {
                    if (r == null) continue;
                    if (!has) { b = r.bounds; has = true; }
                    else b.Encapsulate(r.bounds);
                }
            }
            if (!has) b = new Bounds(Vector3.zero, Vector3.one);
            return b;
        }

        private static Material CreateLitMaterial(string name, string assetPath, Color color, Texture2D baseTex)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            Material m = new Material(sh);
            m.name = name;
            if (baseTex != null) m.SetTexture("_BaseMap", baseTex);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", 0.08f);
            m.SetFloat("_Metallic", 0.0f);
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(m, existing);
                UnityEngine.Object.DestroyImmediate(m);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(m, assetPath);
            return m;
        }

        private static TextMesh CreateLabel(string text, Vector3 anchor, float targetHeight, Color color, Transform parent)
        {
            GameObject go = new GameObject("Label_" + text.Split('\n')[0]);
            go.transform.SetParent(parent, false);
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.font = GetLabelFont();
            tm.fontSize = 64;
            tm.characterSize = 0.5f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;
            tm.lineSpacing = 1.0f;
            tm.text = text;
            go.transform.position = anchor;
            go.transform.rotation = Quaternion.identity;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            float h = mr != null ? mr.bounds.size.y : 0f;
            if (h < 0.0001f) h = 1.0f;
            float k = targetHeight / h;
            go.transform.localScale = Vector3.one * k;
            Labels.Add(tm);
            return tm;
        }

        private static void AddLabel(GameObject parentRoot, string text, Vector3 anchor, float height, Color color)
        {
            CreateLabel(text, anchor, height, color, parentRoot.transform);
        }

        private static void CreateHuman(Transform parent, Vector3 pos, Material mat)
        {
            GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            cap.name = "Human_1.7m";
            UnityEngine.Object.DestroyImmediate(cap.GetComponent<Collider>());
            cap.transform.SetParent(parent, false);
            // Capsule primitive is 2m high, 1m diameter.
            cap.transform.localScale = new Vector3(0.36f, 0.85f, 0.36f);
            cap.transform.position = new Vector3(pos.x, 0.85f, pos.z);
            cap.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static void FrameOrtho(Camera cam, Bounds b, Quaternion rot, float aspect, float margin)
        {
            cam.orthographic = true;
            cam.transform.rotation = rot;
            Vector3 center = b.center;
            float dist = 800f;
            cam.transform.position = center - rot * Vector3.forward * dist;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = dist * 3f + 1000f;

            Vector3 min = Vector3.one * float.MaxValue;
            Vector3 max = Vector3.one * float.MinValue;
            Vector3 ext = b.extents;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = b.center + new Vector3(
                    (i & 1) == 0 ? -ext.x : ext.x,
                    (i & 2) == 0 ? -ext.y : ext.y,
                    (i & 4) == 0 ? -ext.z : ext.z);
                Vector3 p = cam.transform.InverseTransformPoint(corner);
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            float cx = (min.x + max.x) * 0.5f;
            float cy = (min.y + max.y) * 0.5f;
            Vector3 shift = cam.transform.right * cx + cam.transform.up * cy;
            cam.transform.position += shift;
            float halfW = Mathf.Max(Mathf.Abs(min.x - cx), Mathf.Abs(max.x - cx)) + margin;
            float halfH = Mathf.Max(Mathf.Abs(min.y - cy), Mathf.Abs(max.y - cy)) + margin;
            cam.orthographicSize = Mathf.Max(halfH, halfW / aspect);
            float neededH = cam.orthographicSize;
            float neededW = cam.orthographicSize * aspect;
            Debug.Log("[ScaleCompare] FrameOrtho bounds=" + b.size + " center=" + b.center + " rot=" + rot.eulerAngles + " orthoSize=" + cam.orthographicSize + " view=" + neededW + "x" + (neededH * 2f));
        }

        private static void RenderShot(Camera cam, IEnumerable<GameObject> rootsToShow, int w, int h, string file, Quaternion rot, float margin)
        {
            cam.aspect = (float)w / h;
            cam.transform.rotation = rot;
            // 先按当前镜头朝向摆放标签（billboard），只处理当前显示中的标签
            foreach (TextMesh tm in Labels)
            {
                if (tm == null) continue;
                if (tm.gameObject.activeInHierarchy) tm.transform.rotation = rot;
            }
            Bounds frameB = GetBounds(rootsToShow);
            Debug.Log("[ScaleCompare] Render " + file + " size=" + w + "x" + h + " bounds=" + frameB.size);
            FrameOrtho(cam, frameB, rot, (float)w / h, margin);

            RenderTexture rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 4;
            rt.Create();
            cam.targetTexture = rt;
            try
            {
                RenderPipeline.StandardRequest req = new RenderPipeline.StandardRequest();
                req.destination = rt;
                RenderPipeline.SubmitRenderRequest(cam, req);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ScaleCompare] SubmitRenderRequest failed, fallback to Camera.Render: " + e.Message);
                cam.Render();
            }
            RenderTexture.active = rt;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            byte[] png = tex.EncodeToPNG();
            string full = Path.Combine(ShotsFolder, file);
            Directory.CreateDirectory(ShotsFolder);
            File.WriteAllBytes(full, png);
            RenderTexture.active = null;
            cam.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
            Debug.Log("[ScaleCompare] Saved " + full + " (" + png.Length + " bytes)");
        }

        [MenuItem("Tools/屿见/生成建筑真实比例对比场景")]
        public static void Build()
        {
            Directory.CreateDirectory("Assets/Editor");
            Directory.CreateDirectory(MatFolder);
            Directory.CreateDirectory(ShotsFolder);
            AssetDatabase.Refresh();

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Labels.Clear();
            RowRoots.Clear();

            // 场景环境
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.72f, 0.78f, 0.85f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.60f, 0.65f);
            RenderSettings.ambientGroundColor = new Color(0.35f, 0.34f, 0.32f);
            RenderSettings.fog = false;

            Color skyColor = new Color(0.60f, 0.72f, 0.82f, 1f);
            Color labelColor = new Color(0.07f, 0.11f, 0.17f, 1f);

            // 材质
            Material groundMat = CreateLitMaterial("ScaleCompare_Ground", MatFolder + "/ScaleCompare_Ground.mat", new Color(0.80f, 0.79f, 0.75f, 1f), null);
            Material gridMat = CreateLitMaterial("ScaleCompare_Grid", MatFolder + "/ScaleCompare_Grid.mat", new Color(0.45f, 0.48f, 0.50f, 1f), null);
            Material humanMat = CreateLitMaterial("ScaleCompare_Human", MatFolder + "/ScaleCompare_Human.mat", new Color(0.16f, 0.42f, 0.72f, 1f), null);

            // 地面与网格
            GameObject env = new GameObject("Environment");
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            UnityEngine.Object.DestroyImmediate(ground.GetComponent<Collider>());
            ground.transform.SetParent(env.transform, false);
            ground.transform.position = new Vector3(0f, 0f, -30f);
            ground.transform.localScale = new Vector3(45f, 1f, 12f); // 450m x 120m
            ground.GetComponent<MeshRenderer>().sharedMaterial = groundMat;

            GameObject gridRoot = new GameObject("Grid_5m");
            gridRoot.transform.SetParent(env.transform, false);
            for (int x = -130; x <= 130; x += 5)
            {
                GameObject line = GameObject.CreatePrimitive(PrimitiveType.Cube);
                line.name = "GridX_" + x;
                UnityEngine.Object.DestroyImmediate(line.GetComponent<Collider>());
                line.transform.SetParent(gridRoot.transform, false);
                bool major = (x % 10 == 0);
                line.transform.localScale = new Vector3(major ? 0.16f : 0.07f, 0.03f, 120f);
                line.transform.position = new Vector3(x, 0.02f, -30f);
                line.GetComponent<MeshRenderer>().sharedMaterial = gridMat;
            }
            for (int z = -75; z <= 25; z += 5)
            {
                GameObject line = GameObject.CreatePrimitive(PrimitiveType.Cube);
                line.name = "GridZ_" + z;
                UnityEngine.Object.DestroyImmediate(line.GetComponent<Collider>());
                line.transform.SetParent(gridRoot.transform, false);
                bool major = (z % 10 == 0);
                line.transform.localScale = new Vector3(260f, 0.03f, major ? 0.16f : 0.07f);
                line.transform.position = new Vector3(0f, 0.02f, z);
                line.GetComponent<MeshRenderer>().sharedMaterial = gridMat;
            }

            // 灯光
            GameObject lightGo = new GameObject("Sun");
            Light sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.90f, 1f);
            sun.intensity = 1.45f;
            sun.shadows = LightShadows.None;
            lightGo.transform.rotation = Quaternion.Euler(46f, -35f, 0f);

            // 相机
            GameObject camGo = new GameObject("CompareCamera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = skyColor;
            cam.orthographic = true;
            cam.allowHDR = false;
            cam.allowMSAA = true;
            UniversalAdditionalCameraData camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = false;
            camData.antialiasing = AntialiasingMode.None;

            // 两个展示排：后排大地标、前排中小建筑
            GameObject rowA = new GameObject("Row_A_Landmarks");
            GameObject rowB = new GameObject("Row_B_Garden_Pavilions");
            RowRoots.Add(rowA);
            RowRoots.Add(rowB);

            // 后排顺序：八卦楼、海天堂构、眉寿堂、十二洞天、壬秋阁
            string[] rowANames = new string[] { "Fengqing", "Haitian", "Shuzhuang_06", "Shuzhuang_05", "Shuzhuang_07" };
            // 前排顺序：石桥置石、渡月亭、招凉亭、真率亭、千波亭
            string[] rowBNames = new string[] { "Shuzhuang_01", "Shuzhuang_04", "Shuzhuang_08", "Shuzhuang_03", "Shuzhuang_02" };

            int placed = 0;
            placed += PlaceRow(rowANames, rowA, 8f, 0f, 2.6f, labelColor, humanMat);
            placed += PlaceRow(rowBNames, rowB, 5f, -38f, 1.45f, labelColor, humanMat);
            Debug.Log("[ScaleCompare] Placed buildings: " + placed);

            // 保存场景和资产
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            bool saved = EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[ScaleCompare] Scene saved=" + saved + " path=" + ScenePath);

            // 截图 1：后排大地标正视
            rowA.SetActive(true);
            rowB.SetActive(false);
            RenderShot(cam, new GameObject[] { rowA }, 2560, 1100, "01_大地标正立面.png", Quaternion.Euler(0f, 180f, 0f), 2.5f);
            // 截图 2：前排园林亭榭正视
            rowA.SetActive(false);
            rowB.SetActive(true);
            RenderShot(cam, new GameObject[] { rowB }, 2560, 1000, "02_园林亭榭正立面.png", Quaternion.Euler(0f, 180f, 0f), 1.2f);
            // 截图 3：全部建筑斜俯视
            rowA.SetActive(true);
            rowB.SetActive(true);
            RenderShot(cam, RowRoots, 2560, 1440, "03_全部建筑斜俯视.png", Quaternion.Euler(24f, 205f, 0f), 3.0f);
            // 第 4 张暂不输出：前后两排在一张正视图中会互相遮挡，分层图（01/02）+ 斜俯视（03）更清晰。

            // 复位相机到斜俯视并保存场景最终状态
            foreach (TextMesh tm in Labels) { if (tm != null) tm.transform.rotation = cam.transform.rotation; }
            rowA.SetActive(true);
            rowB.SetActive(true);
            FrameOrtho(cam, GetBounds(RowRoots), Quaternion.Euler(24f, 205f, 0f), 16f / 9f, 3f);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath);

            // 把对比场景加入 Build Settings（排在 SampleScene 之后）
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            bool exists = false;
            foreach (EditorBuildSettingsScene s in scenes)
            {
                if (s.path == ScenePath) { exists = true; break; }
            }
            if (!exists) scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();

            WriteDoc();
            Debug.Log("[ScaleCompare] DONE");
        }

        private static int PlaceRow(string[] names, GameObject rowRoot, float gap, float z, float labelHeight, Color labelColor, Material humanMat)
        {
            List<Item> rowItems = new List<Item>();
            foreach (string n in names)
            {
                foreach (Item it in Items) if (it.name == n) rowItems.Add(it);
            }
            float totalW = 0f;
            for (int i = 0; i < rowItems.Count; i++) totalW += rowItems[i].width;
            totalW += gap * (rowItems.Count - 1);
            float x = -totalW * 0.5f;

            foreach (Item it in rowItems)
            {
                string fbxPath = ModelsRoot + "/" + it.folder + "/" + it.folder + ".fbx";
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                if (prefab == null)
                {
                    Debug.LogError("[ScaleCompare] Missing model: " + fbxPath);
                    throw new Exception("Missing model: " + fbxPath);
                }
                string baseTexPath = ModelsRoot + "/" + it.folder + "/textures/basecolor.png";
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(baseTexPath);
                Material mat = CreateLitMaterial("ScaleCompare_" + it.name, MatFolder + "/ScaleCompare_" + it.name + ".mat", Color.white, tex);

                GameObject wrapper = new GameObject("Building_" + it.name);
                wrapper.transform.SetParent(rowRoot.transform, false);
                GameObject model = PrefabUtility.InstantiatePrefab(prefab, wrapper.transform) as GameObject;
                if (model == null)
                {
                    Debug.LogError("[ScaleCompare] Could not instantiate: " + fbxPath);
                    throw new Exception("Could not instantiate: " + fbxPath);
                }
                model.name = it.folder + "_Model";
                model.transform.localPosition = Vector3.zero;

                MeshRenderer[] mrs = model.GetComponentsInChildren<MeshRenderer>(true);
                foreach (MeshRenderer mr in mrs)
                {
                    int n = mr.sharedMaterials != null ? mr.sharedMaterials.Length : 0;
                    if (n <= 0) n = 1;
                    Material[] mats = new Material[n];
                    for (int i = 0; i < n; i++) mats[i] = mat;
                    mr.sharedMaterials = mats;
                }
                // 关闭碰撞器（若有），避免编辑器内拖拽卡顿
                Collider[] cols = model.GetComponentsInChildren<Collider>(true);
                foreach (Collider c in cols) UnityEngine.Object.DestroyImmediate(c);

                Bounds b0 = GetBounds(model);
                Vector3 raw = b0.size;
                Debug.Log("[ScaleCompare] RAW " + it.name + " boundsSize=" + raw.ToString("F4") + " polys=" + CountTris(mrs) + " rot=" + model.transform.rotation.eulerAngles.ToString("F2"));
                if (raw.x < 1e-5f || raw.y < 1e-5f || raw.z < 1e-5f) throw new Exception("Zero bounds: " + it.name);
                Vector3 scale = new Vector3(it.width / raw.x, it.height / raw.y, it.depth / raw.z);
                wrapper.transform.localScale = scale;
                Bounds b1 = GetBounds(wrapper);
                float ax = x + it.width * 0.5f;
                wrapper.transform.position += new Vector3(ax - b1.center.x, -b1.min.y, z - b1.center.z);
                Bounds b = GetBounds(wrapper);
                Debug.Log("[ScaleCompare] FIT " + it.name + " scale=" + wrapper.transform.localScale.ToString("F3") + " finalSize(W,H,D)=" + b.size.x.ToString("F2") + "," + b.size.y.ToString("F2") + "," + b.size.z.ToString("F2"));

                // 标签：悬浮在建筑上方，拍摄时始终朝向镜头
                string text = it.label + "\n" + it.width.ToString("0.#") + "m W  x  " + it.depth.ToString("0.#") + "m D  x  " + it.height.ToString("0.#") + "m H  [" + it.basis + "]";
                AddLabel(rowRoot, text, new Vector3(ax, b.max.y + 1.6f * (labelHeight / 2.2f) + labelHeight * 0.5f, z), labelHeight, labelColor);

                // 1.7m 人形比例尺
                Vector3 hp = new Vector3(b.max.x - 0.4f, 0f, b.min.z - 0.9f);
                CreateHuman(rowRoot.transform, hp, humanMat);

                x += it.width + gap;
            }
            return rowItems.Count;
        }

        private static int CountTris(MeshRenderer[] mrs)
        {
            int total = 0;
            foreach (MeshRenderer mr in mrs)
            {
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) total += (int)(mf.sharedMesh.GetIndexCount(0) / 3);
            }
            return total;
        }

        private static void WriteDoc()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# 屿见 · 建筑现实尺寸与 Unity 比例对照");
            sb.AppendLine();
            sb.AppendLine("生成时间：2026-12-18。目标：让 3D 建筑与真实世界的相对体量对应，而不是全部同大同小。");
            sb.AppendLine();
            sb.AppendLine("## 方法");
            sb.AppendLine();
            sb.AppendLine("- 将每件 FBX 导入 Unity，在场景根物体上用逐轴缩放 `scale = 目标尺寸 / 模型原始渲染包围盒尺寸`，使最终世界尺寸等于下表目标值（宽 X、高 Y、深 Z）。");
            sb.AppendLine("- 尺寸以米为单位。建筑底部贴地（y=0），并放置 1.7m 蓝色胶囊作为人形比例尺。");
            sb.AppendLine("- 带有**公开实测/官方数据**的：八卦楼（官方数据）、海天堂构中楼（建筑面积官方，长宽按模型比例推算，高度估算）、十二洞天（占地面积公开，长宽按模型比例推算，高度估算）。");
            sb.AppendLine("- 其余亭榭/厅堂/桥段暂无公开实测长宽，按园林建筑常见开间/亭径与现场照片人尺度估算；在场景标签里标注 `EST`（估算）或中文“估算”。后续查到测绘数据时只需改 `Assets/Editor/BuildingScaleComparison.cs` 的 `Items` 表重跑菜单即可。");
            sb.AppendLine();
            sb.AppendLine("## 比例对照表");
            sb.AppendLine();
            sb.AppendLine("| 场景标签 | 资产 | 现实对象 | 目标宽×深×高 (m) | 依据 | 说明 |");
            sb.AppendLine("|---|---|---|---|---|---|");
            foreach (Item it in Items)
            {
                sb.AppendLine("| " + it.label + " | " + it.name + " | " + it.note + " | " + it.width.ToString("0.#") + " × " + it.depth.ToString("0.#") + " × " + it.height.ToString("0.#") + " | " + it.basis + " | |");
            }
            sb.AppendLine();
            sb.AppendLine("## 主要来源");
            sb.AppendLine();
            sb.AppendLine("- 八卦楼：厦门市政府/央视 2021-07-28《鼓浪屿地标八卦楼8月1日启动全面修缮》— 院落面积 10880㎡，主楼建筑面积约 5789㎡（另一说约 6300㎡），附楼约 1000㎡，体量和高度均为鼓浪屿别墅之最。鼓浪屿文旅音频导览（audio.glysyw.com《八卦楼》）— 占地 11000㎡、面宽 53.5m、进深 33m、高 26.6m。腾讯新闻 2024-09-26 引厦门日报：面宽 53.3m、进深 33m、高 26.6m、主楼建筑面积约 6300㎡。");
            sb.AppendLine("  - http://gly.xm.gov.cn/zwgk/gzdt/202107/t20210728_2570533.htm");
            sb.AppendLine("  - http://audio.glysyw.com:823/cn/bglgxl43h.html");
            sb.AppendLine("  - https://news.qq.com/rain/a/20240926A03D7N00");
            sb.AppendLine("- 海天堂构：总占地 6500㎡，门楼与五座建筑群，中楼建筑面积 1400㎡、两层、矩形平面（鼓浪屿官方遗产网/申遗资料）。");
            sb.AppendLine("  - https://www.glysyw.com/html/yczs/ycjz/2016/0314/2404.html");
            sb.AppendLine("  - https://m.sohu.com/a/155769971_369160/");
            sb.AppendLine("- 菽庄花园：总面积 20328㎡，水域 3352㎡，建筑物 2451㎡；藏海五景（眉寿堂、壬秋阁、真率亭、四十四桥、招凉亭）与补山五景（顽石山房、十二洞天、亦爱吾庐、听潮楼、小兰亭）。");
            sb.AppendLine("  - https://wapbaike.baidu.com/item/%E8%8F%BD%E5%BA%84%E8%8A%B1%E5%9B%AD");
            sb.AppendLine("- 四十四桥：浅海曲桥全长 100 多米，桥上有枕流石、观鱼台、渡月亭、千波亭、招凉亭。");
            sb.AppendLine("  - https://m.xm.bendibao.com/tour/48586.shtm");
            sb.AppendLine("- 十二洞天：假山溶洞景观，占地约 300㎡，十二个大小不一石洞相连。");
            sb.AppendLine("  - https://www.loongwander.com/zh-CN/article/shuzhuang-garden");
            sb.AppendLine("- 真率亭似菱形、千波亭为正方形、招凉亭为折扇形、渡月亭为半月形、眉寿堂为园主宴客之所、壬秋阁建于壬戌之秋、重檐歇山顶、东西两拱门。");
            sb.AppendLine("  - https://wapbaike.baidu.com/item/%E8%8F%BD%E5%BA%84%E8%8A%B1%E5%9B%AD");
            sb.AppendLine("  - https://www.xm.gov.cn/zjxm/mnwh/jzts/201111/t20111123_439607.htm");
            sb.AppendLine("  - https://mp.weixin.qq.com/s/7Md369IOjSE73YDbobbQdw");
            sb.AppendLine();
            sb.AppendLine("## Unity 场景与截图");
            sb.AppendLine();
            sb.AppendLine("- 场景：`Assets/Scenes/BuildingScaleComparison.unity`");
            sb.AppendLine("- 菜单：`Tools/屿见/生成建筑真实比例对比场景`（修改 `Assets/Editor/BuildingScaleComparison.cs` 里的 `Items` 目标尺寸后可重新生成）");
            sb.AppendLine("- 截图：`Docs/比例对比/`");
            sb.AppendLine("  - `01_大地标正立面.png`：八卦楼、海天堂构、眉寿堂、十二洞天、壬秋阁");
            sb.AppendLine("  - `02_园林亭榭正立面.png`：石桥置石、渡月亭、招凉亭、真率亭、千波亭");
            sb.AppendLine("  - `03_全部建筑斜俯视.png`：全部 10 件（含 5m 地面网格、1.7m 人形比例尺）");
            File.WriteAllText(DocPath, sb.ToString(), new UTF8Encoding(false));
            Debug.Log("[ScaleCompare] Doc written: " + DocPath);
        }

        public static void BuildFromCommandLine()
        {
            try
            {
                Build();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[ScaleCompare] FAILED: " + e);
                EditorApplication.Exit(1);
            }
        }
    }
}
