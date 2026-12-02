using System;
using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 纯 C# 轮询的 Sprite3D 帧动画机：不依赖 <c>Animator</c> / <c>AnimationClip</c> /
    /// <c>.controller</c>，靠每帧写材质上的 <c>_MainTex</c> 与 <c>_MainTex_ST</c> 播放 Aseprite 帧动画。
    ///
    /// 为什么不用 Animator：一个 Aseprite 动画会产出一个 AnimationClip + 一个 AnimatorController，
    /// 叠加上「待机/攻击/走路/收击」就要维护四个 controller 与状态机；而这里每个动画只是
    /// 「一张共享图集 + 一串帧矩形」，播放本质就是改一个 <c>float4</c>。
    ///
    /// 写材质走 <see cref="MaterialPropertyBlock"/>：不改共享材质、不产生 Material 实例。
    /// 代价是该渲染器退出 SRP Batcher 批处理，对单个角色完全可接受。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SpriteFrameAnimator : MonoBehaviour
    {
        private const int MaxFrameStepsPerTick = 64;

        private static readonly Vector2 DefaultCanvasSize = new Vector2(256f, 256f);
        private const float DefaultPixelsPerUnit = 100f;

        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int MainTexStId = Shader.PropertyToID("_MainTex_ST");

        [Tooltip("所有可用动画。Play(name) 按 name 字段查找。")]
        [SerializeField] private SpriteAnimationData[] animations = Array.Empty<SpriteAnimationData>();

        [Tooltip("Awake / OnEnable 时自动播放的动画名。留空则不自动播放。")]
        [SerializeField] private string defaultAnimation;

        [Tooltip("组件启用时自动播放 defaultAnimation。")]
        [SerializeField] private bool playOnEnable = true;

        [Tooltip("负责渲染的 Renderer。留空时自动取本物体上的 Renderer。")]
        [SerializeField] private Renderer target;

        [Tooltip("按当前帧的裁切矩形改写 localScale / localPosition，保持脚底轴心不漂。关闭时绝不碰 transform。")]
        [SerializeField] private bool alignGeometry;

        [Tooltip("Aseprite 导出的画布尺寸（像素）。四个角色动画都是 256×256。")]
        [SerializeField] private Vector2 canvasSize = new Vector2(256f, 256f);

        [Tooltip("贴图的 Pixels Per Unit。素材统一为 100。")]
        [SerializeField] private float pixelsPerUnit = 100f;

        [Tooltip("播放速度倍率。1 = 按 fps 原速，0 = 暂停推进。")]
        [SerializeField] private float playbackSpeed = 1f;

        private MaterialPropertyBlock propertyBlock;
        private Vector3 baseLocalScale = Vector3.one;
        private Vector3 baseLocalPosition;
        private bool geometryCached;

        private int currentAnimationIndex = -1;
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

        /// <summary>非循环动画播到最后一帧时派发一次动画名。</summary>
        public event Action<string> AnimationCompleted;

        /// <summary>是否正在推进（已播放且未暂停、未播完）。</summary>
        public bool IsPlaying => playing && !paused;

        /// <summary>当前动画名；未播放时为空串。</summary>
        public string CurrentAnimation
        {
            get
            {
                SpriteAnimationData anim = Current;
                return anim != null && !string.IsNullOrEmpty(anim.name) ? anim.name : string.Empty;
            }
        }

        /// <summary>当前帧下标；无动画时为 -1。</summary>
        public int CurrentFrame => currentAnimationIndex >= 0 ? currentFrame : -1;

        private SpriteAnimationData Current
        {
            get
            {
                if (animations == null || currentAnimationIndex < 0 || currentAnimationIndex >= animations.Length)
                {
                    return null;
                }

                return animations[currentAnimationIndex];
            }
        }

        /// <summary>
        /// 播放指定动画。
        ///
        /// <paramref name="restart"/> 为 false（默认）时的规则：
        /// <list type="bullet">
        /// <item>同名动画**正在播放** → 什么都不做（不重播、不重置时间、不重写材质）。</item>
        /// <item>同名动画**已播完 / 已暂停 / 已停止** → **从第 0 帧重新播放**。
        ///       这是「玩家重按攻击键」应有的行为：攻击播完后再次按键要能再打一次。</item>
        /// </list>
        /// <paramref name="restart"/> 为 true 时无论当前状态都从第 0 帧重来。
        /// </summary>
        public void Play(string animationName, bool restart = false)
        {
            if (TryBegin(animationName, restart, null, false))
            {
                playing = true;
                paused = false;
            }
        }

        /// <summary>
        /// 播放一次并停在最后一帧；播完回调 <paramref name="onComplete"/>。
        ///
        /// <paramref name="restart"/> 默认 true：PlayOnce 的语义就是「再放一遍」，
        /// 同名动画正在播放时也会从第 0 帧重来，否则连按无法重新触发攻击。
        /// </summary>
        public void PlayOnce(string animationName, bool restart = true, Action onComplete = null)
        {
            if (!TryBegin(animationName, restart, onComplete, true))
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

            SpriteAnimationData anim = Current;
            if (anim == null || anim.FrameCount == 0)
            {
                return;
            }

            bool loop = hasLoopOverride ? loopOverride : anim.loop;
            frameTimer += deltaSeconds * speed;

            for (int step = 0; step < MaxFrameStepsPerTick; step++)
            {
                float duration = anim.DurationOf(currentFrame);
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

                if (next >= anim.FrameCount)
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
                        EnsureFrameApplied(anim, anim.FrameCount - 1);
                        FireCompletedOnce();
                        return;
                    }
                }

                SetFrame(anim, next);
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
            ValidateAnimations();
            CacheGeometry();
        }

        /// <summary>自愈一次序列化数据：剔空帧、丢弃长度不符的 frameDurations、修正非法 fps。</summary>
        private void ValidateAnimations()
        {
            if (animations == null)
            {
                animations = Array.Empty<SpriteAnimationData>();
                return;
            }

            for (int i = 0; i < animations.Length; i++)
            {
                animations[i]?.Validate();
            }
        }

        private void OnEnable()
        {
            CacheGeometry();

            // 已在播放时不打断（禁用再启用不该把动画重置回第 0 帧）。
            if (playOnEnable && !playing && !string.IsNullOrEmpty(defaultAnimation))
            {
                Play(defaultAnimation);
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
            if (currentAnimationIndex >= 0)
            {
                appliedFrame = -1;
                RefreshCurrentFrame();
            }
        }

        /// <summary>
        /// 把非法设置修回可用默认值，返回是否真的改动过。
        ///
        /// **只在值非法时修复**（<c>&lt;= 0</c> / NaN / Infinity）。值合法但与默认值不同
        /// （例如设计师填了 320×320）时**绝不改写** —— 否则每次 OnValidate 都会把手填值冲回默认，
        /// 而 <c>alignGeometry</c> 会据此算出错误的偏移。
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

        private void CacheGeometry()
        {
            if (geometryCached)
            {
                return;
            }

            baseLocalScale = transform.localScale;
            baseLocalPosition = transform.localPosition;
            geometryCached = true;
        }

        private bool TryBegin(string animationName, bool restart, Action onComplete, bool once)
        {
            if (string.IsNullOrEmpty(animationName))
            {
                return false;
            }

            int index = IndexOf(animationName);
            if (index < 0)
            {
                Debug.LogWarning($"[SpriteFrameAnimator] 找不到动画「{animationName}」（{name}）。", this);
                return false;
            }

            bool sameAnimation = index == currentAnimationIndex;

            // 只有「同名且真的在推进」才是幂等目标。
            // 暂停 / 播完 / 已停止都落到下面的重播分支（重按攻击键要能再打一次）。
            bool activelyPlaying = sameAnimation && playing && !paused;

            // 幂等：同名、非强制重播、且正在推进 → 什么都不做，不重播、不重置时间、不重写材质。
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

            currentAnimationIndex = index;
            frameTimer = 0f;
            completedFired = false;
            oneShotCallback = once ? onComplete : null;
            hasLoopOverride = once;
            loopOverride = false;

            SpriteAnimationData anim = animations[index];
            if (anim == null)
            {
                return false;
            }

            if (anim.frames == null || anim.frames.Length == 0)
            {
                Debug.LogWarning($"[SpriteFrameAnimator] 动画「{animationName}」没有任何帧（{name}）。", this);
                return false;
            }

            currentFrame = 0;
            appliedFrame = -1;
            EnsureFrameApplied(anim, 0);
            return true;
        }

        private int IndexOf(string animationName)
        {
            if (animations == null)
            {
                return -1;
            }

            for (int i = 0; i < animations.Length; i++)
            {
                SpriteAnimationData anim = animations[i];
                if (anim != null && anim.name == animationName)
                {
                    return i;
                }
            }

            return -1;
        }

        private void SetFrame(SpriteAnimationData anim, int frame)
        {
            if (frame == currentFrame && appliedFrame == frame)
            {
                return;
            }

            currentFrame = frame;
            EnsureFrameApplied(anim, frame);
        }

        private void RefreshCurrentFrame()
        {
            SpriteAnimationData anim = Current;
            if (anim != null && anim.FrameCount > 0)
            {
                EnsureFrameApplied(anim, Mathf.Clamp(currentFrame, 0, anim.FrameCount - 1));
            }
        }

        private void EnsureFrameApplied(SpriteAnimationData anim, int frame)
        {
            if (anim == null || anim.frames == null || anim.frames.Length == 0)
            {
                return;
            }

            frame = Mathf.Clamp(frame, 0, anim.frames.Length - 1);
            Sprite sprite = anim.frames[frame];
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

            if (alignGeometry)
            {
                ApplyGeometry(sprite);
            }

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

        private void ApplyGeometry(Sprite sprite)
        {
            Rect rect = sprite.textureRect;
            Vector2 trimOffset = SpriteFrameMath.ComputeTrimOffset(sprite, canvasSize);

            Vector2 scale = SpriteFrameMath.ComputeLocalScale(rect, canvasSize, baseLocalScale);
            transform.localScale = new Vector3(scale.x, scale.y, baseLocalScale.z);

            transform.localPosition = SpriteFrameMath.ComputeLocalPosition(
                trimOffset, rect, canvasSize, pixelsPerUnit, baseLocalScale, baseLocalPosition);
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
            Debug.LogWarning($"[SpriteFrameAnimator] 取不到 Renderer（{name}），材质不会被写入。", this);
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

            AnimationCompleted?.Invoke(CurrentAnimation);
            callback?.Invoke();
        }
    }
}
