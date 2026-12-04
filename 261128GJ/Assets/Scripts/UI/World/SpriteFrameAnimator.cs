using System;
using UnityEngine;
using ExpeditionAnew.Data;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 纯 C# 轮询的 Sprite3D 帧动画机：不依赖 <c>Animator</c> / <c>AnimationClip</c> /
    /// <c>.controller</c>，靠每帧写材质上的 <c>_MainTex</c> 与 <c>_MainTex_ST</c> 播放帧动画。
    ///
    /// 为什么不用 Animator：一个动画会产出一个 AnimationClip + 一个 AnimatorController，
    /// 叠加上「待机/攻击/走路/收击」就要维护四个 controller 与状态机；而这里每个动画只是
    /// 「一张共享图集 + 一串帧矩形」，播放本质就是改一个 <c>float4</c>。
    ///
    /// 动画数据来自 <see cref="SpriteAnimationLibrary"/> 资产：本组件只按 <c>clipId</c> 查表。
    /// **它不认识状态机** —— 何时切哪个 clip 由 <see cref="PlayerAnimationStateMachine"/> 决定，
    /// 这里只管「把某个 clip 播出来」。这是两者的解耦点。
    ///
    /// 写材质走 <see cref="MaterialPropertyBlock"/>：不改共享材质、不产生 Material 实例。
    /// 代价是该渲染器退出 SRP Batcher 批处理，对单个角色完全可接受。
    ///
    /// **硬约束：本组件绝不写 <c>transform</c> 的任何字段**（<c>localScale</c> /
    /// <c>localPosition</c> / <c>localRotation</c> 一次都不碰）。帧动画只允许改材质上的
    /// <c>_MainTex</c> 与 <c>_MainTex_ST</c>；立牌位置、缩放、朝向由场景与其它组件负责。
    /// 早期版本曾按每帧裁切矩形补偿几何，实测会压扁角色并让其滑进屏幕深度，已整体删除。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SpriteFrameAnimator : MonoBehaviour
    {
        private const int MaxFrameStepsPerTick = 64;

        private static readonly Vector2 DefaultCanvasSize = new Vector2(256f, 256f);
        private const float DefaultPixelsPerUnit = 100f;

        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int MainTexStId = Shader.PropertyToID("_MainTex_ST");

        [Tooltip("动画库。Play(clipId) 在这个资产里按 id 查 clip。")]
        [SerializeField] private SpriteAnimationLibrary library;

        [Tooltip("Awake / OnEnable 时自动播放的 clip id。留空则回落到 library 的 defaultClipId。")]
        [SerializeField] private string defaultClipId;

        [Tooltip("组件启用时自动播放默认 clip。")]
        [SerializeField] private bool playOnEnable = true;

        [Tooltip("负责渲染的 Renderer。留空时自动取本物体上的 Renderer。")]
        [SerializeField] private Renderer target;

        [Tooltip("单帧画布尺寸（像素）。预导出的角色动画都是 256×256；贴图读不到时用作兜底。")]
        [SerializeField] private Vector2 canvasSize = new Vector2(256f, 256f);

        [Tooltip("贴图的 Pixels Per Unit。素材统一为 100。")]
        [SerializeField] private float pixelsPerUnit = 100f;

        [Tooltip("播放速度倍率。1 = 按 fps 原速，0 = 暂停推进。")]
        [SerializeField] private float playbackSpeed = 1f;

        private MaterialPropertyBlock propertyBlock;

        private SpriteAnimationClip currentClip;
        private string currentClipId;
        private int currentFrame;
        private float frameTimer;
        private bool playing;
        private bool paused;
        private bool loopOverride;
        private bool hasLoopOverride;
        private Action oneShotCallback;
        private bool completedFired;
        private bool warnedMissingRenderer;

        private bool appliedValid;
        private Texture appliedTexture;
        private Vector4 appliedUvRect;
        private int appliedFrame = -1;

        /// <summary>帧号变化时派发新帧下标（含首次应用时的第 0 帧）。</summary>
        public event Action<int> FrameChanged;

        /// <summary>非循环动画播到最后一帧时派发一次 clip id。</summary>
        public event Action<string> AnimationCompleted;

        /// <summary>是否正在推进（已播放且未暂停、未播完）。</summary>
        public bool IsPlaying => playing && !paused;

        /// <summary>当前 clip id；未播放时为空串。</summary>
        public string CurrentClipId => string.IsNullOrEmpty(currentClipId) ? string.Empty : currentClipId;

        /// <summary>当前动画名（等同 <see cref="CurrentClipId"/>，保留旧调用点）。</summary>
        public string CurrentAnimation => CurrentClipId;

        /// <summary>当前帧下标；无动画时为 -1。</summary>
        public int CurrentFrame => currentClip != null ? currentFrame : -1;

        /// <summary>绑定的动画库；可为空。</summary>
        public SpriteAnimationLibrary Library => library;

        /// <summary>
        /// 换一套动画库（例如同一槽位换成另一种怪物的外观）。
        ///
        /// 只改 <see cref="library"/> 并重置播放状态，**不碰 transform、不建对象**：
        /// 下一帧 <see cref="Play"/> 会把新库里的帧写进同一个渲染器的 MPB。
        /// 旧 clip 的引用必须一起丢掉，否则 <see cref="Tick"/> 会拿旧库的帧继续播。
        /// </summary>
        /// <returns>库真的变了才返回 true；同一声明返回 false（幂等，不打断正在播的动画）。</returns>
        public bool SetLibrary(SpriteAnimationLibrary next)
        {
            if (ReferenceEquals(library, next))
            {
                return false;
            }

            library = next;
            currentClip = null;
            currentClipId = string.Empty;
            currentFrame = 0;
            frameTimer = 0f;
            playing = false;
            paused = false;
            hasLoopOverride = false;
            loopOverride = false;
            oneShotCallback = null;
            completedFired = false;
            appliedValid = false;
            appliedFrame = -1;

            ValidateLibrary();
            return true;
        }


        /// <summary>
        /// 播放指定 clip。
        ///
        /// <paramref name="restart"/> 为 false（默认）时的规则：
        /// <list type="bullet">
        /// <item>同一 clip **正在播放** → 什么都不做（不重播、不重置时间、不重写材质）。</item>
        /// <item>同一 clip **已播完 / 已暂停 / 已停止** → **从第 0 帧重新播放**。
        ///       这是「玩家重按攻击键」应有的行为：攻击播完后再次按键要能再打一次。</item>
        /// </list>
        /// <paramref name="restart"/> 为 true 时无论当前状态都从第 0 帧重来。
        /// </summary>
        public void Play(string clipId, bool restart = false)
        {
            if (TryBegin(clipId, restart, null, false))
            {
                playing = true;
                paused = false;
            }
        }

        /// <summary>
        /// 播放一次并停在最后一帧；播完回调 <paramref name="onComplete"/>。
        ///
        /// <paramref name="restart"/> 默认 true：PlayOnce 的语义就是「再放一遍」，
        /// 同一 clip 正在播放时也会从第 0 帧重来，否则连按无法重新触发攻击。
        /// </summary>
        public void PlayOnce(string clipId, bool restart = true, Action onComplete = null)
        {
            if (!TryBegin(clipId, restart, onComplete, true))
            {
                return;
            }

            playing = true;
            paused = false;
        }

        /// <summary>停止并清空播放状态，保留当前帧画面。</summary>
        public void Stop()
        {
            playing = false;
            paused = false;
            frameTimer = 0f;
            oneShotCallback = null;
            hasLoopOverride = false;
        }

        /// <summary>暂停推进；当前帧画面不变。</summary>
        public void Pause()
        {
            if (playing)
            {
                paused = true;
            }
        }

        /// <summary>恢复推进。</summary>
        public void Resume()
        {
            if (playing)
            {
                paused = false;
            }
        }

        /// <summary>
        /// 推进时间。参数是**未乘 playbackSpeed** 的秒数；<see cref="Update"/> 传 <c>Time.deltaTime</c>，
        /// 测试直接传固定步长即可获得确定性。
        /// </summary>
        public void Tick(float deltaSeconds)
        {
            if (!playing || paused || !(deltaSeconds > 0f))
            {
                return;
            }

            float speed = playbackSpeed > 0f ? playbackSpeed : 0f;
            if (speed <= 0f)
            {
                return;
            }

            SpriteAnimationClip clip = currentClip;
            if (clip == null || clip.FrameCount == 0)
            {
                return;
            }

            bool loop = hasLoopOverride ? loopOverride : clip.loop;
            frameTimer += deltaSeconds * speed;

            for (int step = 0; step < MaxFrameStepsPerTick; step++)
            {
                float duration = clip.DurationOf(currentFrame);
                if (duration <= 0f)
                {
                    break;
                }

                if (frameTimer < duration)
                {
                    return;
                }

                frameTimer -= duration;
                int next = currentFrame + 1;

                if (next >= clip.FrameCount)
                {
                    if (loop)
                    {
                        next = 0;
                    }
                    else
                    {
                        // 非循环：停在最后一帧，剩余时间丢弃，完成事件只触发一次。
                        frameTimer = 0f;
                        playing = false;
                        paused = false;
                        EnsureFrameApplied(clip, clip.FrameCount - 1);
                        FireCompletedOnce();
                        return;
                    }
                }

                SetFrame(clip, next);
            }
        }

        /// <summary>清掉已下发的材质覆盖，让渲染器回到共享材质原样。</summary>
        public void ClearMaterialOverrides()
        {
            appliedValid = false;
            appliedFrame = -1;

            Renderer r = ResolveRenderer();
            if (r == null)
            {
                return;
            }

            r.SetPropertyBlock(null);
        }

        private void Awake()
        {
            ValidateLibrary();
        }

        /// <summary>自愈一次序列化数据：剔空 clip、修正非法 fps、丢弃长度不符的 frameDurations。</summary>
        private void ValidateLibrary()
        {
            if (library == null || library.clips == null)
            {
                return;
            }

            library.RemoveNullEntries();
            for (int i = 0; i < library.clips.Length; i++)
            {
                library.clips[i]?.Validate();
            }
        }

        private void OnEnable()
        {
            // 已在播放时不打断（禁用再启用不该把动画重置回第 0 帧）。
            if (!playOnEnable || playing)
            {
                return;
            }

            string id = !string.IsNullOrEmpty(defaultClipId)
                ? defaultClipId
                : library != null ? library.defaultClipId : null;

            if (!string.IsNullOrEmpty(id))
            {
                Play(id);
            }
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        private void OnValidate()
        {
            RepairSettings();

            // 预制体资产 / 导入阶段没有有效场景，此时写材质或 transform 会触发编辑器报错，跳过。
            if (!gameObject.scene.IsValid())
            {
                return;
            }

            // 编辑期参数改动后重刷当前帧的预览，避免 Inspector 里看到的还是旧参数算出来的结果。
            if (currentClip != null)
            {
                appliedFrame = -1;
                RefreshCurrentFrame();
            }
        }

        /// <summary>
        /// 把非法设置修回可用默认值，返回是否真的改动过。
        ///
        /// **只在值非法时修复**（<c>&lt;= 0</c> / NaN / Infinity）。值合法但与默认值不同
        /// （例如设计师填了 320×320）时**绝不改写** —— 否则每次 OnValidate 都会把手填值冲回默认。
        ///
        /// 纯参数修复、不碰 transform / 材质，因此可以在 EditMode 测试里直接调用。
        /// </summary>
        public bool RepairSettings()
        {
            bool changed = false;

            if (!IsPositiveFinite(pixelsPerUnit))
            {
                pixelsPerUnit = DefaultPixelsPerUnit;
                changed = true;
            }

            if (!IsPositiveFinite(canvasSize.x) || !IsPositiveFinite(canvasSize.y))
            {
                canvasSize = DefaultCanvasSize;
                changed = true;
            }

            return changed;
        }

        private static bool IsPositiveFinite(float value) =>
            value > 0f && !float.IsInfinity(value) && !float.IsNaN(value);

        private bool TryBegin(string clipId, bool restart, Action onComplete, bool once)
        {
            if (string.IsNullOrEmpty(clipId))
            {
                return false;
            }

            SpriteAnimationClip clip = library != null ? library.Find(clipId) : null;
            if (clip == null)
            {
                GameLog.WarnAlways(LogCategory.Animation, $"[SpriteFrameAnimator] 动画库里没有 clip「{clipId}」（{name}）。");
                return false;
            }

            bool sameClip = currentClip == clip;

            // 只有「同一 clip 且真的在推进」才是幂等目标。
            // 暂停 / 播完 / 已停止都落到下面的重播分支（重按攻击键要能再打一次）。
            bool activelyPlaying = sameClip && playing && !paused;

            // 幂等：同一 clip、非强制重播、且正在推进 → 什么都不做，不重播、不重置时间、不重写材质。
            if (activelyPlaying && !restart)
            {
                if (once)
                {
                    oneShotCallback = onComplete;
                    hasLoopOverride = true;
                    loopOverride = false;
                }

                return true;
            }

            currentClip = clip;
            currentClipId = clipId;
            frameTimer = 0f;
            completedFired = false;
            oneShotCallback = once ? onComplete : null;
            hasLoopOverride = once;
            loopOverride = false;

            if (clip.frames == null || clip.frames.Length == 0)
            {
                GameLog.WarnAlways(LogCategory.Animation, $"[SpriteFrameAnimator] clip「{clipId}」没有任何帧（{name}）。");
                return false;
            }

            currentFrame = 0;
            appliedFrame = -1;
            EnsureFrameApplied(clip, 0);
            return true;
        }

        private void SetFrame(SpriteAnimationClip clip, int frame)
        {
            if (frame == currentFrame && appliedFrame == frame)
            {
                return;
            }

            currentFrame = frame;
            EnsureFrameApplied(clip, frame);
        }

        private void RefreshCurrentFrame()
        {
            SpriteAnimationClip clip = currentClip;
            if (clip != null && clip.FrameCount > 0)
            {
                EnsureFrameApplied(clip, Mathf.Clamp(currentFrame, 0, clip.FrameCount - 1));
            }
        }

        private void EnsureFrameApplied(SpriteAnimationClip clip, int frame)
        {
            if (clip == null || clip.frames == null || clip.frames.Length == 0)
            {
                return;
            }

            frame = Mathf.Clamp(frame, 0, clip.frames.Length - 1);
            Sprite sprite = clip.frames[frame];
            if (sprite == null)
            {
                return;
            }

            Texture texture = sprite.texture;
            Vector2 textureSize = texture != null
                ? new Vector2(texture.width, texture.height)
                : new Vector2(canvasSize.x, canvasSize.y);

            Vector4 uvRect = SpriteFrameMath.ComputeUvRect(sprite.textureRect, textureSize);

            if (appliedValid && appliedFrame == frame && appliedTexture == texture && appliedUvRect == uvRect)
            {
                return;
            }

            ApplyMaterial(texture, uvRect);

            appliedValid = true;
            appliedFrame = frame;
            appliedTexture = texture;
            appliedUvRect = uvRect;

            FrameChanged?.Invoke(frame);
        }

        private void ApplyMaterial(Texture texture, Vector4 uvRect)
        {
            Renderer r = ResolveRenderer();
            if (r == null)
            {
                WarnMissingRendererOnce();
                return;
            }

            propertyBlock ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(propertyBlock);

            if (texture != null)
            {
                propertyBlock.SetTexture(MainTexId, texture);
            }

            propertyBlock.SetVector(MainTexStId, uvRect);
            r.SetPropertyBlock(propertyBlock);
        }

        private Renderer ResolveRenderer()
        {
            if (target == null)
            {
                target = GetComponent<Renderer>();
            }

            return target;
        }

        private void WarnMissingRendererOnce()
        {
            if (warnedMissingRenderer)
            {
                return;
            }

            warnedMissingRenderer = true;
            GameLog.WarnAlways(LogCategory.Animation, $"[SpriteFrameAnimator] 取不到 Renderer（{name}），材质不会被写入。");
        }

        private void FireCompletedOnce()
        {
            if (completedFired)
            {
                return;
            }

            completedFired = true;

            Action callback = oneShotCallback;
            oneShotCallback = null;

            string id = CurrentClipId;
            AnimationCompleted?.Invoke(id);
            callback?.Invoke();
        }
    }
}
