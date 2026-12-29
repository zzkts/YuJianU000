using System;
using UnityEngine;
using Yujian.BuildingRepair;
using Yujian.Core;
using Yujian.Core.Events;

namespace Yujian.Audio
{
    /// <summary>
    /// 风琴博物馆修复解锁的「簧片风琴叠加层」（2026-12-26）。
    ///
    /// 为什么是叠加层而不是换曲：
    ///   · 素材 yujian_organ_layer 与 IslandBgmPlayer 的 v7 严格同源——
    ///     72 BPM / 12 小节 / 4/4 / D 大调五声 / 40.00s / I-vi-IV-V ×3；
    ///   · 解锁时读取 v7 的 CurrentTimeSamples，把风琴层设到**同一个采样点**再淡入，
    ///     所以「BGM 播到第 30 秒，风琴也从第 30 秒和声进入」，不需要切掉原曲、
    ///     不需要重制 v7、也没有换曲瞬间的断层；
    ///   · 风琴层峰值 -14dBFS，比 v7 低 10dB，叠加后总 RMS 只抬约 0.6dB，
    ///     是「从背景浮出来」，不盖住钩子旋律和音效；
    ///   · 区域跟随与 v7 同步：Mining 淡出让位给战斗，其余区域淡入；只压音量不 Stop，
    ///     循环位置连续。
    ///
    /// 触发：
    ///   · BuildingRepairSite.MarkRepaired() 发布 BuildingRepairCompleted；
    ///     当前场景的「八卦楼（风琴博物馆）」遗址 buildingId == "bagua_lou"，
    ///     同时兼容 "organ_museum"，可在 Inspector 的 triggerBuildingIds 里增删；
    ///     读档恢复走 RestoreRepaired() 也会触发；
    ///   · Start 兜底扫描已修复的遗址，防止事件早于本组件初始化。
    ///
    /// **零配置**：进 Play 自建常驻对象「OrganMuseumBgmLayer (Auto)」，
    /// 解锁前音量恒为 0；删除本脚本 + WAV 即完全还原，不动场景与 AudioCatalog。
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("屿见/音频/风琴博物馆BGM叠加层")]
    public class OrganMuseumBgmLayer : MonoBehaviour
    {
        private const string ResourcePath = "Audio/BGM/yujian_organ_layer";
        private const string AutoObjectName = "OrganMuseumBgmLayer (Auto)";
        private const float AreaFadeSeconds = 1.2f; // 与 IslandBgmPlayer.fadeSeconds 一致

        [Header("触发")]
        [Tooltip("哪些修复遗址建成后解锁风琴层。当前场景的八卦楼遗址 buildingId=bagua_lou；" +
                 "同时兼容 organ_museum，方便以后改用风琴博物馆命名")]
        [SerializeField] private string[] triggerBuildingIds = { "bagua_lou", "organ_museum" };

        [Header("播放")]
        [Tooltip("解锁后淡入秒数。2.5s 左右让风琴像从背景慢慢浮出来")]
        [SerializeField, Min(0f)] private float fadeSeconds = 2.6f;

        [Tooltip("风琴层自身音量（0~1）。素材已比 v7 低 10dB，默认给满即可")]
        [SerializeField, Range(0f, 1f)] private float clipVolume = 1f;

        private static OrganMuseumBgmLayer instance;

        private AudioSource source;
        private bool unlocked;
        private bool alignPending;
        private bool eventSubscribed;
        private float blend;
        private float areaBlend = 1f;
        private float areaTarget = 1f;

        public static OrganMuseumBgmLayer Instance => instance;
        public bool IsUnlocked => unlocked;

        // ---------------- 自举 ----------------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null)
            {
                return;
            }

            OrganMuseumBgmLayer existing = FindFirstObjectByType<OrganMuseumBgmLayer>(FindObjectsInactive.Include);
            if (existing != null)
            {
                instance = existing;
                return;
            }

            GameObject host = new GameObject(AutoObjectName);
            DontDestroyOnLoad(host);
            instance = host.AddComponent<OrganMuseumBgmLayer>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            instance = null;
        }

        // ---------------- 生命周期 ----------------

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Debug.LogWarning("[风琴BGM] 场景中存在多个 OrganMuseumBgmLayer，已停用后到的这个。", this);
                enabled = false;
                return;
            }

            instance = this;

            AudioClip clip = Resources.Load<AudioClip>(ResourcePath);
            if (clip == null)
            {
                Debug.LogError($"[风琴BGM] 找不到素材 Resources/{ResourcePath}。" +
                               "确认 WAV 在 Assets/Resources/Audio/BGM/ 下，导入设置为 PCM / normalize=0。", this);
                return;
            }

            source = GetComponent<AudioSource>();
            if (source == null)
            {
                source = gameObject.AddComponent<AudioSource>();
            }

            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.clip = clip;
            source.volume = 0f;
        }

        private void Start()
        {
            SubscribeEvents();
            ApplyArea(CurrentArea());

            // 兜底：读档 / 预置场景里风琴博物馆已修好时，事件可能早于本组件初始化
            BuildingRepairSite[] sites = FindObjectsByType<BuildingRepairSite>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < sites.Length; i++)
            {
                if (sites[i].IsRepaired &&
                    sites[i].Definition != null &&
                    MatchesBuilding(sites[i].Definition.buildingId))
                {
                    Unlock();
                    break;
                }
            }
        }

        private void OnEnable()
        {
            if (Application.isPlaying)
            {
                SubscribeEvents();
            }
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
            if (instance == this)
            {
                instance = null;
            }
        }

        private void SubscribeEvents()
        {
            if (eventSubscribed)
            {
                return;
            }

            EventBus.Subscribe<BuildingRepairCompleted>(HandleRepairCompleted);
            EventBus.Subscribe<AreaChanged>(HandleAreaChanged);
            eventSubscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!eventSubscribed)
            {
                return;
            }

            EventBus.Unsubscribe<BuildingRepairCompleted>(HandleRepairCompleted);
            EventBus.Unsubscribe<AreaChanged>(HandleAreaChanged);
            eventSubscribed = false;
        }

        // ---------------- 触发 ----------------

        private bool MatchesBuilding(string buildingId)
        {
            if (string.IsNullOrEmpty(buildingId) || triggerBuildingIds == null)
            {
                return false;
            }

            for (int i = 0; i < triggerBuildingIds.Length; i++)
            {
                if (string.Equals(triggerBuildingIds[i], buildingId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private void HandleRepairCompleted(BuildingRepairCompleted completed)
        {
            if (MatchesBuilding(completed.BuildingId))
            {
                Unlock();
            }
        }

        /// <summary>
        /// 解锁风琴层：与 v7 对齐到同一个采样点，音量 0 起播后平滑淡入。
        /// 只调音量、不 Stop 原曲，循环位置连续。
        /// 若 v7 尚未起播，则等到它起播后再对齐，避免风琴抢跑。
        /// </summary>
        public void Unlock()
        {
            if (unlocked || source == null)
            {
                return;
            }

            unlocked = true;
            alignPending = true;
            TryAlignAndPlay();
        }

        private void TryAlignAndPlay()
        {
            if (!unlocked || !alignPending)
            {
                return;
            }

            IslandBgmPlayer island = IslandBgmPlayer.Instance;
            if (island != null && island.CurrentTimeSamples <= 0)
            {
                return;
            }

            source.timeSamples = island != null ? island.CurrentTimeSamples : 0;
            source.Play();
            alignPending = false;
        }

        // ---------------- 区域 ----------------

        private static GameArea CurrentArea()
        {
            GameAreaController controller = FindFirstObjectByType<GameAreaController>();
            return controller != null ? controller.CurrentArea : GameArea.Observation;
        }

        private void HandleAreaChanged(AreaChanged changed)
        {
            ApplyArea(changed.Area);
        }

        private void ApplyArea(GameArea area)
        {
            areaTarget = area == GameArea.Mining ? 0f : 1f;
        }

        // ---------------- 淡入淡出 + 音量 ----------------

        private void Update()
        {
            if (source == null || !unlocked)
            {
                return;
            }

            TryAlignAndPlay();
            if (alignPending)
            {
                return;
            }

            // 稳态下只做两次比较，不分配、不查组件、不每帧 Find
            if (!Mathf.Approximately(blend, 1f))
            {
                float step = fadeSeconds > 0f ? Time.unscaledDeltaTime / fadeSeconds : 1f;
                blend = Mathf.MoveTowards(blend, 1f, step);
            }

            if (!Mathf.Approximately(areaBlend, areaTarget))
            {
                float step = Time.unscaledDeltaTime / AreaFadeSeconds;
                areaBlend = Mathf.MoveTowards(areaBlend, areaTarget, step);
            }

            float master = 1f;
            float music = 1f;
            AudioManager manager = AudioManager.Instance;
            if (manager != null)
            {
                master = manager.GetVolume(AudioChannel.Master);
                music = manager.GetVolume(AudioChannel.Music);
            }

            source.volume = master * music * clipVolume * blend * areaBlend;
        }
    }
}
