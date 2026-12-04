using System;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 怪物外观池的纯函数抽取：从 <c>typeCount</c> 种外观里不重复地取 <c>slots</c> 个下标。
    ///
    /// 只有「挑哪几种」是数学问题，因此这里不碰 Unity 对象、不读时间、不依赖
    /// <c>UnityEngine.Random</c>：同一个 <paramref name="seed"/> 必须给出同一组下标，
    /// 否则「这一趟遇到哪三种怪」无法从存档复现，也无法在 EditMode 里断言。
    ///
    /// 返回的下标互不重复，长度是 <c>min(slots, typeCount)</c>；
    /// 参数非法（&lt;= 0）时返回空数组，而不是抛异常或产生越界下标。
    /// </summary>
    public static class MonsterPoolMath
    {
        /// <summary>随机数被抽干时的兜底种子，避免 xorshift 从 0 出发恒为 0。</summary>
        private const uint NonZeroSeed = 0x9E3779B9u;

        /// <summary>
        /// 抽取下标。顺序即槽位顺序：<c>result[0]</c> 对应 0 号槽位。
        ///
        /// 实现是「部分 Fisher-Yates」：只洗前 <c>take</c> 个位置，
        /// 所以 <c>typeCount</c> 变大时开销仍是线性的，且天然保证不重复。
        /// </summary>
        /// <param name="typeCount">外观种类总数。</param>
        /// <param name="slots">要填的槽位数。</param>
        /// <param name="seed">可复现种子；测试可直接注入固定值。</param>
        public static int[] Pick(int typeCount, int slots, int seed)
        {
            if (typeCount <= 0 || slots <= 0)
            {
                return Array.Empty<int>();
            }

            int take = Math.Min(slots, typeCount);
            var order = new int[typeCount];
            for (int i = 0; i < typeCount; i++)
            {
                order[i] = i;
            }

            uint state = MixSeed(seed);
            var result = new int[take];
            for (int i = 0; i < take; i++)
            {
                state = NextRandom(state);
                int remaining = typeCount - i;
                int j = i + (int)(state % (uint)remaining);
                (order[i], order[j]) = (order[j], order[i]);
                result[i] = order[i];
            }

            return result;
        }

        /// <summary>把外部种子（可能是 0、负数）压成一个 xorshift 可用的非零状态。</summary>
        private static uint MixSeed(int seed)
        {
            uint mixed = unchecked((uint)seed * 2654435761u);
            mixed ^= mixed >> 15;
            return mixed == 0u ? NonZeroSeed : mixed;
        }

        /// <summary>xorshift32：与 <c>ExpeditionGame.NextRandom</c> 同一族算法，行为确定、无分配。</summary>
        private static uint NextRandom(uint state)
        {
            uint x = state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            return x;
        }
    }
}
