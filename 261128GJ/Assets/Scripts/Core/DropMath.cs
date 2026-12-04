using System;
using System.Collections.Generic;

namespace ExpeditionAnew.Core
{
    /// <summary>
    /// 加权掉落池的纯函数抽取。调用方传入一个确定性的 32 位随机数，这里只负责
    /// 「落在哪个权重区间」，不持有任何随机状态。
    ///
    /// 之所以放在 Core：同一份抽取公式被 Gameplay 的击杀路径与 EditMode 用例共用，
    /// 任何一侧都不允许再写一遍累加逻辑，否则在线补算与在线结果会分叉。
    /// </summary>
    public static class DropMath
    {
        /// <summary>
        /// 按权重占比选出下标；<paramref name="weights"/> 全非正或为空时返回 -1（调用方回退）。
        ///
        /// 先把 <paramref name="draw"/> 乘性打散再映射到整数权重区间：小数值的 draw（xorshift 小种子）
        /// 也能铺满整条数轴，避免「低 16 位永远落在第一项」。同一 <paramref name="draw"/> 必然命中同一项，
        /// 全程整数运算、无浮点误差。
        /// </summary>
        /// <param name="weights">每一项的正权重；顺序即池内顺序。</param>
        /// <param name="draw">调用方的确定性随机数（同一存档同一序列必须一致）。</param>
        public static int Pick(IReadOnlyList<int> weights, uint draw)
        {
            if (weights == null || weights.Count == 0) return -1;

            ulong total = 0;
            for (int i = 0; i < weights.Count; i++)
                if (weights[i] > 0) total += (uint)weights[i];
            if (total == 0) return -1;

            ulong mixed = (ulong)draw * 2654435761UL;
            ulong scaled = mixed % total;
            ulong cursor = 0;
            int last = -1;
            for (int i = 0; i < weights.Count; i++)
            {
                if (weights[i] <= 0) continue;
                last = i;
                cursor += (uint)weights[i];
                if (scaled < cursor) return i;
            }

            return last;
        }

        /// <summary>把规则里的池条目投影成正权重数组，供 <see cref="Pick"/> 使用。</summary>
        public static int[] Weights(IReadOnlyList<DropPoolEntry> pool)
        {
            if (pool == null) return Array.Empty<int>();
            var weights = new int[pool.Count];
            for (int i = 0; i < pool.Count; i++) weights[i] = Math.Max(0, pool[i]?.weight ?? 0);
            return weights;
        }
    }
}
