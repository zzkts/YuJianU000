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

            if (!RequireTestScene("小船模型"))
            {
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
        /// 放一个海战出口：船开进港口 3 米内停 3 秒就撤回岛屿建筑系统。
        /// 有港口物体时放在港口上，否则退回海岛角落。
        ///
        /// 位置按 <see cref="Yujian.Island.IslandDefinition.BuildableCenter"/> 推：
        /// 可建造区是中心 ±44 米，取右前角再往外 8 米落在水面上（岛体本身不能开船）。
        /// 建完可以自由拖动 —— 这只是个起点建议。
        /// </summary>
        [MenuItem("屿见/原型/开船战斗/⑤ 创建海战出口（港口）", false, 564)]
        public static void CreateExitGate()
        {
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("海战出口", "请先退出 Play Mode。", "知道了");
                return;
            }

            if (!RequireTestScene("海战出口"))
            {
                return;
            }

            Scene scene = SceneManager.GetActiveScene();

            if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
            {
                return;
            }

            Yujian.Island.IslandDefinition island =
                Object.FindFirstObjectByType<Yujian.Island.IslandDefinition>(FindObjectsInactive.Include);

            Vector3 center = island != null ? island.BuildableCenter : Vector3.zero;
            float waterY = island != null ? island.WaterLevel : -1.4f;

            // 有港口就放在港口上（判定中心默认跟随港口），没有才退回右前角：
            // 可建造区是 ±44，再往外 8 米，避免落在岛体里开不进去
            Yujian.Prototype.PrototypePortEntrance port =
                Object.FindFirstObjectByType<Yujian.Prototype.PrototypePortEntrance>(FindObjectsInactive.Include);

            Vector3 position = port != null
                ? port.transform.position
                : center + new Vector3(52f, 0f, -52f);

            position.y = waterY;

            Transform existing = null;
            PrototypeBattleExitGate[] gates = Object.FindObjectsByType<PrototypeBattleExitGate>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            if (gates.Length > 0)
            {
                existing = gates[0].transform;
                Selection.activeGameObject = existing.gameObject;
                EditorGUIUtility.PingObject(existing.gameObject);

                Debug.Log("[BattleExit] 场景里已经有出口，已选中，没有重复创建。", existing);
                return;
            }

            GameObject gateObject = new GameObject("BattleExitGate");
            gateObject.transform.position = position;
            gateObject.AddComponent<PrototypeBattleExitGate>();

            Undo.RegisterCreatedObjectUndo(gateObject, "Create Battle Exit Gate");

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Selection.activeGameObject = gateObject;

            Debug.Log($"[BattleExit] 已在 {position} 创建出口（半径 3 米 / 停留 3 秒）。" +
                      "判定中心默认跟随港口；想用这个物体自己的位置，把 Anchor To Port 关掉。" + " Scene 视图里能看到判定球。", gateObject);
        }

        /// <summary>
        /// 在港口旁边创建一个「工作间」实体：岛屿阶段点它打开钩爪配置 / 强化面板。
        /// 名字固定为「工作间」，因为需求里就是这么指的。
        /// </summary>
        [MenuItem("屿见/原型/开船战斗/⑨ 创建工作间", false, 567)]
        public static void CreateWorkbench()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("工作间", "请先退出 Play Mode。", "知道了");
                return;
            }

            if (!RequireTestScene("工作间"))
            {
                return;
            }

            Scene scene = SceneManager.GetActiveScene();

            if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
            {
                return;
            }

            PrototypeGrappleWorkbench existing = Object.FindFirstObjectByType<PrototypeGrappleWorkbench>(
                FindObjectsInactive.Include);

            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                EditorGUIUtility.PingObject(existing.gameObject);
                Debug.Log("[Workbench] 场景里已经有工作间，已选中，没有重复创建。", existing);
                return;
            }

            Yujian.Prototype.PrototypePortEntrance port =
                Object.FindFirstObjectByType<Yujian.Prototype.PrototypePortEntrance>(FindObjectsInactive.Include);

            Yujian.Island.IslandDefinition island =
                Object.FindFirstObjectByType<Yujian.Island.IslandDefinition>(FindObjectsInactive.Include);

            Vector3 position = port != null
                ? port.transform.position + new Vector3(6f, 0f, 6f)
                : (island != null ? island.BuildableCenter : Vector3.zero) + new Vector3(40f, 0f, -40f);

            position.y = (island != null ? island.WaterLevel : -1.4f) + 1.2f;

            GameObject workbench = GameObject.CreatePrimitive(PrimitiveType.Cube);
            workbench.name = "工作间";
            workbench.transform.position = position;
            workbench.transform.localScale = new Vector3(2.4f, 2.4f, 2.4f);

            MeshRenderer workbenchRenderer = workbench.GetComponent<MeshRenderer>();

            if (workbenchRenderer != null)
            {
                workbenchRenderer.sharedMaterial =
                    Yujian.Prototype.PrototypeBoatMaterials.CreateLit(new Color(0.55f, 0.42f, 0.28f), "Workbench");
            }

            workbench.AddComponent<Yujian.Prototype.PrototypeGrappleWorkbench>();

            Undo.RegisterCreatedObjectUndo(workbench, "Create Workbench");
            EditorSceneManager.MarkSceneDirty(scene);

            Selection.activeGameObject = workbench;

            Debug.Log("[Workbench] 已创建工作间。它自带 BoxCollider（点击判定靠它），" +
                      "可以直接拖动摆位置；岛屿阶段鼠标点击即打开钩爪配置 / 强化面板。", workbench);
        }

        /// <summary>
        /// 给**选中的港口物体**挂上入口脚本。
        ///
        /// 会自动补一个 BoxCollider（按模型包围盒撑开）——没有碰撞体射线就打不到，
        /// 表现是「点港口完全没反应」，而且不会报任何错，最难查。
        /// </summary>
        [MenuItem("屿见/原型/开船战斗/⑥ 给选中物体挂港口入口", false, 566)]
        public static void AttachPortEntrance()
        {
            if (!RequireTestScene("港口入口"))
            {
                return;
            }

            GameObject selected = Selection.activeGameObject;

            if (selected == null)
            {
                EditorUtility.DisplayDialog("港口入口",
                    "先在 Hierarchy 里选中你做好的港口物体，再点这个菜单。", "知道了");
                return;
            }

            if (selected.GetComponent<PrototypePortEntrance>() != null)
            {
                EditorUtility.DisplayDialog("港口入口",
                    $"「{selected.name}」已经有港口入口脚本了。", "好");
                return;
            }

            // 没碰撞体就补一个：射线打不到它，点击永远没反应
            if (selected.GetComponent<Collider>() == null &&
                selected.GetComponentInChildren<Collider>() == null)
            {
                BoxCollider box = Undo.AddComponent<BoxCollider>(selected);
                Renderer[] childRenderers = selected.GetComponentsInChildren<Renderer>();

                if (childRenderers.Length > 0)
                {
                    Bounds bounds = childRenderers[0].bounds;

                    for (int i = 1; i < childRenderers.Length; i++)
                    {
                        bounds.Encapsulate(childRenderers[i].bounds);
                    }

                    // 世界包围盒转成局部，才能正确填进 BoxCollider
                    box.center = selected.transform.InverseTransformPoint(bounds.center);
                    box.size = bounds.size;
                }

                Debug.Log($"[Port] 已给「{selected.name}」补了一个 BoxCollider（按模型包围盒）。", selected);
            }

            Undo.AddComponent<PrototypePortEntrance>(selected);

            Scene scene = selected.scene;

            if (!Application.isPlaying && scene.IsValid())
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }

            Selection.activeGameObject = selected;

            Debug.Log($"[Port] 已给「{selected.name}」挂上港口入口。进入方式：点它 → 切到清洁系统。", selected);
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

            if (!RequireTestScene("强制重建"))
            {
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
        /// 只允许在 Test 场景里搭建。
        /// 开船战斗是原型，脚本本身是全局的，但一旦在正式场景（GameScene）里搭起来，
        /// 退出 Play 后那些临时物体不会自动消失，等于污染了正式工程。
        /// </summary>
        private static bool RequireTestScene(string actionName)
        {
            Scene scene = SceneManager.GetActiveScene();

            if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
            {
                return false;
            }

            if (scene.name == "Test")
            {
                return true;
            }

            EditorUtility.DisplayDialog(actionName,
                $"当前场景是「{scene.name}」。\n\n" +
                "开船战斗属于原型内容，只允许在 Test 场景里搭建，\n" +
                "以免影响正式场景 GameScene。\n\n" +
                "请先打开 Assets/Scenes/Test.unity。", "知道了");

            return false;
        }

        /// <summary>
        /// 在岛前缘生成一个港口入口：平台 + 两根桩 + 碰撞体 + 入口脚本。
        /// 给「还没做港口物体」的情况一个能直接用的起点，位置在岛的 -Z 侧（船出发的那一侧）。
        /// </summary>
        [MenuItem("屿见/原型/开船战斗/⑦ 生成港口入口（Test 场景）", false, 567)]
        public static void CreatePortEntrance()
        {
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("港口入口", "请先退出 Play Mode。", "知道了");
                return;
            }

            if (!RequireTestScene("港口入口"))
            {
                return;
            }

            Scene scene = SceneManager.GetActiveScene();

            PrototypePortEntrance[] existing = Object.FindObjectsByType<PrototypePortEntrance>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            if (existing.Length > 0)
            {
                Selection.activeGameObject = existing[0].gameObject;
                EditorGUIUtility.PingObject(existing[0].gameObject);
                Debug.Log("[Port] 场景里已经有港口入口，已选中，没有重复生成。", existing[0]);
                return;
            }

            Yujian.Island.IslandDefinition island =
                Object.FindFirstObjectByType<Yujian.Island.IslandDefinition>(FindObjectsInactive.Include);

            Vector3 center = island != null ? island.BuildableCenter : Vector3.zero;
            float waterY = island != null ? island.WaterLevel : -1.4f;

            // 岛前缘（-Z 侧，船出发的方向）再往外一点，玩家一进场就看得见
            GameObject root = new GameObject("PortEntrance");
            root.transform.position = center + new Vector3(0f, waterY, -54f);

            Material deckMaterial = GetOrCreateMaterial("BoatDeck", new Color(0.58f, 0.44f, 0.29f));
            Material hullMaterial = GetOrCreateMaterial("BoatHull", new Color(0.34f, 0.23f, 0.16f));

            // 平台
            GameObject deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
            deck.name = "Deck";
            deck.transform.SetParent(root.transform, false);
            deck.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            deck.transform.localScale = new Vector3(5f, 0.5f, 7f);
            Paint(deck, deckMaterial, true);

            // 两根桩：让它看起来像个码头而不是一块板
            CreatePile(root.transform, "PileLeft", new Vector3(-2.2f, -0.9f, -2.8f), hullMaterial);
            CreatePile(root.transform, "PileRight", new Vector3(2.2f, -0.9f, -2.8f), hullMaterial);
            CreatePile(root.transform, "PileBackLeft", new Vector3(-2.2f, -0.9f, 2.8f), hullMaterial);
            CreatePile(root.transform, "PileBackRight", new Vector3(2.2f, -0.9f, 2.8f), hullMaterial);

            // 点击判定：平台整体一个 BoxCollider
            BoxCollider box = Undo.AddComponent<BoxCollider>(root);
            box.center = new Vector3(0f, 0.25f, 0f);
            box.size = new Vector3(5f, 0.5f, 7f);

            Undo.AddComponent<PrototypePortEntrance>(root);

            Undo.RegisterCreatedObjectUndo(root, "Create Port Entrance");

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Selection.activeGameObject = root;

            Debug.Log($"[Port] 已在 {root.transform.position} 生成港口入口（平台 5×7 + 4 根桩）。" +
                      "点它 → 进入清洁系统。位置可以自由拖动。", root);
        }

        private static void CreatePile(Transform parent, string name, Vector3 localPosition, Material material)
        {
            GameObject pile = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pile.name = name;
            pile.transform.SetParent(parent, false);
            pile.transform.localPosition = localPosition;
            pile.transform.localScale = new Vector3(0.35f, 0.9f, 0.35f);
            Paint(pile, material, false);
        }

        /// <summary>给零件刷材质。keepCollider 决定是否保留 Collider（平台要留，桩不用）。</summary>
        private static void Paint(GameObject part, Material material, bool keepCollider)
        {
            if (!keepCollider)
            {
                Collider collider = part.GetComponent<Collider>();

                if (collider != null)
                {
                    Object.DestroyImmediate(collider);
                }
            }

            int ignoreLayer = LayerMask.NameToLayer("Ignore Raycast");

            if (ignoreLayer >= 0)
            {
                part.layer = ignoreLayer;
            }

            MeshRenderer renderer = part.GetComponent<MeshRenderer>();

            if (renderer != null && material != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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
