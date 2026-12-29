using UnityEngine;
using UnityEngine.UI;

namespace Yujian.UI
{
    /// <summary>
    /// 场景实体「图鉴」按钮（BottomNav/Button_图鉴）的点击绑定（2026-12-26）。
    ///
    /// 原来「图鉴」按钮由 <see cref="CodexBootstrap"/> 在 Play 时 new 出来并用代码 AddListener——
    /// 编辑期 Hierarchy 里看不到，位置/样式都没法调（「隐性的 UI」）。
    /// 现在 Test 场景的 BottomNav 下是实体按钮，由本组件在 Awake 把 onClick 接到
    /// <see cref="CodexUI.Toggle"/>；Bootstrap 检测到场景已有 Button_图鉴 会跳过创建，
    /// 场景里没有时仍照旧运行时生成（兜底），两条路径行为一致。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Button))]
    public class CodexNavButton : MonoBehaviour
    {
        private void Awake()
        {
            // 只在 Awake 取一次组件，不上热路径
            Button button = GetComponent<Button>();

            if (button != null)
            {
                button.onClick.AddListener(CodexUI.Toggle);
            }
        }
    }
}
