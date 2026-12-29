using UnityEngine;
using Yujian.Core;
using Yujian.Core.Events;

namespace Yujian.Audio
{
    /// <summary>
    /// 岛屿氛围 BGM 播放器（2026-12-21）：闽南五声 + 海岛意象的 40 秒无缝循环曲。
    /// 素材 v7（递进钩子版·中段加厚）：8 声部闭环拱形递进——前 6 小节逐层加入、
    /// 后 6 小节逐层退出（声部数 4→8→4，首尾集合一致保证无缝），能量拱形 4.49dB
    /// （v6 为 3.05dB，本轮把 mid 低频声部 gain 0.210→0.280 加厚中段）；
    /// 固定钩子动机 D4-E4-F#4-A4（复现 3 次、级进为主、最高只到 B4）。
    /// 重心 2284Hz / RMS -17.94dBFS / 峰值 -4.0dBFS / 接缝 0.311，体检全通过。
    /// v6（递进钩子版）/v5（留白版）/v4（质感版）/v3 保留作备份。
    ///
    /// **零配置**：进 Play 模式自建常驻对象（层级里叫「IslandBgm (Auto)」），
    /// 从 Resources/Audio/BGM/ 自动加载素材，不需要拖引用、不需要改 AudioCatalog、不需要改场景。
    ///
    /// 为什么不用 AudioManager.PlayMusic：
    ///   · 项目音乐系统按区域切曲（Mining/Building/Shop），但开局是 Observation，
    ///     AudioManager 的区域处理里没有 Observation —— 直接配 catalog 会导致开局静音；
    ///   · 叙事要求这首曲子不能盖住战斗（Mining 区的大数值刷敌爽快感），
    ///     而 AudioManager 切曲会淡出旧曲再从头播，回来时循环点会被重置；
    ///   · 本类只做「一首氛围曲的在场/离场」，职责单一，不碰那条通用音乐系统。
    ///
    /// 播放范围（叙事一致性）：
    ///   · Observation / Building / Shop：淡入播放；
    ///   · Mining（清洁/战斗）：淡出静音，把空间让给战斗音效，不抢戏。
    ///   淡出只压音量、**不 Stop**，所以回到非战斗区时循环位置是连续的，不会跳回开头。
    ///
    /// 音量：AudioManager 的主音量 × 音乐音量；没有 AudioManager 时按 1×1（照常响）。
    /// 素材本身已按 -4.0 dBFS 峰值母带处理，给游戏音效留了 headroom，不要再在 Inspector 里放大。
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("屿见/音频/岛屿氛围BGM播放器")]
    public class IslandBgmPlayer : MonoBehaviour
    {
        private const string ResourcePath = "Audio/BGM/yujian_island_bgm_v7";
        private const string AutoObjectName = "IslandBgm (Auto)";

        [Header("播放")]
        [Tooltip("淡入淡出秒数。0 表示直接切换")]
        [SerializeField, Min(0f)] private float fadeSeconds = 1.2f;

        [Tooltip("曲子自身音量（0~1）。素材已留 headroom，默认给满即可")]
        [SerializeField, Range(0f, 1f)] private float clipVolume = 1f;

        [Tooltip("是否订阅区域切换自动淡入淡出。关掉则一直播放")]
        [SerializeField] private bool followArea = true;

        private static IslandBgmPlayer instance;

        private AudioSource source;
        private AudioClip clip;
        private bool areaSubscribed;
        private float blend;
        private float target;

        public static IslandBgmPlayer Instance => instance;

        /// <summary>当前循环播放到的采样位置，供叠加层（风琴）做相位对齐；未起播时为 0。</summary>
        public int CurrentTimeSamples => source != null ? source.timeSamples : 0;

        /// <summary>当前区域淡入淡出混合值（0~1），供叠加层同步跟随区域。</summary>
        public float CurrentBlend => blend;

        // ---------------- 自举 ----------------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null)
            {
                return;
            }

            IslandBgmPlayer existing = FindFirstObjectByType<IslandBgmPlayer>(FindObjectsInactive.Include);
            if (existing != null)
            {
                instance = existing;
                return;
            }

            GameObject host = new GameObject(AutoObjectName);
            DontDestroyOnLoad(host);
            instance = host.AddComponent<IslandBgmPlayer>();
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
                Debug.LogWarning("[岛屿BGM] 场景里存在多个 IslandBgmPlayer，已停用后到的这个。" +
                                 "两个播放器同时响会叠加成 2 倍音量。", this);
                enabled = false;
                return;
            }

            instance = this;

            clip = Resources.Load<AudioClip>(ResourcePath);
            if (clip == null)
            {
                Debug.LogError($"[岛屿BGM] 找不到素材 Resources/{ResourcePath}。" +
                               "确认 WAV 在 Assets/Resources/Audio/BGM/ 下，且导入设置为 PCM / normalize=0。", this);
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
            if (source == null)
            {
                return;
            }

            // 先起播（音量 0），再按当前区域淡入。这样区域切换时只是压/放音量，
            // 循环位置始终连续，不会每进一次战斗就把曲子从头播。
            source.Play();

            if (followArea)
            {
                SubscribeArea();
                ApplyArea(CurrentArea());
            }
            else
            {
                target = 1f;
            }
        }

        private void OnEnable()
        {
            if (followArea && Application.isPlaying)
            {
                SubscribeArea();
            }
        }

        private void OnDisable()
        {
            UnsubscribeArea();
        }

        private void OnDestroy()
        {
            UnsubscribeArea();
            if (instance == this)
            {
                instance = null;
            }
        }

        private void SubscribeArea()
        {
            if (areaSubscribed)
            {
                return;
            }

            EventBus.Subscribe<AreaChanged>(HandleAreaChanged);
            areaSubscribed = true;
        }

        private void UnsubscribeArea()
        {
            if (!areaSubscribed)
            {
                return;
            }

            EventBus.Unsubscribe<AreaChanged>(HandleAreaChanged);
            areaSubscribed = false;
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
            // 战斗/清洁区静音，其余区域（含开局 Observation）播放。
            target = area == GameArea.Mining ? 0f : 1f;
        }

        // ---------------- 淡入淡出 + 音量 ----------------

        private void Update()
        {
            if (source == null || !source.isPlaying)
            {
                return;
            }

            // 只在 blend 还没到目标时推进——稳态下每帧只做两次比较，不分配、不查组件。
            if (!Mathf.Approximately(blend, target))
            {
                float step = fadeSeconds > 0f
                    ? Time.unscaledDeltaTime / fadeSeconds
                    : 1f;
                blend = Mathf.MoveTowards(blend, target, step);
            }

            // 音量跟随 AudioManager 的分组设置；没有管理器时按满音量。
            float master = 1f;
            float music = 1f;
            AudioManager manager = AudioManager.Instance;
            if (manager != null)
            {
                master = manager.GetVolume(AudioChannel.Master);
                music = manager.GetVolume(AudioChannel.Music);
            }

            source.volume = master * music * clipVolume * blend;
        }

        /// <summary>手动播放（比如从设置界面重新开启氛围曲）。</summary>
        public void Play()
        {
            if (source != null && !source.isPlaying)
            {
                source.Play();
            }
            target = 1f;
        }

        /// <summary>手动淡出（不 Stop，循环位置保留）。</summary>
        public void Stop()
        {
            target = 0f;
        }
    }
}
