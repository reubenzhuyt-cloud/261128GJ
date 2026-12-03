using System;
using UnityEngine;
using ExpeditionAnew.Data;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// P1 视图解析 IUiTween 的薄适配器。IUiTween 是实例接口，绝不能静态调用；
    /// 每帧只解析一次并缓存，解析失败时保持静默（动画跳过），绝不在 OnEnable 抛异常。
    /// </summary>
    internal static class P1Tween
    {
        public static IUiTween Resolve(MonoBehaviour provider, Component owner, string ownerName,
            ref IUiTween cache, ref bool resolved)
        {
            if (cache != null) return cache;
            if (resolved) return null;

            if (provider is IUiTween provided) cache = provided;
            if (cache == null && owner) cache = owner.GetComponentInParent<IUiTween>(true);
            if (cache == null && owner) cache = owner.GetComponentInChildren<IUiTween>(true);

            resolved = true;
            if (cache == null)
                GameLog.WarnAlways(LogCategory.UI, $"[{ownerName}] no IUiTween available; animations skipped.");
            return cache;
        }
    }
}
