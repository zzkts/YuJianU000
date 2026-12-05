using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Yujian.Prototype;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 在**编辑期**把整条小船建出来：真实材质资产 + 真实场景物体 + 挂好的脚本（2026-12-05）。
    ///
    /// 和之前那套运行时代码建模的根本区别：
    ///   · 之前的 `PrototypeBoatDeckGear.Build()` 是运行时 `new GameObject` + `CreatePrimitive`，
    ///     退出 Play 全部消失，Inspector 里没有实例，模型也不能手动改。
    ///   · 这里生成的是**存进 .unity 的物体**和**存进 .mat 的材质**。
    ///     退出 Play 依然在，能直接拖、能改 Transform、能在 Inspector 调脚本参数。
    ///   · 脚本只负责驱动（摇杆跟着 WASD 倾斜、转杆跟着鼠标转），不再负责建模。
    ///
    /// 用法：菜单「屿见/原型/开船战斗/③ 生成小船模型（编辑期实体）」。
    /// 重复执行会先删掉旧的 Boat 再重建，不会产生两份。
    /// </summary>
    public static class BoatModelBuilder
    {
        private const string MenuPath = "屿见/原型/开船战斗/③ 生成小船模型（编辑期实体）";
        private const string MaterialFolder = "Assets/Materials/Prototype";
        private const string BoatName = "Boat";

        [MenuItem(MenuPath, false, 562)]
        public static void BuildFromMenu()
        {
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("小船模型",
                    "请先退出 Play Mode。运行期建的物体不会被保存。", "知道了");
                return;
            }

            if (Build())
            {
                EditorUtility.DisplayDialog("小船模型",
                    "已生成：\n\n" +
                    "· Boat（船体 4 件）\n· LeftStick（摇杆 4 件）\n· Launcher（发射器 6 件）\n" +
                    "· 4 个材质资产在 Assets/Materials/Prototype\n\n" +
                    "选中 Boat 可以看到全部零件，脚本挂在它上面。\n" +
                    "场景已保存。", "好");
            }
        }

        /// <summary>
        /// 强制重建。**会删掉现有的 Boat 以及你在它上面手调过的全部位置和旋转。**
        /// 只在「模型结构本身要换」时用；平时想调位置，直接在 Hierarchy 里拖就行，
        /// 脚本不会覆盖你调过的东西。
        /// </summary>
        [MenuItem("屿见/原型/开船战斗/④ 强制重建小船模型（会抹掉手调）", false, 563)]
        public static void RebuildFromMenu()
        {
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("小船模型",
                    "请先退出 Play Mode。", "知道了");
                return;
            }

            if (!EditorUtility.DisplayDialog("强制重建",
                "会删掉现有的 Boat 和它的全部零件，包括你手调过的位置、旋转、材质。\n\n" +
                "确定要重建吗？", "重建", "取消"))
            {
                return;
            }

            if (Build(forceRebuild: true))
            {
                EditorUtility.DisplayDialog("小船模型",
                    "已重建。场景已保存。", "好");
            }
        }

        /// <summary>
        /// 建船。返回是否真的建了（场景不对 / 已在 Play / 已有船且未强制时返回 false）。
        /// 供自动执行和菜单共用，两边走同一条路径，不会出现「菜单能用、自动那条不行」。
        /// </summary>
        /// <param name="forceRebuild">
        /// true = 删掉现有的 Boat 重建。**会抹掉你手调过的所有位置和旋转**，只在确实要重来一次时用。
        /// </param>
        public static bool Build(bool forceRebuild = false)
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling)
            {
                return false;
            }

            Scene scene = SceneManager.GetActiveScene();

            if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
            {
                return false;
            }

            // 场景里必须已经有战斗原型，否则建出来的船没有东西驱动它
            PrototypeBoatCombat combat = Object.FindFirstObjectByType<PrototypeBoatCombat>(
                FindObjectsInactive.Include);

            if (combat == null)
            {
                return false;
            }

            // 已有船：默认**不重建**。模型是场景实体，位置和旋转都是你手调的，
            // 重跑一次就全没了——那种「改完又变回去」的事最让人崩溃。
            Transform existing = combat.transform.Find(BoatName);

            if (existing != null)
            {
                if (!forceRebuild)
                {
                    Selection.activeGameObject = existing.gameObject;
                    EditorGUIUtility.PingObject(existing.gameObject);

                    Debug.Log("[BoatModel] 场景里已经有 Boat，没有重建（保护你手调过的位置）。" +
                              "真要重来请用菜单「④ 强制重建小船模型」。", existing);

                    return false;
                }

                Object.DestroyImmediate(existing.gameObject);
            }

            Material hullMaterial = GetOrCreateMaterial("BoatHull", new Color(0.34f, 0.23f, 0.16f));
            Material deckMaterial = GetOrCreateMaterial("BoatDeck", new Color(0.58f, 0.44f, 0.29f));
            Material metalMaterial = GetOrCreateMaterial("BoatMetal", new Color(0.30f, 0.33f, 0.38f));
            Material goldMaterial = GetOrCreateMaterial("BoatGold", new Color(0.92f, 0.78f, 0.42f));

            GameObject boatObject = new GameObject(BoatName);
            boatObject.transform.SetParent(combat.transform, false);
            boatObject.transform.localPosition = Vector3.zero;
            boatObject.transform.localRotation = Quaternion.identity;

            Transform boat = boatObject.transform;

            // ---- 船体 ----
            CreateBox(boat, "Hull", new Vector3(0f, 0f, 0.4f), new Vector3(2.6f, 1.1f, 6.6f), hullMaterial);
            CreateBox(boat, "Deck", new Vector3(0f, 0.58f, 0.4f), new Vector3(2.3f, 0.12f, 6.0f), deckMaterial);
            CreateBox(boat, "Bow", new Vector3(0f, 0.1f, 3.7f), new Vector3(1.9f, 0.9f, 1.9f), hullMaterial,
                new Vector3(0f, 45f, 0f));
            CreateBox(boat, "Stern", new Vector3(0f, 0.35f, -3.0f), new Vector3(2.2f, 0.8f, 0.9f), deckMaterial);

            // ---- 左侧摇杆 ----
            Transform stickRoot = CreateEmpty(boat, "LeftStick", new Vector3(-0.78f, 0.64f, 1.5f));

            CreateCylinder(stickRoot, "BasePlate", new Vector3(0f, 0.03f, 0f),
                new Vector3(0.44f, 0.03f, 0.44f), metalMaterial);
            CreateBox(stickRoot, "Guard", new Vector3(0f, 0.02f, -0.22f),
                new Vector3(0.42f, 0.10f, 0.10f), metalMaterial);

            Transform stickPivot = CreateEmpty(stickRoot, "StickPivot", new Vector3(0f, 0.06f, 0f));

            CreateCylinder(stickPivot, "Shaft", new Vector3(0f, 0.26f, 0f),
                new Vector3(0.09f, 0.26f, 0.09f), metalMaterial);
            CreateSphere(stickPivot, "Knob", new Vector3(0f, 0.52f, 0f),
                Vector3.one * 0.13f, goldMaterial);

            // ---- 右侧发射器 ----
            Transform launcherRoot = CreateEmpty(boat, "Launcher", new Vector3(0.78f, 0.64f, 1.5f));

            CreateBox(launcherRoot, "Body", new Vector3(0f, 0.2f, 0f),
                new Vector3(0.44f, 0.40f, 0.72f), metalMaterial);
            CreateCylinder(launcherRoot, "Nozzle", new Vector3(0f, 0.2f, 0.41f),
                new Vector3(0.16f, 0.09f, 0.16f), goldMaterial, new Vector3(90f, 0f, 0f));

            Transform muzzle = CreateEmpty(launcherRoot, "Muzzle", new Vector3(0f, 0.2f, 0.5f));

            Transform crankPivot = CreateEmpty(launcherRoot, "CrankPivot",
                new Vector3(-0.50f, 0.35f, 0f));

            // 转杆的轴沿 X（左右横置）：枢轴绕 X 转，把手在竖直平面里前后翻。
            // 中间用 (0,0,90) 就是把 Cylinder 从默认的 Y 轴掰到 X 轴。
            CreateCylinder(crankPivot, "Axle", Vector3.zero,
                new Vector3(0.10f, 0.10f, 0.10f), metalMaterial, new Vector3(0f, 0f, 90f));
            CreateBox(crankPivot, "Arm", new Vector3(0f, 0.13f, 0f),
                new Vector3(0.035f, 0.26f, 0.035f), metalMaterial);
            CreateCylinder(crankPivot, "Grip", new Vector3(0f, 0.26f, 0.03f),
                new Vector3(0.075f, 0.06f, 0.075f), goldMaterial);

            // ---- 把引用拖给脚本 ----
            PrototypeBoatDeckGear gear = combat.GetComponent<PrototypeBoatDeckGear>();

            if (gear == null)
            {
                gear = combat.gameObject.AddComponent<PrototypeBoatDeckGear>();
            }

            SerializedObject serialized = new SerializedObject(gear);
            serialized.FindProperty("boatRoot").objectReferenceValue = boat;
            serialized.FindProperty("stickPivot").objectReferenceValue = stickPivot;
            serialized.FindProperty("crankPivot").objectReferenceValue = crankPivot;
            serialized.FindProperty("launcherMuzzle").objectReferenceValue = muzzle;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            // ---- 让战斗主类认识这条船 ----
            SerializedObject combatSerialized = new SerializedObject(combat);
            SerializedProperty boatProperty = combatSerialized.FindProperty("boatOverride");

            if (boatProperty != null)
            {
                boatProperty.objectReferenceValue = boat;
                combatSerialized.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log($"[BoatModel] 已在 {scene.name} 生成小船模型（船体 4 + 摇杆 4 + 发射器 6），场景已保存。", boatObject);
            return true;
        }

        // ---------------- 建模工具 ----------------

        private static Transform CreateEmpty(Transform parent, string name, Vector3 localPosition)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            return go.transform;
        }

        private static GameObject CreateBox(Transform parent, string name, Vector3 localPosition,
            Vector3 localScale, Material material, Vector3? euler = null)
        {
            return CreatePrimitive(parent, name, PrimitiveType.Cube, localPosition, localScale, material, euler);
        }

        private static GameObject CreateCylinder(Transform parent, string name, Vector3 localPosition,
            Vector3 localScale, Material material, Vector3? euler = null)
        {
            return CreatePrimitive(parent, name, PrimitiveType.Cylinder, localPosition, localScale, material, euler);
        }

        private static GameObject CreateSphere(Transform parent, string name, Vector3 localPosition,
            Vector3 localScale, Material material)
        {
            return CreatePrimitive(parent, name, PrimitiveType.Sphere, localPosition, localScale, material, null);
        }

        private static GameObject CreatePrimitive(Transform parent, string name, PrimitiveType type,
            Vector3 localPosition, Vector3 localScale, Material material, Vector3? euler)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localScale;

            if (euler.HasValue)
            {
                go.transform.localRotation = Quaternion.Euler(euler.Value);
            }

            // 船与设备都不该挡住钩爪射线：放到 Ignore Raycast 层
            int ignoreLayer = LayerMask.NameToLayer("Ignore Raycast");

            if (ignoreLayer >= 0)
            {
                go.layer = ignoreLayer;
            }

            // 设备零件不要碰撞体；船体保留碰撞体（船要是实体）
            bool keepCollider = name == "Hull";

            Collider collider = go.GetComponent<Collider>();

            if (collider != null && !keepCollider)
            {
                Object.DestroyImmediate(collider);
            }

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();

            if (renderer != null && material != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            return go;
        }

        /// <summary>取或建一个纯色 URP Lit 材质。已经存在就直接复用，不重复造资产。</summary>
        private static Material GetOrCreateMaterial(string name, Color color)
        {
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
            {
                Directory.CreateDirectory(MaterialFolder);
                AssetDatabase.Refresh();
            }

            string path = $"{MaterialFolder}/{name}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);

            if (existing != null)
            {
                existing.color = color;
                EditorUtility.SetDirty(existing);
                return existing;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");

            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }

            if (shader == null)
            {
                Debug.LogWarning("[BoatModel] 找不到 URP Lit / Standard 着色器，材质会是默认粉色。");
                return null;
            }

            Material material = new Material(shader)
            {
                name = name,
                color = color,
            };

            AssetDatabase.CreateAsset(material, path);
            AssetDatabase.SaveAssets();

            return material;
        }
    }
}
