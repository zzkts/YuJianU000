using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// 开场过场动画（2026-12-04 重写）。
///
/// 原来的版本只在 loopPointReached 里隐藏「过场动画显示」，缺三件事：
///   1. 不处理全屏 —— 画面按显示层原有的尺寸走，不会铺满屏幕；
///   2. 不处理镜头优先级 —— 场景里 depth 更高的相机（比如开船原型的 BoatCamera，
///      depth = 100）会盖在过场画面上；
///   3. loopPointReached 在 Start 里订阅 —— 短视频可能在订阅之前就播完了，事件永远收不到。
///
/// 现在这个版本按「镜头 → 冻结 → 层级 → 适配 → 播放 → 收尾」六步走，
/// 每一步都可以在 Inspector 上单独关掉。
///
/// 字段 videoPlayer / 过场动画显示 保持原名，场景里的赋值不会丢。
/// </summary>
public class 开场动画 : MonoBehaviour
{
    [Header("引用")]
    [Tooltip("场景里的 VideoPlayer。为空时自动在同物体查找")]
    public VideoPlayer videoPlayer;

    [Tooltip("过场动画的显示层（含 RawImage 的面板或 Canvas）。播完会被隐藏")]
    public GameObject 过场动画显示;

    [Header("播放")]
    [Tooltip("进入场景自动播放。VideoPlayer 上的 Play On Awake 应该是关的，由这里统一驱动")]
    public bool 自动播放 = true;

    [Tooltip("播放结束后隐藏「过场动画显示」")]
    public bool 播完自动隐藏 = true;

    [Header("镜头优先级")]
    [Tooltip("播放期间禁用场景里其他所有相机，让过场画面绝对优先。\n\n" +
             "开船原型那台 depth = 100 的 BoatCamera 就是靠这个让位的。\n" +
             "播放期间 Game 视图会报「No cameras rendering」黄字，属于预期，播完自动恢复")]
    public bool 过场镜头优先 = true;

    [Tooltip("把显示层所在的 Canvas 临时提到最高层级（32000），播完还原")]
    public bool 提升显示层级 = true;

    [Header("画面")]
    [Tooltip("填满屏幕：按屏幕比例铺满并裁掉溢出边缘。关掉则完整显示、多余处留黑边")]
    public bool 填满屏幕 = true;

    [Tooltip("播放期间冻结游戏（Time.timeScale = 0）。视频不受影响，游戏的移动/计时/刷怪会停住")]
    public bool 播放时冻结游戏 = true;

    [Header("调试")]
    public bool 打印日志 = true;

    private readonly Dictionary<Camera, bool> 被禁用相机 = new Dictionary<Camera, bool>();
    private Canvas 显示层画布;
    private int 原层级;
    private bool 已记录层级;
    private RawImage 显示图;
    private int 上次屏宽;
    private int 上次屏高;
    private float 原时间缩放 = 1f;
    private bool 已冻结;
    private bool 已收尾;
    private bool 显示层是自动创建的;
    private RenderTexture 自建纹理;

    private void Awake()
    {
        if (videoPlayer == null)
        {
            videoPlayer = GetComponent<VideoPlayer>();
        }

        // 订阅放 Awake：短视频可能在 Start 之前就播完，Start 里订阅会漏事件。
        // 这个项目已经因为「事件晚订一步」翻车过。
        if (videoPlayer != null)
        {
            videoPlayer.loopPointReached -= 播放结束;
            videoPlayer.loopPointReached += 播放结束;
            videoPlayer.prepareCompleted -= 准备完成;
            videoPlayer.prepareCompleted += 准备完成;
        }
    }

    private void Start()
    {
        if (videoPlayer == null)
        {
            Debug.LogError("[开场动画] 没有 VideoPlayer，开场无法播放，直接放行。", this);
            收尾("没有播放器");
            return;
        }

        if (videoPlayer.clip == null && string.IsNullOrEmpty(videoPlayer.url))
        {
            Debug.LogWarning("[开场动画] VideoPlayer 上没有视频，直接放行。", this);
            收尾("没有视频");
            return;
        }

        找到显示层();

        if (过场镜头优先)
        {
            应用镜头优先();
        }

        if (播放时冻结游戏)
        {
            冻结游戏();
        }

        if (提升显示层级)
        {
            提升层级();
        }

        if (videoPlayer.isPrepared)
        {
            准备完成(videoPlayer);
        }
        else
        {
            videoPlayer.Prepare();
        }

        if (自动播放 && !videoPlayer.isPlaying)
        {
            videoPlayer.Play();
        }

        if (打印日志)
        {
            Debug.Log($"[开场动画] 开始播放，屏幕 {Screen.width}x{Screen.height}，" +
                      $"{(填满屏幕 ? "填满" : "完整显示")}。", this);
        }

        // 有些情况下 loopPointReached 不会来（视频卡住），用长度兜底
        开始兜底计时();
    }

