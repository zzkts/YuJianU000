using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using Yujian.Core;
using Yujian.Player;

namespace Yujian.Mining
{
    /// <summary>
    /// 挖矿输入。
    /// 职责：接收点击输入 → 射线找到矿石 → 请求 DamageSystem 计算伤害 → 调用 Ore.TakeDamage()
    /// → 矿石死亡则发放奖励。
    /// 不扣血、不显示伤害数字、不播放受击表现，这些全部由 Ore 自己负责。
    /// </summary>
    public class MiningInput : MonoBehaviour
    {
        [Header("输入")]
        [Tooltip("复用工程已有的 Assets/InputSystem_Actions.inputactions 中的 Player/Attack 动作，" +
                 "该动作已绑定鼠标左键、触摸点击、手柄等，无需新建输入资产")]
        [SerializeField] private InputActionReference clickAction;

        [Header("拾取")]
        [Tooltip("用于屏幕坐标转射线的相机")]
        [SerializeField] private Camera viewCamera;

        [Tooltip("可被点击的图层，应只勾选 Ore 层，避免射线命中地面或建筑")]
        [SerializeField] private LayerMask oreLayers = ~0;

        [Tooltip("射线最大检测距离")]
        [SerializeField] private float maxRayDistance = 200f;

        [Header("UI 屏蔽")]
        [Tooltip("勾选后，落在 UI（商店面板等）上的点击不会穿透到矿石。" +
                 "Physics.Raycast 看不见 Canvas，所以必须单独判定一次")]
        [SerializeField] private bool blockClicksOverUI = true;

        [Header("依赖")]
        [Tooltip("玩家垃圾，矿石击碎后在此发放奖励（2026-11-19 起采矿只产垃圾，金币由回收站产出）")]
        [SerializeField] private PlayerGarbage playerGarbage;

        [Tooltip("伤害计算系统")]
        [SerializeField] private DamageSystem damageSystem;

        [Tooltip("暴击点系统。留空则本局没有暴击点（普通攻击照常）")]
        [SerializeField] private CritPointSystem critPointSystem;

        [Header("调试")]
        [Tooltip("是否在 Console 打印击碎与奖励发放日志")]
        [SerializeField] private bool logMiningFlow = true;

        [Tooltip("是否在 Console 打印点击落空的原因。阶段 1 排错用，正式游玩时建议关闭")]
        [SerializeField] private bool logMissedClicks = true;

        /// <summary>UI 射线结果的复用缓冲，避免每次点击都分配新 List。</summary>
        /// <summary>EventSystem 缺失的警告只打一次，避免每次点击刷屏。</summary>
        private bool warnedAboutMissingEventSystem;

        private void Awake()
        {
            if (clickAction == null)
            {
                Debug.LogError("[MiningInput] Click Action 未配置。请把 Assets/InputSystem_Actions.inputactions " +
                               "拖入该字段，并在弹出的动作列表中选中 Player/Attack。", this);
            }

            if (viewCamera == null)
            {
                viewCamera = Camera.main;
                if (viewCamera == null)
                {
                    Debug.LogError("[MiningInput] 未配置 View Camera，且场景中没有带 MainCamera 标签的相机，点击将无效。", this);
                }
            }

            if (damageSystem == null)
            {
                Debug.LogError("[MiningInput] DamageSystem 未配置，点击无法造成伤害。", this);
            }

            // 飞书 2.1.4 的暴击点依赖 CritPointSystem。
            // 场景若还没跑过配置向导，运行时自动补一个，避免暴击玩法完全缺失。
            if (critPointSystem == null && damageSystem != null)
            {
                critPointSystem = damageSystem.GetComponent<CritPointSystem>();

                if (critPointSystem == null)
                {
                    critPointSystem = damageSystem.gameObject.AddComponent<CritPointSystem>();
                    Debug.Log("[MiningInput] 场景里没有 CritPointSystem，已自动补到 DamageSystem 所在物体上。", this);
                }
            }

            if (playerGarbage == null)
            {
                playerGarbage = FindFirstObjectByType<PlayerGarbage>(FindObjectsInactive.Include);
            }

            if (playerGarbage == null)
            {
                Debug.LogError("[MiningInput] PlayerGarbage 未配置，击碎奖励无法发放。" +
                               "请运行菜单「屿见/建筑/配置垃圾回收站系统」自动接线。", this);
            }

            if (oreLayers.value == 0)
            {
                Debug.LogWarning("[MiningInput] Ore Layers 没有勾选任何图层，射线不会命中任何矿石。", this);
            }
        }

