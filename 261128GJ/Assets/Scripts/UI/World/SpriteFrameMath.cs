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
    /// <item>画布空间：Aseprite 的 <c>canvasSize</c>（本项目 256×256），原点同样在**左下角**。
    ///       画布锚点取 <c>(canvasW/2, 0)</c>，即脚底轴心。</item>
    /// </list>
    ///
    /// 本层负责两件事：帧矩形 → UV，以及帧裁切框 → 立牌几何（缩放 / 位置）。
    /// 几何的写入轴向**不写死轴名**，一律由 mesh 自己的 UV 基（<see cref="TryComputeUvBasis"/>）推出：
    /// 内置 Plane 的可见平面是 local XZ、Quad 是 XY，实例还被绕成 `(90, 0, 180)`。
    /// 写死 local X/Y 才是旧版「压扁角色 + 滑进屏幕深度」的根因。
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

        /// <summary>
        /// 从 mesh 的顶点 / UV 推出「一个单位 UV 位移」对应的 local 顶点位移向量。
        ///
        /// 立牌可见平面的朝向完全由 mesh + 场景旋转决定（内置 Plane 是 local XZ，Quad 是 local XY，
        /// 并且实例还被绕成 <c>(90,0,180)</c>）。与其猜轴号，不如直接用 mesh 自己的 UV 基：
        /// 返回的 <paramref name="du"/> / <paramref name="dv"/> 是**local 空间**里
        /// <c>+u</c> / <c>+v</c> 方向的单位 UV 位移，天然带正负号，也不需要认轴名。
        /// </summary>
        /// <returns>取到 UV 基返回 true；顶点/UV 缺失或退化时返回 false。</returns>
        public static bool TryComputeUvBasis(
            Vector3[] vertices, Vector2[] uvs, out Vector3 du, out Vector3 dv)
        {
            du = Vector3.zero;
            dv = Vector3.zero;

            if (vertices == null || uvs == null || vertices.Length < 3 ||
                vertices.Length != uvs.Length)
            {
                return false;
            }
            // 最小二乘求 du/dv：对每个顶点列 «u_i * du + v_i * dv ≈ p_i − p_origin»。
            // 立牌是平面四边形、UV 与顶点一一对应，用三点即可精确解出（取面积最大的三点更稳）。
            Vector3 origin = vertices[0];
            float bestArea = 0f;
            int bi = -1;
            int bj = -1;
            int count = vertices.Length;

            for (int i = 1; i < count; i++)
            {
                for (int j = i + 1; j < count; j++)
                {
                    Vector2 ui = uvs[i] - uvs[0];
                    Vector2 uj = uvs[j] - uvs[0];
                    float area = Mathf.Abs(ui.x * uj.y - ui.y * uj.x);
                    if (area <= bestArea)
                    {
                        continue;
                    }

                    bestArea = area;
                    bi = i;
                    bj = j;
                }
            }

            if (bi < 0 || bestArea <= 1e-8f)
            {
                return false;
            }

            Vector2 a = uvs[bi] - uvs[0];
            Vector2 b = uvs[bj] - uvs[0];
            Vector3 pa = vertices[bi] - origin;
            Vector3 pb = vertices[bj] - origin;

            float det = a.x * b.y - a.y * b.x;
            if (Mathf.Abs(det) <= 1e-8f)
            {
                return false;
            }

            float invDet = 1f / det;
            du = (pa * b.y - pb * a.y) * invDet;
            dv = (pb * a.x - pa * b.x) * invDet;

            return du.sqrMagnitude > 1e-12f && dv.sqrMagnitude > 1e-12f;
        }

        /// <summary>
        /// 降级用：mesh 不可读（拿不到顶点/UV）时，从 <c>mesh.bounds.size</c> 推出可见平面的两轴。
        ///
        /// 立牌是一个薄板：**最薄的那根轴就是厚度**（朝向深度），剩下两轴即可见平面。
        /// 这只够让「按比例缩放」正确（拉伸问题解决），拿不到 U/V 朝向因此不做镜像判断。
        /// </summary>
        public static bool TryFallbackUvBasis(Vector3 localBoundsSize, out Vector3 du, out Vector3 dv)
        {
            du = Vector3.zero;
            dv = Vector3.zero;

            Vector3 abs = new Vector3(
                Mathf.Abs(localBoundsSize.x), Mathf.Abs(localBoundsSize.y), Mathf.Abs(localBoundsSize.z));

            if (abs.x <= 1e-6f && abs.y <= 1e-6f && abs.z <= 1e-6f)
            {
                return false;
            }

            // 厚度 = 最小的那根轴；并列时让更靠后的轴当厚度（Plane 的厚度在 Y，Quad 在 Z）。
            int thickness = 0;
            if (abs.y <= abs[thickness]) thickness = 1;
            if (abs.z <= abs[thickness]) thickness = 2;

            // 剩余两轴按轴号升序即「屏幕横向、屏幕纵向」：Quad→XY，Plane→XZ。
            int first;
            int second;
            switch (thickness)
            {
                case 0: first = 1; second = 2; break;
                case 1: first = 0; second = 2; break;
                default: first = 0; second = 1; break;
            }

            du = Vector3.zero;
            dv = Vector3.zero;
            du[first] = 1f;
            dv[second] = 1f;
            return abs[first] > 1e-6f && abs[second] > 1e-6f;
        }

        /// <summary>
        /// 帧裁切框相对整张画布的几何缩放：沿 <c>du</c> 的主轴乘 <c>w/canvasW</c>、
        /// 沿 <c>dv</c> 的主轴乘 <c>h/canvasH</c>，其余轴保留基准。
        ///
        /// 轴由 UV 基的主分量决定，因此 Plane（XZ）与 Quad（XY）走同一段代码，
        /// 且永远不会写到朝向深度的那根轴上。
        /// </summary>
        public static Vector3 ComputeCanvasScale(
            Vector3 baseScale, Vector3 du, Vector3 dv, Vector2 uvSpan)
        {
            if (!(uvSpan.x > 0f) || !(uvSpan.y > 0f) ||
                float.IsInfinity(uvSpan.x) || float.IsInfinity(uvSpan.y))
            {
                return baseScale;
            }

            if (!TryDominantAxis(du, dv, out int uAxis, out int vAxis) || uAxis == vAxis)
            {
                return baseScale;
            }

            Vector3 scale = baseScale;
            scale[uAxis] = baseScale[uAxis] * uvSpan.x;
            scale[vAxis] = baseScale[vAxis] * uvSpan.y;
            return scale;
        }

        /// <summary>
        /// 帧裁切框的 UV 尺寸占整张画布的比例 <c>(w/canvasW, h/canvasH)</c>。
        /// 覆盖整张画布时返回 <c>(1,1)</c>，即恒等变换。
        /// </summary>
        public static Vector2 ComputeUvSpan(Rect frameRect, Vector2 canvasSize)
        {
            if (!(canvasSize.x > 0f) || !(canvasSize.y > 0f) ||
                float.IsInfinity(canvasSize.x) || float.IsInfinity(canvasSize.y))
            {
                return Vector2.one;
            }

            return new Vector2(frameRect.width / canvasSize.x, frameRect.height / canvasSize.y);
        }

        /// <summary>从 <c>Frame_12</c> / <c>xxx_7</c> 这类名字里取末尾数字。失败返回 false。</summary>
        private static bool TryDominantAxis(Vector3 du, Vector3 dv, out int uAxis, out int vAxis)
        {
            uAxis = DominantAxis(du);
            vAxis = DominantAxis(dv);

            if (uAxis < 0 || vAxis < 0)
            {
                return false;
            }

            // 两者的主分量必须落在不同轴上，否则说明这个 mesh 的 UV 不是轴对齐的，
            // 用「按轴乘比例」表达不了 —— 宁可不动几何也不猜。
            return uAxis != vAxis;
        }

        private static int DominantAxis(Vector3 v)
        {
            float x = Mathf.Abs(v.x);
            float y = Mathf.Abs(v.y);
            float z = Mathf.Abs(v.z);

            if (x >= y && x >= z) return x > 1e-6f ? 0 : -1;
            if (y >= x && y >= z) return y > 1e-6f ? 1 : -1;
            return z > 1e-6f ? 2 : -1;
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
