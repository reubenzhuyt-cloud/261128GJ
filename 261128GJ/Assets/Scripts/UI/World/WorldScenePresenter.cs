using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using ExpeditionAnew.Data;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 「世界画面」呈现器：按当前页切换 UI 背后的世界视觉，并保证与 pager 永不失同步。
    ///
    /// - 状态机极简：<see cref="WorldSceneState"/> 只由页号推动（<see cref="ApplyPage"/>），
    ///   不自己持有第二份「当前页」。
    /// - 每条 <see cref="WorldEntry"/> 显式给出 <c>state</c> 与它自己的根节点/精灵/相机设置，
    ///   绝不按下标或对象名查找，因此移动场景层级不会静默错配。
    /// - 切换策略：默认短交叉淡入（<see cref="CrossFadeSeconds"/>）；把
    ///   <see cref="crossFade"/> 关掉则硬切。两种策略都保证同一时刻只有目标项在推进，
    ///   且切换在途时再次切换会立刻接管（不排队、不挂死）。
    /// - 全部引用可空：缺失的项只告警一次并跳过，绝不抛异常。
    ///
    /// 注意：本类只管「世界画面」，不写任何页面 CanvasGroup —— 页面可见性归 PagePager 独占。
    /// </summary>
    [System.Obsolete("由 GameManager 取代，见 ui/world.md")]
    public sealed class WorldScenePresenter : MonoBehaviour
    {
        /// <summary>一个世界画面条目。`state` 显式声明它代表哪一页的世界。</summary>
        [Serializable]
        public struct WorldEntry
        {
            [Tooltip("该条目对应的世界状态（显式值，不是列表位置）。")]
            public WorldSceneState state;

            [Tooltip("该世界画面的根节点；切换时按 alpha 淡入淡出。")]
            public CanvasGroup root;

            [Tooltip("可选：该世界画面专属的精灵；留空表示不需在代码里改图，由场景摆放决定。")]
            public SpriteRenderer artwork;

            [Tooltip("可选：切到该世界时生效的相机背景色（仅在被驱动时写入，不会自建相机）。")]
            public Camera backgroundCamera;

            [Tooltip("可选：相机背景色。仅当 backgroundCamera 非空时写入。")]
            public Color cameraBackground;
        }

        /// <summary>交叉淡入时长（秒）。默认策略；改这里即可整体调整世界切换的观感。</summary>
        public const float CrossFadeSeconds = 0.15f;

        [Header("世界画面条目（每页一条，state 显式填写）")]
        [SerializeField] private WorldEntry[] entries = Array.Empty<WorldEntry>();

        [Header("切换策略")]
        [Tooltip("开启：短交叉淡入（默认 0.15s）。关闭：立即硬切。")]
        [SerializeField] private bool crossFade = true;

        [Header("初始状态")]
        [Tooltip("启动时（还没有页切换信号之前）应显示的世界。")]
        [SerializeField] private WorldSceneState initialState = WorldSceneState.Battle;

        private readonly HashSet<WorldSceneState> warned = new();
        private Coroutine fading;
        private WorldSceneState current = WorldSceneState.Battle;

        /// <summary>当前生效的世界状态。</summary>
        public WorldSceneState Current => current;

        private void Awake()
        {
            // 启动先把所有条目归位，避免场景里手工留下的中间态在首帧露出来。
            ApplyState(initialState, false);
        }

        /// <summary>
        /// 由页号推动状态机。这是唯一的外部入口，调用方应挂到 pager 的 PageChanged，
        /// 因此世界画面不可能与 UI 页面脱同步。
        /// </summary>
        public void ApplyPage(int page)
        {
            ApplyState(WorldSceneStateMap.FromPage(page), crossFade);
        }

        /// <summary>直接指定状态（诊断/过场用）。</summary>
        public void ApplyState(WorldSceneState state, bool animate)
        {
            current = state;
            ApplyCamera(state);

            if (fading != null)
            {
                StopCoroutine(fading);
                fading = null;
            }

            if (!animate || !isActiveAndEnabled)
            {
                for (int i = 0; i < entries.Length; i++)
                    SetAlpha(entries[i], entries[i].state == state ? 1f : 0f);
                return;
            }

            fading = StartCoroutine(CrossFade(state));
        }

        private IEnumerator CrossFade(WorldSceneState target)
        {
            // 快照起始 alpha，保证从任意中间态接管都不会跳。
            int count = entries?.Length ?? 0;
            var from = new float[count];
            for (int i = 0; i < count; i++) from[i] = entries[i].root ? entries[i].root.alpha : 0f;

            float elapsed = 0f;
            while (elapsed < CrossFadeSeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = CrossFadeSeconds > 0f ? Mathf.Clamp01(elapsed / CrossFadeSeconds) : 1f;
                for (int i = 0; i < count; i++)
                {
                    float goal = entries[i].state == target ? 1f : 0f;
                    SetAlpha(entries[i], Mathf.Lerp(from[i], goal, t));
                }
                yield return null;
            }

            for (int i = 0; i < count; i++)
                SetAlpha(entries[i], entries[i].state == target ? 1f : 0f);
            fading = null;
        }

        private void SetAlpha(WorldEntry entry, float alpha)
        {
            if (!entry.root)
            {
                if (warned.Add(entry.state))
                    GameLog.WarnAlways(LogCategory.World, $"[WorldScenePresenter] 世界条目「{entry.state}」缺少根节点引用，已跳过。");
                return;
            }

            if (!Mathf.Approximately(entry.root.alpha, alpha)) entry.root.alpha = alpha;
            // 只有目标世界可交互；其余只保留绘制，不吞掉 UI 的射线。
            bool visible = alpha > 0.001f;
            bool interactive = alpha > 0.5f;
            if (entry.root.blocksRaycasts != interactive) entry.root.blocksRaycasts = interactive;
            if (entry.root.interactable != interactive) entry.root.interactable = interactive;
            if (visible && !entry.root.gameObject.activeSelf) entry.root.gameObject.SetActive(true);
        }

        private void ApplyCamera(WorldSceneState state)
        {
            if (entries == null) return;
            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                if (!entry.backgroundCamera) continue;
                // 只有目标世界的相机设置生效；不同世界可各带一台相机。
                if (entry.state != state) continue;
                entry.backgroundCamera.backgroundColor = entry.cameraBackground;
            }
        }

        /// <summary>诊断：某状态是否已绑定了根节点。</summary>
        public bool HasEntry(WorldSceneState state)
        {
            if (entries == null) return false;
            for (int i = 0; i < entries.Length; i++)
                if (entries[i].state == state && entries[i].root) return true;
            return false;
        }
    }
}
