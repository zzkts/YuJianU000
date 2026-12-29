using UnityEngine;
using Yujian.Core;
using Yujian.Core.Events;

namespace Yujian.Audio
{
    /// <summary>
    /// 战斗/清洁区 BGM 播放器（2026-12-24）：40 秒无缝循环纯打击驱动候选 C1
    /// （用户选定无木质层的 C1_percussion_pre_wood.wav，108BPM / 18 小节 / 14.2 击每小节）。
    /// 无旋律墙，重心 1085Hz / RMS -20.80dBFS / 峰值 -4.0dBFS / 接缝 0.001，
    /// 给 1~3kHz 的钩爪命中、回收与点击音留出空间，服务「清扫无意志垃圾堆」的爽快感。
    ///
    /// **零配置、独立可还原**：进 Play 自建常驻对象「CombatBgm (Auto)」，
    /// 从 Resources/Audio/BGM/ 加载，不拖引用、不改 AudioManager / AudioCatalog /
    /// IslandBgmPlayer / GameScene。删掉本文件与 yujian_combat_c1.wav(.meta) 即完全还原。
    ///
    /// 播放范围（叙事一致性）：
    ///   · 仅 Mining（出海清洁/战斗）：淡入；
    ///   · Observation / Building / Shop：淡出静音，把空间交还给岛屿氛围曲 v7。
    ///   淡出只压音量、**不 Stop**，回到战斗区时循环位置连续，不会跳回开头。
    ///
    /// 音量：AudioManager 主音量 × 音乐音量 × clipVolume（默认 0.85，略收以避让战斗音效）。
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("屿见/音频/战斗区BGM播放器")]
    public class CombatBgmPlayer : MonoBehaviour
    {
        private const string ResourcePath = "Audio/BGM/yujian_combat_c1";
        private const string AutoObjectName = "CombatBgm (Auto)";

        [Header("播放")]
        [Tooltip("进出战斗区的淡入淡出秒数。0 表示直接切换")]
        [SerializeField, Min(0f)] private float fadeSeconds = 0.35f;

        [Tooltip("曲子自身音量（0~1）。纯打击鼓点冲击强，默认略收给战斗音效让位")]
        [SerializeField, Range(0f, 1f)] private float clipVolume = 0.85f;

        [Tooltip("是否订阅区域切换自动淡入淡出。关掉则一直播放")]
        [SerializeField] private bool followArea = true;

        private static CombatBgmPlayer instance;

        private AudioSource source;
        private AudioClip clip;
        private bool areaSubscribed;
        private float blend;
        private float target;

        public static CombatBgmPlayer Instance => instance;

        // ---------------- 自举 ----------------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null)
            {
                return;
            }

            CombatBgmPlayer existing = FindFirstObjectByType<CombatBgmPlayer>(FindObjectsInactive.Include);
            if (existing != null)
            {
                instance = existing;
                return;
            }

            GameObject host = new GameObject(AutoObjectName);
            DontDestroyOnLoad(host);
            instance = host.AddComponent<CombatBgmPlayer>();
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
                Debug.LogWarning("[战斗BGM] 场景里存在多个 CombatBgmPlayer，已停用后到的这个。" +
                                 "两个播放器同时响会叠加成 2 倍音量。", this);
                enabled = false;
                return;
            }

            instance = this;

            clip = Resources.Load<AudioClip>(ResourcePath);
            if (clip == null)
            {
                Debug.LogError($"[战斗BGM] 找不到素材 Resources/{ResourcePath}。" +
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

            // 先以 0 音量起播，再按当前区域淡入/淡出；循环位置始终连续。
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
            // 仅战斗/清洁区播放，其余区域静音，与 IslandBgmPlayer 的淡出区间互补。
            target = area == GameArea.Mining ? 1f : 0f;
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

        /// <summary>手动播放（比如调试时强制开启战斗曲）。</summary>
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
