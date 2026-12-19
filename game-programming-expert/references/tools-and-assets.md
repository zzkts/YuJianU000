# 工具链与资产管线

## 一、编辑器工具

**什么时候写编辑器工具**：同一件事要重复做三次以上、或需要保证序列化正确（手写 YAML 风险高）、或策划需要点一下就能改配置。

规则：
- 生成**编辑期实体**（真实 GameObject / 材质资产），不要运行时 `new`——运行时建的退出 Play 就没了、Inspector 里也没有实例可调
- 菜单路径：项目名/分类/动作，如「屿见/原型/开船战斗/① 开启」
- 生成前检查：是否已有、是否在执行期、场景对不对（**只允许在目标场景操作**，避免污染正式场景）
- 用 `Undo.RegisterCreatedObjectUndo` 支持撤销
- 生成后 `MarkSceneDirty` + `SaveScene`，并 `Selection.activeGameObject`
- 引用用 `SerializedObject` 自动拖好，别让用户手动拖
- **重复执行要幂等**：已有就选中并提示，不要重建把用户手动调过的位置/旋转冲掉

**运行时 vs 编辑期**：
- 要策划在 Inspector 里能看到 → 组件必须在编辑期挂在物体上（`RequireComponent` + 场景物体）
- 运行时 `AddComponent` 的组件没有 Inspector
- 如果模型/对象必须运行时生成，把可调参数放到「生成它的那个组件」上（例如敌人耐力配在 Combat 上）

## 二、资产导入：模型（FBX / OBJ）

### 排查顺序（「拖进去看不见」）

1. **Hierarchy 里有子物体吗？** 没有 → 没导入成功
2. **子物体的 MeshFilter 是 None 吗？** 是 → 网格没进来（导入设置/文件格式/连接）
3. **量包围盒**：0.001 米（太小）还是 100 米（太大）→ 缩放问题
4. **看不到外表只看到里面** → 面绕序反了（背面剔除），不是模型坏了

### 常见问题与处理

| 症状 | 原因 | 处理 |
|---|---|---|
| 拖出来什么都没有 | Unity 没导入网格（可能 FBX 是 ASCII 或不兼容格式） | 检查 MeshFilter；尝试转 OBJ（见下） |
| 模型小得像灰 | 建模软件按厘米导出，`useFileUnits=1` 自动 ×0.01 | `globalScale=100` 或 `import` 里 Scale Factor |
| 模型大得离谱 | 文件单位是米但被当厘米 | `globalScale=0.01` 或按包围盒归一化 |
| 只能看到里面 | 面绕序反了 | 反转三角形顶点顺序（或材质 `Cull Off` 临时救急） |
| 没有颜色/白模 | 材质没导入，或转换时丢了材质 | 补 MTL / 手动赋材质 |
| 发粉 | 材质 Shader 与渲染管线不匹配 | URP 项目改为 `Universal Render Pipeline/Lit` |
| 朝向不对（躺着） | 建模软件 Z-up / Y-up 差异 | 改导入的 Bake Axis Conversion 或手动转 |

### ASCII FBX 导入失败（Unity 6）

症状：数据完整（Vertices/PolygonVertexIndex/Connections 都在），但 Unity 只建一个空 GameObject，MeshFilter=0，改设置/强导都没用。

处理：写脚本把 ASCII FBX 最小子集转成 OBJ：
- 读 `Vertices: *N { a: ... }` 和 `PolygonVertexIndex: *M { a: ... }`
- 负索引 `~i`（按位取反）= 面的最后一项
- 读取 `LayerElementMaterial`（ByPolygon 索引）+ `Material` 的 `DiffuseColor` → 生成 MTL + `usemtl` 分组
- **按有向体积判断要不要反转面顺序**（不同模型可能反向不一致，不能一刀切）
- 缩放按包围盒归一化到目标尺寸

### 面的朝向：有向体积法

闭合网格：`V = Σ dot(p0, cross(p1, p2)) / 6`
- V > 0 → 法线朝外
- V < 0 → 朝内，反转所有三角面

不要用「面重心到模型中心的点积」——对扁平物体（鱼）会误判。

## 三、资产导入：贴图与材质

- 确认模型有没有 UV（`LayerElementUV`），没有 UV 的模型贴图贴不上
- lowpoly 风格可能用「材质分色」而不是贴图（多材质槽 + 纯色）——先确认，别盲目找贴图
- 贴图压缩：移动端带 alpha 的用 ASTC/ETC2；UI 用 RGBA
- 材质要共享（同材质才能合批），改颜色用 `MaterialPropertyBlock`

## 四、构建与版本

- 每次修改后编译验证（`dotnet build` / Unity 编译）；编辑器脚本与运行时程序集分开验证
- 资源文件一定保留 `.meta`（GUID 是引用真相源），不要手动删或改 GUID
- 场景文件是 YAML，手改要小心字段名（字段名必须与代码里一致，改错会被静默丢弃）
- 分支：小改动直接提交；大改先开分支；提交前看 `git status` 有没有临时文件
- 测试文件放 `Assets/Tests/Editor/`，EditMode 测试用 `[Test]`（NUnit）

## 五、场景与 UI 的工程底线

- **验证性/原型内容不能污染正式场景**：要么单独场景，要么编辑器菜单可一键还原，要么全部运行时生成（退出 Play 消失）
- 多场景项目：给自动改场景的菜单加「场景名检查」，不是目标场景就拒绝
- 全局状态（鼠标锁定、时间缩放、相机、UI）的每一次开启都要配一条还原路径
- 隐藏 UI 要记录「隐藏前的状态」，还原时回到原样，不能一律打开