        private void OnEnable()
        {
            if (clickAction == null)
            {
                return;
            }

            // performed 在一次按下中只触发一次：按住不松手不会重复攻击
            clickAction.action.performed += OnClickPerformed;
            clickAction.action.Enable();
        }

        private void OnDisable()
        {
            if (clickAction == null)
            {
                return;
            }

            clickAction.action.performed -= OnClickPerformed;
            clickAction.action.Disable();
        }

        /// <summary>
        /// 置 true 时忽略鼠标点击，改由外部调用 <see cref="ProcessMiningAt"/>。
        /// 2026-11-30 为 WASD 瞄准原型加的开关；原型关闭时必须是 false，否则整局点不动。
        /// </summary>
        public static bool SuppressPointerClick { get; set; }

        private void OnClickPerformed(InputAction.CallbackContext context)
        {
            if (SuppressPointerClick)
            {
                // 原型接管了点击落点，这里不能再按指针位置打一次
                return;
            }

            if (Pointer.current == null)
            {
                if (logMissedClicks)
                {
                    Debug.LogWarning("[MiningInput] Pointer.current 为空，本次点击没有可用的屏幕坐标。", this);
                }

                return;
            }

            ProcessMiningAt(Pointer.current.position.ReadValue());
        }

        /// <summary>
        /// 对指定屏幕坐标执行一次挖矿。
        /// 独立成方法是为了后续支持多指触摸：每个触点传入各自的屏幕坐标即可复用同一套逻辑。
        /// 2026-11-30：改为 public，供 WASD 原型把「屏幕中心准星」当成点击位置。
        /// </summary>
        public void ProcessMiningAt(Vector2 screenPosition)
        {
            if (damageSystem == null || playerGarbage == null)
            {
                // Awake 已经打印过明确错误，这里不再重复刷屏
                return;
            }

            if (viewCamera == null)
            {
                Debug.LogError("[MiningInput] View Camera 为空，无法发射射线。", this);
                return;
            }

            // 商店面板等 UI 上的点击不应该穿透到矿石
            if (IsPointerOverUI(screenPosition))
            {
                return;
            }

            Ray ray = viewCamera.ScreenPointToRay(screenPosition);
            RaycastHit[] hits = Physics.RaycastAll(
                ray, maxRayDistance, oreLayers, QueryTriggerInteraction.Ignore);

            if (hits.Length == 0)
            {
                if (logMissedClicks)
                {
                    Debug.Log($"[MiningInput] 点击落空：射线没有命中任何碰撞体。" +
                              $"当前 Ore Layers = [{DescribeLayerMask(oreLayers)}]。" +
                              $"请依次检查：(1) 矿石根物体是否在 Ore 层 " +
                              $"(2) 矿石是否挂了 Collider " +
                              $"(3) 相机是否朝向矿石所在位置");
                }

                return;
            }

            // 暴击点优先：它可能被矿石挡住，所以先在所有命中里找，而不是只取最近的一击
            CritPoint critPoint = null;

            for (int i = 0; i < hits.Length; i++)
            {
                critPoint = hits[i].collider.GetComponentInParent<CritPoint>();

                if (critPoint != null)
                {
                    break;
                }
            }

            if (critPoint != null)
            {
                ProcessCritPoint(critPoint);
                return;
            }

            Ore ore = null;

            for (int i = 0; i < hits.Length; i++)
            {
                ore = hits[i].collider.GetComponentInParent<Ore>();

                if (ore != null)
                {
                    break;
                }
            }

            if (ore == null)
            {
                if (logMissedClicks)
                {
                    RaycastHit nearest = hits[0];
                    string hitLayer = LayerMask.LayerToName(nearest.collider.gameObject.layer);
                    Debug.Log($"[MiningInput] 命中了 {nearest.collider.name}（层 {hitLayer}），" +
                              $"但它的父级上既没有 Ore 也没有 CritPoint。射线确实在发射，只是打到了别的东西。");
                }

                return;
            }

            // 先取出名字与奖励：TakeDamage 可能击碎并销毁矿石
            string oreName = ore.name;
            int reward = ore.Reward;
            // 垃圾聚合体由 GarbageDropper 分档发放奖励，这里不能再发一次
            bool suppressReward = ore.SuppressDeathReward;

            // D3=A：普通攻击不再随机暴击，isCritical 恒为 false；
            // 暴击只由上面的暴击点分支产生
            float damage = damageSystem.CalculatePlayerDamage(out bool isCritical);
            if (damage <= 0f)
            {
                // DamageSystem 已经打印了明确错误，这里不再重复刷屏
                return;
            }

            bool destroyed = ore.TakeDamage(damage, DamageSource.Player, isCritical);

            if (!destroyed)
            {
                // 普通攻击完成后再掷暴击点的骰子；击碎时不生成，反正马上要清场
                if (critPointSystem != null)
                {
                    critPointSystem.NotifyPlayerAttack(ore);
                }

                return;
            }

            if (!suppressReward)
            {
                playerGarbage.AddGarbage(reward);
            }

            if (logMiningFlow)
            {
                Debug.Log($"[MiningInput] 击碎 {oreName}，" +
                          (suppressReward ? "奖励由掉落系统分档发放" : $"发放 {reward} 垃圾") +
                          $"，当前垃圾 {playerGarbage.CurrentGarbage}");
            }
        }

