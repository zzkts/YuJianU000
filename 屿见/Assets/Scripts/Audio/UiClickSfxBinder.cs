using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Yujian.Audio
{
    /// <summary>
    /// 全局按钮点击音播放器：给场景里所有 <see cref="Button"/> 挂上点击音，并负责实际发声。
    ///
    /// **不需要任何手动配置**：进入 Play 模式时本类会自己建一个常驻实例
    /// （层级里叫「UiClickSfx (Auto)」，空物体，不渲染），之后每个场景加载都会重新扫一遍按钮，
    /// 并且**每秒补扫一次**——运行时克隆出来的按钮（商店条目、建造栏格子）也能自动接上，
    /// 不用在每个 Instantiate 后面写 Bind。
    ///
    /// 发声优先级：
    ///   1. AudioCatalog 里配了 UiClick / UiClickB / UiClickC → 走 AudioManager（享受配置表的音量与冷却）；
    ///   2. 没配 → 直接用 Resources/Audio/UI 下的三份 WAV 播（开箱即响，不依赖任何资产配置）；
    ///   3. 连素材都缺 → 只警告一次，不静默失败。
    ///
    /// 覆盖范围与理由：
    ///   · <see cref="Button"/>：自动接 onClick。键盘/手柄 Submit 也能覆盖，且不会误伤拖动。
    ///   · Toggle / Dropdown：**不自动接**。它们只有 onValueChanged，代码里 isOn = true 也会触发，
    ///     会在面板初始化时凭空响一声；要用就在它们自己的回调里调 <c>UiClickSfx.Play()</c>。
    ///   · Slider：不接。拖动过程连续触发，会变成"擦擦擦"。
    ///   · 自定义 IPointerClickHandler：不自动接。只能靠 EventTrigger 桥接，
    ///     而 EventTrigger 实现了 IDragHandler，会抢走 ScrollRect 的拖动（列表直接滑不动）。
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("屿见/音频/按钮点击音播放器")]
    public class UiClickSfxBinder : MonoBehaviour
    {
        private const string ResourceFolder = "Audio/UI/";
        private const string AutoObjectName = "UiClickSfx (Auto)";

        private static readonly string[] ResourceNames =
        {
            "sfx_ui_click_a",
            "sfx_ui_click_b",
            "sfx_ui_click_c",
        };

        [Tooltip("OnEnable 时自动扫描场景里的按钮")]
        [SerializeField] private bool bindOnEnable = true;

        [Tooltip("连隐藏（未激活）的按钮一起绑定。商店分页这类默认隐藏的面板需要打开它")]
        [SerializeField] private bool includeInactive = true;

        [Tooltip("补扫间隔（秒）。运行时克隆出来的按钮最多这么久之后会被自动接上；0 表示只在场景加载时扫一次")]
        [SerializeField, Min(0f)] private float rescanIntervalSeconds = 1f;

        [Tooltip("扫不到任何按钮时打一条警告。纯玩法场景可以关掉")]
        [SerializeField] private bool warnWhenNothingBound;

        private static UiClickSfxBinder instance;

        private readonly List<Button> boundButtons = new List<Button>();
        private readonly List<UnityAction> boundActions = new List<UnityAction>();

        private AudioSource fallbackSource;
        private AudioClip[] fallbackClips;
        private bool warnedMissingClips;
        private bool warnedNoButtons;
        private float nextScanTime;

        /// <summary>当前实例。进入 Play 模式后一定不为空（自建）。</summary>
        public static UiClickSfxBinder Instance => instance;

        // ---------------- 自动创建 ----------------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null)
            {
                return;
            }

            UiClickSfxBinder existing = FindFirstObjectByType<UiClickSfxBinder>(FindObjectsInactive.Include);

            if (existing != null)
            {
                instance = existing;
                return;
            }

            GameObject host = new GameObject(AutoObjectName);
            DontDestroyOnLoad(host);
            instance = host.AddComponent<UiClickSfxBinder>();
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
                // 场景里手动放了一个、自建实例也存在：保留先到的。
                // 必须停用本实例，否则两个绑定器会给同一个按钮各挂一个监听，点一下响两声。
                Debug.LogWarning("[按钮音效] 场景里存在多个 UiClickSfxBinder，已停用后到的这个。", this);
                enabled = false;
                return;
            }

            instance = this;
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneLoaded += HandleSceneLoaded;

            if (bindOnEnable)
            {
                BindAll();
            }
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            ClearBindings();
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // 旧场景的按钮可能已经销毁，先清干净再重扫
            ClearBindings();
            BindAll();
            nextScanTime = Time.unscaledTime + Mathf.Max(0.2f, rescanIntervalSeconds);
        }

        private void Update()
        {
            if (rescanIntervalSeconds <= 0f)
            {
                return;
            }

            float now = Time.unscaledTime;

            if (now < nextScanTime)
            {
                return;
            }

            nextScanTime = now + Mathf.Max(0.2f, rescanIntervalSeconds);
            BindAll();
        }

        // ---------------- 绑定 ----------------

        /// <summary>扫描当前场景并绑定所有按钮，返回本次新绑定的数量。</summary>
        public int BindAll()
        {
            PruneDestroyed();

            FindObjectsInactive inactive = includeInactive
                ? FindObjectsInactive.Include
                : FindObjectsInactive.Exclude;

            Button[] buttons = FindObjectsByType<Button>(inactive, FindObjectsSortMode.None);
            int added = 0;

            for (int i = 0; i < buttons.Length; i++)
            {
                if (Bind(buttons[i]))
                {
                    added++;
                }
            }

            if (buttons.Length == 0 && warnWhenNothingBound && !warnedNoButtons)
            {
                warnedNoButtons = true;
                Debug.LogWarning("[按钮音效] 当前场景里没有任何 Button，暂时没活干。" +
                                 "如果这个场景应该有按钮，检查它们是否在 Canvas 下、是否被禁用了。", this);
            }

            return added;
        }

        /// <summary>清掉已经销毁的按钮引用，避免补扫时列表无限增长。</summary>
        private void PruneDestroyed()
        {
            for (int i = boundButtons.Count - 1; i >= 0; i--)
            {
                if (boundButtons[i] != null)
                {
                    continue;
                }

                boundButtons.RemoveAt(i);
                boundActions.RemoveAt(i);
            }
        }

        /// <summary>给单个按钮挂点击音。已挂过就跳过，可重复调用。返回是否新挂。</summary>
        public static bool Bind(Button button)
        {
            UiClickSfxBinder binder = instance;

            if (binder == null || button == null)
            {
                return false;
            }

            return binder.BindInstance(button);
        }

        private bool BindInstance(Button button)
        {
            if (button == null || boundButtons.Contains(button))
            {
                return false;
            }

            UnityAction action = () => UiClickSfx.Play();
            button.onClick.AddListener(action);
            boundButtons.Add(button);
            boundActions.Add(action);
            return true;
        }

        private void ClearBindings()
        {
            for (int i = 0; i < boundButtons.Count; i++)
            {
                Button button = boundButtons[i];

                if (button != null)
                {
                    button.onClick.RemoveListener(boundActions[i]);
                }
            }

            boundButtons.Clear();
            boundActions.Clear();
        }

        // ---------------- 发声 ----------------

        /// <summary>播放指定变体（0~2）。配置表优先，没配就用 Resources 素材。</summary>
        public void PlayVariant(int index)
        {
            if (index < 0 || index >= UiClickSfx.Variants.Length)
            {
                return;
            }

            AudioId id = UiClickSfx.Variants[index];

            if (AudioManager.HasClip(id))
            {
                AudioManager.Play(id);
                return;
            }

            AudioClip clip = GetFallbackClip(index);

            if (clip == null)
            {
                return;
            }

            if (fallbackSource == null)
            {
                fallbackSource = gameObject.GetComponent<AudioSource>();

                if (fallbackSource == null)
                {
                    fallbackSource = gameObject.AddComponent<AudioSource>();
                }

                fallbackSource.playOnAwake = false;
                fallbackSource.loop = false;
                fallbackSource.spatialBlend = 0f;
            }

            fallbackSource.pitch = 1f;
            fallbackSource.volume = CurrentVolume();
            fallbackSource.PlayOneShot(clip);
        }

        /// <summary>主音量 × 界面音量。没有 AudioManager 时按满音量。</summary>
        private static float CurrentVolume()
        {
            AudioManager manager = AudioManager.Instance;

            if (manager == null)
            {
                return 1f;
            }

            return manager.GetVolume(AudioChannel.Master) * manager.GetVolume(AudioChannel.Ui);
        }

        private AudioClip GetFallbackClip(int index)
        {
            if (fallbackClips == null)
            {
                fallbackClips = new AudioClip[ResourceNames.Length];
            }

            if (fallbackClips[index] != null)
            {
                return fallbackClips[index];
            }

            string path = ResourceFolder + ResourceNames[index];
            fallbackClips[index] = Resources.Load<AudioClip>(path);

            if (fallbackClips[index] == null && !warnedMissingClips)
            {
                warnedMissingClips = true;
                Debug.LogError($"[按钮音效] 找不到素材 Resources/{path}。" +
                               "三份 WAV 应放在 Assets/Resources/Audio/UI/ 下，" +
                               "或者在 AudioCatalog 里配置 UiClick / UiClickB / UiClickC 三条。", this);
            }

            return fallbackClips[index];
        }
    }
}
