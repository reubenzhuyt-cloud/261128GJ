using UnityEngine;
using UnityEngine.EventSystems;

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
    ///   3) 松手后延迟 <see cref="ReturnDelay"/> 再缓慢归位（可关）。
    ///
    /// 旋转是**拖拽驱动的状态**，不是补间动画：因此直接写 <c>localRotation</c>，
    /// 绝不经过 <see cref="IUiTween"/>——与 Pager 的拖拽 alpha 同一约定，并发补间会互相打架。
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
        // | Smoothing         | 1/秒         | 指数平滑系数：越大越跟手，越小越「重」                     |
        // | ReturnDelay       | 秒           | 松手后多久开始归位                                        |
        // | ReturnSpeed       | 1/秒         | 归位的指数速率                                            |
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

        /// <summary>指数平滑系数（1/秒）。</summary>
        public const float Smoothing = 12f;

        /// <summary>松手后开始归位的延迟（秒）。</summary>
        public const float ReturnDelay = 1.2f;

        /// <summary>归位速率（1/秒）。</summary>
        public const float ReturnSpeed = 5f;

        /// <summary>小于该角度（度）的残留直接抹平，避免永远到不了的渐近尾巴。</summary>
        public const float RestEpsilon = 0.01f;

        [Header("被旋转的主体")]
        [Tooltip("实际被旋转的节点（立绘主体，不是相机）。")]
        [SerializeField] private Transform iconPivot;

        [Tooltip("主体上的 SpriteRenderer（可选）；留空时按类型在 iconPivot 下自动查找。")]
        [SerializeField] private SpriteRenderer iconRenderer;

        [Header("手感")]
        [Tooltip("拖动 1 像素映射多少度（未含 followFactor）。")]
        [SerializeField] private float degreesPerUnit = 0.35f;

        [Tooltip("跟手比例 0..1：实际只吃掉拖动量的这一部分。")]
        [Range(0f, 1f)]
        [SerializeField] private float followFactor = 0.45f;

        [Tooltip("松手后是否缓慢归位。")]
        [SerializeField] private bool returnToRest = true;

        [Tooltip("静止时是否带一点预置倾角，让 yaw=0 也读出厚度。")]
        [SerializeField] private bool faceCameraBias = true;

        private Vector2 accumulated;
        private float targetYaw, targetPitch;
        private float appliedYaw, appliedPitch;
        private float idleSince;
        private bool dragging;
        private bool idledOut;
        private bool warnedNoPivot;

        /// <summary>当前**已应用**（平滑后）的偏航角（度）。</summary>
        public float CurrentYaw => appliedYaw;

        /// <summary>当前**已应用**（平滑后）的俯仰角（度）。</summary>
        public float CurrentPitch => appliedPitch;

        /// <summary>是否正被拖动（测试/诊断用）。</summary>
        public bool IsDragging => dragging;

        /// <summary>归位阶段是否已经启动（测试/诊断用）。</summary>
        public bool HasIdledOut => idledOut;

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
                    Debug.LogWarning($"[{nameof(IconInspector)}] 缺少序列化引用「iconPivot」，检视旋转已停用。");
                }
                enabled = false;
                return;
            }

            if (!iconRenderer) iconRenderer = iconPivot.GetComponentInChildren<SpriteRenderer>(true);
            idleSince = Time.unscaledTime;
            ApplyRotation();
        }

        private void OnEnable()
        {
            idleSince = Time.unscaledTime;
            idledOut = false;
        }

        private void OnDisable() => ApplyRotation();

        /// <summary>换图：把大图交给主体渲染器（类型取用，不按名字查找）。</summary>
        public void SetIcon(Sprite sprite)
        {
            if (!iconRenderer && iconPivot) iconRenderer = iconPivot.GetComponentInChildren<SpriteRenderer>(true);
            if (!iconRenderer) return;
            iconRenderer.sprite = sprite;
        }

        /// <summary>切换到新物品时清零：拖动累计、目标、已应用角度与静止预置一起复位。</summary>
        public void ResetInspection()
        {
            accumulated = Vector2.zero;
            targetYaw = targetPitch = 0f;
            appliedYaw = appliedPitch = 0f;
            dragging = false;
            NotifyActivity();
            ApplyRotation();
        }

        /// <summary>把一次拖动位移喂进状态机；<see cref="OnDrag"/> 转发到这里，便于无 UI 环境测试。</summary>
        public void DragBy(Vector2 delta)
        {
            accumulated += delta;
            RecomputeTargets();
            NotifyActivity();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            dragging = true;
            NotifyActivity();
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!enabled || !iconPivot) return;
            DragBy(eventData.delta);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            dragging = false;
            NotifyActivity();
        }

        private void RecomputeTargets()
        {
            // 累计位移分别映射到偏航（水平）与俯仰（竖向），先经软钳制再作为平滑目标。
            targetYaw = SoftClamp(RawTarget(accumulated.x, degreesPerUnit, followFactor), SoftLimit, HardLimit);
            targetPitch = SoftClamp(RawTarget(accumulated.y, degreesPerUnit, followFactor), PitchSoftLimit, PitchHardLimit);
        }

        /// <summary>
        /// 推进平滑与归位。由 <see cref="LateUpdate"/> 每帧调用；
        /// 公开是为了让 EditMode 测试在不进 Play Mode 时驱动同一条代码路径。
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f || !iconPivot) return;

            // 松手超过延迟、且还没进入过归位阶段，则一次性切换进归位（idledOut 保证只触发一次）。
            if (returnToRest && !dragging && !idledOut && Time.unscaledTime - idleSince >= ReturnDelay)
                idledOut = true;

            if (idledOut && !dragging)
            {
                float k = 1f - Mathf.Exp(-ReturnSpeed * deltaTime);
                targetYaw = Mathf.Lerp(targetYaw, 0f, k);
                targetPitch = Mathf.Lerp(targetPitch, 0f, k);
                accumulated = Vector2.Lerp(accumulated, Vector2.zero, k);
                if (Mathf.Abs(targetYaw) < RestEpsilon) targetYaw = 0f;
                if (Mathf.Abs(targetPitch) < RestEpsilon) targetPitch = 0f;
            }

            float t = 1f - Mathf.Exp(-Smoothing * deltaTime);
            appliedYaw = Mathf.Lerp(appliedYaw, targetYaw, t);
            appliedPitch = Mathf.Lerp(appliedPitch, targetPitch, t);
            if (Mathf.Abs(appliedYaw) < RestEpsilon && Mathf.Abs(targetYaw) < RestEpsilon) appliedYaw = 0f;
            if (Mathf.Abs(appliedPitch) < RestEpsilon && Mathf.Abs(targetPitch) < RestEpsilon) appliedPitch = 0f;
            ApplyRotation();
        }

        private void LateUpdate() => Tick(Time.unscaledDeltaTime);

        /// <summary>记一次「仍在操作」：重启闲置计时并取消进行中的归位。</summary>
        private void NotifyActivity()
        {
            idleSince = Time.unscaledTime;
            idledOut = false;
        }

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