    private void Update()
    {
        if (已收尾)
        {
            return;
        }

        // 每帧扫一遍：船原型这类系统是运行时才建相机的，只在 Start 禁一次会漏
        if (过场镜头优先)
        {
            应用镜头优先();
        }

        // 窗口尺寸变了（切全屏是异步的）就重新摆画面
        if (Screen.width != 上次屏宽 || Screen.height != 上次屏高)
        {
            适配尺寸();
        }
    }

    /// <summary>
    /// 找显示层。找不到就**自动建一个全屏层**——这是黑屏最常见的原因：
    /// VideoPlayer 把画面解码到 RenderTexture，但场景里没有任何 Image 显示这个纹理，
    /// 结果就是「视频在播、屏幕全黑、Console 也不报错」。
    /// 本组件宁可在运行时补一个，也不要求使用者记住拖引用。
    /// </summary>
    private void 找到显示层()
    {
        if (过场动画显示 == null)
        {
            Debug.LogWarning("[开场动画] 过场动画显示 没有赋值，已自动创建全屏显示层。" +
                             "（如果不需要手动层，这条警告可以忽略）", this);

            过场动画显示 = 创建显示层();
            显示层是自动创建的 = true;
        }

        显示图 = 过场动画显示.GetComponent<RawImage>();

        if (显示图 == null)
        {
            显示图 = 过场动画显示.GetComponentInChildren<RawImage>(true);
        }

        显示层画布 = 过场动画显示.GetComponent<Canvas>();

        if (显示层画布 == null)
        {
            显示层画布 = 过场动画显示.GetComponentInParent<Canvas>();
        }

        // 关键：非 Overlay 的 Canvas 依赖相机渲染，而「过场镜头优先」会把相机全禁掉，
        // 那种情况下画面会跟着一起消失。统一改成 Overlay，画面就不再依赖任何相机。
        if (显示层画布 != null && 显示层画布.renderMode != RenderMode.ScreenSpaceOverlay)
        {
            if (打印日志)
            {
                Debug.Log($"[开场动画] 显示层原本是 {显示层画布.renderMode}，" +
                          "改为 ScreenSpaceOverlay（否则禁相机时画面会一起消失）。", this);
            }

            显示层画布.renderMode = RenderMode.ScreenSpaceOverlay;
        }

        确保输出纹理();
    }

    /// <summary>
    /// 保证 VideoPlayer 真的有一个 RenderTexture 输出，并且显示层指向它。
    /// 三种情况都处理：输出模式不对、纹理为空、纹理尺寸和视频不一致。
    /// </summary>
    private void 确保输出纹理()
    {
        if (videoPlayer == null)
        {
            return;
        }

        if (videoPlayer.renderMode != VideoRenderMode.RenderTexture)
        {
            videoPlayer.renderMode = VideoRenderMode.RenderTexture;
        }

        float 视频宽 = videoPlayer.width > 0 ? videoPlayer.width : 1920f;
        float 视频高 = videoPlayer.height > 0 ? videoPlayer.height : 1080f;

        int 宽 = Mathf.Max(2, Mathf.RoundToInt(视频宽));
        int 高 = Mathf.Max(2, Mathf.RoundToInt(视频高));

        RenderTexture 当前 = videoPlayer.targetTexture;

        if (当前 == null || 当前.width != 宽 || 当前.height != 高)
        {
            RenderTexture 新纹理 = new RenderTexture(宽, 高, 0, RenderTextureFormat.ARGB32)
            {
                name = "SplashVideoRT",
                hideFlags = HideFlags.DontSave,
            };
            新纹理.Create();

            // 上一次自建的纹理要释放，否则每次重建都漏一张整屏大小的 RT
            if (自建纹理 != null && 自建纹理 != 当前)
            {
                自建纹理.Release();
                Destroy(自建纹理);
            }

            自建纹理 = 新纹理;
            videoPlayer.targetTexture = 新纹理;

            if (打印日志)
            {
                Debug.Log($"[开场动画] 新建输出纹理 {宽}x{高}。", this);
            }
        }

        if (显示图 != null)
        {
            显示图.texture = videoPlayer.targetTexture;
            显示图.color = Color.white;
        }
    }

