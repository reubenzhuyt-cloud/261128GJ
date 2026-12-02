using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// SpriteAspectFitter 的几何宽高比换算契约。
/// 全部为纯数学 / 临时对象，无场景依赖，EditMode 可直接跑。
///
/// 约定：源图高度归一化为 1，宽度 = 贴图宽高比。
///   256×128（2:1）→ localScale (2, 1, 1)
///   128×256（1:2）→ localScale (0.5, 1, 1)
/// </summary>
public sealed class SpriteAspectFitterTests
{
    private GameObject host;
    private Material material;

    [TearDown]
    public void TearDown()
    {
        if (host != null)
        {
            Object.DestroyImmediate(host);
        }

        if (material != null)
        {
            Object.DestroyImmediate(material);
        }

        host = null;
        material = null;
    }

    /// <summary>
    /// 建一个带 MeshRenderer 的临时宿主。<paramref name="tex"/> 非空时挂 Sprite3D 材质并写入该贴图；
    /// 为空时不给渲染器任何材质（sharedMaterial 为 null），用于稳定复现「取不到贴图」分支。
    /// 宿主先置为 inactive，避免 AddComponent 触发 Awake，从而让每条用例只由显式 Fit() 驱动。
    /// </summary>
    private SpriteAspectFitter CreateFitter(Texture tex)
    {
        host = new GameObject("SpriteAspectFitterTestHost", typeof(MeshRenderer));
        host.SetActive(false);
        var renderer = host.GetComponent<MeshRenderer>();

        if (tex != null)
        {
            Shader shader = Shader.Find("Expedition/Sprite3D");
            Assert.That(shader, Is.Not.Null, "项目内置 shader 必须能找到。");
            material = new Material(shader);
            material.SetTexture("_MainTex", tex);
            renderer.sharedMaterial = material;
        }

        return host.AddComponent<SpriteAspectFitter>();
    }

    private static Texture2D MakeTexture(int width, int height)
    {
        return new Texture2D(width, height, TextureFormat.RGBA32, false);
    }

    [Test]
    public void FitScalesWidthByTextureAspect()
    {
        var tex = MakeTexture(256, 128);
        try
        {
            var fitter = CreateFitter(tex);
            host.transform.localScale = Vector3.one;

            fitter.Fit();

            Vector3 s = host.transform.localScale;
            Assert.That(s.x, Is.EqualTo(2f).Within(.0001f), "2:1 贴图应得到 x=2。");
            Assert.That(s.y, Is.EqualTo(1f).Within(.0001f), "高度归一化为 1。");
        }
        finally
        {
            Object.DestroyImmediate(tex);
        }
    }

    [Test]
    public void FitScalesNarrowTexture()
    {
        var tex = MakeTexture(128, 256);
        try
        {
            var fitter = CreateFitter(tex);
            host.transform.localScale = Vector3.one;

            fitter.Fit();

            Vector3 s = host.transform.localScale;
            Assert.That(s.x, Is.EqualTo(0.5f).Within(.0001f), "1:2 贴图应得到 x=0.5。");
            Assert.That(s.y, Is.EqualTo(1f).Within(.0001f));
        }
        finally
        {
            Object.DestroyImmediate(tex);
        }
    }

    [Test]
    public void FitPreservesZScale()
    {
        var tex = MakeTexture(256, 128);
        try
        {
            var fitter = CreateFitter(tex);
            host.transform.localScale = new Vector3(1f, 1f, 3f);

            fitter.Fit();

            Assert.That(host.transform.localScale.z, Is.EqualTo(3f).Within(.0001f),
                "只改 x/y，z 必须原样保留。");
        }
        finally
        {
            Object.DestroyImmediate(tex);
        }
    }

    [Test]
    public void FitIgnoresMissingTexture()
    {
        var fitter = CreateFitter(null); // 无材质 = 无贴图
        Vector3 before = new Vector3(1.5f, 0.75f, 2f);
        host.transform.localScale = before;

        // 缺贴图：不抛异常、不改 scale（告警有 warnedMissing 锁存，反复调用也只刷一次）。
        Assert.DoesNotThrow(() => fitter.Fit(), "缺贴图不得抛异常。");
        Assert.That(host.transform.localScale, Is.EqualTo(before), "缺贴图不得改 scale。");

        Assert.DoesNotThrow(() => fitter.Fit(), "重复调用同样不得抛异常。");
        Assert.That(host.transform.localScale, Is.EqualTo(before), "重复调用也不得改 scale。");
    }

    [Test]
    public void ComputeScaleIsPure()
    {
        Vector3 one = Vector3.one;

        Assert.That(SpriteAspectFitter.ComputeScale(2f, 1f, one),
            Is.EqualTo(new Vector3(2f, 1f, 1f)));
        Assert.That(SpriteAspectFitter.ComputeScale(2f, 0.5f, one),
            Is.EqualTo(new Vector3(1f, 0.5f, 1f)));
        Assert.That(SpriteAspectFitter.ComputeScale(0.5f, 1f, new Vector3(1f, 1f, 4f)),
            Is.EqualTo(new Vector3(0.5f, 1f, 4f)), "z 取自 baseScale。");

        Assert.That(SpriteAspectFitter.ComputeScale(0f, 1f, one), Is.EqualTo(one),
            "非法宽高比原样返回。");
        Assert.That(SpriteAspectFitter.ComputeScale(float.NaN, 1f, one), Is.EqualTo(one),
            "NaN 宽高比原样返回。");
    }
}
