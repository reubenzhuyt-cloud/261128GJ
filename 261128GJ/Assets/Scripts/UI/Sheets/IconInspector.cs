using UnityEngine;
using UnityEngine.EventSystems;
using ExpeditionAnew.Data;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 物品立绘的「检视」手感：在立绘区拖动时，让 3D 主体轻微转动。
    ///
    /// 相机始终保持**正交**（避免美术被透视压缩变形）；「有厚度」的观感靠**斜置构图 + 偏航耦合**获得：
    /// 偏航转动时同步叠加一点俯仰与侧倾，扁平四边形就会读成一张被倾斜的卡牌，而不是一张被压扁的贴纸。
    ///
    /// 手感三要素：
    ///   1) 跟手但不等比——拖动位移 × <see cref="degreesPerUnit"/> × <see cref="followFactor"/>；
    ///   2) 30° 内线性跟手，30°~45° 增量递减（<see cref="SoftClamp"/>），永远逼近但不超过 45°；
    ///   3) **松手弹性回正**：<see cref="OnEndDrag"/> 当场进入 returning 状态并记录起始姿态，
    ///      随后由 <see cref="Tick"/> 在 <see cref="returnDuration"/> 内按 <see cref="EaseOutBack"/>
    ///      缓出（带轻微过冲）收敛；t ≥ 1 时姿态被**精确**写成静止态，不留残余抖动。
    ///      新的一次拖拽会立刻打断回正（<see cref="CancelReturn"/>）。只有把 <see cref="returnToRest"/>
    ///      关掉才是「保持松手时的角度」。
    ///
    /// 旋转与回正都是**拖拽状态的延续**，不是独立补间：因此直接写 <c>localRotation</c>，
    /// 绝不经过 <see cref="IUiTween"/>——与 Pager 的拖拽 alpha 同一约定，并发补间会互相打架；
    /// 而且 <see cref="IUiTween"/> 没有「任意 Transform 旋转 + 自定义缓动 + 可取消」的入口。
    /// </summary>
    public sealed class IconInspector : MonoBehaviour,
        IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        // ------------------------------------------------------------------ 常量表
        //
        // | 常量              | 单位         | 作用                                                     |
        // |-------------------|--------------|----------------------------------------------------------|
        // | SoftLimit         | 度           | 偏航线性区上限，此内完全跟手                              |
        // | HardLimit         | 度           | 偏航绝不超过的软天花板（渐近，永不抵达）                   |
        // | PitchSoftLimit    | 度           | 俯仰线性区上限（竖向拖拽幅度本来就小，所以更窄）           |
        // | PitchHardLimit    | 度           | 俯仰软天花板                                              |
        // | PitchCoupling     | 度/度        | 偏航 → 俯仰耦合系数：让偏航带上「卡牌翻起」的厚度感        |
        // | RollCoupling      | 度/度        | 偏航 → 侧倾耦合系数（负值 = 反向侧倾，读起来更自然）       |
        // | RestPitch/RestRoll| 度           | 静止时的预置倾角，使 yaw=0 也不是完全轴对齐               |
        // | Smoothing         | 1/秒         | 拖动中的指数平滑系数：越大越跟手，越小越「重」             |
        // | degreesPerUnit    | 度/像素      | 见上，可在 Inspector 调（默认 0.35）                       |
        // | followFactor      | 无量纲       | 见上，可在 Inspector 调（默认 0.45）                       |

        /// <summary>偏航线性区上限（度）。</summary>
        public const float SoftLimit = 30f;

        /// <summary>偏航软天花板（度）：渐近逼近，永不抵达。</summary>
        public const float HardLimit = 45f;

        /// <summary>俯仰线性区上限（度）。</summary>
        public const float PitchSoftLimit = 14f;

        /// <summary>俯仰软天花板（度）。</summary>
        public const float PitchHardLimit = 20f;

        /// <summary>偏航 → 俯仰耦合系数。</summary>
        public const float PitchCoupling = 0.16f;

        /// <summary>偏航 → 侧倾耦合系数（负值）。</summary>
        public const float RollCoupling = -0.05f;

        /// <summary>静止预置俯仰（度）。</summary>
        public const float RestPitch = 6f;

        /// <summary>静止预置侧倾（度）。</summary>
        public const float RestRoll = 0f;

        /// <summary>指数平滑系数（1/秒）。只作用于拖动中的跟手，不参与松手归位。</summary>
        public const float Smoothing = 12f;

        /// <summary>松手回正的最短合法时长（秒）：防止序列化被手滑改成 0 导致除零。</summary>
        public const float MinReturnDuration = 0.01f;

        /// <summary>松手回正的最长时长（秒）：需求硬约束「0.5 秒内到位」。</summary>
        public const float MaxReturnDuration = 0.5f;

        /// <summary>
        /// <see cref="EaseOutBack"/> 的过冲系数。理论过冲量 = 4s³ / (27(s+1)²)：
        /// s = 0.85 时约 2.66%，肉眼是一次「弹一下」而不会持续振荡。
        /// （教科书的 s = 1.70158 过冲 10%，s = 1.4 过冲 7%，都太重。）
        /// </summary>
        public const float ReturnOvershoot = 0.85f;

        /// <summary>小于该角度（度）的残留直接抹平，避免永远到不了的渐近尾巴。</summary>
        public const float RestEpsilon = 0.01f;

        [Header("被旋转的主体")]
        [Tooltip("实际被旋转的节点（立绘主体，不是相机）。")]
        [SerializeField] private Transform iconPivot;

        [Tooltip("主体上的渲染器（SpriteRenderer 或 MeshRenderer，可选）；留空时按类型在 iconPivot 下自动查找。")]
        [SerializeField] private Renderer iconRenderer;

        [Header("手感")]
        [Tooltip("拖动 1 像素映射多少度（未含 followFactor）。")]
        [SerializeField] private float degreesPerUnit = 0.35f;

        [Tooltip("跟手比例 0..1：实际只吃掉拖动量的这一部分。")]
        [Range(0f, 1f)]
        [SerializeField] private float followFactor = 0.45f;

        [Tooltip("松手后是否弹性回正。默认开启：松手即启动缓动，0.5 秒内精确落回静止朝向。")]
        [SerializeField] private bool returnToRest = true;

        [Tooltip("松手回正总时长（秒），上限由 Inspector 值决定，最小 0.01。")]
        [SerializeField] private float returnDuration = 0.5f;

        [Tooltip("静止时是否带一点预置倾角，让 yaw=0 也读出厚度。")]
        [SerializeField] private bool faceCameraBias = true;

        [Header("诊断")]
        [Tooltip("打印检视手势与回正的状态变化，用于确认「松手立即回正」是否生效。")]
        [SerializeField] private bool logInspect = false;

        /// <summary>`_MainTex` 的属性 id（避免每帧字符串哈希）。</summary>
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        /// <summary>全透明 1×1 纹理的惰性缓存：清图时写它而不是写 null（null 在某些 shader 路径退化成白块）。</summary>
        private static Texture2D transparentTexture;

        private Vector2 accumulated;
        private float targetYaw, targetPitch;
        private float appliedYaw, appliedPitch;
        private bool dragging;
        private bool warnedNoPivot;
        private bool warnedNoRenderer;

        /// <summary>写 <see cref="Renderer"/> 属性块用的复用实例；绝不用 <c>renderer.material</c>（会造材质实例）。</summary>
        private MaterialPropertyBlock propertyBlock;

        /// <summary>松手回正是否在进行中（已启动缓动、尚未精确落位）。</summary>
        private bool returning;

        /// <summary>回正已推进的时间（秒），只增不减，到 <see cref="returnDuration"/> 即停。</summary>
        private float returnElapsed;

        /// <summary>回正起点快照（松手瞬间的已应用角度），插值从它出发到精确 0。</summary>
        private float returnFromYaw, returnFromPitch;

        /// <summary>统一诊断出口。前缀 `[IconDBG]` 便于 Console 过滤；Inspector 可开启。</summary>
        private void LogInspect(string message)
        {
            if (!logInspect) return;
            GameLog.Ui($"[IconDBG] {message}");
        }

        /// <summary>当前**已应用**（平滑后）的偏航角（度）。</summary>
        public float CurrentYaw => appliedYaw;

        /// <summary>当前**已应用**（平滑后）的俯仰角（度）。</summary>
        public float CurrentPitch => appliedPitch;

        /// <summary>松手回正时长（秒），测试与诊断用。</summary>
        public float ReturnDuration => returnDuration;

        /// <summary>是否正被拖动（测试/诊断用）。</summary>
        public bool IsDragging => dragging;

        /// <summary>松手弹性回正是否在进行中（测试/诊断用）。</summary>
        public bool IsReturning => returning;

        /// <summary>
        /// 是否处于静止态（已回正或从未拖动过）。松手回正后必须为 true。
        /// </summary>
        public bool IsAtRest => !dragging && !returning &&
                               Mathf.Abs(appliedYaw) < RestEpsilon && Mathf.Abs(appliedPitch) < RestEpsilon;

        /// <summary>
        /// 松手回正的缓出曲线（纯函数，便于测试直接断言）：
        ///   p = t - 1；f(t) = 1 + (s+1)p³ + s·p²，s = <see cref="ReturnOvershoot"/>。
        /// f(0) = 0、f(1) = 1（精确），在 t ≈ 0.69 处越过 1（过冲约 2.66%），此后单调收敛回 1，
        /// 不会持续振荡。t 越界时先钳到 [0,1]，因此 t ≥ 1 恒为精确 1。
        /// </summary>
        public static float EaseOutBack(float t)
        {
            t = Mathf.Clamp01(t);
            float p = t - 1f;
            return 1f + (ReturnOvershoot + 1f) * p * p * p + ReturnOvershoot * p * p;
        }

        /// <summary>
        /// 软钳制：|x| ≤ soft 时原样返回；超出后剩余量按指数衰减逼近 hard，
        /// 因此结果单调递增、永不超过 hard。偏航与俯仰共用同一条曲线，只是限值不同。
        /// </summary>
        public static float SoftClamp(float x, float soft, float hard)
        {
            float a = Mathf.Abs(x);
            if (a <= soft) return x;
            float room = hard - soft;
            if (room <= 0f) return Mathf.Sign(x) * soft;
            float over = a - soft;
            return Mathf.Sign(x) * (soft + room * (1f - Mathf.Exp(-over / room)));
        }

        /// <summary>拖动像素 → 未经钳制的目标角度（度）。跟手比例在此计入。</summary>
        public static float RawTarget(float dragUnits, float degreesPerUnit, float followFactor) =>
            dragUnits * degreesPerUnit * followFactor;

        private void Awake()
        {
            if (!iconPivot)
            {
                if (!warnedNoPivot)
                {
                    warnedNoPivot = true;
                    GameLog.WarnAlways(LogCategory.UI, $"[{nameof(IconInspector)}] 缺少序列化引用「iconPivot」，检视旋转已停用。");
                }
                enabled = false;
                return;
            }

            if (!iconRenderer) ResolveRenderer();
            ApplyRotation();
        }

        /// <summary>
        /// 按类型在 iconPivot 下解析渲染器：先找 SpriteRenderer（老的 2D 立绘路径），
        /// 找不到再找 MeshRenderer（当前场景是内置 Plane + Expedition/IconLit3D）。
        /// 两次都找不到时返回 null，调用方降级为「只旋转不换图」。
        /// </summary>
        private void ResolveRenderer()
        {
            if (!iconPivot) return;
            iconRenderer = iconPivot.GetComponentInChildren<SpriteRenderer>(true);
            if (!iconRenderer) iconRenderer = iconPivot.GetComponentInChildren<MeshRenderer>(true);
        }

        private void OnEnable() => ApplyRotation();

        /// <summary>编辑期兜底：时长必须落在 [MinReturnDuration, MaxReturnDuration]，否则回正会瞬时完成或超过 0.5s 上限。</summary>
        private void OnValidate()
        {
            returnDuration = Mathf.Clamp(returnDuration, MinReturnDuration, MaxReturnDuration);
        }

        /// <summary>
        /// 组件被禁用/拆场时，若手势没正常结束，落到静止态，避免留下歪着的角度。
        /// </summary>
        private void OnDisable()
        {
            if (dragging || returning)
            {
                LogInspect($"OnDisable 时手势未收尾（yaw={CurrentYaw:F2}）→ 强制回正");
                RestoreRestPose();
            }
            ApplyRotation();
        }

        /// <summary>换图：把大图交给主体渲染器（类型取用，不按名字查找）。</summary>
        public void SetIcon(Sprite sprite)
        {
            if (!iconRenderer && iconPivot) ResolveRenderer();

            if (!iconRenderer)
            {
                if (!warnedNoRenderer)
                {
                    warnedNoRenderer = true;
                    GameLog.WarnAlways(LogCategory.UI, $"[{nameof(IconInspector)}] iconPivot 下找不到 SpriteRenderer / MeshRenderer，检视只能旋转、不会换图。");
                }
                return;
            }

            // 老路径：SpriteRenderer 直接吃 Sprite。
            if (iconRenderer is SpriteRenderer spriteRenderer)
            {
                spriteRenderer.sprite = sprite;
                return;
            }

            // 新路径：MeshRenderer（内置 Plane + Expedition/IconLit3D）走 MaterialPropertyBlock。
            // 绝不用 renderer.material —— 那会克隆材质资产、产生孤儿实例，还会污染共用同一材质的其它对象。
            //
            // 前提：本项目图标是独立 Sprite（单图 textureType:8，非 atlas 打包），
            // 因此 sprite.texture 就是完整的原图；若将来改成 atlas，需要换成 sprite 对应的图集页。
            if (propertyBlock == null) propertyBlock = new MaterialPropertyBlock();
            iconRenderer.GetPropertyBlock(propertyBlock);
            propertyBlock.SetTexture(MainTexId, sprite != null ? sprite.texture : TransparentTexture);
            iconRenderer.SetPropertyBlock(propertyBlock);
        }

        /// <summary>
        /// 全透明 1×1 纹理（惰性创建、跨实例共享）。用于清空 `_MainTex`：
        /// 写 null 会让部分 shader 采样退化成白块，因此必须给一张真正全透明的图。
        /// </summary>
        private static Texture2D TransparentTexture
        {
            get
            {
                if (transparentTexture) return transparentTexture;
                transparentTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false)
                {
                    name = "IconInspector_Transparent",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                transparentTexture.SetPixel(0, 0, Color.clear);
                transparentTexture.Apply(false);
                return transparentTexture;
            }
        }

        /// <summary>切换到新物品时清零：拖动累计、目标、已应用角度与静止预置一起复位。</summary>
        public void ResetInspection()
        {
            LogInspect($"ResetInspection 调用：归位前 yaw={CurrentYaw:F2} pitch={CurrentPitch:F2}");
            RestoreRestPose();
            LogInspect($"ResetInspection 完成：yaw={CurrentYaw:F2} pitch={CurrentPitch:F2} " +
                       $"euler={EulerText()}");
        }

        /// <summary>
        /// 把手势状态整体落回静止态，并**立即**应用旋转（硬切）。
        ///
        /// 用途：<see cref="ResetInspection"/>（换物品 / 关表单）与 <see cref="OnDisable"/> 的安全网。
        /// 松手回正**不走这里**——那条路径是 <see cref="BeginReturn"/> 的弹性缓动。
        ///
        /// 关键：必须同时重置 **当前值（applied）** 与 **目标值（target）** 以及拖动累计量，
        /// 还要清掉回正进度，否则之后的 <see cref="Tick"/> 会拿旧状态把角度拉回去。
        /// </summary>
        private void RestoreRestPose()
        {
            accumulated = Vector2.zero;
            targetYaw = 0f;          // ← 目标值归零（否则 Tick 会拉回旧角度）
            targetPitch = 0f;
            appliedYaw = 0f;         // ← 当前值归零（立刻生效，不等 Tick）
            appliedPitch = 0f;
            dragging = false;
            CancelReturn();          // ← 丢弃任何进行中的缓动
            ApplyRotation();         // ← 立即写 localRotation，不等下一帧
        }

        /// <summary>`localRotation` 的欧拉角文本，仅用于诊断。</summary>
        private string EulerText() =>
            iconPivot ? iconPivot.localRotation.eulerAngles.ToString("F2") : "N/A";

        /// <summary>把一次拖动位移喂进状态机；<see cref="OnDrag"/> 转发到这里，便于无 UI 环境测试。</summary>
        public void DragBy(Vector2 delta)
        {
            // 拖动一旦发生就接管姿态：先丢弃进行中的回正，避免「缓动与输入打架」。
            CancelReturn();
            accumulated += delta;
            RecomputeTargets();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (returning) LogInspect($"OnBeginDrag 打断回正：yaw={CurrentYaw:F2}");
            CancelReturn();          // ← 新拖拽立刻接管，缓动不得再覆盖
            dragging = true;
            LogInspect($"OnBeginDrag yaw={CurrentYaw:F2} targetYaw={targetYaw:F2} returnToRest={returnToRest}");
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!enabled || !iconPivot) return;
            CancelReturn();
            DragBy(eventData.delta);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            float beforeYaw = CurrentYaw;
            float beforeTarget = targetYaw;
            LogInspect($"OnEndDrag 归位前 yaw={beforeYaw:F2} targetYaw={beforeTarget:F2} returnToRest={returnToRest}");

            if (!returnToRest)
            {
                // 保持角度（可选行为）：只结束手势，角度与目标都原地不动。
                dragging = false;
                CancelReturn();
                LogInspect($"OnEndDrag 保持角度（returnToRest=false）：yaw={CurrentYaw:F2} " +
                           $"targetYaw={targetYaw:F2} euler={EulerText()}");
                return;
            }

            // 松手这一帧只「启动」回正：记录起点、置位状态，不写任何角度。
            // 姿态变化全部交给后续 Tick，因此这一帧仍然是松手瞬间的角度。
            BeginReturn();
            LogInspect($"OnEndDrag 启动弹性回正：fromYaw={returnFromYaw:F2} " +
                       $"duration={returnDuration:F2}s（本帧不改姿态）");
        }

        /// <summary>
        /// 进入 returning 状态：快照当前已应用角度作为起点，清零进度。
        /// 目标值一并归零，避免回正结束后仍留着旧 target 被 <see cref="Tick"/> 的平滑拉歪。
        /// </summary>
        private void BeginReturn()
        {
            dragging = false;
            targetYaw = 0f;
            targetPitch = 0f;
            accumulated = Vector2.zero;

            if (!iconPivot)
            {
                // 没有可旋转主体时不存在回正：保持静止，且不让 returning 卡住 IsAtRest。
                CancelReturn();
                return;
            }

            returnFromYaw = appliedYaw;
            returnFromPitch = appliedPitch;
            returnElapsed = 0f;
            returning = true;
        }

        /// <summary>退出 returning 并把进度清零；不碰角度本身（调用方决定姿态归谁）。</summary>
        private void CancelReturn()
        {
            returning = false;
            returnElapsed = 0f;
            returnFromYaw = 0f;
            returnFromPitch = 0f;
        }

        /// <summary>
        /// 推进一次回正。t = elapsed / duration 走 <see cref="EaseOutBack"/>，
        /// 角度按起点到 0 线性插值；**不**再过 <see cref="SoftClamp"/>，
        /// 因此过冲阶段出现的小幅负角必须原样保留（那正是「弹一下」）。
        ///
        /// t ≥ 1 时走硬赋值分支：姿态被精确写成 (RestPitch, 0, RestRoll)，
        /// 不依赖 1 - f(t) 的浮点残差，避免亚像素抖动。
        /// </summary>
        private void TickReturn(float deltaTime)
        {
            returnElapsed += deltaTime;
            float duration = Mathf.Clamp(returnDuration, MinReturnDuration, MaxReturnDuration);

            // 1e-6 的锁存容差：逐帧累加 dt 会有浮点误差，绝不因此让「刚好 0.5s」差一点点没到位。
            if (returnElapsed >= duration - 1e-6f)
            {
                CancelReturn();
                appliedYaw = 0f;
                appliedPitch = 0f;
                targetYaw = 0f;
                targetPitch = 0f;
                ApplyRotation();
                LogInspect($"回正完成（elapsed={returnElapsed:F3}s）：yaw=0 pitch=0 euler={EulerText()}");
                return;
            }

            float f = EaseOutBack(returnElapsed / duration);
            appliedYaw = Mathf.LerpUnclamped(returnFromYaw, 0f, f);
            appliedPitch = Mathf.LerpUnclamped(returnFromPitch, 0f, f);
            ApplyRotation();
        }

        private void RecomputeTargets()
        {
            // 累计位移分别映射到偏航（水平）与俯仰（竖向），先经软钳制再作为平滑目标。
            targetYaw = SoftClamp(RawTarget(accumulated.x, degreesPerUnit, followFactor), SoftLimit, HardLimit);
            targetPitch = SoftClamp(RawTarget(accumulated.y, degreesPerUnit, followFactor), PitchSoftLimit, PitchHardLimit);
        }

        /// <summary>
        /// 推进状态机。由 <see cref="LateUpdate"/> 每帧调用；
        /// 公开是为了让 EditMode 测试在不进 Play Mode 时驱动同一条代码路径。
        ///
        /// 两条互斥路径：
        ///   - returning：按 <see cref="returnDuration"/> 走 <see cref="EaseOutBack"/> 收敛到精确静止态；
        ///   - 否则：拖动中的指数平滑跟手。
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f) return;

            if (!iconPivot)
            {
                // 主体在回正途中被销毁：没有可写目标，直接收尾，避免 returning 永久卡住。
                if (returning) CancelReturn();
                return;
            }

            if (returning)
            {
                TickReturn(deltaTime);
                return;
            }

            float t = 1f - Mathf.Exp(-Smoothing * deltaTime);
            appliedYaw = Mathf.Lerp(appliedYaw, targetYaw, t);
            appliedPitch = Mathf.Lerp(appliedPitch, targetPitch, t);
            if (Mathf.Abs(appliedYaw) < RestEpsilon && Mathf.Abs(targetYaw) < RestEpsilon) appliedYaw = 0f;
            if (Mathf.Abs(appliedPitch) < RestEpsilon && Mathf.Abs(targetPitch) < RestEpsilon) appliedPitch = 0f;
            ApplyRotation();
        }

        private void LateUpdate() => Tick(Time.unscaledDeltaTime);

        /// <summary>
        /// 复合旋转：
        ///   pitch = RestPitch + 拖拽俯仰 + 偏航 × PitchCoupling
        ///   yaw   = 偏航
        ///   roll  = RestRoll  + 偏航 × RollCoupling
        /// 直接写 localRotation（拖拽状态，不是补间动画）。
        /// </summary>
        private void ApplyRotation()
        {
            if (!iconPivot) return;

            float pitch = (faceCameraBias ? RestPitch : 0f) + appliedPitch + appliedYaw * PitchCoupling;
            float roll = (faceCameraBias ? RestRoll : 0f) + appliedYaw * RollCoupling;
            iconPivot.localRotation = Quaternion.Euler(pitch, appliedYaw, roll);
        }
    }
}