    /// <summary>运行时兜底：建一个根级 Overlay Canvas + 全屏 RawImage。</summary>
    private GameObject 创建显示层()
    {
        GameObject 画布物体 = new GameObject("AutoSplashCanvas",
            typeof(Canvas), typeof(CanvasScaler));

        // 挂在根级：放进别的 Canvas 下会继承它的渲染设置，层级和尺寸都不可控
        画布物体.transform.SetParent(null, false);

        Canvas 画布 = 画布物体.GetComponent<Canvas>();
        画布.renderMode = RenderMode.ScreenSpaceOverlay;
        画布.sortingOrder = 32000;

        CanvasScaler 缩放 = 画布物体.GetComponent<CanvasScaler>();
        // ConstantPixelSize + 1：sizeDelta 就是真实像素，宽高比换算才准
        缩放.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        缩放.scaleFactor = 1f;

        GameObject 图物体 = new GameObject("Screen", typeof(RawImage));
        图物体.transform.SetParent(画布物体.transform, false);

        RawImage 图 = 图物体.GetComponent<RawImage>();
        图.color = Color.white;
        图.raycastTarget = false;

        RectTransform 矩形 = 图.rectTransform;
        矩形.anchorMin = Vector2.zero;
        矩形.anchorMax = Vector2.one;
        矩形.offsetMin = Vector2.zero;
        矩形.offsetMax = Vector2.zero;

        return 画布物体;
    }

    private void 提升层级()
    {
        if (显示层画布 == null)
        {
            return;
        }

        if (!已记录层级)
        {
            原层级 = 显示层画布.sortingOrder;
            已记录层级 = true;
        }

        显示层画布.overrideSorting = true;
        显示层画布.sortingOrder = 32000;

        if (打印日志)
        {
            Debug.Log($"[开场动画] 显示层层级 {原层级} → 32000，盖住所有 UI。", this);
        }
    }

    /// <summary>
    /// 让过场画面绝对优先：把除自己以外所有已启用相机临时禁用。
    /// Camera.allCameras 只返回「当前启用」的，所以每帧调用天然能捕获新创建的相机。
    /// </summary>
    private void 应用镜头优先()
    {
        Camera[] 全部 = Camera.allCameras;

        for (int i = 0; i < 全部.Length; i++)
        {
            Camera 相机 = 全部[i];

            if (相机 == null || 被禁用相机.ContainsKey(相机))
            {
                continue;
            }

            被禁用相机[相机] = 相机.enabled;
            相机.enabled = false;

            if (打印日志)
            {
                Debug.Log($"[开场动画] 过场镜头优先：禁用相机「{相机.name}」（depth {相机.depth}）。", this);
            }
        }
    }

    private void 恢复相机()
    {
        if (被禁用相机.Count == 0)
        {
            return;
        }

        foreach (KeyValuePair<Camera, bool> 项 in 被禁用相机)
        {
            if (项.Key != null)
            {
                项.Key.enabled = 项.Value;
            }
        }

        if (打印日志)
        {
            Debug.Log($"[开场动画] 已恢复 {被禁用相机.Count} 台相机。", this);
        }

        被禁用相机.Clear();
    }

    private void 冻结游戏()
    {
        if (已冻结)
        {
            return;
        }

        原时间缩放 = Time.timeScale > 0.0001f ? Time.timeScale : 1f;
        Time.timeScale = 0f;
        已冻结 = true;

        if (打印日志)
        {
            Debug.Log($"[开场动画] 游戏已冻结（timeScale {原时间缩放} → 0）。", this);
        }
    }

    private void 恢复游戏()
    {
        if (!已冻结)
        {
            return;
        }

        Time.timeScale = 原时间缩放;
        已冻结 = false;

        if (打印日志)
        {
            Debug.Log($"[开场动画] 游戏时间已恢复（timeScale {原时间缩放}）。", this);
        }
    }

    /// <summary>视频准备完成后才知道真实分辨率，尺寸适配必须在这里做。</summary>
    private void 准备完成(VideoPlayer vp)
    {
        // prepare 之后 width/height 才可靠，这里再校正一次输出纹理
        确保输出纹理();
        适配尺寸();
    }

