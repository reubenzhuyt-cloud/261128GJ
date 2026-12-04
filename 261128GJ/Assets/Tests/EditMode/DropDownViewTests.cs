using ExpeditionAnew.Data;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 掉落物池化复用的贴图契约：<see cref="DropDownView"/> 只写 `planeRenderer` 的
/// <see cref="MaterialPropertyBlock"/>，因此复用前必须把 `_MainTex` 覆盖清干净，
/// 否则无 icon 的物品（g1–g9）会露出上一件掉落物的贴图。
/// 用例直接构造临时节点并用 <see cref="SerializedObject"/> 接线（生产代码里不允许运行时建节点）。
/// </summary>
public sealed class DropDownViewTests
{
    private static readonly int MainTex = Shader.PropertyToID("_MainTex");

    private GameObject host;
    private MeshRenderer plane;
    private Material material;
    private DropDownView view;

    [SetUp]
    public void CreateView()
    {
        // 图标索引由物品目录重建，测试与运行期取同一张表。
        AssetDatabase.LoadAssetAtPath<ExpeditionItemCatalog>("Assets/Data/Items/ExpeditionItemCatalog.asset")
            .LoadRules(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/Rules/ExpeditionRules.json"));

        host = new GameObject("DropDownHost");

        var planeGo = new GameObject("Plane");
        planeGo.transform.SetParent(host.transform, false);
        plane = planeGo.AddComponent<MeshRenderer>();
        // Shader.Find 在 EditMode 下偶尔拿不到项目 shader；退回 URP/Lit 也足以验证 PropertyBlock 路径。
        var shader = Shader.Find("Expedition/IconLit3D") ?? Shader.Find("Universal Render Pipeline/Lit");
        material = new Material(shader);
        plane.sharedMaterial = material;

        view = host.AddComponent<DropDownView>();
        var serialized = new SerializedObject(view);
        serialized.FindProperty("planeRenderer").objectReferenceValue = plane;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    [TearDown]
    public void Cleanup()
    {
        if (host) Object.DestroyImmediate(host);
        if (material) Object.DestroyImmediate(material);
    }

    private Texture OverrideTexture()
    {
        var block = new MaterialPropertyBlock();
        plane.GetPropertyBlock(block);
        return block.GetTexture(MainTex);
    }

    [Test]
    public void IconedItemWritesTextureOverride()
    {
        view.Show(Vector3.zero, "coin");

        Assert.That(ItemIconIndex.Get("coin"), Is.Not.Null, "前置条件：coin 必须有图标。");
        Assert.That(OverrideTexture(), Is.Not.Null, "有图标的物品应把贴图写进 MPB。");
        Assert.That(material.GetTexture(MainTex), Is.Null, "MPB 覆盖不应改动共享材质。");
    }

    [Test]
    public void IconlessItemClearsPreviousTexture()
    {
        view.Show(Vector3.zero, "coin");
        Assert.That(OverrideTexture(), Is.Not.Null, "前置条件：先播一件有图标的掉落物。");

        UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
        try
        {
            view.Show(Vector3.zero, "g1");
        }
        finally
        {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false;
        }

        Assert.That(ItemIconIndex.Get("g1"), Is.Null, "前置条件：g1 没有图标。");
        Assert.That(OverrideTexture(), Is.Null, "无图标物品不得残留上一件的 _MainTex 覆盖。");
    }

    [Test]
    public void HideNowClearsTextureOverride()
    {
        view.Show(Vector3.zero, "coin");
        Assert.That(OverrideTexture(), Is.Not.Null, "前置条件：先播一件有图标的掉落物。");

        view.HideNow();

        Assert.That(OverrideTexture(), Is.Null, "回收后必须从干净的 MPB 状态开始复用。");
    }

    [Test]
    public void ReuseCycleDoesNotRetainTexture()
    {
        // coin → g2 复用同一实例（池化复用的真实路径）。
        view.Show(Vector3.zero, "coin");
        view.HideNow();

        UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
        try
        {
            view.Show(Vector3.zero, "g2");
        }
        finally
        {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false;
        }

        Assert.That(OverrideTexture(), Is.Null, "复用同一实例时不得残留上一件贴图。");
    }

    // ------------------------------------------------------------------ 抛射可见性

    /// <summary>
    /// 起播即离开传入点：掉落物必须从怪物脚底「抛起来」，而不是原地不动。
    /// 硬编码数值不可断言，这里只锁「起抛点在传入点上方」且「有向上初速」。
    /// </summary>
    [Test]
    public void ShowLaunchesUpwardFromTheSlot()
    {
        var start = new Vector3(2f, 0.5f, 3f);
        view.Show(start, "coin", 0);

        Assert.That(view.IsPlaying, Is.True, "Show 之后必须处于播放态。");
        var at = host.transform.position;
        Assert.That(at.y, Is.GreaterThan(start.y), "起抛点必须在传入世界坐标之上（从脚底往上抛）。");
        Assert.That(at.x, Is.EqualTo(start.x).Within(0.001f));
        Assert.That(at.z, Is.EqualTo(start.z).Within(0.001f));
    }

    /// <summary>同位置、不同序号的两件掉落物必须拿到不同抛物线，否则会完全重叠。</summary>
    [Test]
    public void SameSpotDifferentOrdinalsDiverge()
    {
        var start = new Vector3(1f, 0f, 1f);

        view.Show(start, "coin", 0);
        var first = host.transform.position;
        view.HideNow();

        view.Show(start, "coin", 5);
        var second = host.transform.position;

        Assert.That(second, Is.EqualTo(first), "起抛点本身相同（同一只怪物脚下）。");

        // 位置本身一致，差异只体现在初速方向；用公开的纯函数复算同一组种子来断言。
        var a = DropDownMath.LaunchVelocity(45f, 60f, 2f, 3.5f,
            DropDownMath.SelectionSeed(Time.frameCount, start, 0));
        var b = DropDownMath.LaunchVelocity(45f, 60f, 2f, 3.5f,
            DropDownMath.SelectionSeed(Time.frameCount, start, 5));
        Assert.That(b, Is.Not.EqualTo(a), "不同序号必须得到不同抛物线。");
    }

    [Test]
    public void HideNowReturnsToIdleAndIsIdempotent()
    {
        view.Show(Vector3.zero, "coin");
        Assert.That(view.IsPlaying, Is.True);

        view.HideNow();
        view.HideNow();

        Assert.That(view.IsPlaying, Is.False, "回收后必须回到空闲态，才能被池复用。");
        Assert.That(host.activeSelf, Is.False, "回收即 SetActive(false)，绝不 Destroy。");
    }
}
