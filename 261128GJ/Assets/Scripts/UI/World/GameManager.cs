using System;
using System.Collections.Generic;
using UnityEngine;
using ExpeditionAnew.Data;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 世界层渲染内容的激活切换：纯 enum 状态机 + entry 表，由页号单一驱动。
    ///
    /// - 状态：<see cref="WorldState"/> 只有 P1/P2/P3，数值 0/1/2 与 <see cref="WorldSceneState"/>
    ///   的 Battle/Camp/Settings 同页同义（那套语义命名留给已废弃的 <see cref="WorldScenePresenter"/>），
    ///   本类按页号命名，避免「第几页」和「哪个世界」再出现第二套翻译。
    /// - 条目：每条 <see cref="WorldEntry"/> 用 <c>state</c> 显式声明自己代表哪个世界，绝不按下标
    ///   或对象名查找，因此移动场景层级不会静默错配。
    /// - 切换：目标 entry 的 root 激活，其余 entry 的 root 关闭；<c>root</c> 为空的条目直接跳过
    ///   （P3 占位子树还没搭好时也不会抛异常）。切换是硬切，不做淡入，理由见
    ///   <see cref="ApplyState"/>。
    /// - 幂等：同一状态重复调用不重播、不重写相机颜色。
    /// - 同步：可选订阅 <see cref="PagePager.PageChanged"/>，并在 <c>OnEnable</c> 用
    ///   <see cref="PagePager.CurrentPage"/> 对齐一次；<c>OnDisable</c>/<c>OnDestroy</c> 必须退订。
    ///
    /// 注意：本类只管场景根下的世界层（`Game/P1..P3`），**绝不**写 UI 页面根
    /// （`Game UI/Pages/Track/P1..P3`）的 active 状态与 CanvasGroup，那两者由
    /// <see cref="PagePager"/> 独占。
    /// </summary>
    public sealed class GameManager : MonoBehaviour
    {
        /// <summary>
        /// 世界状态。0 = P1（远征/战斗）、1 = P2（角色/营地）、2 = P3（设置）。
        /// 与 <see cref="WorldSceneState"/> 的数值一一对应，页号映射统一走
        /// <see cref="WorldSceneStateMap.FromPage"/>，因此两套枚举不会各自漂移。
        /// </summary>
        public enum WorldState
        {
            P1 = 0,
            P2 = 1,
            P3 = 2
        }

        /// <summary>一个世界画面条目。`state` 显式声明它代表哪一页的世界。</summary>
        [Serializable]
        public sealed class WorldEntry
        {
            [Tooltip("该条目对应的世界状态（显式值，不是列表位置）。")]
            public WorldState state;

            [Tooltip("该世界画面的根节点；切换时整体激活/关闭。允许为空，为空时跳过该条目。")]
            public GameObject root;

            [Tooltip("可选：切到该世界时生效的相机背景色（仅在被驱动时写入，不会自建相机）。")]
            public Camera backgroundCamera;

            [Tooltip("可选：相机背景色。仅当 backgroundCamera 非空时写入。")]
            public Color cameraBackground = Color.black;

            [Tooltip("预留：该世界的淡入时长。当前实现是硬切（世界根不是 UI Graphic，见类注释）。")]
            public float fadeSeconds = 0.15f;
        }

        [Header("世界画面条目（每页一条，state 显式填写）")]
        [SerializeField] private WorldEntry[] entries = Array.Empty<WorldEntry>();

        [Header("初始状态")]
        [Tooltip("启动时（还没有页切换信号之前）应显示的世界。")]
        [SerializeField] private WorldState initialState = WorldState.P1;

        [Header("页号来源")]
        [Tooltip("可选：页切换事件源。为空时只接受外部 ApplyPage 调用。")]
        [SerializeField] private PagePager pager;

        [Tooltip("开启则在 OnEnable 订阅 pager.PageChanged，并用 pager.CurrentPage 同步一次。")]
        [SerializeField] private bool subscribeToPager = true;

        /// <summary>已告警过的重复状态，避免 OnValidate 每次序列化都刷同一条警告。</summary>
        private readonly HashSet<WorldState> duplicateWarned = new();

        private WorldState current = WorldState.P1;
        private bool applied;
        private bool subscribed;

        /// <summary>当前生效的世界状态。</summary>
        public WorldState Current => current;

        /// <summary>当前状态对应的页号（0=P1，1=P2，2=P3）。</summary>
        public int CurrentPageIndex => (int)current;

        // ------------------------------------------------------------------ 生命周期

        private void Awake()
        {
            // 先把条目归位，避免场景里手工留下的中间态在首帧露出来。
            ApplyState(initialState, false);
        }

        private void OnEnable()
        {
            Subscribe();
            if (subscribed) ApplyState(FromPage(pager.CurrentPage), false);
        }

        private void OnDisable() => Unsubscribe();

        private void OnDestroy() => Unsubscribe();

        private void Subscribe()
        {
            if (subscribed || !subscribeToPager || !pager) return;
            pager.PageChanged += OnPageChanged;
            subscribed = true;
        }

        /// <summary>
        /// 退订。重复订阅会让一次翻页被应用两次，因此禁用/销毁两条路径都必须走到这里，
        /// 且用 <see cref="subscribed"/> 保证幂等。
        /// </summary>
        private void Unsubscribe()
        {
            if (!subscribed) return;
            if (pager) pager.PageChanged -= OnPageChanged;
            subscribed = false;
        }

        private void OnPageChanged(int page) => ApplyPage(page);

        // ------------------------------------------------------------------ 公开 API

        /// <summary>由页号推动状态机。0/1/2 → P1/P2/P3；越界一律钳制到 P1（与 pager 一致），不抛异常。</summary>
        public void ApplyPage(int pageIndex) => ApplyState(FromPage(pageIndex), true);

        /// <summary>
        /// 直接指定状态（诊断/过场用）。幂等：状态未变时立即返回，既不重播也不重写相机颜色。
        ///
        /// 为什么不做淡入：世界层根节点只有 Transform 与其下的 <c>SpriteRenderer</c>，不是 UI
        /// Graphic，<see cref="IUiTween"/> 的入口全部只接受 <c>CanvasGroup</c> / <c>RectTransform</c>，
        /// 对非 UI 对象调用无效；而 AGENTS.md §5 禁止绕过门面直接调 XTween。因此这里硬切
        /// <c>SetActive</c>，<c>animate</c> 与 <see cref="WorldEntry.fadeSeconds"/> 仅为日后迁移保留。
        /// </summary>
        public void ApplyState(WorldState state, bool animate = true)
        {
            if (applied && state == current) return;

            applied = true;
            current = state;

            int count = entries?.Length ?? 0;
            for (int i = 0; i < count; i++)
            {
                var entry = entries[i];
                // 空条目/空根节点一律静默跳过：P3 子树可能由场景搭建进度决定是否已存在。
                if (entry == null || !entry.root) continue;

                bool target = entry.state == state;
                if (entry.root.activeSelf != target) entry.root.SetActive(target);

                // 只有目标世界的相机设置生效；不同世界可各带一台相机。
                if (target && entry.backgroundCamera)
                    entry.backgroundCamera.backgroundColor = entry.cameraBackground;
            }
        }

        /// <summary>诊断：某状态是否已绑定了根节点。</summary>
        public bool HasEntry(WorldState state)
        {
            if (entries == null) return false;
            for (int i = 0; i < entries.Length; i++)
                if (entries[i] != null && entries[i].state == state && entries[i].root) return true;
            return false;
        }

        /// <summary>
        /// 运行时装配入口：由组合根在没有场景实例时注入条目表（已存在的 <c>entries</c> 会被覆盖）。
        /// 只写条目与订阅源，<b>不</b>改变 <see cref="ApplyState"/> 的切换语义；调用方需自行触发一次
        /// <see cref="ApplyPage"/>。用于场景里还没挂好 <c>GameManager</c> 时的兜底，幂等由调用方保证。
        /// </summary>
        public void Configure(IReadOnlyList<WorldEntry> worldEntries, PagePager pageSource = null)
        {
            if (worldEntries == null) return;
            var list = new List<WorldEntry>(worldEntries.Count);
            for (int i = 0; i < worldEntries.Count; i++)
                if (worldEntries[i] != null) list.Add(worldEntries[i]);
            entries = list.ToArray();
            if (pageSource && pageSource != pager)
            {
                Unsubscribe();
                pager = pageSource;
            }
            // 条目刚换过：清掉「已应用」标记，让下一次 ApplyState 真正写一次激活状态
            // （否则当前状态与 initialState 相同会被幂等短路，世界根永远不会切换）。
            applied = false;
            if (isActiveAndEnabled) Subscribe();
        }

        /// <summary>Inspector 手动测试入口：重放初始状态（即使当前已经是该状态）。</summary>
        [ContextMenu("Apply Initial State")]
        private void ApplyInitialState()
        {
            applied = false;
            ApplyState(initialState, false);
        }

        // ------------------------------------------------------------------ 内部

        /// <summary>页号 → 状态。复用 <see cref="WorldSceneStateMap"/> 的钳制规则，再显式翻译，避免数值耦合。</summary>
        private static WorldState FromPage(int page) => WorldSceneStateMap.FromPage(page) switch
        {
            WorldSceneState.Camp => WorldState.P2,
            WorldSceneState.Settings => WorldState.P3,
            _ => WorldState.P1
        };

        /// <summary>重复 state 只告警一次（每个状态一次），其余条目保持可编辑。</summary>
        private void OnValidate()
        {
            if (entries == null) return;

            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                if (entry == null) continue;
                if (entry.fadeSeconds < 0f) entry.fadeSeconds = 0f;

                for (int j = i + 1; j < entries.Length; j++)
                {
                    if (entries[j] == null || entries[j].state != entry.state) continue;
                    if (duplicateWarned.Add(entry.state))
                        GameLog.WarnAlways(LogCategory.World, $"[GameManager] 世界条目「{entry.state}」重复，切换时只认第一个带根节点的条目。");
                    break;
                }
            }
        }
    }
}
