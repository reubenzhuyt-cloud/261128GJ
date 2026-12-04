using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 一个跳字实例：把文字、颜色、字号写进预设的 <see cref="Text"/>，然后按固定时间轴
    /// 闪白 → 放大 → 淡出，结束后自动隐藏等待池化复用。
    ///
    /// 时间轴（t 自 <see cref="Play"/> 起算）：
    /// <c>0 → flashWhiteSeconds</c> 纯白 + 0→1 透明度 + startScale→1；
    /// <c>growStartSeconds → growToMaxSeconds</c> 过渡到元素色 + 1→peakScale；
    /// <c>growToMaxSeconds → +fadeSeconds</c> 保持峰值 + 1→0 透明度。
    /// 位置不再上浮，只在锚点附近 <see cref="spawnRegionRadius"/> 内做确定性随机偏置。
    ///
    /// 本类**不建任何节点**（AGENTS.md §9）：所有引用来自 `FloatingText.prefab`，
    /// 美术可在预制体里调字体/描边/尺寸，代码只做驱动。
    /// 曲线全部来自 <see cref="FloatingTextCurve"/> 纯函数，便于单测。
    /// </summary>
    public sealed class FloatingTextView : MonoBehaviour
    {
        [Header("场景/预制体引用")]
        [Tooltip("显示文字的 Text（预制体子节点）。")]
        [SerializeField] private Text label;

        [Tooltip("旧预制体字段名兼容：与 label 指向同一个 Text。留空则由 label 兜底。")]
        [SerializeField] private Text text;

        [Tooltip("控制整条淡出的 CanvasGroup（挂在预制体根上）。")]
        [SerializeField] private CanvasGroup group;

        [Header("时间轴参数（美术可调）")]
        [Tooltip("闪白时长（秒）：纯白 + 透明度 0→1 + startScale→1。")]
        [SerializeField] private float flashWhiteSeconds = 0.2f;

        [Tooltip("开始过渡到元素色/放大放到的起算时刻（秒）。")]
        [SerializeField] private float growStartSeconds = 0.2f;

        [Tooltip("成长到峰值倍率的结束时刻（秒）。")]
        [SerializeField] private float growToMaxSeconds = 0.4f;

        [Tooltip("峰值之后淡出到 0 的时长（秒）。")]
        [SerializeField] private float fadeSeconds = 1.0f;

        [Tooltip("起播时的初始倍率。")]
        [SerializeField] private float startScale = 0.6f;

        [Tooltip("成长段的峰值倍率。")]
        [SerializeField] private float peakScale = 1.15f;

        [Tooltip("锚点附近随机偏置的半径（UI 像素）：x 为水平、y 为垂直。")]
        [SerializeField] private Vector2 spawnRegionRadius = new Vector2(18f, 14f);

        private RectTransform rect;
        private Vector2 anchor;
        private Color elementColor = Color.white;
        private int offsetSeed;
        private float startedAt;
        private float elapsed;
        private bool playing;

        /// <summary>实际使用的 Text：优先 <c>label</c>，退回旧字段 <c>text</c>（兼容老预制体）。</summary>
        private Text Label => label ? label : text;

        private RectTransform Rect => rect ? rect : rect = (RectTransform)transform;

        /// <summary>当前是否正在播放（供池化回收判定）。</summary>
        public bool IsPlaying => playing;

        /// <summary>整条时间轴的时长（秒）。</summary>
        private float TotalSeconds => Mathf.Max(0.01f, Mathf.Max(0f, growToMaxSeconds) + Mathf.Max(0f, fadeSeconds));

        /// <summary>
        /// 设置跳字内容并复位到锚点。
        ///
        /// 拆成「<see cref="Setup"/> + <see cref="Play"/>」而不是单一 `Play(...)`，是为了让
        /// 设置内容与播放时序解耦：spawner 可以先摆位置再统一起播，测试也能只验 Setup。
        /// <paramref name="seed"/> 决定 <see cref="spawnRegionRadius"/> 内的偏置，同 seed 同位置。
        /// </summary>
        public void Setup(string text, Color color, int fontSize, Vector2 anchoredPos, int seed = 0)
        {
            elementColor = new Color(color.r, color.g, color.b, 1f);

            var target = Label;
            if (target)
            {
                target.text = text ?? string.Empty;
                target.color = elementColor;
                target.enabled = true;
                target.fontSize = Mathf.Max(1, fontSize);
            }

            if (group)
            {
                group.alpha = 1f;
                group.blocksRaycasts = false;
                group.interactable = false;
            }

            anchor = anchoredPos;
            offsetSeed = seed;

            var r = Rect;
            if (r)
            {
                r.anchoredPosition = anchoredPos;
                r.localScale = Vector3.one * Mathf.Max(0f, startScale);
            }

            elapsed = 0f;
            playing = false;
            gameObject.SetActive(true);
        }

        /// <summary>播放：按时间轴闪白 → 放大 → 淡出 → 隐藏。</summary>
        public void Play()
        {
            if (!Rect)
            {
                HideNow();
                return;
            }

            var r = Rect;
            r.anchoredPosition = anchor + FloatingTextCurve.RandomOffset(offsetSeed, spawnRegionRadius);
            r.localScale = Vector3.one * Mathf.Max(0f, startScale);

            startedAt = Time.unscaledTime;
            elapsed = 0f;
            playing = true;
            gameObject.SetActive(true);
            Apply(0f);
        }

        private void Update()
        {
            if (!playing) return;

            elapsed = Mathf.Max(elapsed, Time.unscaledTime - startedAt);
            Apply(elapsed);

            if (elapsed >= TotalSeconds) HideNow();
        }

        /// <summary>把 t 时刻的曲线值写进 label / group / 缩放。</summary>
        private void Apply(float t)
        {
            float alpha = FloatingTextCurve.AlphaAt(t, flashWhiteSeconds, growToMaxSeconds, fadeSeconds);
            float scale = FloatingTextCurve.ScaleAt(t, flashWhiteSeconds, growStartSeconds, growToMaxSeconds,
                startScale, peakScale);
            Color color = FloatingTextCurve.ColorAt(t, elementColor, flashWhiteSeconds, growStartSeconds,
                growToMaxSeconds);
            color.a = alpha;

            var target = Label;
            if (target) target.color = color;

            if (group)
            {
                // 淡出由 Text 顶点的 alpha 承担（label 存在时）——双写两层 alpha 会变成 alpha²，
                // 视觉上比曲线更快掉到 0；没有 label 时才用 CanvasGroup 兜底。
                group.alpha = target ? 1f : alpha;
                group.blocksRaycasts = false;
                group.interactable = false;
            }

            var r = Rect;
            if (r) r.localScale = Vector3.one * Mathf.Max(0f, scale);
        }

        /// <summary>隐藏并复位，供 spawner 回收。可被定时器与池化判定重复调用（幂等）。</summary>
        public void HideNow()
        {
            playing = false;
            elapsed = 0f;

            if (group) group.alpha = 1f;
            var r = Rect;
            if (r) r.localScale = Vector3.one;

            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        private void OnDisable() => playing = false;

        /// <summary>只在编辑器里校验参数，不在运行期补建。</summary>
        private void OnValidate()
        {
            if (flashWhiteSeconds < 0f) flashWhiteSeconds = 0f;
            if (growStartSeconds < 0f) growStartSeconds = 0f;
            if (growToMaxSeconds < growStartSeconds) growToMaxSeconds = growStartSeconds;
            if (fadeSeconds <= 0f) fadeSeconds = 1f;
            if (startScale < 0f) startScale = 0f;
            if (peakScale < 0f) peakScale = 0f;
            if (spawnRegionRadius.x < 0f || spawnRegionRadius.y < 0f)
                spawnRegionRadius = new Vector2(Mathf.Abs(spawnRegionRadius.x), Mathf.Abs(spawnRegionRadius.y));
        }
    }
}
