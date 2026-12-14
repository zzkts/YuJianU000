using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using Yujian.Audio;

namespace Yujian.EditorTools
{
    /// <summary>
    /// 按钮点击音（三选一）的落地向导。
    ///
    /// 三步，对应三个菜单项，都可以重复运行：
    ///   ① 把三份 WAV 的导入参数调好，并写进 AudioCatalog（UiClick / UiClickB / UiClickC 三条）；
    ///   ② 把 <see cref="UiClickSfxBinder"/> 挂到当前场景的 EventSystem 上；
    ///   ③ 自检：配置表、AudioManager、绑定器、素材是否都到位，缺哪一环直接说。
    ///
    /// 不直接改 .unity / .asset 文本，全部走 Unity API 并 MarkSceneDirty，由编辑器自己写盘。
    /// </summary>
    public static class UiClickSfxSetupWizard
    {
        private const string CatalogPath = "Assets/Data/Audio/AudioCatalog.asset";
        private const string ClipFolder = "Assets/Audio/SFX/UI";

        /// <summary>变体表：ID ↔ 文件。顺序与 UiClickSfx.Variants 一致。</summary>
        private static readonly (AudioId id, string file, string note)[] Variants =
        {
            (AudioId.UiClick, "sfx_ui_click_a.wav", "A5 低"),
            (AudioId.UiClickB, "sfx_ui_click_b.wav", "C#6 中"),
            (AudioId.UiClickC, "sfx_ui_click_c.wav", "E6 高"),
        };

        [MenuItem("屿见/音频/① 写入按钮点击音效（三选一）", false, 200)]
        public static void WriteCatalogEntries()
        {
            AudioCatalog catalog = AssetDatabase.LoadAssetAtPath<AudioCatalog>(CatalogPath);

            if (catalog == null)
            {
                Debug.LogError($"[按钮音效] 找不到音频配置表 {CatalogPath}。" +
                               "请先运行菜单「屿见/通用模块/配置通用模块（事件·音频·UI）」。");
                return;
            }

            int created = 0;
            int updated = 0;
            int missing = 0;

            for (int i = 0; i < Variants.Length; i++)
            {
                (AudioId id, string file, string note) = Variants[i];
                string path = $"{ClipFolder}/{file}";
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);

                if (clip == null)
                {
                    Debug.LogError($"[按钮音效] 找不到 {path}（{note}）。" +
                                   "文件被移走或没导入成功，请检查后重跑本菜单。");
                    missing++;
                    continue;
                }

                ConfigureImporter(path);

                AudioCatalog.Entry entry = catalog.EditorGetOrCreateEntry(id, out bool isNew);
                entry.EditorSet(clip, AudioChannel.Ui, 1f, Vector2.one, 0.03f, false, 3f, 40f);

                if (isNew)
                {
                    created++;
                }
                else
                {
                    updated++;
                }
            }

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();

            Debug.Log($"[按钮音效] 配置表已写入：新增 {created} 条，更新 {updated} 条" +
                      (missing > 0 ? $"，缺失 {missing} 条（见上面的错误）" : "。") +
                      $"\n条目：{string.Join(" / ", System.Array.ConvertAll(Variants, v => $"{v.id}={v.note}"))}" +
                      $"\n下一步：菜单「屿见/音频/② 把绑定器挂到场景 EventSystem」，然后 Ctrl+S 保存场景。", catalog);
        }

        [MenuItem("屿见/音频/② 把绑定器挂到场景 EventSystem", false, 201)]
        public static void AddBinderToEventSystem()
        {
            EventSystem eventSystem = Object.FindFirstObjectByType<EventSystem>();

            if (eventSystem == null)
            {
                Debug.LogError("[按钮音效] 当前场景里没有 EventSystem。请先确认 UI 能正常点击（Canvas 下应有一个 EventSystem）。");
                return;
            }

            if (eventSystem.GetComponent<UiClickSfxBinder>() != null)
            {
                Debug.Log($"[按钮音效] 「{eventSystem.name}」上已经有绑定器了，没有重复添加。", eventSystem);
                return;
            }

            Undo.AddComponent<UiClickSfxBinder>(eventSystem.gameObject);
            EditorSceneManager.MarkSceneDirty(eventSystem.gameObject.scene);

            Debug.Log($"[按钮音效] 已把绑定器挂到「{eventSystem.name}」。\n" +
                      "Ctrl+S 保存场景后生效。\n" +
                      "注意：这一步是**可选**的——不挂也会在运行时自动创建一个常驻实例。\n" +
                      "运行时才生成的按钮（商店列表、背包格子）需要实例化后调用 UiClickSfxBinder.Bind(button)。", eventSystem);
        }

