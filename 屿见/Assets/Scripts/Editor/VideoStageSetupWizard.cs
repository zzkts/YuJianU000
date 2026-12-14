using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;
using Yujian.UI;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 在 Test 场景里一键生成「全屏视频播放器」物体（2026-12-04）。
    ///
    /// 为什么必须由编辑器来建、而不是直接改 .unity 文件：
    ///   Unity 正开着这个项目时，外部对场景文件的修改会在编辑器保存时被它内存里的版本覆盖，
    ///   而手写 VideoPlayer 的原生序列化字段一旦有偏差，场景会直接打不开。
    ///   这种活儿交给编辑器自己序列化才安全。
    ///
    /// 用法：菜单「屿见 → 视频 → 在 Test 场景创建全屏视频播放器」，点完直接 Play。
    /// </summary>
    public static class VideoStageSetupWizard
    {
        private const string TargetScenePath = "Assets/Scenes/Test.unity";
        private const string PreferredFolder = "Assets/Video";
        private const string RootName = "Video";

        [MenuItem("屿见/视频/在 Test 场景创建全屏视频播放器", false, 560)]
        public static void CreateInTestScene()
        {
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("全屏视频",
                    "请先退出 Play Mode。\n\n运行中创建的物体不会被保存，白做一次。", "知道了");
                return;
            }

            VideoClip clip = FindPreferredClip();

            if (clip == null)
            {
                EditorUtility.DisplayDialog("全屏视频",
                    "项目里没有找到任何 VideoClip。\n\n" +
                    "先把 mp4 拖进 Assets/Video，等导入完成（不要有红色报错）后再点这个菜单。", "知道了");
                return;
            }

            if (!OpenTargetScene())
            {
                return;
            }

            GameObject existing = FindExistingStage();

            if (existing != null)
            {
                Selection.activeGameObject = existing;
                EditorGUIUtility.PingObject(existing);
                EditorUtility.DisplayDialog("全屏视频",
                    $"场景里已经有「{existing.name}」，已在 Hierarchy 中选中。\n\n" +
                    "要换视频改它的 VideoPlayer.Clip 即可。", "好");
                return;
            }

            GameObject root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "创建全屏视频播放器");

            // VideoPlayer：输出方式交给 VideoFullscreenStage 在运行时接管，
            // 这里只要保证「不自动播、不循环、有片源、有音频出口」。
            VideoPlayer player = root.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.isLooping = false;
            player.waitForFirstFrame = true;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.clip = clip;

            AudioSource audio = root.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.volume = 1f;

            player.audioOutputMode = VideoAudioOutputMode.AudioSource;
            player.SetTargetAudioSource(0, audio);

            // 全屏、适配、跳过、收尾都在这个组件里
            root.AddComponent<VideoFullscreenStage>();

            Scene scene = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Selection.activeGameObject = root;

            Debug.Log($"[VideoFullscreen] 已在 {scene.name} 创建「{RootName}」：" +
                      $"{clip.width}x{clip.height}、{clip.length:0.0} 秒。场景已保存，可以直接 Play。", root);

            EditorUtility.DisplayDialog("全屏视频",
                $"完成。\n\n物体：{RootName}\n视频：{clip.name}\n" +
                $"{clip.width}x{clip.height}，{clip.length:0.0} 秒\n\n" +
                "场景已自动保存。直接 Play 即可看到全屏开场。\n\n" +
                "想调整：选中 Video 物体，Inspector 里的 Video Fullscreen Stage 有\n" +
                "Cover/Contain、是否跳过、是否切窗口全屏等开关。", "好");
        }

        private static bool OpenTargetScene()
        {
            Scene active = SceneManager.GetActiveScene();

            if (active.path == TargetScenePath)
            {
                return true;
            }

            if (!System.IO.File.Exists(TargetScenePath))
            {
                EditorUtility.DisplayDialog("全屏视频",
                    $"找不到 {TargetScenePath}。\n\n场景可能改名或移走了，请手动打开目标场景后再点菜单。",
                    "知道了");
                return false;
            }

            // 当前场景有未保存改动时先问一句，不替用户做决定
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return false;
            }

            EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);
            return true;
        }

        private static GameObject FindExistingStage()
        {
            VideoFullscreenStage stage = Object.FindFirstObjectByType<VideoFullscreenStage>(
                FindObjectsInactive.Include);

            return stage != null ? stage.gameObject : null;
        }

        /// <summary>优先 Assets/Video 下的视频；没有就取全项目第一个。都没有返回 null。</summary>
        private static VideoClip FindPreferredClip()
        {
            List<VideoClip> preferred = new List<VideoClip>();
            List<VideoClip> others = new List<VideoClip>();

            string[] guids = AssetDatabase.FindAssets("t:VideoClip");

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);

                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }

                VideoClip clip = AssetDatabase.LoadAssetAtPath<VideoClip>(path);

                if (clip == null)
                {
                    continue;
                }

                if (path.StartsWith(PreferredFolder))
                {
                    preferred.Add(clip);
                }
                else
                {
                    others.Add(clip);
                }
            }

            if (preferred.Count > 0)
            {
                return preferred[0];
            }

            return others.Count > 0 ? others[0] : null;
        }

        [MenuItem("屿见/视频/列出项目里的视频…", false, 561)]
        public static void ListClips()
        {
            string[] guids = AssetDatabase.FindAssets("t:VideoClip");

            if (guids.Length == 0)
            {
                Debug.Log("[VideoFullscreen] 项目里没有任何 VideoClip。" +
                          "如果 Assets/Video 里有 mp4 却查不到，说明导入时报错了，去看 Console 的 0xc00d5212。");
                return;
            }

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                VideoClip clip = AssetDatabase.LoadAssetAtPath<VideoClip>(path);

                if (clip == null)
                {
                    continue;
                }

                Debug.Log($"[VideoFullscreen] {i + 1}. {clip.name} — {clip.width}x{clip.height}，" +
                          $"{clip.length:0.0} 秒，{path}", clip);
            }
        }
    }
}
