# 引擎与项目坑库（Unity 6 / URP 蒸馏）

来自真实项目「屿见」的踩坑记录。每条：症状 → 根因 → 解法。

## 一、生命周期与组件

| 症状 | 根因 | 解法 |
|---|---|---|
| 某个组件 `Awake` 里读另一组件字段是 null | 同物体多组件 Awake 顺序不保证 | 放 `Start` 读、或显式 `EnsureBuilt()` 懒初始化 |
| 运行时 `AddComponent` 的组件在 Inspector 里调不了 | 运行时创建的实例不在场景里 | 组件编辑期挂在物体上（`RequireComponent` + 场景物体）；或把参数放到「生成它的组件」上 |
| 生成后引用没接，运行正常但没效果 | 缺引用静默失效 | `Awake` 里兜底 `Find`，找不到 `LogWarning` |
| 场景里改的模型位置/旋转被脚本覆盖 | 脚本每帧 `localRotation = Euler(...)` 直接覆盖 | 记录初始旋转，动画**叠加**在它上面（`base * delta`） |

## 二、UI 与场景隔离

| 症状 | 根因 | 解法 |
|---|---|---|
| 进入某阶段后另一阶段的 UI 还在 | `SetActive`/隐藏漏了，且 UI 自己 `Update` 又打开 | 记录「隐藏前的 enabled/active 状态」；每帧强压一次（只遍历记录列表）；退出按原状态恢复 |
| 还原时把本该隐藏的面板打开了 | 一律 `enabled = true` | 存 `canvasEnabledBefore`，还原回原样 |
| `Canvas` 关不到某些 UI | `FindObjectsInactive.Exclude` 只找激活对象 | 用 `FindObjectsInactive.Include` 扫全部，再逐个记录状态 |
| 旧版内置资源报 Error | Unity 6 移除了 `UI/Skin/UISprite.psd` | 不调 `Resources.GetBuiltinResource<Sprite>`，用运行时程序生成的 sprite（`RuntimeUISprite.RoundedPanel` 之类） |
| 全屏 UI 让相机拖不动 / 点不到场景 | 全屏 `Image` 的 `raycastTarget = true` | 非交互元素全部 `raycastTarget = false` |
| 隐藏的 UI 仍占内存或脚本还在跑 | `SetActive(false)` vs `enabled=false` 语义不同 | 纯渲染隐藏用 `enabled`；要停脚本用 `SetActive` |
| 阶段 HUD 在非战斗时也显示 | HUD 的 `Awake` 里直接挂上 Canvas | 默认隐藏（`SetActive(false)`），进阶段时显式打开 |

## 三、相机与输入

| 症状 | 根因 | 解法 |
|---|---|---|
| 鼠标被锁 / 点不了 / 镜头不动 | 全局 `Cursor.lockState` 残留，或相机脚本被禁用 | 退出路径统一解锁 + 还原；每帧检测非战斗态强制解锁 |
| 相机被另一个相机盖住 | `depth` 更高 | 检查所有 Camera 的 depth，或进入阶段时禁用其他相机 |
| 拖不动相机 | `blockWhenPointerOverUI` + 全屏 UI 遮挡 | `raycastTarget=false` 或关闭该选项 |
| 手柄/键盘方向不一致 | 键盘八向 vs 手柄 360° | 统一用输入向量，手柄优先，死区 0.15 |
| 视角转动和船体朝向互相打架 | 同一 yaw 同时驱动船和相机 | 相机独立世界朝向；船头单独管理（坦克式：A/D 转船头，相机跟随） |

## 四、模型与资产

| 症状 | 根因 | 解法 |
|---|---|---|
| FBX 拖进来是空的 | ASCII FBX 不兼容（数据完整但导入器不认） | 转 OBJ：顶点/面 + MTL（`DiffuseColor`）+ 材质分组 |
| 只看到模型里面 | 面绕序反了 | 按**有向体积**判断，负的反转三角形顺序（不要统一反转，各模型可能不一致） |
| 模型小得看不见 | `useFileUnits` 把厘米转米 | `globalScale=100`；或按包围盒归一化 |
| 白模 / 没颜色 | 材质没导 / 转换丢材质 | 补 MTL；lowpoly 常见是「材质分色」不是贴图 |
| 材质发粉 | Shader 不匹配 URP | 改成 `Universal Render Pipeline/Lit` |
| 模型躺着 / 朝向错 | Z-up vs Y-up | 导入时转轴，或在场景里转 |

## 五、测试与验证

| 症状 | 根因 | 解法 |
|---|---|---|
| batchmode 跑测试不生成 XML、返回 0 | `-testPlatform EditMode` 大小写 | 必须用**小写** `editmode` |
| 多个 Unity 实例报错打不开项目 | 编辑器开着 / 锁文件残留 | 关编辑器，删 `Temp/UnityLockfile` |
| 测试输出路径带空格/中文没有文件 | Unity 对非 ASCII 路径写不出 | 用 `C:\temp\*.xml` |
| 断言通过但游戏还是不行 | 只测了逻辑，没测渲染/交互 | 验证分级：静态/编译/测试/实机，交付必须写清级别 |

## 六、编辑器脚本

| 症状 | 根因 | 解法 |
|---|---|---|
| 菜单跑完场景没变 | 没 `MarkSceneDirty` + `SaveScene` | 改完设置脏标记并保存 |
| 重复跑菜单把用户手调的东西冲掉 | 无条件重建 | 已有则选中并提示；重建单独放菜单并弹确认 |
| 菜单在别的场景也能点，污染正式场景 | 没校验场景名 | 菜单开头检查当前场景名，不是目标场景就弹窗拒绝 |
| 生成的物体 ID 冲突 / 打不开 | 手写 YAML 字段写错 | 让 Unity 自己序列化（编辑器脚本生成），别手写 YAML |
| 引用的资源 GUID 不存在 | 新文件还没被 Unity 导入 | 先让 Unity 导入生成 `.meta`，再引用 |

## 七、跨阶段/跨系统

| 症状 | 根因 | 解法 |
|---|---|---|
| 进出阶段后状态残留（船停在终点、敌人残血、落点还在） | 复用对象的内部状态没清 | 退出销毁 + 每次重建，比逐个写 Reset 更可靠；或每个组件提供 Reset |
| 第二次进入战斗 HUD 没了 | HUD 被扫描进要隐藏的列表 | 隐藏时显式排除自己的 UI（传 exclude 参数），或被记录列表里剔除 |
| 数据库/存档隔夜失效 | 状态没落盘 | 关键进度写存档，读档有迁移 |

## 八、通用检查

- 两个 Unity/IDE 同时开着 → 先确认哪个在改
- 所有 `SetActive(false)` 都要有对称的恢复路径
- 所有「一次性」的隐藏/禁用同理
- 所有时间缩放、鼠标锁定、相机切换：用一条 `finally` 路径统一还原
- 没 Play 过的不说「修复完成」，只说「编译通过，未 Play 验证」
