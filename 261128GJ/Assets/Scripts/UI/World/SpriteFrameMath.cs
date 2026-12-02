using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// Sprite3D 帧动画的纯数学层：全部为 <c>public static</c> 无副作用函数，可直接单测。
    ///
    /// 坐标系约定（全文统一，改动前先读这一段）：
    /// <list type="bullet">
    /// <item>纹理 / Sprite 像素空间：原点在**左下角**，Y 轴向上。<c>Sprite.rect</c>、
    ///       <c>Sprite.textureRect</c> 都按这套坐标给出。</item>
    /// <item>材质 UV 空间：<c>_MainTex_ST</c> 的 <c>(x,y)</c> 是 tiling、<c>(z,w)</c> 是 offset，
    ///       采样公式为 <c>uv * tiling + offset</c>，uv 原点在贴图左下角。</item>
    /// </list>
    ///
    /// 本层**只负责把帧矩形换算成 UV**。立牌的几何（位置 / 缩放 / 朝向）由场景与其它组件负责，
    /// 帧动画不参与 —— 旧版的裁切补偿换算已随「帧统一为 256×256」整体删除。
    /// </summary>
    public static class SpriteFrameMath
    {
        /// <summary>贴图尺寸非法时 <see cref="ComputeUvRect"/> 的退化返回值（等价于「整张贴图」）。</summary>
        public static readonly Vector4 FullUvRect = new Vector4(1f, 1f, 0f, 0f);

        /// <summary>
        /// 把一帧的像素矩形换算成 <c>_MainTex_ST</c>。
        /// </summary>
        /// <param name="frameRect">帧在贴图里的像素矩形（<c>Sprite.textureRect</c>，左下角原点）。</param>
        /// <param name="textureSize">整张贴图的像素尺寸。</param>
        /// <returns><c>(tilingX, tilingY, offsetX, offsetY)</c>，可直接交给 <c>SetVector("_MainTex_ST", v)</c>。</returns>
        /// <remarks>
        /// 直接按矩形与贴图尺寸归一化，因此**单行与多行网格都成立**（不假设 tilingY 恒为 1）。
        /// 返回的是**标准归一化矩形**（左下角 + 尺寸），不含任何镜像。
        /// 水平/垂直翻转由 shader 的 <c>_FlipU</c> / <c>_FlipV</c> 在**帧内局部坐标**完成，
        /// 因此这里绝不能预先取反，否则两者叠加会得到「第 N-1-k 帧」。
        /// </remarks>
        public static Vector4 ComputeUvRect(Rect frameRect, Vector2 textureSize)
        {
            if (!(textureSize.x > 0f) || !(textureSize.y > 0f) ||
                float.IsInfinity(textureSize.x) || float.IsInfinity(textureSize.y))
            {
                return FullUvRect;
            }

            return new Vector4(
                frameRect.width / textureSize.x,
                frameRect.height / textureSize.y,
                frameRect.x / textureSize.x,
                frameRect.y / textureSize.y);
        }

        /// <summary>从 <c>Frame_12</c> / <c>xxx_7</c> 这类名字里取末尾数字。失败返回 false。</summary>
        public static bool TryParseFrameIndex(string spriteName, out int index)
        {
            index = 0;
            if (string.IsNullOrEmpty(spriteName))
            {
                return false;
            }

            int end = spriteName.Length;
            int begin = end;
            while (begin > 0 && char.IsDigit(spriteName[begin - 1]))
            {
                begin--;
            }

            if (begin == end)
            {
                return false;
            }

            return int.TryParse(spriteName.Substring(begin, end - begin), out index);
        }

        /// <summary>
        /// 按名字末尾数字升序比较，供编辑器端排序帧数组。
        /// 解析不出数字的名字排到后面，并按原始字符串保序，避免顺序不稳定。
        /// </summary>
        public static int SortCompare(string a, string b)
        {
            bool hasA = TryParseFrameIndex(a, out int indexA);
            bool hasB = TryParseFrameIndex(b, out int indexB);

            if (hasA && hasB)
            {
                int byIndex = indexA.CompareTo(indexB);
                return byIndex != 0 ? byIndex : string.CompareOrdinal(a, b);
            }

            if (hasA != hasB)
            {
                return hasA ? -1 : 1;
            }

            return string.CompareOrdinal(a, b);
        }
    }
}
