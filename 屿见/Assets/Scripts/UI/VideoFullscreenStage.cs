using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Yujian.UI
{
    /// <summary>
    /// 让「场景里已有的 VideoPlayer」在一开始全屏播放（2026-12-04）。
    ///
    /// 挂法：选中 Hierarchy 里的 Video 物体 → Add Component → Video Fullscreen Stage。
    /// 不需要再手动建 Canvas / RawImage，也不需要改它原来的输出设置。
    ///
    /// 它做了什么：
    ///   1. 接管 VideoPlayer —— 不管原来 renderMode 是 CameraNearPlane 还是 RenderTexture，
    ///      统一改成「RenderTexture + 全屏 RawImage」。这样视频的宽高比由我们控制，
    ///      不会出现「1920x1120 的视频被拉进 16:9 窗口」那种变形；
    ///   2. 建一层根级 Canvas（sortingOrder 32000），把游戏 HUD 完全盖住，播完自动撤掉；
    ///   3. 按 Cover / Contain 摆放画面 —— Cover 填满并裁边，Contain 完整显示留黑边；
    ///   4. 播完或玩家跳过（点击 / 空格 / ESC / 回车）后淡出，把屏幕交还给游戏。
    ///
    /// 兜底（视频坏掉时不能卡死旧逻辑）：
    ///   · 没配 Clip 也没有 URL → 打 Warning 直接放行；
    ///   · Prepare 超时 → 放行；
    ///   · 播放超时（长度 + 余量）→ 强制收尾；
    ///   · VideoPlayer 报错 → 放行。
    ///   以上四种情况游戏都能正常进，只是没有开场动画。
    ///
    /// 不销毁自己挂的物体：播完只是隐藏覆盖层，之后还能再调 Play() 重播。
    /// </summary>
    [RequireComponent(typeof(VideoPlayer))]
    [DisallowMultipleComponent]
    public class VideoFullscreenStage : MonoBehaviour
    {
        [Header("视频源")]
        [Tooltip("填了就用这个视频，留空则用同物体 VideoPlayer 上的 Clip。" +
                 "留一个自己的字段是为了让场景/预制体能直接指定片源，不依赖 VideoPlayer 的原生序列化")]
        [SerializeField] private VideoClip clipOverride;

        [Header("播放")]
        [Tooltip("进入这个场景就自动播放")]
        [SerializeField] private bool playOnStart = true;

        [Tooltip("如果 VideoPlayer 进场景时已经在播，是否从头重播（保证开场一致）")]
        [SerializeField] private bool restartIfAlreadyPlaying = true;

        [Header("全屏")]
        [Tooltip("勾上 = Cover：画面填满屏幕并裁掉超出边缘；关掉 = Contain：完整显示，多余处留黑边")]
        [SerializeField] private bool fillScreen = true;

        [Tooltip("视频之外的背景色（Contain 模式下就是黑边颜色）")]
        [SerializeField] private Color backgroundColor = Color.black;

        [Tooltip("把游戏窗口切成全屏窗口。不切的话「铺满」的只是当前那个小窗口")]
        [SerializeField] private bool forceFullscreenWindow = true;

        [Tooltip("覆盖层层级，要高于所有游戏 UI")]
        [SerializeField] private int canvasSortingOrder = 32000;

        [Header("镜头优先级")]
        [Tooltip("播放期间把场景里其他所有相机全部禁用，让过场镜头绝对优先。\n\n" +
                 "为什么要这个：本组件用 Overlay Canvas，正常情况下已经在所有相机之上。" +
                 "但如果场景里存在「直接往相机上画」的东西（后处理、Camera 模式的 UI、" +
                 "depth 很高的原型相机），画面仍可能被干扰。全部禁用是最彻底的做法。\n\n" +
                 "代价：播放期间 Game 视图会报「No cameras rendering」的黄字，这是预期的。" +
                 "播完会自动恢复每个相机的原始开关状态")]
        [SerializeField] private bool muteOtherCamerasWhilePlaying = true;

        [Header("结束")]
        [Tooltip("播放结束后隐藏全屏画面（覆盖层）。关掉的话视频会停在最后一帧挡住游戏")]
        [SerializeField] private bool hideOnFinish = true;

        [Tooltip("播放结束后把整个 Video 物体一起禁用。开场只播一次的场合打开它，" +
                 "播完物体就从 Hierarchy 里消失，不占渲染也不占解码器")]
        [SerializeField] private bool deactivateSelfOnFinish = true;

        [Tooltip("播放期间冻结游戏（Time.timeScale = 0），播完自动恢复。\n\n" +
                 "视频本身不受 timeScale 影响，所以画面和声音照常播；" +
                 "而游戏里的移动、计时、刷怪、动画全部停住——这就是「开场期间游戏静止」")]
        [SerializeField] private bool freezeGameWhilePlaying = true;

        [Tooltip("允许玩家点击 / 空格 / ESC / 回车跳过")]
        [SerializeField] private bool skippable = true;

        [Tooltip("结束淡出时长（秒）")]
        [SerializeField, Min(0f)] private float fadeOutSeconds = 0.4f;

        [Tooltip("播放结束（含跳过、含兜底放行）时触发。可以在别的组件里接「视频完了再显示主菜单」")]
        [SerializeField] private UnityEvent onFinished = new UnityEvent();

        [Header("兜底")]
        [Tooltip("Prepare 超时（秒）")]
        [SerializeField, Min(0.5f)] private float prepareTimeout = 3f;

        [Tooltip("播放超时余量（秒）")]
        [SerializeField, Min(0f)] private float playTimeoutPadding = 2f;

        [Header("调试")]
        [SerializeField] private bool logFlow = true;

        /// <summary>播放结束（正常播完 / 跳过 / 兜底放行）时触发。</summary>
        public event Action Finished;

        /// <summary>当前是否处于播放中。</summary>
        public bool IsPlaying { get; private set; }

        private VideoPlayer player;
        private Canvas canvas;
        private RawImage screen;
        private CanvasGroup canvasGroup;
        private RenderTexture renderTexture;
        private Coroutine playRoutine;
        private bool finishing;
        private float savedTimeScale = 1f;
        private bool timeScaleFrozen;
        private int lastScreenWidth;
        private int lastScreenHeight;

        /// <summary>被本组件临时禁用的相机及其原始开关状态。键为相机，值为原来是否启用。</summary>
        private readonly System.Collections.Generic.Dictionary<Camera, bool> mutedCameras =
            new System.Collections.Generic.Dictionary<Camera, bool>();

        private void Awake()
        {
            player = GetComponent<VideoPlayer>();

            // 兜底：场景文件里如果只挂了本组件（没挂 VideoPlayer），这里补上。
            // 不依赖 RequireComponent 的自动补全——那条路径在反序列化时不一定生效，
            // 而这个项目已经因为「少一个组件/少一根线」静默失效过两次。
            if (player == null)
            {
                Debug.LogWarning("[VideoFullscreen] 同物体上没有 VideoPlayer，已自动补一个。", this);
                player = gameObject.AddComponent<VideoPlayer>();
            }

            EnsureAudioSource();

            BuildStage();
            TakeOverPlayer();
        }

        /// <summary>需要出声但没有 AudioSource 时补一个。不出声（Clip 无音轨）也不影响。</summary>
        private void EnsureAudioSource()
        {
            AudioSource audio = GetComponent<AudioSource>();

            if (audio == null)
            {
                audio = gameObject.AddComponent<AudioSource>();
            }

            audio.playOnAwake = false;
        }

        private void Start()
        {
            if (!playOnStart)
            {
                return;
            }

            Play();
        }

        /// <summary>开始（或重新开始）全屏播放。外部也可以手动调。</summary>
        public void Play()
        {
            if (playRoutine != null)
            {
                StopCoroutine(playRoutine);
            }

            finishing = false;

            // 片源优先用自己配的：这样场景里只靠 clipOverride 就能指定视频，
            // 不依赖 VideoPlayer 原生字段的序列化结果
            if (clipOverride != null && player.clip != clipOverride)
            {
                player.clip = clipOverride;
                player.source = VideoSource.VideoClip;
            }

            if (!HasPlayableSource())
            {
                Debug.LogWarning("[VideoFullscreen] VideoPlayer 上既没有 Clip 也没有 URL，" +
                                 "跳过开场直接放行。请把 11(1).mp4 拖到 Video 物体的 Clip 字段。", this);
                FinishImmediately("没有可播放的源");
                return;
            }

            if (!gameObject.activeInHierarchy)
            {
                gameObject.SetActive(true);
            }

            if (forceFullscreenWindow)
            {
                ApplyFullscreenWindow();
            }

            canvas.gameObject.SetActive(true);
            canvasGroup.alpha = 1f;
            IsPlaying = true;
            FreezeGame();

            if (logFlow)
            {
                Debug.Log($"[VideoFullscreen] 开始播放，屏幕 {Screen.width}x{Screen.height}，" +
                          $"{(fillScreen ? "Cover 填满" : "Contain 完整")}。", this);
            }

            playRoutine = StartCoroutine(PlayRoutine());
        }

        /// <summary>立刻放下开场的遮挡层（不播或播到一半时都可以调）。</summary>
        public void Dismiss()
        {
            if (finishing)
            {
                return;
            }

            if (playRoutine != null)
            {
                StopCoroutine(playRoutine);
                playRoutine = null;
            }

            StartCoroutine(EndRoutine("手动关闭"));
        }

        private IEnumerator PlayRoutine()
        {
            if (player.isPlaying && restartIfAlreadyPlaying)
            {
                player.Stop();
            }

            player.Prepare();

            float waited = 0f;

            while (!player.isPrepared && waited < prepareTimeout)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            if (!player.isPrepared)
            {
                Debug.LogWarning($"[VideoFullscreen] {prepareTimeout:0.#} 秒内没准备好（多半是编码不支持，" +
                                 "HEVC 会报 0xc00d5212），跳过开场直接放行。", this);
                playRoutine = null;
                FinishImmediately("准备超时");
                yield break;
            }

            int width = player.width > 0 ? (int)player.width : 1920;
            int height = player.height > 0 ? (int)player.height : 1080;

            EnsureRenderTexture(width, height);

            player.targetTexture = renderTexture;
            screen.texture = renderTexture;
            ApplyAspect(width, height);

            player.Play();

            double length = player.length > 0.01 ? player.length : EstimateLength();
            float playLimit = (float)length + playTimeoutPadding;
            float played = 0f;

            if (logFlow)
            {
                Debug.Log($"[VideoFullscreen] 播放中：{width}x{height}，{length:0.0} 秒，" +
                          $"最长等 {playLimit:0.0} 秒。", this);
            }

            while (played < playLimit && IsPlaying)
            {
                played += Time.unscaledDeltaTime;
                yield return null;
            }

            if (IsPlaying)
            {
                Debug.LogWarning($"[VideoFullscreen] 超过 {playLimit:0.#} 秒仍未结束，强制收尾。", this);
                playRoutine = null;
                StartCoroutine(EndRoutine("播放超时"));
            }
        }

        private void Update()
        {
            if (IsPlaying)
            {
                // 每帧扫一遍：船原型这类系统是在运行时才建相机的，
                // 只在 Play 那一刻禁用一次会漏掉后建的相机
                EnforceCameraMute();
                RefreshAspectIfScreenChanged();
            }

            if (!IsPlaying || finishing || !skippable)
            {
                return;
            }

            if (WasSkipPressed())
            {
                Dismiss();
            }
        }

        /// <summary>
        /// 让过场镜头绝对优先：把除自己以外所有已启用相机临时禁用。
        ///
        /// <c>Camera.allCameras</c> 只返回「当前启用」的相机，所以每帧调用天然能捕获
        /// 播放期间新创建的相机，已禁用的不会重复处理。
        /// 原始开关状态存在字典里，恢复时逐个还原——不能统一设成 true，
        /// 那会把原本就故意关掉的相机打开。
        /// </summary>
        private void EnforceCameraMute()
        {
            if (!muteOtherCamerasWhilePlaying)
            {
                return;
            }

            Camera[] cameras = Camera.allCameras;

            for (int i = 0; i < cameras.Length; i++)
            {
                Camera cam = cameras[i];

                if (cam == null || mutedCameras.ContainsKey(cam))
                {
                    continue;
                }

                mutedCameras[cam] = cam.enabled;
                cam.enabled = false;

                if (logFlow)
                {
                    Debug.Log($"[VideoFullscreen] 过场镜头优先：已禁用相机「{cam.name}」" +
                              $"（depth {cam.depth}）。", this);
                }
            }
        }

        /// <summary>恢复所有被禁用的相机。必须先于恢复时间调用——顺序无所谓，但一条路径都不能漏。</summary>
        private void RestoreOtherCameras()
        {
            if (mutedCameras.Count == 0)
            {
                return;
            }

            foreach (System.Collections.Generic.KeyValuePair<Camera, bool> pair in mutedCameras)
            {
                if (pair.Key != null)
                {
                    pair.Key.enabled = pair.Value;
                }
            }

            if (logFlow)
            {
                Debug.Log($"[VideoFullscreen] 已恢复 {mutedCameras.Count} 台相机的渲染。", this);
            }

            mutedCameras.Clear();
        }

        /// <summary>
        /// 窗口尺寸变了就重新适配画面。
        ///
        /// 为什么必须有这段：Screen.fullScreenMode 的切换是异步的，调用之后
        /// Screen.width / height 要过一两帧才变成新值。只在 prepare 完成时适配一次的话，
        /// 视频会按「切全屏之前的窗口尺寸」摆位——表现就是画面只占屏幕一角，
        /// 或者超出屏幕被切掉。开船原型那台 depth=100 的相机不影响 Overlay Canvas，
        /// 但它自带的全屏/竖屏布局会改窗口尺寸，所以这个场景特别容易撞上。
        /// </summary>
        private void RefreshAspectIfScreenChanged()
        {
            if (screen == null || renderTexture == null)
            {
                return;
            }

            if (Screen.width == lastScreenWidth && Screen.height == lastScreenHeight)
            {
                return;
            }

            if (logFlow && lastScreenWidth > 0)
            {
                Debug.Log($"[VideoFullscreen] 屏幕尺寸变化 {lastScreenWidth}x{lastScreenHeight} → " +
                          $"{Screen.width}x{Screen.height}，重新适配画面。", this);
            }

            lastScreenWidth = Screen.width;
            lastScreenHeight = Screen.height;
            ApplyAspect(renderTexture.width, renderTexture.height);
        }

        /// <summary>跳过输入。本工程禁旧 Input，只认新 Input System。</summary>
        private static bool WasSkipPressed()
        {
            Keyboard keyboard = Keyboard.current;

            if (keyboard != null &&
                (keyboard.escapeKey.wasPressedThisFrame ||
                 keyboard.spaceKey.wasPressedThisFrame ||
                 keyboard.enterKey.wasPressedThisFrame))
            {
                return true;
            }

            Mouse mouse = Mouse.current;
            return mouse != null && mouse.leftButton.wasPressedThisFrame;
        }

        private IEnumerator EndRoutine(string reason)
        {
            if (finishing)
            {
                yield break;
            }

            finishing = true;

            if (logFlow)
            {
                Debug.Log($"[VideoFullscreen] 收尾（{reason}）。", this);
            }

            if (player != null && player.isPlaying)
            {
                player.Stop();
            }

            if (canvasGroup != null && fadeOutSeconds > 0.01f)
            {
                float elapsed = 0f;

                while (elapsed < fadeOutSeconds)
                {
                    elapsed += Time.unscaledDeltaTime;
                    canvasGroup.alpha = 1f - Mathf.Clamp01(elapsed / fadeOutSeconds);
                    yield return null;
                }
            }

            IsPlaying = false;
            playRoutine = null;

            if (hideOnFinish && canvas != null)
            {
                canvas.gameObject.SetActive(false);
            }

            RestoreGame();
            Finished?.Invoke();
            onFinished.Invoke();
            finishing = false;

            DeactivateIfRequested();
        }

        /// <summary>
        /// 播完把整个物体禁用。必须放在最后一步：
        /// SetActive(false) 会中断当前协程，所有收尾（恢复时间、释放纹理、通知外部）都要先做完。
        /// </summary>
        private void DeactivateIfRequested()
        {
            if (!deactivateSelfOnFinish)
            {
                return;
            }

            if (logFlow)
            {
                Debug.Log("[VideoFullscreen] 播放结束，Video 物体已禁用（画面与解码器一并释放）。", this);
            }

            gameObject.SetActive(false);
        }

        private void FinishImmediately(string reason)
        {
            IsPlaying = false;
            finishing = true;
            playRoutine = null;

            if (player != null && player.isPlaying)
            {
                player.Stop();
            }

            if (hideOnFinish && canvas != null)
            {
                canvas.gameObject.SetActive(false);
            }

            RestoreGame();
            Finished?.Invoke();
            onFinished.Invoke();
            finishing = false;

            if (logFlow)
            {
                Debug.Log($"[VideoFullscreen] 直接放行（{reason}），游戏正常开始。", this);
            }

            DeactivateIfRequested();
        }

        private bool HasPlayableSource()
        {
            if (player == null)
            {
                return false;
            }

            if (clipOverride != null)
            {
                return true;
            }

            if (player.source == VideoSource.Url)
            {
                return !string.IsNullOrWhiteSpace(player.url);
            }

            return player.clip != null;
        }

        private double EstimateLength()
        {
            if (player.clip != null)
            {
                return player.clip.length;
            }

            return 30.0;
        }

        /// <summary>
        /// 接管原 VideoPlayer：统一改成 RenderTexture 输出。
        /// 原来的 CameraNearPlane 会把视频按相机视口拉伸，宽高比一不匹配就变形，
        /// 而且没法做 Cover 裁切——这就是「换了输出模式才能真全屏」的原因。
        /// </summary>
        private void TakeOverPlayer()
        {
            player.playOnAwake = false;

            // 场景里 VideoPlayer 的 Play On Awake 可能是勾上的（Unity 自动补的默认值就是 1），
            // 原生组件会先于本组件开播，导致「视频已经播了一段才开始全屏」。
            // 这里直接掐掉，时序完全交给 PlayRoutine。
            if (player.isPlaying)
            {
                player.Stop();
            }

            player.isLooping = false;
            player.waitForFirstFrame = true;
            player.skipOnDrop = true;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.targetTexture = null;
            player.targetCamera = null;
            player.targetCameraAlpha = 0f;

            player.loopPointReached -= HandleLoopPointReached;
            player.loopPointReached += HandleLoopPointReached;
            player.errorReceived -= HandleErrorReceived;
            player.errorReceived += HandleErrorReceived;

            AudioSource audio = GetComponent<AudioSource>();

            if (audio != null)
            {
                player.audioOutputMode = VideoAudioOutputMode.AudioSource;
                player.SetTargetAudioSource(0, audio);
            }
            else
            {
                player.audioOutputMode = VideoAudioOutputMode.None;
            }
        }

        private void BuildStage()
        {
            GameObject canvasObject = new GameObject("VideoFullscreenCanvas",
                typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));

            // 放到场景根级：如果挂在某个 Canvas 下面，会继承父 Canvas 的渲染设置，层级不可控
            canvasObject.transform.SetParent(null, false);

            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = canvasSortingOrder;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            // ConstantPixelSize + scaleFactor 1：sizeDelta 就是真实像素，宽高比换算才准
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = 1f;

            canvasGroup = canvasObject.GetComponent<CanvasGroup>();
            canvasGroup.alpha = 1f;
            canvasGroup.blocksRaycasts = true;
            canvasGroup.interactable = false;

            GameObject imageObject = new GameObject("Screen", typeof(RawImage));
            imageObject.transform.SetParent(canvasObject.transform, false);

            screen = imageObject.GetComponent<RawImage>();
            screen.color = backgroundColor;
            screen.raycastTarget = true;

            RectTransform rect = screen.rectTransform;            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private void EnsureRenderTexture(int width, int height)
        {
            if (renderTexture != null && renderTexture.width == width && renderTexture.height == height)
            {
                return;
            }

            if (renderTexture != null)
            {
                renderTexture.Release();
                Destroy(renderTexture);
            }

            renderTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
            {
                name = "VideoFullscreenRT",
            };
            renderTexture.Create();
        }

        /// <summary>Cover / Contain 摆放。这是「不变形又能铺满」的唯一办法。</summary>
        private void ApplyAspect(float videoWidth, float videoHeight)
        {
            if (screen == null || videoHeight <= 0.01f)
            {
                return;
            }

            float screenWidth = Screen.width;
            float screenHeight = Screen.height;
            float videoAspect = videoWidth / videoHeight;
            float screenAspect = screenWidth / Mathf.Max(1f, screenHeight);

            float width;
            float height;

            if (fillScreen)
            {
                if (videoAspect > screenAspect)
                {
                    height = screenHeight;
                    width = height * videoAspect;
                }
                else
                {
                    width = screenWidth;
                    height = width / videoAspect;
                }
            }
            else
            {
                if (videoAspect > screenAspect)
                {
                    width = screenWidth;
                    height = width / videoAspect;
                }
                else
                {
                    height = screenHeight;
                    width = height * videoAspect;
                }
            }

            RectTransform rect = screen.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(width, height);

            // 记下这次适配用的屏幕尺寸，Update 里据此判断要不要重算
            lastScreenWidth = Screen.width;
            lastScreenHeight = Screen.height;

            if (logFlow)
            {
                Debug.Log($"[VideoFullscreen] 画面适配：屏幕 {Screen.width}x{Screen.height}，" +
                          $"视频 {videoWidth:0}x{videoHeight:0}，" +
                          $"绘制 {width:0}x{height:0}（{(fillScreen ? "Cover 裁切" : "Contain 留边")}）。", this);
            }
        }

        /// <summary>
        /// 冻结游戏时间。Time.timeScale = 0 之后：
        ///   · Time.deltaTime 变 0 → 移动、动画、计时、刷怪全部停住；
        ///   · VideoPlayer 走自己的时钟，画面和声音照常；
        ///   · 本类所有等待都用 Time.unscaledDeltaTime，所以入口不会被自己冻死。
        ///
        /// 保存原值而不是硬写回 1：如果玩家在别处已经把 timeScale 调过（暂停菜单等），
        /// 这里恢复到原状才对。
        /// </summary>
        private void FreezeGame()
        {
            if (!freezeGameWhilePlaying || timeScaleFrozen)
            {
                return;
            }

            savedTimeScale = Time.timeScale > 0.0001f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            timeScaleFrozen = true;

            if (logFlow)
            {
                Debug.Log($"[VideoFullscreen] 游戏已冻结（timeScale {savedTimeScale} → 0），" +
                          "视频播完或跳过时自动恢复。", this);
            }
        }

        /// <summary>恢复游戏时间。所有退出路径都必须走到这里，否则游戏会永久静止。</summary>
        private void RestoreGame()
        {
            // 相机恢复放在最前面，且不受 timeScaleFrozen 影响：
            // 「没播成」的路径下 timeScale 可能没冻过，但相机可能已经被禁用了
            RestoreOtherCameras();

            if (!timeScaleFrozen)
            {
                return;
            }

            Time.timeScale = savedTimeScale;
            timeScaleFrozen = false;

            if (logFlow)
            {
                Debug.Log($"[VideoFullscreen] 游戏时间已恢复（timeScale {savedTimeScale}）。", this);
            }
        }

        private void ApplyFullscreenWindow()
        {
            if (Screen.fullScreenMode == FullScreenMode.FullScreenWindow)
            {
                return;
            }

            if (logFlow)
            {
                Debug.Log($"[VideoFullscreen] 切全屏窗口（原 {Screen.width}x{Screen.height} {Screen.fullScreenMode}）。", this);
            }

            Screen.fullScreenMode = FullScreenMode.FullScreenWindow;
        }

        private void HandleLoopPointReached(VideoPlayer source)
        {
            if (IsPlaying && !finishing)
            {
                StartCoroutine(EndRoutine("播放完成"));
            }
        }

        private void HandleErrorReceived(VideoPlayer source, string message)
        {
            Debug.LogWarning($"[VideoFullscreen] VideoPlayer 报错：{message}。跳过开场直接放行。", this);
            FinishImmediately("播放器报错");
        }

        private void OnDisable()
        {
            // 安全网：物体被禁用时如果时间还冻着，必须解开。
            // 冻住的 timeScale 没有任何 UI 提示，玩家只会觉得「游戏卡死了」。
            RestoreGame();
        }

        private void OnDestroy()
        {
            // 同 OnDisable：销毁路径也要把时间交还，否则退出播放后全局静止
            RestoreGame();

            if (player != null)
            {
                player.loopPointReached -= HandleLoopPointReached;
                player.errorReceived -= HandleErrorReceived;
            }

            if (renderTexture != null)
            {
                renderTexture.Release();
                Destroy(renderTexture);
                renderTexture = null;
            }

            if (canvas != null)
            {
                Destroy(canvas.gameObject);
            }
        }
    }
}
