using UnityEngine;
using ExpeditionAnew.Data;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 把「立牌」几何按贴图宽高比缩放，使 shader 直接 Stretch 采样也不会变形。
    ///
    /// 约定：源图**高度归一化为 <see cref="normalizedHeight"/>**（默认 1 个世界单位），
    /// 宽度取 <c>texWidth / texHeight * normalizedHeight</c>。
    /// 于是 2:1 的图得到 <c>localScale = (2, 1, 1)</c>，1:2 的图得到 <c>(0.5, 1, 1)</c>。
    ///
    /// 为什么用几何缩放而不是 shader 内 UV 重映射：UV 重映射会改变采样密度，
    /// 缩小后 mip 变糊、放大后出摩尔纹；几何缩放保持采样密度不变，画质更好。
    ///
    /// 只写 <c>transform.localScale</c> 的 x/y，z 原样保留；绝不碰 position / rotation，
    /// 也不使用 MaterialPropertyBlock —— 这是几何问题，不是材质属性问题。
    /// </summary>
    [RequireComponent(typeof(MeshRenderer))]
    [DisallowMultipleComponent]
    public sealed class SpriteAspectFitter : MonoBehaviour
    {
        [Tooltip("原图。留空时自动取材质的 textureProperty 贴图。")]
        [SerializeField] private Texture texture;

        [Tooltip("材质上的贴图属性名。仅在 texture 留空时使用。")]
        [SerializeField] private string textureProperty = "_MainTex";

        [Tooltip("Awake 时按贴图比例缩一次。运行时换图后请手动调用 Fit()。")]
        [SerializeField] private bool fitOnAwake = true;

        [Tooltip("Inspector 改参数时即时预览（编辑期调用 Fit）。")]
        [SerializeField] private bool fitOnValidate = true;

        [Tooltip("源图高度对应的世界高度；宽度 = 高度 × 贴图宽高比。")]
        [SerializeField] private float normalizedHeight = 1f;

        [Tooltip("关闭后 Fit() 不做任何事，仅保留给以后用其它方式缩放。")]
        [SerializeField] private bool applyToLocalScale = true;

        private bool warnedMissing;
        private MeshRenderer cachedRenderer;

        /// <summary>当前取到的贴图；可为空（此时 Fit 静默跳过）。</summary>
        public Texture SourceTexture => texture;

        /// <summary>按贴图宽高比改写 <c>localScale</c> 的 x / y（z 不变）。</summary>
        public void Fit()
        {
            if (!applyToLocalScale)
            {
                return;
            }

            Texture tex = ResolveTexture();
            if (!TryGetAspect(tex, out float texAspect))
            {
                WarnMissingOnce();
                return;
            }

            float height = normalizedHeight > 0f ? normalizedHeight : 1f;
            Vector3 baseScale = transform.localScale;
            transform.localScale = ComputeScale(texAspect, height, baseScale);
        }

        /// <summary>
        /// 纯换算：z 保持 <paramref name="baseScale"/> 的值，x / y 按
        /// <paramref name="normalizedHeight"/> 与 <paramref name="texAspect"/> 改写。
        /// </summary>
        /// <param name="texAspect">贴图宽高比 = width / height。</param>
        /// <param name="normalizedHeight">源图高度对应的世界高度。</param>
        /// <param name="baseScale">取 z 的基准缩放（通常是当前 localScale）。</param>
        public static Vector3 ComputeScale(float texAspect, float normalizedHeight, Vector3 baseScale)
        {
            if (!(texAspect > 0f) || float.IsInfinity(texAspect))
            {
                return baseScale;
            }

            float height = normalizedHeight > 0f ? normalizedHeight : 1f;
            return new Vector3(texAspect * height, height, baseScale.z);
        }

        private Texture ResolveTexture()
        {
            if (texture != null)
            {
                return texture;
            }

            if (string.IsNullOrEmpty(textureProperty))
            {
                return null;
            }

            if (cachedRenderer == null)
            {
                cachedRenderer = GetComponent<MeshRenderer>();
            }

            if (cachedRenderer == null)
            {
                return null;
            }

            Material mat = cachedRenderer.sharedMaterial;
            return mat != null ? mat.GetTexture(textureProperty) : null;
        }

        private static bool TryGetAspect(Texture tex, out float aspect)
        {
            aspect = 0f;
            if (tex == null || tex.width <= 0 || tex.height <= 0)
            {
                return false;
            }

            aspect = (float)tex.width / tex.height;
            return aspect > 0f && !float.IsInfinity(aspect);
        }

        private void WarnMissingOnce()
        {
            if (warnedMissing)
            {
                return;
            }

            warnedMissing = true;
            GameLog.WarnAlways(LogCategory.World,
                $"[SpriteAspectFitter] 取不到贴图（{name}），localScale 保持不变。");
        }

        private void Awake()
        {
            if (fitOnAwake)
            {
                Fit();
            }
        }

        private void OnValidate()
        {
            if (!fitOnValidate)
            {
                return;
            }

            // 预制体资产 / 导入阶段没有有效场景，此时写 transform 会触发编辑器报错，跳过。
            if (!gameObject.scene.IsValid())
            {
                return;
            }

            Fit();
        }
    }
}
