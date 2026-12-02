using System.Reflection;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// 世界层状态机：纯 enum + entry 表，由页号单一驱动。
///
/// 全部用临时 GameObject + SerializedObject 接线，不依赖真实场景，也不进 Play Mode。
/// <c>OnEnable</c>/<c>OnDisable</c> 在 EditMode 下不会被 Unity 自动派发，测试用反射直接调用
/// 同样的方法体（与 <c>ExpeditionPagerReentryTests</c> 调私有接线方法同一手法），
/// 因此测的是真实订阅/退订逻辑本身。
/// </summary>
public sealed class GameManagerTests
{
    private GameObject host;
    private GameObject p1;
    private GameObject p2;
    private GameObject p3;
    private GameManager manager;

    [SetUp]
    public void CreateManager()
    {
        host = new GameObject("GameManagerHost");
        manager = host.AddComponent<GameManager>();

        p1 = new GameObject("P1");
        p2 = new GameObject("P2");
        p3 = new GameObject("P3");

        Wire(manager, new[]
        {
            (GameManager.WorldState.P1, p1, (Camera)null),
            (GameManager.WorldState.P2, p2, (Camera)null),
            (GameManager.WorldState.P3, p3, (Camera)null)
        });

        // EditMode 下组件生命周期不保证被派发；显式跑一次 Awake，让「初始状态已应用」成为确定前提。
        Invoke(manager, "Awake");
    }

    [TearDown]
    public void Destroy()
    {
        if (host) UnityEngine.Object.DestroyImmediate(host);
        if (p1) UnityEngine.Object.DestroyImmediate(p1);
        if (p2) UnityEngine.Object.DestroyImmediate(p2);
        if (p3) UnityEngine.Object.DestroyImmediate(p3);
        host = null;
        p1 = p2 = p3 = null;
        manager = null;
    }

    // ------------------------------------------------------------------ 页号映射

    [Test]
    public void ApplyPageMapsToState()
    {
        manager.ApplyPage(0);
        Assert.That(manager.Current, Is.EqualTo(GameManager.WorldState.P1), "页 0 必须是 P1。");

        manager.ApplyPage(1);
        Assert.That(manager.Current, Is.EqualTo(GameManager.WorldState.P2), "页 1 必须是 P2。");

        manager.ApplyPage(2);
        Assert.That(manager.Current, Is.EqualTo(GameManager.WorldState.P3), "页 2 必须是 P3。");
        Assert.That(manager.CurrentPageIndex, Is.EqualTo(2), "CurrentPageIndex 必须回读成页号。");
    }

    [Test]
    public void ApplyPageClampsOutOfRange()
    {
        manager.ApplyPage(1);
        Assert.DoesNotThrow(() => manager.ApplyPage(-1), "负数页号不得抛异常。");
        Assert.That(manager.Current, Is.EqualTo(GameManager.WorldState.P1), "越界一律钳制到 P1。");

        manager.ApplyPage(1);
        Assert.DoesNotThrow(() => manager.ApplyPage(9), "超界页号不得抛异常。");
        Assert.That(manager.Current, Is.EqualTo(GameManager.WorldState.P1), "钳制规则与 pager 一致，越界落 P1。");
    }

    // ------------------------------------------------------------------ 激活切换

    [Test]
    public void ApplyStateTogglesOnlyTargetRoot()
    {
        manager.ApplyState(GameManager.WorldState.P2, false);

        Assert.That(p2.activeSelf, Is.True, "目标世界的根必须激活。");
        Assert.That(p1.activeSelf, Is.False, "非目标世界的根必须关闭。");
        Assert.That(p3.activeSelf, Is.False, "非目标世界的根必须关闭。");
        Assert.That(host.activeSelf, Is.True, "状态机不得关掉自己。");
    }

    /// <summary>
    /// 幂等：同状态重复调用不得重写相机颜色。用外部改写作为哨兵值——若第二次调用重写了，
    /// 颜色就会退回到 entry 里的配置值。
    /// </summary>
    [Test]
    public void ApplyStateIsIdempotent()
    {
        var cameraGo = new GameObject("WorldCamera", typeof(Camera));
        try
        {
            var camera = cameraGo.GetComponent<Camera>();
            var entryColor = new Color(0.25f, 0.5f, 0.75f, 1f);
            var externalColor = new Color(1f, 0f, 0f, 1f);

            Wire(manager, new[] { (GameManager.WorldState.P2, p2, camera) }, entryColor);

            manager.ApplyState(GameManager.WorldState.P2, false);
            Assert.That(camera.backgroundColor, Is.EqualTo(entryColor), "首次应用必须写入相机底色。");

            camera.backgroundColor = externalColor;
            manager.ApplyState(GameManager.WorldState.P2, false);
            Assert.That(camera.backgroundColor, Is.EqualTo(externalColor),
                "同一状态重复应用不得重写相机颜色（说明发生了重播）。");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(cameraGo);
        }
    }

