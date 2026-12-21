// GameMusicPlayer.cs —— 由 game-music-toolkit 生成。
// 用途：BGM 淡入/交叉淡出/循环 + 音效播放池，一个组件管住游戏里的所有音频播放。
// 用法：新建空物体 AudioRoot 挂上本组件 → 把音频拖进 Bgm Tracks / Sfx Clips → 调 PlayMusic / PlaySfx。
// 依赖：Unity 内建 AudioSource，无需任何插件。
//
// 注意：Unity 不读 WAV 里的 smpl 循环块，循环靠 AudioSource.loop 打开。
// 本工具渲染时已把混响尾巴叠回开头，所以整段循环不会有咔嗒声。

using System.Collections.Generic;
using UnityEngine;

namespace GameMusicToolkitSoft // 2026-12-21：与 yujian_island_bgm/unity 的同名脚本重名，改命名空间以免 Unity 编译冲突
{
    [DisallowMultipleComponent]
    public class GameMusicPlayer : MonoBehaviour
    {
        [Header("BGM")]
        [Tooltip("背景音乐列表，按索引播放")]
        public AudioClip[] bgmTracks = new AudioClip[0];
        [Tooltip("场景开始时自动播放第 0 首")]
        public bool playOnStart = true;
        [Range(0f, 1f)] public float musicVolume = 0.8f;
        [Tooltip("交叉淡化默认时长（秒）")]
        public float defaultFade = 1.0f;

        [Header("音效")]
        public AudioClip[] sfxClips = new AudioClip[0];
        [Range(0f, 1f)] public float sfxVolume = 1.0f;
        [Tooltip("同时可播放的音效数，超出会复用最早的那个")]
        public int sfxVoices = 8;
        [Tooltip("同一音效的最小重触发间隔（秒），防止叠音糊掉")]
        public float sfxMinInterval = 0.03f;

        private AudioSource[] _bgm = new AudioSource[2];
        private int _activeBgm = -1;          // 当前生效的 BGM 槽位
        private int _pendingBgm = -1;         // 交叉淡化时的目标槽位
        private float _bgmTarget = 0f;        // 目标音量（0 表示正在淡出）
        private List<AudioSource> _sfxPool = new List<AudioSource>();
        private int _sfxCursor = 0;
        private float _fadeSpeed = 1f;
        private bool _fading;
        private Dictionary<string, int> _sfxIndex = new Dictionary<string, int>();
        private float[] _sfxLastPlayed;

        private void Awake()
        {
            for (int i = 0; i < 2; i++)
            {
                _bgm[i] = gameObject.AddComponent<AudioSource>();
                _bgm[i].playOnAwake = false;
                _bgm[i].loop = true;
                _bgm[i].volume = 0f;
                _bgm[i].spatialBlend = 0f;
            }
            int voices = Mathf.Max(1, sfxVoices);
            for (int i = 0; i < voices; i++)
            {
                AudioSource src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.volume = sfxVolume;
                src.spatialBlend = 0f;
                _sfxPool.Add(src);
            }
            _sfxLastPlayed = new float[Mathf.Max(1, sfxClips.Length)];
            for (int i = 0; i < sfxClips.Length; i++)
            {
                if (sfxClips[i] != null && !_sfxIndex.ContainsKey(sfxClips[i].name))
                {
                    _sfxIndex.Add(sfxClips[i].name, i);
                }
            }
        }

        private void Start()
        {
            if (playOnStart && bgmTracks.Length > 0)
            {
                PlayMusic(0, defaultFade);
            }
        }

        /// <summary>淡入播放指定 BGM（同一首正在播时不重启）。</summary>
        public void PlayMusic(int index, float fadeSeconds = -1f)
        {
            if (bgmTracks.Length == 0)
            {
                Debug.LogWarning("[GameMusicPlayer] Bgm Tracks 为空，无法播放");
                return;
            }
            if (index < 0 || index >= bgmTracks.Length)
            {
                Debug.LogWarning(string.Format("[GameMusicPlayer] BGM 索引 {0} 越界（共 {1} 首）",
                    index, bgmTracks.Length));
                return;
            }
            if (bgmTracks[index] == null)
            {
                Debug.LogWarning(string.Format("[GameMusicPlayer] BGM {0} 槽位为空", index));
                return;
            }
            if (_activeBgm >= 0 && _bgm[_activeBgm].clip == bgmTracks[index]
                && _bgm[_activeBgm].isPlaying)
            {
                // 已经在播这一首：只把音量拉回去（可能正处于淡出过程中）
                _pendingBgm = _activeBgm;
                _bgmTarget = musicVolume;
                _fading = true;
                return;
            }
            CrossfadeTo(index, fadeSeconds < 0f ? defaultFade : fadeSeconds);
        }

