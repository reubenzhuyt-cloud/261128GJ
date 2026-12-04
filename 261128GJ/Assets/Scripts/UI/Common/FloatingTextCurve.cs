using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 跳字时间轴的全部纯计算：缩放、透明度、颜色、生成点随机偏置。
    /// 时间轴自 <c>Play()</c> 起算，单位秒；本类不碰任何 Unity 对象，也不直接用
    /// <see cref="UnityEngine.Random"/>（随机只看 <c>seed</c>）。
    /// </summary>
    public static class FloatingTextCurve
    {
        /// <summary>
        /// 缩放：<c>startScale</c> →（闪白段）→ 1 →（成长段）→ <c>peakScale</c>，之后保持峰值。
        /// </summary>
        public static float ScaleAt(float t, float flashWhiteSeconds, float growStartSeconds, float growToMaxSeconds,
            float startScale, float peakScale)
        {
            float peak = Mathf.Max(0f, peakScale);
            float start = Mathf.Max(0f, startScale);
            if (t <= 0f) return start;

            float growEnd = Mathf.Max(0f, growToMaxSeconds);
            float growStart = Mathf.Clamp(growStartSeconds, 0f, growEnd);
            float flashEnd = Mathf.Clamp(flashWhiteSeconds, 0f, Mathf.Max(growStart, 0f));

            if (t < flashEnd) return Mathf.Lerp(start, 1f, t / flashEnd);

            if (t < growStart) return 1f;

            if (t < growEnd)
            {
                float span = growEnd - growStart;
                if (span <= 0f) return peak;
                return Mathf.Lerp(1f, peak, (t - growStart) / span);
            }

            return peak;
        }

        /// <summary>
        /// 透明度：闪白段 0→1，成长段保持 1，淡出段 1→0，结束后恒为 0。
        /// </summary>
        public static float AlphaAt(float t, float flashWhiteSeconds, float growToMaxSeconds, float fadeSeconds)
        {
            if (t <= 0f) return 0f;

            float flashEnd = Mathf.Max(0f, flashWhiteSeconds);
            float fadeStart = Mathf.Max(flashEnd, growToMaxSeconds);

            if (t < flashEnd) return Mathf.Clamp01(t / flashEnd);
            if (t < fadeStart) return 1f;

            float fade = Mathf.Max(0f, fadeSeconds);
            if (fade <= 0f) return 0f;

            float remain = 1f - (t - fadeStart) / fade;
            return Mathf.Clamp01(remain);
        }

        /// <summary>颜色：闪白段纯白，成长段白 → 元素色，之后保持元素色。</summary>
        public static Color ColorAt(float t, Color elementColor, float flashWhiteSeconds, float growStartSeconds,
            float growToMaxSeconds)
        {
            Color target = new Color(elementColor.r, elementColor.g, elementColor.b, 1f);
            if (t <= 0f) return Color.white;

            float growStart = Mathf.Max(0f, growStartSeconds);
            float growEnd = Mathf.Max(growStart, growToMaxSeconds);

            if (t < growStart) return Color.white;
            if (t < growEnd)
            {
                float span = growEnd - growStart;
                if (span <= 0f) return target;
                return Color.Lerp(Color.white, target, (t - growStart) / span);
            }

            return target;
        }

        /// <summary>生成点随机偏置：落在 <c>[−radius.x, radius.x] × [−radius.y, radius.y]</c> 内。</summary>
        public static Vector2 RandomOffset(int seed, Vector2 radius)
        {
            float x = (DropDownMath.NextUnit(seed, 11) * 2f - 1f) * Mathf.Abs(radius.x);
            float y = (DropDownMath.NextUnit(seed, 12) * 2f - 1f) * Mathf.Abs(radius.y);
            return new Vector2(x, y);
        }
    }
}
