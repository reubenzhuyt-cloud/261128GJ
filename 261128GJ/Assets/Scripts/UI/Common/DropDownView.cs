using ExpeditionAnew.Data;
using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 一件掉落物的表现：从怪物脚底抛出，自写重力积分落地，落地后顺时针自转，
    /// 停留一段时间再淡出并被池化回收。
    ///
    /// 本类**不建任何节点**（AGENTS.md §9）：所有可视对象来自 `Assets/Prefabs/UI/DropDown.prefab`，
    /// 只写 `planeRenderer` 的 <see cref="MaterialPropertyBlock"/>（`_MainTex`）与节点变换。
    /// 不用 Rigidbody / Collider / 任何物理查询；数值来自 <see cref="DropDownMath"/> 纯函数。
    /// </summary>
    public sealed class DropDownView : MonoBehaviour
    {
        [Header("场景/预制体引用")]
        [Tooltip("承载图标贴图的 MeshRenderer（预制体子节点 Plane 上）。")]
        [SerializeField] private MeshRenderer planeRenderer;

        [Tooltip("控制整件淡出的 CanvasGroup（挂在预制体根上）。")]
        [SerializeField] private CanvasGroup group;

        [Header("抛射参数")]
        [Tooltip("抛射仰角下限（度）。")]
        [SerializeField] private float launchAngleMin = 45f;

        [Tooltip("抛射仰角上限（度）。")]
        [SerializeField] private float launchAngleMax = 60f;

        [Tooltip("初速下限（世界单位/秒）。")]
        [SerializeField] private float launchSpeedMin = 2.0f;

        [Tooltip("初速上限（世界单位/秒）。")]
        [SerializeField] private float launchSpeedMax = 3.5f;

        [Tooltip("重力加速度（世界单位/秒²）。")]
        [SerializeField] private float gravity = 9.8f;

        [Header("落地后表现")]
        [Tooltip("落地后自转角速度（度/秒，顺时针）。")]
        [SerializeField] private float spinDegreesPerSecond = 90f;

        [Tooltip("落地后停留多久开始淡出（秒）。")]
        [SerializeField] private float landedLifetimeSeconds = 2.0f;

        [Tooltip("淡出时长（秒）。")]
        [SerializeField] private float fadeOutSeconds = 0.35f;

        [Tooltip("落地高度（世界 Y）。抛射落到该高度即停止模拟。")]
        [SerializeField] private float groundPlaneHeight = 0f;

        [Tooltip("起抛点相对传入世界坐标的偏移（怪物脚底 → 头顶）。")]
        [SerializeField] private Vector3 launchOffset = new Vector3(0f, 0.35f, 0f);

        [Tooltip("硬回收上限（秒）。0 = 按「落地停留 + 淡出 + 2s」自动推算。")]
        [SerializeField] private float maxLifetimeSeconds = 0f;

        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        private MaterialPropertyBlock block;
        private Transform cachedTransform;
        private Vector3 position;
        private Vector3 velocity;
        private float spinDegrees;
        private float landedAt;
        private float startedAt;
        private bool landed;
        private bool playing;

        private Transform CachedTransform => cachedTransform ? cachedTransform : cachedTransform = transform;

        /// <summary>当前是否正在播放（供池化回收判定）。</summary>
        public bool IsPlaying => playing;

        /// <summary>
        /// 播一件掉落物。<paramref name="itemId"/> 是唯一输入，贴图由本类自己从
        /// <see cref="ItemIconIndex"/> 查；查不到只告警并保留占位图，绝不抛异常。
        ///
        /// <paramref name="ordinal"/> 是本次击杀内的序号：同帧同位置的多件掉落物靠它拿到
        /// 不同抛射种子，否则会完全重叠在一点（看起来只掉了一件）。
        /// </summary>
        public void Show(Vector3 worldStart, string itemId, int ordinal = 0)
        {
            Show(worldStart, itemId, ordinal, DropDownMath.SelectionSeed(Time.frameCount, worldStart, ordinal));
        }

        /// <summary>显式喂种子的重载（测试/复现用）：同一 seed 必然得到同一条抛物线。</summary>
        public void Show(Vector3 worldStart, string itemId, int ordinal, int seed)
        {
            ApplyIcon(itemId);

            position = new Vector3(worldStart.x + launchOffset.x,
                Mathf.Max(groundPlaneHeight, worldStart.y + launchOffset.y), worldStart.z + launchOffset.z);

            velocity = DropDownMath.LaunchVelocity(launchAngleMin, launchAngleMax,
                launchSpeedMin, launchSpeedMax, seed);

            spinDegrees = 0f;
            landed = position.y <= groundPlaneHeight;
            startedAt = Time.unscaledTime;
            landedAt = startedAt;
            playing = true;

            if (group) group.alpha = 1f;

            var t = CachedTransform;
            t.position = position;
            t.localRotation = Quaternion.identity;

            gameObject.SetActive(true);
        }

        /// <summary>查表并把图标写进 <see cref="MaterialPropertyBlock"/>；缺失时清空覆盖并告警（回落材质占位图）。</summary>
        private void ApplyIcon(string itemId)
        {
            if (!planeRenderer)
            {
                GameLog.Error(LogCategory.UI,
                    "[DropDownView] planeRenderer 引用为空，掉落物表现已跳过。" +
                    "请把 DropDown.prefab 的 Plane 节点接进本字段。");
                return;
            }

            var icon = ItemIconIndex.Get(itemId);
            if (icon == null)
            {
                ClearIcon();
                GameLog.Warn(LogCategory.UI,
                    "[DropDownView] 物品 id 没有图标，保留占位图：" + (itemId ?? "<null>"));
                return;
            }

            block ??= new MaterialPropertyBlock();
            planeRenderer.GetPropertyBlock(block);
            block.SetTexture(MainTexId, icon.texture);
            planeRenderer.SetPropertyBlock(block);
        }

        /// <summary>清掉 <see cref="MaterialPropertyBlock"/> 的 <c>_MainTex</c> 覆盖，回落到材质自带的占位图。</summary>
        private void ClearIcon()
        {
            if (!planeRenderer) return;

            block ??= new MaterialPropertyBlock();
            planeRenderer.GetPropertyBlock(block);
            // SetTexture(id, null) 会抛 ArgumentNullException；清 block 才是复位覆盖的合法写法。
            block.Clear();
            planeRenderer.SetPropertyBlock(block);
        }

        private void Update()
        {
            if (!playing) return;

            // 兜底回收：父节点被整层 SetActive(false) 后 Update 会停，实例会永远卡在 playing，
            // 池被占满就再也不掉东西。硬上限与「飞行 + 停留 + 淡出」三段的总时长同量级。
            if (DropDownMath.ShouldRecycle(Time.unscaledTime - startedAt, MaxLifetimeSeconds))
            {
                HideNow();
                return;
            }

            if (!landed) StepSimulation();
            else StepLanded();

            var t = CachedTransform;
            t.position = position;
            t.localRotation = Quaternion.Euler(0f, 0f, -spinDegrees);
        }

        /// <summary>一件掉落物最长存活多久（秒）；0 表示不设上限。<see cref="DropDownMath.ShouldRecycle"/> 消费它。</summary>
        private float MaxLifetimeSeconds => maxLifetimeSeconds > 0f
            ? maxLifetimeSeconds
            : Mathf.Max(0f, landedLifetimeSeconds) + Mathf.Max(0f, fadeOutSeconds) + 2f;

        /// <summary>一步重力积分；越过地面就吸附到 <see cref="groundPlaneHeight"/> 并转为落地态。</summary>
        private void StepSimulation()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;

            var next = DropDownMath.StepPosition(position, velocity, gravity, dt);

            if (next.y <= groundPlaneHeight)
            {
                position = new Vector3(next.x, groundPlaneHeight, next.z);
                velocity = Vector3.zero;
                landed = true;
                landedAt = Time.unscaledTime;
                return;
            }

            velocity = DropDownMath.StepVelocity(velocity, gravity, dt);
            position = next;
        }

        /// <summary>落地后自转、停留、淡出并回收。</summary>
        private void StepLanded()
        {
            float elapsed = Time.unscaledTime - landedAt;
            spinDegrees = DropDownMath.LandedRotation(spinDegreesPerSecond, elapsed);

            float fadeStart = Mathf.Max(0f, landedLifetimeSeconds);
            if (elapsed < fadeStart) return;

            float fade = Mathf.Max(0.01f, fadeOutSeconds);
            float alpha = 1f - (elapsed - fadeStart) / fade;
            if (group) group.alpha = Mathf.Clamp01(alpha);

            if (alpha <= 0f) HideNow();
        }

        /// <summary>回收：复位并 <c>SetActive(false)</c>，绝不 Destroy。</summary>
        public void HideNow()
        {
            playing = false;
            landed = false;
            spinDegrees = 0f;
            velocity = Vector3.zero;
            startedAt = landedAt = 0f;

            ClearIcon();

            if (group) group.alpha = 1f;

            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        private void OnDisable()
        {
            // 整层被关掉时池仍会把这个实例当成「在播」，复位成空闲态才能被复用。
            playing = false;
            landed = false;
            velocity = Vector3.zero;
        }

        /// <summary>只在编辑器里校验参数，不在运行期补建。</summary>
        private void OnValidate()
        {
            if (launchAngleMin > launchAngleMax) (launchAngleMin, launchAngleMax) = (launchAngleMax, launchAngleMin);
            if (launchSpeedMin > launchSpeedMax) (launchSpeedMin, launchSpeedMax) = (launchSpeedMax, launchSpeedMin);
            if (launchAngleMin < 0f) launchAngleMin = 0f;
            if (launchAngleMax > 89f) launchAngleMax = 89f;
            if (launchSpeedMin < 0f) launchSpeedMin = 0f;
            if (gravity <= 0f) gravity = 9.8f;
            if (landedLifetimeSeconds < 0f) landedLifetimeSeconds = 0f;
            if (fadeOutSeconds <= 0f) fadeOutSeconds = 0.35f;
            if (maxLifetimeSeconds < 0f) maxLifetimeSeconds = 0f;
        }
    }
}
