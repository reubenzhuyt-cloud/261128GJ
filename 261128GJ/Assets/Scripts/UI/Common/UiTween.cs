using System;
using System.Collections.Generic;
using SevenStrikeModules.XTween;
using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// IUiTween 的 XTween 实现。全工程只有本文件允许直接调用 XTween。
    /// 所有入口都做空值 / 已销毁检查，XTween 侧失败时退化为直接落到终态，绝不抛异常。
    /// </summary>
    public sealed class UiTween : MonoBehaviour, IUiTween
    {
        /// <summary>
        /// 按目标组件引用登记的活跃动画，用于 KillAll。
        /// XTween 本身没有按 target 索引（只有全局 Kill_All），因此自己维护一份；
        /// 键用 Component 引用本身，避免 Unity 6 已废弃的实例 ID API。
        /// </summary>
        private readonly Dictionary<Component, List<XTween_Interface>> active = new();

        // ---------------------------------------------------------------- 接口实现

        public void FadeIn(CanvasGroup g, float dur = 0.2f)
        {
            if (!g) return;
            g.alpha = 0f;
            var tween = Try(() => g.xt_Alpha_To(1f, dur, true));
            if (tween == null) g.alpha = 1f;
            else Track(g, tween).SetEase(EaseMode.OutQuad).Play();
        }

        public void FadeOut(CanvasGroup g, float dur = 0.16f)
        {
            if (!g) return;
            var tween = Try(() => g.xt_Alpha_To(0f, dur, true));
            if (tween == null) g.alpha = 0f;
            else Track(g, tween).SetEase(EaseMode.OutQuad).Play();
        }

        public void PopIn(RectTransform rt, float dur = 0.22f)
        {
            if (!rt) return;
            rt.localScale = Vector3.one * 0.9f;
            var tween = Try(() => rt.xt_Scale_To(Vector3.one, dur, false, true));
            if (tween == null) rt.localScale = Vector3.one;
            else Track(rt, tween).SetEase(EaseMode.OutBack).Play();
        }

        public void PunchScale(RectTransform rt, float amount = 0.08f, float dur = 0.18f)
        {
            if (!rt) return;
            float peak = 1f + Mathf.Abs(amount);
            float up = Mathf.Max(0.01f, dur * 0.4f);
            float down = Mathf.Max(0.01f, dur - up);
            var tween = Try(() => rt.xt_Scale_To(Vector3.one * peak, up, false, true));
            if (tween == null)
            {
                rt.localScale = Vector3.one;
                return;
            }
            Track(rt, tween).SetEase(EaseMode.OutQuad).OnComplete(_ => PunchBack(rt, down)).Play();
        }

        public void MoveTo(RectTransform rt, Vector2 anchoredPos, float dur = 0.3f)
        {
            if (!rt) return;
            var tween = Try(() => rt.xt_AnchoredPosition_To(anchoredPos, dur, false, true));
            if (tween == null) rt.anchoredPosition = anchoredPos;
            else Track(rt, tween).SetEase(EaseMode.OutCubic).Play();
        }

        public void Shake(RectTransform rt, float amount = 6f, float dur = 0.22f)
        {
            if (!rt) return;
            var strength = new Vector3(amount, 0f, 0f);
            var tween = Try(() => rt.xt_ShakePosition(strength, 18f, 0.85f, dur, true));
            if (tween == null) return;
            Track(rt, tween).SetEase(EaseMode.Linear).Play();
        }

        public void KillAll(Component target)
        {
            if (target == null) return;
            if (!active.TryGetValue(target, out var list)) return;
            active.Remove(target);
            for (int i = 0; i < list.Count; i++) KillQuietly(list[i]);
        }

        // ---------------------------------------------------------------- 内部

        private static XTween_Interface Try(Func<XTween_Interface> create)
        {
            try
            {
                return create();
            }
            catch (Exception)
            {
                return null;
            }
        }

        private XTween_Interface Track(Component owner, XTween_Interface tween)
        {
            if (tween == null || owner == null) return tween;
            if (!active.TryGetValue(owner, out var list))
            {
                list = new List<XTween_Interface>(2);
                active[owner] = list;
            }
            list.Add(tween);
            tween.OnComplete(_ => Forget(owner, tween)).OnKill(() => Forget(owner, tween));
            return tween;
        }

        private void Forget(Component owner, XTween_Interface tween)
        {
            if (owner == null) return;
            if (!active.TryGetValue(owner, out var list)) return;
            list.Remove(tween);
            if (list.Count == 0) active.Remove(owner);
        }

        private static void KillQuietly(XTween_Interface tween)
        {
            try
            {
                tween?.Kill(true);
            }
            catch (Exception)
            {
                // 目标已销毁时 XTween 内部可能已回收，忽略即可。
            }
        }

        private static void PunchBack(RectTransform rt, float dur)
        {
            if (!rt) return;
            var tween = Try(() => rt.xt_Scale_To(Vector3.one, dur, false, true));
            if (tween == null) rt.localScale = Vector3.one;
            else tween.SetEase(EaseMode.OutQuad).Play();
        }

        private void OnDestroy() => active.Clear();
    }
}
