using UnityEngine;

namespace Yujian.Prototype
{
    /// <summary>
    /// 开船战斗的音效播放（2026-12-07）。
    ///
    /// 四个事件对应四段音效，全部 2D 播放（不随距离衰减）：玩家在任何距离都该听清反馈。
    /// 音量按「混在一起不糊」标定：命中 1.0、每圈伤害 0.55、暴击 0.9、满槽 1.0。
    ///
    /// 素材默认从 `Resources/Audio/SFX/` 自动加载，所以不拖引用也能响；
    /// 想在 Inspector 里换素材，直接填下面四个 Clip 字段即可（填了就不再读 Resources）。
    /// </summary>
    [DisallowMultipleComponent]
    public class PrototypeBoatAudio : MonoBehaviour
    {
        [Header("素材（留空则从 Resources 自动加载）")]
        [SerializeField] private AudioClip hookHitClip;
        [SerializeField] private AudioClip damageTickClip;
        [SerializeField] private AudioClip critClip;
        [SerializeField] private AudioClip gaugeFullClip;
        [SerializeField] private AudioClip hookRetractClip;

        [Header("音量")]
        [Tooltip("钩爪咬住：单次判定，可以给足")]
        [SerializeField, Range(0f, 1f)] private float hookHitVolume = 1f;

        [Tooltip("每圈伤害：会反复响，压低避免吵")]
        [SerializeField, Range(0f, 1f)] private float damageTickVolume = 0.55f;

        [Tooltip("暴击：要听得出比普攻更值钱")]
        [SerializeField, Range(0f, 1f)] private float critVolume = 0.9f;

        [Tooltip("槽满重击：一轮的高潮")]
        [SerializeField, Range(0f, 1f)] private float gaugeFullVolume = 1f;

        [Tooltip("钩爪收回：整段循环，压在命中下面")]
        [SerializeField, Range(0f, 1f)] private float hookRetractVolume = 0.42f;

        [Header("调试")]
        [SerializeField] private bool logFlow = false;

        private const string ResourceRoot = "Audio/SFX/";

        [Header("回收音响应")]
        [Tooltip("回收循环淡入淡出时长（秒）。越小越跟手；低于 0.01 可能有爆音")]
        [SerializeField, Range(0.005f, 0.2f)] private float retractFadeSeconds = 0.02f;

        private AudioSource source;
        private AudioSource retractSource;
        private bool resolved;
        private float retractBlend;
        private float retractTarget;

        private void Awake()
        {
            ResolveClips();
        }

        /// <summary>由外部注入（测试或运行时生成组件时用）。传 null 不会覆盖已加载的。</summary>
        public void Configure(AudioClip hit, AudioClip tick, AudioClip crit, AudioClip full)
        {
            hookHitClip = hit != null ? hit : hookHitClip;
            damageTickClip = tick != null ? tick : damageTickClip;
            critClip = crit != null ? crit : critClip;
            gaugeFullClip = full != null ? full : gaugeFullClip;
            resolved = true;
        }

        private void ResolveClips()
        {
            if (resolved)
            {
                return;
            }

            resolved = true;

            if (hookHitClip == null)
            {
                hookHitClip = Load("sfx_hook_hit");
            }

            if (damageTickClip == null)
            {
                damageTickClip = Load("sfx_damage_tick");
            }

            if (critClip == null)
            {
                critClip = Load("sfx_hook_crit");
            }

            if (gaugeFullClip == null)
            {
                gaugeFullClip = Load("sfx_gauge_full");
            }

            if (hookRetractClip == null)
            {
                hookRetractClip = Load("sfx_hook_retract");
            }

            if (source == null)
            {
                source = GetComponent<AudioSource>();

                if (source == null)
                {
                    source = gameObject.AddComponent<AudioSource>();
                }

                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.loop = false;
            }

            if (retractSource == null)
            {
                // 收回循环用独立的 AudioSource：循环不能和一次性 PlayOneShot 共用同一个源
                retractSource = gameObject.AddComponent<AudioSource>();
                retractSource.playOnAwake = false;
                retractSource.loop = true;
                retractSource.spatialBlend = 0f;
                retractSource.volume = 0f;
            }
        }

        private static AudioClip Load(string fileName)
        {
            AudioClip clip = Resources.Load<AudioClip>(ResourceRoot + fileName);

            if (clip == null)
            {
                // 只报一次，不刷屏：这个音效缺了不影响玩法，但要让作者知道
                Debug.LogWarning($"[BoatAudio] 没找到音效 {ResourceRoot}{fileName}。" +
                                 "确认它在 Assets/Resources/Audio/SFX/ 下，或在 Inspector 里直接填 Clip。");
            }

            return clip;
        }

        public void PlayHookHit() => Play(hookHitClip, hookHitVolume, "命中");

        public void PlayDamageTick() => Play(damageTickClip, damageTickVolume, "伤害");

        public void PlayCrit() => Play(critClip, critVolume, "暴击");

        public void PlayGaugeFull() => Play(gaugeFullClip, gaugeFullVolume, "满槽");

        /// <summary>
        /// 进入 / 离开「钩爪回收」状态。
        /// 每帧传同一个值只做比较，不会重启动；只有状态翻转才起播或开始淡出。
        /// 素材本身就是无缝循环（整段循环，不裁首尾），所以起来时直接从 0 播、不做跳变对齐。
        /// </summary>
        public void SetHookRetract(bool active)
        {
            ResolveClips();

            if (retractSource == null || hookRetractClip == null)
            {
                return;
            }

            float target = active ? 1f : 0f;

            if (retractTarget == target)
            {
                return;
            }

            retractTarget = target;

            if (active && !retractSource.isPlaying)
            {
                retractSource.clip = hookRetractClip;
                retractSource.time = 0f;
                retractBlend = 0f;
                retractSource.volume = 0f;
                retractSource.Play();
            }

            if (logFlow)
            {
                Debug.Log($"[BoatAudio] 回收循环 {(active ? "起播" : "淡出")}", this);
            }
        }

        private void Update()
        {
            if (retractSource == null || !retractSource.isPlaying)
            {
                return;
            }

            // 用 unscaledDeltaTime：子弹时间会把 timeScale 压得很低，淡入淡出不该跟着变慢
            retractBlend = Mathf.MoveTowards(retractBlend, retractTarget,
                Time.unscaledDeltaTime / Mathf.Max(0.001f, retractFadeSeconds));
            retractSource.volume = retractBlend * hookRetractVolume;

            if (retractTarget <= 0f && retractBlend <= 0f)
            {
                retractSource.Stop();
            }
        }

        private void OnDisable()
        {
            if (retractSource != null)
            {
                retractSource.Stop();
            }

            retractBlend = 0f;
            retractTarget = 0f;
        }

        private void Play(AudioClip clip, float volume, string label)
        {
            ResolveClips();

            if (clip == null || source == null)
            {
                return;
            }

            source.PlayOneShot(clip, volume);

            if (logFlow)
            {
                Debug.Log($"[BoatAudio] {label}", this);
            }
        }
    }
}
