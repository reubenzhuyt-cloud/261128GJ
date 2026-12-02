using System.Collections.Generic;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// PagePager 手势状态机的自愈性：真实的抬起不一定以 IEndDrag 回来
/// （在矩形外松开、失焦、子级 ScrollRect 抢走拖拽），任何一条路径都不能让 pager 永久失效。
/// 只调用公开接口，不需要场景。
/// </summary>
public sealed class ExpeditionPagerGestureTests
{
    private static PagePager NewPager(out GameObject root)
    {
        root = new GameObject("Pager", typeof(RectTransform));
        return root.AddComponent<PagePager>();
    }

    private static PointerEventData Pointer(int id, Vector2? position = null,
        PointerEventData.InputButton button = PointerEventData.InputButton.Left) =>
        new(EventSystem.current)
        {
            pointerId = id,
            button = button,
            position = position ?? Vector2.zero,
            pressPosition = Vector2.zero
        };

    [Test]
    public void BeginDragMarksDraggingAndEndDragClears()
    {
        var pager = NewPager(out var root);
        try
        {
            Assert.That(pager.IsDragging, Is.False);
            pager.OnBeginDrag(Pointer(1));
            Assert.That(pager.IsDragging, Is.True);
            pager.OnEndDrag(Pointer(1));
            Assert.That(pager.IsDragging, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>旧实现里只靠 IEndDrag 清理，指针在矩形外松开就会永久锁死。</summary>
    [Test]
    public void PointerUpWithoutEndDragStillReleasesTheGesture()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.OnBeginDrag(Pointer(7));
            Assert.That(pager.IsDragging, Is.True);

            pager.OnPointerUp(Pointer(7));
            Assert.That(pager.IsDragging, Is.False, "IPointerUp 必须是 IEndDrag 之外的第二条收尾路径。");

            // 再次按下 / 拖拽必须重新生效，不能被旧手势挡住。
            pager.OnBeginDrag(Pointer(8));
            Assert.That(pager.IsDragging, Is.True, "残留手势不得阻止后续拖拽。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void PointerDownClearsAStaleGestureFromAnotherPointer()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.OnBeginDrag(Pointer(3));
            Assert.That(pager.IsDragging, Is.True);

            // 新的一次按下代表上一次手势已经没人管了。
            pager.OnPointerDown(Pointer(4));
            Assert.That(pager.IsDragging, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>结束事件来自别的指针时不能翻页，但旧手势必须被清掉。</summary>
    [Test]
    public void EndDragFromAnotherPointerClearsWithoutChangingPage()
    {
        var pager = NewPager(out var root);
        try
        {
            int changes = 0;
            pager.PageChanged += _ => changes++;
            pager.OnBeginDrag(Pointer(5));
            pager.OnEndDrag(Pointer(6));

            Assert.That(pager.IsDragging, Is.False, "陌生指针的结束事件也要清掉旧手势。");
            Assert.That(pager.CurrentPage, Is.Zero);
            Assert.That(changes, Is.Zero, "陌生指针不能触发翻页。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void DisableAndFocusLossResetTheGesture()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.OnBeginDrag(Pointer(9));
            Assert.That(pager.IsDragging, Is.True);
            pager.CancelGesture();
            Assert.That(pager.IsDragging, Is.False, "被打断时必须清掉手势。");

            pager.OnBeginDrag(Pointer(10));
            Assert.That(pager.IsDragging, Is.True);
            pager.CancelGesture();
            Assert.That(pager.IsDragging, Is.False, "失焦时要清掉手势，否则 alt-tab 会锁死翻页。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>半格偏移必须被抹平：任何收尾都落到整页。</summary>
    [Test]
    public void AbortedGestureSnapsBackToWholePage()
    {
        var root = new GameObject("Pager", typeof(RectTransform));
        try
        {
            var track = new GameObject("Track", typeof(RectTransform));
            track.transform.SetParent(root.transform, false);
            ((RectTransform)track.transform).sizeDelta = new Vector2(1290f, 100f);
            var pager = root.AddComponent<PagePager>();

            var serialized = new UnityEditor.SerializedObject(pager);
            serialized.FindProperty("track").objectReferenceValue = track.transform as RectTransform;
            serialized.FindProperty("pageWidth").floatValue = 430f;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            pager.GoTo(1, false);
            var rect = (RectTransform)track.transform;
            Assert.That(rect.anchoredPosition.x, Is.EqualTo(-430f).Within(.01f));

            // 先横拖过阈值（此时轴向已锁定为横向），再拖半格后强制收尾。
            pager.OnBeginDrag(Pointer(11, new Vector2(100f, 0f)));
            pager.OnDrag(Pointer(11, new Vector2(100f - 200f, 0f)));
            Assert.That(rect.anchoredPosition.x, Is.EqualTo(-630f).Within(.01f),
                "横向到 200px 时轨道应跟随到 -430-200。");

            pager.CancelGesture();

            Assert.That(pager.IsDragging, Is.False);
            Assert.That(rect.anchoredPosition.x, Is.EqualTo(-430f).Within(.01f),
                "收尾必须回到整页，不能留半格偏移。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// 回归（本次 bug）：安全网以前每帧读 legacy <c>UnityEngine.Input</c>，本项目只启用 Input System，
    /// 于是每一帧都抛 InvalidOperationException —— 守卫自己成了「手势再也回不来」的原因。
    /// 这条守卫必须能跑完整套逻辑而不抛异常，并且真的会把挂死的手势收掉。
    /// </summary>
    [Test]
    public void SafetyGuardRunsTheWholeWayWithoutThrowing()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.OnBeginDrag(Pointer(21));
            Assert.That(pager.IsDragging, Is.True);

            // 抬起事件永远送不到：只剩超时这一条路。
            Assert.DoesNotThrow(() => DriveGuard(pager, seconds: 1.5f),
                "安全网不得读 legacy Input（Input System only 下会抛 InvalidOperationException）。");

            Assert.That(pager.IsDragging, Is.False, "超过 1s 没有指针按住，手势必须被强制收尾。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// 反向断言：阈值没到之前绝不能收手势，否则「滑到一半被收掉」会变成新的手感 bug。
    /// </summary>
    [Test]
    public void SafetyGuardDoesNotFireBeforeTheTimeout()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.OnBeginDrag(Pointer(22));
            DriveGuard(pager, seconds: .6f);
            Assert.That(pager.IsDragging, Is.True, "不足 1s 时不得收掉手势。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// 一次巨大帧间隔（暂停/卡顿恢复）不能一帧就判死手势：安全网按帧钳制累计，
    /// 因此单帧 5s 只算 0.25s，必须连续多帧静默才收尾。
    /// </summary>
    [Test]
    public void SafetyGuardClampsHugeFrameDeltas()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.OnBeginDrag(Pointer(23));
            pager.AdvanceGestureGuard(5f);
            Assert.That(pager.IsDragging, Is.True, "单帧巨大 delta 不得直接判死手势。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// 超时收尾之后状态机必须重新武装（这正是「只能滑一次」的症状）。
    /// </summary>
    [Test]
    public void PagerReArmsAfterTheSafetyGuardClearsAStaleGesture()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.OnBeginDrag(Pointer(24));
            DriveGuard(pager, seconds: 1.5f);
            Assert.That(pager.IsDragging, Is.False);

            pager.OnPointerDown(Pointer(25));
            pager.OnBeginDrag(Pointer(25));
            Assert.That(pager.IsDragging, Is.True, "安全网收尾后必须能立刻开始下一次手势。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// 安全网不能误伤：指针真的按着（事件数据里 pointerPress / pointerDrag 仍在）时，
    /// 哪怕静默很久也必须保持手势，否则「按住不动」会被当成挂死。
    /// </summary>
    [Test]
    public void SafetyGuardKeepsALiveGesture()
    {
        var pager = NewPager(out var root);
        var pressTarget = new GameObject("PressTarget", typeof(RectTransform));
        try
        {
            pressTarget.transform.SetParent(root.transform, false);

            var held = Pointer(26);
            held.pointerPress = pressTarget;
            held.pointerDrag = root;

            pager.OnPointerDown(held);
            pager.OnBeginDrag(held);

            DriveGuard(pager, seconds: 3f);
            Assert.That(pager.IsDragging, Is.True, "指针仍按着时安全网不得收掉手势。");

            // 抬起后事件数据清空，同一条守卫必须立刻开始计时并收尾。
            held.pointerPress = null;
            held.pointerDrag = null;
            DriveGuard(pager, seconds: 1.5f);
            Assert.That(pager.IsDragging, Is.False, "抬起后安全网必须收尾。");
        }
        finally
        {
            Object.DestroyImmediate(pressTarget);
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// 源码级断言：本项目 Active Input Handling 为 Input System only，任何 legacy
    /// <c>Input.*</c> 调用都会在运行时抛异常。扫描运行时脚本目录，防止再次被加回来。
    /// </summary>
    [Test]
    public void NoRuntimeScriptTouchesTheLegacyInputClass()
    {
        string scripts = System.IO.Path.Combine(UnityEngine.Application.dataPath, "Scripts");
        Assert.That(System.IO.Directory.Exists(scripts), Is.True, "运行时脚本目录必须存在：" + scripts);

        var legacy = new System.Text.RegularExpressions.Regex(
            @"(?<![\w.])(?:UnityEngine\.)?Input\s*\.\s*(mousePosition|mouseScrollDelta|GetMouse|GetAxis|" +
            @"GetKey|touches|touchCount|anyKey|inputString|acceleration|multiTouchEnabled|ResetInputAxes|" +
            @"GetTouch|simulateMouseWithTouches|imeIsSelected)");

        var offenders = new List<string>();
        foreach (string file in System.IO.Directory.GetFiles(scripts, "*.cs", System.IO.SearchOption.AllDirectories))
        {
            string[] lines = System.IO.File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                int comment = line.IndexOf("//", System.StringComparison.Ordinal);
                if (comment >= 0) line = line[..comment];
                if (legacy.IsMatch(line)) offenders.Add($"{file}:{i + 1}: {line.Trim()}");
            }
        }

        Assert.That(offenders, Is.Empty,
            "legacy UnityEngine.Input 在 Input System only 下会抛异常，必须改用 Input System：\n" +
            string.Join("\n", offenders));
    }

    /// <summary>按帧驱动安全网，每帧 1/60 秒，直到给定秒数用完。</summary>
    private static void DriveGuard(PagePager pager, float seconds)
    {
        const float step = 1f / 60f;
        for (int i = 0; i < Mathf.CeilToInt(seconds / step); i++)
            pager.AdvanceGestureGuard(step);
    }
}