        /// <summary>交叉淡化切到另一首 BGM。</summary>
        public void CrossfadeTo(int index, float fadeSeconds = -1f)
        {
            if (bgmTracks.Length == 0 || index < 0 || index >= bgmTracks.Length
                || bgmTracks[index] == null)
            {
                Debug.LogWarning(string.Format("[GameMusicPlayer] 无法切到 BGM {0}", index));
                return;
            }
            float fade = fadeSeconds < 0f ? defaultFade : Mathf.Max(0f, fadeSeconds);
            int target = _activeBgm < 0 ? 0 : 1 - _activeBgm;
            AudioSource src = _bgm[target];
            src.clip = bgmTracks[index];
            src.loop = true;
            src.volume = fade <= 0f ? musicVolume : 0f;
            src.Play();
            _pendingBgm = target;
            _bgmTarget = musicVolume;
            _fadeSpeed = 1f / Mathf.Max(0.01f, fade);
            _fading = fade > 0f;
            if (fade <= 0f)
            {
                FinishFade();
            }
        }

        /// <summary>淡出并停止 BGM。</summary>
        public void StopMusic(float fadeSeconds = 0.8f)
        {
            float fade = Mathf.Max(0f, fadeSeconds);
            _bgmTarget = 0f;
            _pendingBgm = -1;                 // 没有目标槽位：两路一起淡出
            _fadeSpeed = 1f / Mathf.Max(0.01f, fade);
            _fading = fade > 0f;
            if (fade <= 0f)
            {
                FinishFade();
            }
        }

        public void FadeOutMusic(float fadeSeconds = 0.8f)
        {
            StopMusic(fadeSeconds);
        }

        /// <summary>播放音效（按索引）。</summary>
        public void PlaySfx(int index, float volumeScale = 1f)
        {
            if (index < 0 || index >= sfxClips.Length || sfxClips[index] == null)
            {
                Debug.LogWarning(string.Format("[GameMusicPlayer] 音效索引 {0} 无效", index));
                return;
            }
            if (Time.unscaledTime - _sfxLastPlayed[index] < sfxMinInterval)
            {
                return;                       // 同帧重复触发节流
            }
            _sfxLastPlayed[index] = Time.unscaledTime;
            AudioSource src = _sfxPool[_sfxCursor];
            _sfxCursor = (_sfxCursor + 1) % _sfxPool.Count;
            src.volume = Mathf.Clamp01(sfxVolume * volumeScale);
            src.PlayOneShot(sfxClips[index], 1f);
        }

        /// <summary>按文件名播放音效（与 clip.name 一致，便于脚本里写常量）。</summary>
        public bool PlaySfxByName(string clipName, float volumeScale = 1f)
        {
            int index;
            if (!string.IsNullOrEmpty(clipName) && _sfxIndex.TryGetValue(clipName, out index))
            {
                PlaySfx(index, volumeScale);
                return true;
            }
            Debug.LogWarning(string.Format("[GameMusicPlayer] 找不到名为 {0} 的音效", clipName));
            return false;
        }

        public void SetMusicVolume(float volume)
        {
            musicVolume = Mathf.Clamp01(volume);
            _bgmTarget = musicVolume;
        }

        public void SetSfxVolume(float volume)
        {
            sfxVolume = Mathf.Clamp01(volume);
        }

        private void Update()
        {
            if (!_fading)
            {
                return;            // 没有进行中的淡入淡出就不再每帧检查，避免空转
            }
            float delta = _fadeSpeed * Time.unscaledDeltaTime;
            bool moving = false;
            for (int i = 0; i < 2; i++)
            {
                float goal = (i == _pendingBgm) ? _bgmTarget : 0f;
                if (Mathf.Abs(_bgm[i].volume - goal) > 0.0005f)
                {
                    _bgm[i].volume = Mathf.MoveTowards(_bgm[i].volume, goal, delta);
                    moving = true;
                }
            }
            if (_pendingBgm >= 0)
            {
                if (Mathf.Abs(_bgm[_pendingBgm].volume - _bgmTarget) <= 0.001f)
                {
                    FinishFade();
                }
            }
            else if (!moving && _bgmTarget <= 0f)
            {
                FinishFade();
            }
        }

        private void FinishFade()
        {
            _fading = false;
            if (_pendingBgm >= 0)
            {
                for (int i = 0; i < 2; i++)
                {
                    if (i != _pendingBgm)
                    {
                        _bgm[i].Stop();
                        _bgm[i].volume = 0f;
                    }
                }
                _activeBgm = _pendingBgm;
                _pendingBgm = -1;
            }
            else if (_bgmTarget <= 0f)
            {
                for (int i = 0; i < 2; i++)
                {
                    _bgm[i].Stop();
                    _bgm[i].volume = 0f;
                }
                _activeBgm = -1;
            }
        }
    }
}