    private void 适配尺寸()
    {
        if (显示图 == null || videoPlayer == null)
        {
            return;
        }

        float 视频宽 = videoPlayer.width > 0 ? videoPlayer.width : 1920f;
        float 视频高 = videoPlayer.height > 0 ? videoPlayer.height : 1080f;

        if (视频高 <= 0.01f)
        {
            return;
        }

        上次屏宽 = Screen.width;
        上次屏高 = Screen.height;

        float 屏宽 = Screen.width;
        float 屏高 = Screen.height;
        float 视频比 = 视频宽 / 视频高;
        float 屏幕比 = 屏宽 / Mathf.Max(1f, 屏高);

        float 宽;
        float 高;

        if (填满屏幕)
        {
            // Cover：哪个方向不够就按哪个方向放大，溢出部分被父级裁掉
            if (视频比 > 屏幕比)
            {
                高 = 屏高;
                宽 = 高 * 视频比;
            }
            else
            {
                宽 = 屏宽;
                高 = 宽 / 视频比;
            }
        }
        else
        {
            // Contain：完整显示，短边留黑边
            if (视频比 > 屏幕比)
            {
                宽 = 屏宽;
                高 = 宽 / 视频比;
            }
            else
            {
                高 = 屏高;
                宽 = 高 * 视频比;
            }
        }

        RectTransform 矩形 = 显示图.rectTransform;
        矩形.anchorMin = new Vector2(0.5f, 0.5f);
        矩形.anchorMax = new Vector2(0.5f, 0.5f);
        矩形.pivot = new Vector2(0.5f, 0.5f);
        矩形.anchoredPosition = Vector2.zero;
        矩形.sizeDelta = new Vector2(宽, 高);

        if (打印日志)
        {
            Debug.Log($"[开场动画] 画面适配：屏幕 {屏宽:0}x{屏高:0}，视频 {视频宽:0}x{视频高:0}，" +
                      $"绘制 {宽:0}x{高:0}（{(填满屏幕 ? "裁切" : "留边")}）。", this);
        }
    }

    /// <summary>兜底：loopPointReached 在某些情况下不会触发（视频卡在最后一帧），按长度加余量强收。</summary>
    private void 开始兜底计时()
    {
        float 长度 = videoPlayer != null && videoPlayer.length > 0.01 ? (float)videoPlayer.length : 30f;
        StartCoroutine(兜底收尾(长度 + 2f));
    }

    private System.Collections.IEnumerator 兜底收尾(float 秒)
    {
        float 已过 = 0f;

        while (已过 < 秒 && !已收尾)
        {
            已过 += Time.unscaledDeltaTime;
            yield return null;
        }

        if (!已收尾)
        {
            Debug.LogWarning($"[开场动画] 超过 {秒:0.#} 秒仍未收到播放结束，强制收尾。", this);
            收尾("播放超时");
        }
    }

    public void 播放结束(VideoPlayer vp)
    {
        收尾("播放完成");
    }

    /// <summary>
    /// 收尾。每条退出路径都要走这里，否则会出现「相机全黑」「游戏永久静止」这类无法自行恢复的状态。
    /// </summary>
    private void 收尾(string 原因)
    {
        if (已收尾)
        {
            return;
        }

        已收尾 = true;

        if (videoPlayer != null && videoPlayer.isPlaying)
        {
            videoPlayer.Stop();
        }

        恢复相机();
        恢复游戏();

        if (提升显示层级 && 已记录层级 && 显示层画布 != null)
        {
            显示层画布.sortingOrder = 原层级;
        }

        if (播完自动隐藏 && 过场动画显示 != null)
        {
            过场动画显示.SetActive(false);
        }

        // 自动建的显示层用完就销毁，免得一个空 Canvas 永远留在场景里占层级
        if (显示层是自动创建的 && 过场动画显示 != null)
        {
            Destroy(过场动画显示);
            过场动画显示 = null;
        }

        if (打印日志)
        {
            Debug.Log($"[开场动画] 收尾（{原因}），游戏可以开始了。", this);
        }
    }

    private void OnDisable()
    {
        // 安全网：物体被禁用时如果相机还全黑/时间还冻着，必须解开
        恢复相机();
        恢复游戏();
    }

    private void OnDestroy()
    {
        恢复相机();
        恢复游戏();

        if (videoPlayer != null)
        {
            videoPlayer.loopPointReached -= 播放结束;
            videoPlayer.prepareCompleted -= 准备完成;
            videoPlayer.targetTexture = null;
        }

        if (自建纹理 != null)
        {
            自建纹理.Release();
            Destroy(自建纹理);
            自建纹理 = null;
        }
    }
}
