using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 表现层动画门面。刻意不暴露 XTween 类型，便于替换实现。
    /// </summary>
    public interface IUiTween
    {
        void FadeIn(CanvasGroup g, float dur = 0.2f);
        void FadeOut(CanvasGroup g, float dur = 0.16f);
        void PopIn(RectTransform rt, float dur = 0.22f);
        void PunchScale(RectTransform rt, float amount = 0.08f, float dur = 0.18f);
        void MoveTo(RectTransform rt, Vector2 anchoredPos, float dur = 0.3f);
        void Shake(RectTransform rt, float amount = 6f, float dur = 0.22f);
        void KillAll(Component target);
    }
}