        /// <summary>
        /// 点中暴击点：按暴击倍数结算一次伤害并播放暴击表现。
        /// 暴击点不会因此消失，会原地保留到存在时间结束（头顶进度条显示剩余时间）。
        /// 伤害仍然走 Ore.TakeDamage(isCritical: true)，飘字会显示 CRIT。
        /// </summary>
        private void ProcessCritPoint(CritPoint point)
        {
            Ore owner = point.Owner;

            if (owner == null || !owner.IsAlive)
            {
                // 矿石已经没了，暴击点会在自己的 Update 里自行清场。
                return;
            }

            string oreName = owner.name;
            int reward = owner.Reward;
            bool suppressReward = owner.SuppressDeathReward;
            float damage = damageSystem.CalculateCritPointDamage(out bool isSuperCritical);

            if (damage <= 0f)
            {
                return;
            }

            bool destroyed = owner.TakeDamage(damage, DamageSource.Player, true, isSuperCritical);
            critPointSystem?.NotifyCritPointHit(point);

            if (!destroyed)
            {
                if (logMiningFlow)
                {
                    Debug.Log($"[MiningInput] 点中暴击点，对 {oreName} 造成 {damage} 伤害。");
                }

                return;
            }

            if (!suppressReward)
            {
                playerGarbage.AddGarbage(reward);
            }

            if (logMiningFlow)
            {
                Debug.Log($"[MiningInput] 暴击点击碎 {oreName}，" +
                          (suppressReward ? "奖励由掉落系统分档发放" : $"发放 {reward} 垃圾") +
                          $"，当前垃圾 {playerGarbage.CurrentGarbage}");
            }
        }

        /// <summary>
        /// 判断指定屏幕坐标是否落在 UI 上。实现统一在 <see cref="PointerOverUI"/>，
        /// 本类只保留自己的开关（blockClicksOverUI）与一次性警告标记。
        /// </summary>
        private bool IsPointerOverUI(Vector2 screenPosition)
        {
            if (!blockClicksOverUI)
            {
                return false;
            }

            return PointerOverUI.IsOver(screenPosition, this, ref warnedAboutMissingEventSystem);
        }

        /// <summary>把 LayerMask 里的图层名拼成可读文本，供报错信息使用。</summary>
        private static string DescribeLayerMask(LayerMask mask)
        {
            if (mask.value == 0)
            {
                return "未勾选任何图层";
            }

            StringBuilder builder = new StringBuilder();

            for (int i = 0; i < 32; i++)
            {
                if ((mask.value & (1 << i)) == 0)
                {
                    continue;
                }

                if (builder.Length > 0)
                {
                    builder.Append(", ");
                }

                string layerName = LayerMask.LayerToName(i);
                builder.Append(string.IsNullOrEmpty(layerName) ? $"Layer {i}" : layerName);
            }

            return builder.ToString();
        }
    }
}
