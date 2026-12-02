using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// Sprite3D 帧动画的纯数学层：全部为 <c>public static</c> 无副作用函数，可直接单测。
    ///
    /// 坐标系约定（全文统一，改动前先读这一段）：
    /// <list type="bullet">
    /// <item>纹理 / Sprite 像素空间：原点在**左下角**，Y 轴向上。<c>Sprite.rect</c>、
    ///       <c>Sprite.textureRect</c>、<c>Sprite.pivot</c> 都按这套坐标给出（pivot 单位是像素，
    ///       以 rect 左下角为原点，所以 0.5 表示 rect 正中间，可以为负）。</item>
    /// <item>画布空间：Aseprite 的 <c>canvasSize</c>（本项目为 256×256），同样原点在**左下角**。
    ///       <c>canvasAnchorX = canvasWidth / 2</c> 就是角色的脚底轴心 X。</item>
    /// <item>材质 UV 空间：<c>_MainTex_ST</c> 的 <c>(x,y)</c> 是 tiling、<c>(z,w)</c> 是 offset，
    ///       采样公式为 <c>uv * tiling + offset</c>，uv 原点在贴图左下角。</item>
    /// <item>local space：<c>transform.localPosition</c> / <c>localScale</c>，X/Y 与画布 X/Y 一一对应，
    ///       **不**做任何轴重映射（立牌 quad 的朝向问题由父节点旋转处理，本层不猜）。</item>
    /// </list>
    /// </summary>
    public static class SpriteFrameMath
    {
        /// <summary>贴图尺寸非法时 <see cref="ComputeUvRect"/> 的退化返回值（等价于「整张贴图」）。</summary>
        public static readonly Vector4 FullUvRect = new Vector4(1f, 1f, 0f, 0f);

        /// <summary>
        /// 把一帧的像素矩形换算成 <c>_MainTex_ST</c>。
        /// </summary>
        /// <param name="textureRect">帧在共享图集里的像素矩形（<c>Sprite.textureRect</c>，左下角原点）。</param>
        /// <param name="textureSize">整张图集的像素尺寸。</param>
        /// <returns><c>(tilingX, tilingY, offsetX, offsetY)</c>，可直接交给 <c>SetVector("_MainTex_ST", v)</c>。</returns>
        /// <remarks>
        /// 返回的是**标准归一化矩形**（左下角 + 尺寸），不含任何镜像。
        /// 水平/垂直翻转由 shader 的 <c>_FlipU</c> / <c>_FlipV</c> 在**帧内局部坐标**完成，
        /// 因此这里绝不能预先取反，否则两者叠加会得到「第 N-1-k 帧」。
        /// </remarks>
        public static Vector4 ComputeUvRect(Rect textureRect, Vector2 textureSize)
        {
            if (!(textureSize.x > 0f) || !(textureSize.y > 0f) ||
                float.IsInfinity(textureSize.x) || float.IsInfinity(textureSize.y))
            {
                return FullUvRect;
            }

            return new Vector4(
                textureRect.width / textureSize.x,
                textureRect.height / textureSize.y,
                textureRect.x / textureSize.x,
                textureRect.y / textureSize.y);
        }

        /// <summary>
        /// 画布空间的裁切偏移，单位像素。即「这一帧的内容框」相对画布左下角的位移。
        /// </summary>
        /// <remarks>
        /// 推导：AsepriteImporter 把 pivot 归一化到 rect 内，且把轴心钉在画布脚底
        /// （<c>canvasAnchorX = canvasW/2</c>、<c>canvasAnchorY = 0</c>），于是
        /// <c>pivotPx = (canvasW/2 - offsetX, -offsetY)</c>，反解得
        /// <c>offsetX = canvasW/2 - pivotPx.x</c>、<c>offsetY = -pivotPx.y</c>。
        ///
        /// 验证证据：<c>SpriteFrameAnimatorTests.ComputeTrimOffsetMatchesAllThirtyFourFrames</c>
        /// 对四个动画全部 34 帧逐帧断言（期望值为 `.aseprite.meta` 推出的硬编码整数像素，
        /// 非本函数自算），且 <c>AllThirtyFourFramesKeepFeetAnchorFixed</c> 断言脚底锚点
        /// 在 34 帧内漂移 &lt; 1px。gongji 的 pivot 最极端两帧（Frame_4 ≈ 0.751、
        /// Frame_9 ≈ 0.425）另有 <c>GongjiExtremePivotFramesMatchHardcodedOffsets</c> 单独覆盖。
        /// </remarks>
        public static Vector2 ComputeTrimOffset(Sprite sprite, Vector2 canvasSize)
        {
            if (sprite == null)
            {
                return Vector2.zero;
            }

            Vector2 pivotPx = sprite.pivot;
            return new Vector2(
                canvasSize.x * 0.5f - pivotPx.x,
                -pivotPx.y);
        }

        /// <summary>
        /// 把画布内的帧矩形换算成 <c>localScale</c> 的 X/Y（Z 由调用方保留）。
        /// 结果 = <c>(w/canvasW, h/canvasH) * baseScale.xy</c>。
        /// </summary>
        public static Vector2 ComputeLocalScale(Rect textureRect, Vector2 canvasSize, Vector3 baseScale)
        {
            if (!(canvasSize.x > 0f) || !(canvasSize.y > 0f))
            {
                return new Vector2(baseScale.x, baseScale.y);
            }

            return new Vector2(
                textureRect.width / canvasSize.x * baseScale.x,
                textureRect.height / canvasSize.y * baseScale.y);
        }

        /// <summary>
        /// 在保持「脚底轴心」钉住原位的约束下，算出这一帧该用的 <c>localPosition</c>。
        /// </summary>
        /// <remarks>
        /// 内容框中心相对画布脚底轴心的偏移：
        /// <c>centerOffsetPx = (trimOffset.x + w/2 - canvasW/2, trimOffset.y + h/2 - 0)</c>。
        /// 除以 <paramref name="ppu"/> 得到世界单位后再按 <paramref name="baseScale"/> 缩放，
        /// 最后叠加到 <paramref name="basePosition"/>。X/Y 只写到 localPosition 的 X/Y 上。
        /// </remarks>
        public static Vector3 ComputeLocalPosition(
            Vector2 trimOffset,
            Rect textureRect,
            Vector2 canvasSize,
            float ppu,
            Vector3 baseScale,
            Vector3 basePosition)
        {
            float unitsPerPixel = ppu > 0f && !float.IsInfinity(ppu) ? 1f / ppu : 0f;

            float centerOffsetPxX = trimOffset.x + textureRect.width * 0.5f - canvasSize.x * 0.5f;
            float centerOffsetPxY = trimOffset.y + textureRect.height * 0.5f;

            Vector3 offset = new Vector3(
                centerOffsetPxX * unitsPerPixel,
                centerOffsetPxY * unitsPerPixel,
                0f);

            return basePosition + Vector3.Scale(offset, baseScale);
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