    [Test]
    public void NullRootEntryIsSkipped()
    {
        var bare = new GameObject("BareManagerHost");
        try
        {
            var bareManager = bare.AddComponent<GameManager>();
            Wire(bareManager, new[]
            {
                (GameManager.WorldState.P1, (GameObject)null, (Camera)null),
                (GameManager.WorldState.P2, (GameObject)null, (Camera)null)
            });

            Assert.DoesNotThrow(() => bareManager.ApplyState(GameManager.WorldState.P3, false),
                "未绑根节点的条目（例如 P3 占位子树还没建）必须静默跳过。");
            Assert.That(bareManager.Current, Is.EqualTo(GameManager.WorldState.P3));
            Assert.That(bareManager.HasEntry(GameManager.WorldState.P2), Is.False, "空根节点不算已绑定条目。");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(bare);
        }
    }

    // ------------------------------------------------------------------ 订阅生命周期

    /// <summary>
    /// 退订：禁用后再翻页不得再应用。重复订阅会让一次翻页被应用两次，因此这条是硬约束。
    /// </summary>
    [Test]
    public void UnsubscribeOnDisablePreventsDoubleApply()
    {
        var pagerGo = new GameObject("Pager");
        try
        {
            var pager = pagerGo.AddComponent<PagePager>();
            WirePager(manager, pager);

            Invoke(manager, "OnEnable");
            Assert.That(manager.Current, Is.EqualTo(GameManager.WorldState.P1), "首次启用必须按 pager.CurrentPage 对齐。");

            pager.GoTo(1, false);
            Assert.That(manager.Current, Is.EqualTo(GameManager.WorldState.P2), "订阅期间翻页必须应用世界状态。");

            Invoke(manager, "OnDisable");
            pager.GoTo(2, false);
            Assert.That(manager.Current, Is.EqualTo(GameManager.WorldState.P2),
                "禁用后退订，翻页不得再应用世界状态。");

            // 重新启用：订阅必须恢复，并用 CurrentPage 立即对齐一次。
            Invoke(manager, "OnEnable");
            Assert.That(manager.Current, Is.EqualTo(GameManager.WorldState.P3),
                "重新启用必须按 pager.CurrentPage 对齐（证明订阅已恢复、且没有重复订阅）。");

            pager.GoTo(0, false);
            Assert.That(manager.Current, Is.EqualTo(GameManager.WorldState.P1), "重新启用后必须恢复跟随翻页。");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(pagerGo);
        }
    }

    // ------------------------------------------------------------------ 接线工具

    private static void Wire(GameManager target, (GameManager.WorldState state, GameObject root, Camera camera)[] rows,
        Color cameraColor = default)
    {
        var serialized = new UnityEditor.SerializedObject(target);
        var entries = serialized.FindProperty("entries");
        entries.arraySize = rows.Length;
        for (int i = 0; i < rows.Length; i++)
        {
            var element = entries.GetArrayElementAtIndex(i);
            element.FindPropertyRelative("state").intValue = (int)rows[i].state;
            element.FindPropertyRelative("root").objectReferenceValue = rows[i].root;
            element.FindPropertyRelative("backgroundCamera").objectReferenceValue = rows[i].camera;
            element.FindPropertyRelative("cameraBackground").colorValue = cameraColor;
            element.FindPropertyRelative("fadeSeconds").floatValue = 0.15f;
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void WirePager(GameManager target, PagePager pager)
    {
        var serialized = new UnityEditor.SerializedObject(target);
        serialized.FindProperty("pager").objectReferenceValue = pager;
        serialized.FindProperty("subscribeToPager").boolValue = true;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void Invoke(GameManager target, string method)
    {
        var info = typeof(GameManager).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(info, Is.Not.Null, $"{method} 必须存在（退订只在生命周期里发生）。");
        try
        {
            info.Invoke(target, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            throw ex.InnerException;
        }
    }
}
