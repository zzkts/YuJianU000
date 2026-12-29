using System;
using System.Collections.Generic;
using UnityEngine;

namespace Yujian.Codex
{
    /// <summary>
    /// 图鉴的收集状态。职责：
    ///   1. 记住哪些物品已经解锁（按稳定 id）；
    ///   2. 提供 <see cref="Unlock(string)"/> / <see cref="IsUnlocked(string)"/>；
    ///   3. 解锁时发事件，图鉴 UI 自己订阅刷新。
    ///
    /// 2026-12-13 本轮只做运行时状态：不写存档。
    /// 以后接存档时，把 unlockedIds 交给一个 SaveParticipant 即可，本类其余逻辑不用动。
    ///
    /// 不判断物品存不存在——那是 <see cref="CodexCatalog"/> 的事；
    /// 不知道 UI，也不碰场景。
    /// </summary>
    [DisallowMultipleComponent]
    public class CodexCollection : MonoBehaviour
    {
        [Tooltip("图鉴配置表。留空时优先加载 Resources/CodexCatalog，再退回内置占位表")]
        [SerializeField] private CodexCatalog catalog;

        private readonly HashSet<string> unlockedIds = new HashSet<string>();

        private static CodexCollection instance;

        /// <summary>全局唯一实例。没有时在 Play Mode 自动补一个。</summary>
        public static CodexCollection Instance => EnsureInstance();

        /// <summary>配置表。第一次读取时解析。</summary>
        public CodexCatalog Catalog
        {
            get
            {
                if (catalog == null)
                {
                    catalog = CodexCatalog.LoadOrPlaceholder();
                }

                return catalog;
            }
        }

        /// <summary>新解锁一件物品时触发，参数是配置表里的那一行。</summary>
        public event Action<CodexEntry> OnEntryUnlocked;

        /// <summary>已解锁件数（用于“已收集 3 / 6”这类显示）。</summary>
        public int UnlockedCount => unlockedIds.Count;

        /// <summary>已解锁的原始 id 集合，只读。</summary>
        public IReadOnlyCollection<string> UnlockedIds => unlockedIds;

        /// <summary>这件物品解锁了没有。id 为空一律视为未解锁。</summary>
        public bool IsUnlocked(string id)
        {
            return !string.IsNullOrEmpty(id) && unlockedIds.Contains(id);
        }

        /// <summary>这一行配置解锁了没有。</summary>
        public bool IsUnlocked(CodexEntry entry)
        {
            return entry != null && IsUnlocked(entry.id);
        }

        /// <summary>
        /// 解锁一件物品。已经解锁过返回 false，不重复发事件。
        /// 配置表里不存在这个 id 时报错并返回 false——静默解锁一个表里没有的物品，
        /// 只会表现为「日志说解锁了，图鉴里却找不到」。
        /// </summary>
        public bool Unlock(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                Debug.LogWarning("[CodexCollection] Unlock 收到空 id，已忽略。", this);
                return false;
            }

            if (unlockedIds.Contains(id))
            {
                return false;
            }

            CodexEntry entry = Catalog != null ? Catalog.Find(id) : null;

            if (entry == null)
            {
                Debug.LogError($"[CodexCollection] 配置表里没有 id 为「{id}」的图鉴物品，" +
                               "无法解锁。请先在 CodexCatalog 里补上这一行。", this);
                return false;
            }

            unlockedIds.Add(id);

            Debug.Log($"[CodexCollection] 解锁图鉴物品「{entry.displayName}」（{id}），" +
                      $"已收集 {unlockedIds.Count} 件。", this);

            // 2026-12-26：在出海战斗里解锁的图鉴物品，同步记进「本趟拾取」（右侧图标栏用）
            CodexRunPickups.Record(id);
            OnEntryUnlocked?.Invoke(entry);
            return true;
        }

        /// <summary>[调试] 解锁配置表里的全部物品，方便验收 UI。</summary>
        [ContextMenu("调试：解锁全部图鉴物品")]
        public void DebugUnlockAll()
        {
            CodexCatalog source = Catalog;

            if (source == null)
            {
                return;
            }

            for (int i = 0; i < source.Entries.Count; i++)
            {
                CodexEntry entry = source.Entries[i];

                if (entry != null)
                {
                    Unlock(entry.id);
                }
            }
        }

        /// <summary>清空解锁状态。只用于测试。</summary>
        public void ClearAll()
        {
            unlockedIds.Clear();
        }

        /// <summary>场景里没有就补一个，保证图鉴 UI 与调试入口都能拿到它。</summary>
        public static CodexCollection EnsureInstance()
        {
            if (instance != null)
            {
                return instance;
            }

            instance = FindFirstObjectByType<CodexCollection>(FindObjectsInactive.Include);

            if (instance == null && Application.isPlaying)
            {
                GameObject host = new GameObject("[CodexCollection]");
                instance = host.AddComponent<CodexCollection>();
            }

            return instance;
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Debug.LogWarning("[CodexCollection] 场景中存在多个图鉴收集组件，已保留最先初始化的那个。", this);
                Destroy(this);
                return;
            }

            instance = this;
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }
    }
}