        [MenuItem("屿见/音频/③ 自检：按钮音效链路", false, 202)]
        public static void SelfCheck()
        {
            StringBuilder report = new StringBuilder("[按钮音效] 自检\n");
            int problems = 0;

            AudioCatalog catalog = AssetDatabase.LoadAssetAtPath<AudioCatalog>(CatalogPath);
            report.AppendLine(catalog != null
                ? $"  ✓ 配置表 {CatalogPath}"
                : $"  ✗ 配置表缺失：{CatalogPath}");

            if (catalog == null)
            {
                problems++;
            }

            for (int i = 0; i < Variants.Length; i++)
            {
                (AudioId id, string file, string note) = Variants[i];
                string path = $"{ClipFolder}/{file}";
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);

                if (clip == null)
                {
                    report.AppendLine($"  ✗ {id}（{note}）：文件不存在 {path}");
                    problems++;
                    continue;
                }

                bool inCatalog = catalog != null && catalog.TryGet(id, out _);
                report.AppendLine(inCatalog
                    ? $"  ✓ {id}（{note}）：{file}，{clip.length:0.000}s，{clip.frequency}Hz"
                    : $"  ✓ {id}（{note}）：配置表里没配，运行时会走 Resources 兜底（一样会响）");
            }

            AudioManager manager = Object.FindFirstObjectByType<AudioManager>();

            if (manager == null)
            {
                report.AppendLine("  ✗ 场景里没有 AudioManager，播放请求会被丢弃");
                problems++;
            }
            else
            {
                SerializedObject serialized = new SerializedObject(manager);
                SerializedProperty catalogProperty = serialized.FindProperty("catalog");

                if (catalogProperty == null)
                {
                    report.AppendLine("  ✗ AudioManager 上找不到 catalog 字段（脚本是否已编译？）");
                    problems++;
                }
                else if (catalogProperty.objectReferenceValue == null)
                {
                    report.AppendLine("  ✗ AudioManager 的 catalog 字段是空的，所有音效都是空操作");
                    problems++;
                }
                else
                {
                    report.AppendLine($"  ✓ AudioManager 已接配置表「{catalogProperty.objectReferenceValue.name}」");
                }
            }

            EventSystem eventSystem = Object.FindFirstObjectByType<EventSystem>();

            if (eventSystem == null)
            {
                report.AppendLine("  ✗ 场景里没有 EventSystem，按钮本身也点不了");
                problems++;
            }
            else if (eventSystem.GetComponent<UiClickSfxBinder>() == null)
            {
                report.AppendLine("  ✓ EventSystem 上没挂绑定器——运行时会自动创建（不挂也能用）");
            }
            else
            {
                report.AppendLine($"  ✓ 绑定器在「{eventSystem.name}」上");
            }

            report.AppendLine(problems == 0
                ? "  结论：链路完整。进 Play 模式点任意按钮即可听到；未做 Play 验收前不要当作已验收。"
                : $"  结论：有 {problems} 处待修（见上）。");

            if (problems == 0)
            {
                Debug.Log(report.ToString(), catalog);
            }
            else
            {
                Debug.LogWarning(report.ToString(), catalog);
            }
        }

        /// <summary>
        /// UI 短音效的导入参数：解压到内存 + PCM 不压缩。
        /// 10KB 的点击音用压缩格式只会增加解码开销，还可能在连点时引入起播延迟。
        /// </summary>
        private static void ConfigureImporter(string path)
        {
            AudioImporter importer = AssetImporter.GetAtPath(path) as AudioImporter;

            if (importer == null)
            {
                Debug.LogWarning($"[按钮音效] 取不到 {path} 的导入器，跳过导入参数设置（不影响播放，只影响起播延迟）。");
                return;
            }

            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.PCM;
            settings.preloadAudioData = true;
            importer.defaultSampleSettings = settings;
            importer.forceToMono = true;
            importer.SaveAndReimport();
        }
    }
}
