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

    // ------------------------------------------------------------------ 起手点归属

    /// <summary>起手点在纵向 ScrollRect 上（P2/P3 的页根就是它）。</summary>
    [Test]
    public void ResolveOwnerMapsScrollRectToScroll()
    {
        var go = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
        try
        {
            Assert.That(PagePager.ResolveOwner(go), Is.EqualTo(PagePager.GestureOwner.Scroll));
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    /// <summary>Button / Slider / Toggle 都是 Selectable，一律算控件。</summary>
    [Test]
    public void ResolveOwnerMapsButtonToControl()
    {
        var go = new GameObject("Button", typeof(RectTransform), typeof(Button));
        try
        {
            Assert.That(PagePager.ResolveOwner(go), Is.EqualTo(PagePager.GestureOwner.Control));
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    /// <summary>裸 Graphic（非 Selectable）只是背景：不主张任何手势，pager 可以抢。</summary>
    [Test]
    public void ResolveOwnerMapsBareGraphicToNone()
    {
        var go = new GameObject("Bg", typeof(RectTransform), typeof(Image));
        try
        {
            Assert.That(PagePager.ResolveOwner(go), Is.EqualTo(PagePager.GestureOwner.None));
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    // ------------------------------------------------------------------ 轴判定

    /// <summary>横向明显压过纵向（10 vs 1，远过 1.25 倍）。</summary>
    [Test]
    public void LockAxisHorizontal()
    {
        Assert.That(PagePager.LockAxis(10f, 1f), Is.EqualTo(PagePager.GestureAxis.Horizontal));
        Assert.That(PagePager.LockAxis(-10f, 1f), Is.EqualTo(PagePager.GestureAxis.Horizontal));
    }

    /// <summary>纵向明显压过横向（1 vs 10，过 1.25 倍）。</summary>
    [Test]
    public void LockAxisVertical()
    {
        Assert.That(PagePager.LockAxis(1f, 10f), Is.EqualTo(PagePager.GestureAxis.Vertical));
        Assert.That(PagePager.LockAxis(1f, -10f), Is.EqualTo(PagePager.GestureAxis.Vertical));
    }

    /// <summary>
    /// 轴比不够明确时必须返回 null（留在 Pending），绝不先扣住轨道。
    /// (10,9) 是明确的斜滑；(10,8) 恰好压在 1.25 倍边界上，两侧都不成立，同样算不明确。
    /// </summary>
    [Test]
    public void LockAxisAmbiguous()
    {
        Assert.That(PagePager.LockAxis(10f, 9f), Is.Null);
        Assert.That(PagePager.LockAxis(10f, 8f), Is.Null, "10/8 正好是 1.25，两个方向都不严格成立。");
        Assert.That(PagePager.LockAxis(8f, 8f), Is.Null);
        Assert.That(PagePager.LockAxis(0f, 0f), Is.Null);
    }

    // ------------------------------------------------------------------ 归属规则表

    /// <summary>横向永远归 pager —— 包括起手在 ScrollRect 上（它只吃纵向）。这是本次修正的核心。</summary>
    [Test]
    public void HorizontalAlwaysGoesToPager()
    {
        Assert.That(PagePager.DecideGesture(PagePager.GestureAxis.Horizontal,
            PagePager.GestureOwner.Scroll), Is.EqualTo(PagePager.GestureDecision.Pager));
        Assert.That(PagePager.DecideGesture(PagePager.GestureAxis.Horizontal,
            PagePager.GestureOwner.Control), Is.EqualTo(PagePager.GestureDecision.Pager));
        Assert.That(PagePager.DecideGesture(PagePager.GestureAxis.Horizontal,
            PagePager.GestureOwner.None), Is.EqualTo(PagePager.GestureDecision.Pager));
    }

    /// <summary>竖直且起手在 ScrollRect 上：让给它滚动。</summary>
    [Test]
    public void VerticalOnScrollRectGoesToScroll()
    {
        Assert.That(PagePager.DecideGesture(PagePager.GestureAxis.Vertical,
            PagePager.GestureOwner.Scroll), Is.EqualTo(PagePager.GestureDecision.Scroll));
    }

    /// <summary>竖直且起手在 Button/Slider 上：谁都不要，让控件自己处理（Slider 要竖着拖）。</summary>
    [Test]
    public void VerticalOnButtonGoesToNone()
    {
        Assert.That(PagePager.DecideGesture(PagePager.GestureAxis.Vertical,
            PagePager.GestureOwner.Control), Is.EqualTo(PagePager.GestureDecision.None));
    }

    /// <summary>竖直且起手在空白处：pager 不翻页，也不抢滚动（P1 就是这样：竖直 = 空操作）。</summary>
    [Test]
    public void VerticalOnEmptyGoesToNone()
    {
        Assert.That(PagePager.DecideGesture(PagePager.GestureAxis.Vertical,
            PagePager.GestureOwner.None), Is.EqualTo(PagePager.GestureDecision.None));
        Assert.That(PagePager.DecideGesture(PagePager.GestureAxis.None,
            PagePager.GestureOwner.Scroll), Is.EqualTo(PagePager.GestureDecision.None));
    }

    // ------------------------------------------------------------------ 状态机

    /// <summary>
    /// 起手在 Button 上：位移低于 uGUI 拖拽阈值时保持 Pending（这次按下按点击走），
    /// 越过阈值才接管翻页（拖动优先于按钮）。
    /// </summary>
    [Test]
    public void ControlOwnerKeepsPendingUnderDragThreshold()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.HitOwnerProbe = _ => PagePager.GestureOwner.Control;

            pager.StepGesture(true, new Vector2(100f, 100f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Pending));

            pager.StepGesture(true, new Vector2(108f, 100f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Pending),
                "压在 Button 上、位移 8px 仍低于拖拽阈值，不得接管。");

            // 11px：越过 uGUI 的 10px 拖拽阈值，但仍低于判轴门槛（12px），继续等。
            pager.StepGesture(true, new Vector2(111f, 100f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Pending),
                "判轴门槛大于拖拽阈值，11px 时轴还不该定。");

            pager.StepGesture(true, new Vector2(113f, 100f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.LockedHorizontal),
                "越过拖拽阈值与判轴门槛后必须接管翻页。");

            // 纯函数边界：阈值本身不接管，越过 1px 就接管。
            Assert.That(PagePager.ControlTakesClick(PagePager.GestureOwner.Control, 10f, 10f), Is.False,
                "位移恰好等于拖拽阈值时 uGUI 仍会发 BeginDrag，pager 必须一并接管。");
            Assert.That(PagePager.ControlTakesClick(PagePager.GestureOwner.Control, 9.99f, 10f), Is.True);
            Assert.That(PagePager.ControlTakesClick(PagePager.GestureOwner.None, 1f, 10f), Is.False,
                "空白处起手没有点击可让，一越过起点阈值就接管。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// 起手在 ScrollRect 上仍能被横向拖动接管翻页 —— 这是「P2/P3 整页都是 ScrollRect
    /// 所以永远翻不动」那个 bug 的回归断言。
    /// </summary>
    [Test]
    public void HorizontalDragOnScrollRectStillPages()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.HitOwnerProbe = _ => PagePager.GestureOwner.Scroll;

            pager.StepGesture(true, new Vector2(200f, 200f));
            pager.StepGesture(true, new Vector2(140f, 205f));

            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.LockedHorizontal),
                "命中 ScrollRect 不得让横向手势让路。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>竖直手势压在 ScrollRect 上：识别但不消费，直接收尾交还滚动。</summary>
    [Test]
    public void VerticalDragOnScrollRectHandsOff()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.HitOwnerProbe = _ => PagePager.GestureOwner.Scroll;

            pager.StepGesture(true, new Vector2(200f, 200f));
            pager.StepGesture(true, new Vector2(205f, 140f));

            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Idle),
                "竖直让给 ScrollRect：pager 必须立刻放手。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// 轴重估只做一次：先锁横向，斜向拉到 30px 时几何仍是横向 → 只消耗掉那一次机会；
    /// 之后哪怕纵向位移压倒性变大，也不许再改轴（否则斜滑会在两轴之间来回翻）。
    /// </summary>
    [Test]
    public void AxisReevaluationOnlyOnce()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.HitOwnerProbe = _ => PagePager.GestureOwner.None;

            pager.StepGesture(true, new Vector2(0f, 0f));
            pager.StepGesture(true, new Vector2(100f, 1f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.LockedHorizontal));

            // 24px 门槛已到 → 消耗掉唯一一次重估，但几何仍然是横向。
            pager.StepGesture(true, new Vector2(100f, 30f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.LockedHorizontal));

            // 纵向远远压过横向：重估机会已用完，必须锁死在横向。
            pager.StepGesture(true, new Vector2(100f, 400f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.LockedHorizontal),
                "重估只允许一次，之后不再改轴。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// 反向：那一次重估若真的改判纵向，就必须立刻 Cancel 交还 ScrollRect，
    /// 而不是带着横向锁定继续抢。
    /// </summary>
    [Test]
    public void AxisReevaluationCanHandBackOnce()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.HitOwnerProbe = _ => PagePager.GestureOwner.Scroll;

            pager.StepGesture(true, new Vector2(0f, 0f));
            pager.StepGesture(true, new Vector2(20f, 1f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.LockedHorizontal));

            pager.StepGesture(true, new Vector2(0f, 40f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Idle),
                "斜滑重估成纵向后必须交还滚动。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>轮询的边沿检测：没有按下就没有手势；松手必须收尾。</summary>
    [Test]
    public void PollingEdgeDetectionOpensAndClosesTheGesture()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.HitOwnerProbe = _ => PagePager.GestureOwner.None;

            pager.StepGesture(false, new Vector2(10f, 10f));
            Assert.That(pager.IsDragging, Is.False, "没按下就不该有手势（无设备时保持 Idle）。");

            pager.StepGesture(true, new Vector2(10f, 10f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Pending));

            pager.StepGesture(false, new Vector2(10f, 10f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Idle), "松手必须收尾。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// 让路之后手指仍按着：不得每帧重新起手（否则会反复打断 ScrollRect 的拖动）。
    /// 必须先真正抬起，下一次按下才重新武装。
    /// </summary>
    [Test]
    public void HandedOffGestureDoesNotRearmWhileFingerIsDown()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.HitOwnerProbe = _ => PagePager.GestureOwner.Scroll;

            pager.StepGesture(true, new Vector2(200f, 200f));
            pager.StepGesture(true, new Vector2(202f, 150f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Idle));

            // 手指还按着并继续移动：不许重新起手。
            pager.StepGesture(true, new Vector2(300f, 150f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Idle));

            // 抬起后再按下：重新武装。
            pager.StepGesture(false, new Vector2(300f, 150f));
            pager.StepGesture(true, new Vector2(300f, 150f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Pending));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// 回归（用户实测：P2 上下滑动被莫名阻断）：
    /// 竖直让路必须是**零侵入** —— 不停 ScrollRect 惯性、不改它的任何属性、
    /// 不写 CanvasGroup、不动 track。pager 只要把自己退回 Idle 就够了。
    /// </summary>
    [Test]
    public void VerticalHandoffLeavesScrollRectUntouched()
    {
        var root = new GameObject("Pages", typeof(RectTransform));
        var pageGo = new GameObject("P2", typeof(RectTransform));
        var content = new GameObject("Content", typeof(RectTransform));
        try
        {
            pageGo.transform.SetParent(root.transform, false);
            content.transform.SetParent(pageGo.transform, false);

            var pageRect = (RectTransform)pageGo.transform;
            var contentRect = (RectTransform)content.transform;
            pageRect.sizeDelta = new Vector2(430f, 800f);
            contentRect.sizeDelta = new Vector2(430f, 2400f);

            // 页根就是 ScrollRect：m_Vertical=1 / m_Horizontal=0，与本项目场景一致。
            var scroll = pageGo.AddComponent<ScrollRect>();
            scroll.content = contentRect;
            scroll.vertical = true;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.inertia = true;

            var group = pageGo.AddComponent<CanvasGroup>();
            group.alpha = 1f;
            group.interactable = true;
            group.blocksRaycasts = true;

            var trackGo = new GameObject("Track", typeof(RectTransform));
            trackGo.transform.SetParent(root.transform, false);
            var track = (RectTransform)trackGo.transform;
            track.sizeDelta = new Vector2(1290f, 800f);

            var pager = root.AddComponent<PagePager>();
            var serialized = new UnityEditor.SerializedObject(pager);
            serialized.FindProperty("track").objectReferenceValue = track;
            serialized.FindProperty("pageWidth").floatValue = 430f;
            var pagesProp = serialized.FindProperty("pages");
            pagesProp.arraySize = 1;
            var entry = pagesProp.GetArrayElementAtIndex(0);
            entry.FindPropertyRelative("page").intValue = 0;
            entry.FindPropertyRelative("root").objectReferenceValue = pageRect;
            entry.FindPropertyRelative("group").objectReferenceValue = group;
            entry.FindPropertyRelative("scroll").objectReferenceValue = scroll;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            pager.HitOwnerProbe = _ => PagePager.GestureOwner.Scroll;

            float trackXBefore = track.anchoredPosition.x;
            float alphaBefore = group.alpha;
            float scrollPosBefore = scroll.verticalNormalizedPosition;

            // 竖直拖 60px：轴比明确是 Vertical，起手点在 ScrollRect 上 → 必须让路。
            pager.StepGesture(true, new Vector2(200f, 400f));
            pager.StepGesture(true, new Vector2(203f, 370f));
            pager.StepGesture(true, new Vector2(205f, 340f));

            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Idle),
                "竖直让路后 pager 必须立刻退回 Idle。");
            Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(scrollPosBefore).Within(0.0001f),
                "pager 不得改动 ScrollRect 的滚动位置。");
            Assert.That(group.alpha, Is.EqualTo(alphaBefore).Within(0.0001f),
                "pager 不得在手势中写 CanvasGroup.alpha。");
            Assert.That(track.anchoredPosition.x, Is.EqualTo(trackXBefore).Within(0.0001f),
                "竖直让路不得移动轨道。");
            Assert.That(scroll.enabled, Is.True, "绝对禁止禁用 ScrollRect。");
            Assert.That(scroll.vertical, Is.True, "不得改 ScrollRect.vertical。");
            Assert.That(scroll.horizontal, Is.False, "不得改 ScrollRect.horizontal。");

            // 全程（含让路那一帧）都不许写 CanvasGroup.blocksRaycasts。
            Assert.That(group.blocksRaycasts, Is.True, "不得在让路路径上关射线。");
        }
        finally
        {
            Object.DestroyImmediate(content);
            Object.DestroyImmediate(pageGo);
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// 竖向滑动起手时横向抖动占优（10px 横 / 7px 竖）也不得被判成横向：
    /// 判轴门槛必须大于起手阈值，否则纵向滚动刚起步就被 pager 抢走。
    /// </summary>
    [Test]
    public void VerticalDragWithLateralJitterIsNotStolenByPager()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.HitOwnerProbe = _ => PagePager.GestureOwner.Scroll;

            pager.StepGesture(true, new Vector2(200f, 400f));
            // 9px 横向抖动 + 8px 竖向：旧实现 travel>=8 就会判 Horizontal 并接管。
            pager.StepGesture(true, new Vector2(209f, 408f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Pending),
                "判轴门槛内的抖动不得触发接管。");

            // 继续竖直走：明确是纵向，让路且零侵入。
            pager.StepGesture(true, new Vector2(211f, 460f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Idle),
                "明确竖直后必须让路给 ScrollRect。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    // ------------------------------------------------------------------ 弹层屏蔽手势

    /// <summary>
    /// 测试替身：只继承 <see cref="SheetBase"/>，不做任何额外事，用来驱动静态计数。
    /// EditMode 里 <c>AddComponent</c> 不会触发 <c>Awake</c>/<c>OnEnable</c>，
    /// 因此这里显式暴露「被直接 SetActive(false) 关掉」的 OnDisable 路径。
    /// </summary>
    private sealed class TestSheet : SheetBase
    {
        public void SimulateForcedDisable() => OnDisable();
    }

    private static TestSheet NewSheet(string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        return go.AddComponent<TestSheet>();
    }

    /// <summary>带轨道的 pager：手势屏蔽必须能断言轨道真的没动。</summary>
    private static PagePager NewPagerWithTrack(out GameObject root, out RectTransform track)
    {
        root = new GameObject("Pager", typeof(RectTransform));
        var trackGo = new GameObject("Track", typeof(RectTransform));
        trackGo.transform.SetParent(root.transform, false);
        track = (RectTransform)trackGo.transform;
        track.sizeDelta = new Vector2(1290f, 100f);

        var pager = root.AddComponent<PagePager>();
        var serialized = new UnityEditor.SerializedObject(pager);
        serialized.FindProperty("track").objectReferenceValue = track;
        serialized.FindProperty("pageWidth").floatValue = 430f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return pager;
    }

    /// <summary>弹层打开期间：注入按下采样也不得开 Pending、不得移动轨道。</summary>
    [Test]
    public void BlockedPagerIgnoresPointerPress()
    {
        SheetBase.ResetStatics();
        var pager = NewPagerWithTrack(out var root, out var track);
        var sheet = NewSheet("ItemDetailSheet");
        try
        {
            pager.SubscribeSheetBlocking();
            pager.HitOwnerProbe = _ => PagePager.GestureOwner.None;
            pager.GoTo(0, false);
            float before = track.anchoredPosition.x;

            sheet.Show();
            Assert.That(SheetBase.OpenCount, Is.EqualTo(1), "Show 必须把静态计数加一（真正打开的唯一权威）。");
            Assert.That(pager.IsGestureBlocked, Is.True, "屏蔽来源 = SheetBase.OpenCount > 0，零接线。");

            pager.StepGesture(true, new Vector2(200f, 200f));
            pager.StepGesture(true, new Vector2(100f, 200f));
            pager.StepGesture(true, new Vector2(0f, 200f));

            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Idle),
                "屏蔽期间不得进入 Pending / Locked。");
            Assert.That(track.anchoredPosition.x, Is.EqualTo(before).Within(.01f),
                "屏蔽期间不得移动轨道。");
        }
        finally
        {
            Object.DestroyImmediate(sheet.gameObject);
            Object.DestroyImmediate(root);
            SheetBase.ResetStatics();
        }
    }

    /// <summary>
    /// 拖到中途被弹层打断：`AnyOpened` 事件必须**当场**收手势并回弹到当前页，
    /// 不等下一次 Update 轮询才发现，也绝不留半格偏移。
    /// </summary>
    [Test]
    public void BlockingMidDragCancelsAndSnapsBack()
    {
        SheetBase.ResetStatics();
        var pager = NewPagerWithTrack(out var root, out var track);
        var sheet = NewSheet("SettlementSheet");
        try
        {
            pager.SubscribeSheetBlocking();
            pager.HitOwnerProbe = _ => PagePager.GestureOwner.None;
            pager.GoTo(0, false);

            pager.StepGesture(true, new Vector2(200f, 0f));
            pager.StepGesture(true, new Vector2(100f, 0f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.LockedHorizontal));
            Assert.That(track.anchoredPosition.x, Is.EqualTo(-100f).Within(.01f),
                "中途拖拽必须真的把轨道带偏，否则这条断言没有意义。");

            sheet.Show();

            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Idle));
            Assert.That(pager.IsDragging, Is.False);
            Assert.That(track.anchoredPosition.x, Is.EqualTo(0f).Within(.01f),
                "打断后必须回到当前页边界。");
        }
        finally
        {
            Object.DestroyImmediate(sheet.gameObject);
            Object.DestroyImmediate(root);
            SheetBase.ResetStatics();
        }
    }

    /// <summary>
    /// 屏蔽期间手指一直按着再解除：不得因为「上一帧仍是按下」而凭空起一次手势，
    /// 必须等真正的抬起 → 下一次按下才重新武装。解除后屏蔽必须立刻消失（无残留计数）。
    /// </summary>
    [Test]
    public void UnblockDoesNotSpawnPhantomGesture()
    {
        SheetBase.ResetStatics();
        var pager = NewPagerWithTrack(out var root, out var track);
        var sheet = NewSheet("CompareSheet");
        try
        {
            pager.SubscribeSheetBlocking();
            pager.HitOwnerProbe = _ => PagePager.GestureOwner.None;

            sheet.Show();
            pager.StepGesture(true, new Vector2(200f, 400f));
            pager.StepGesture(true, new Vector2(100f, 400f));
            pager.StepGesture(true, new Vector2(0f, 400f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Idle));

            sheet.Hide();
            Assert.That(SheetBase.OpenCount, Is.Zero, "Hide 必须把计数减回去。");
            Assert.That(pager.IsGestureBlocked, Is.False, "弹层关闭后手势必须立刻恢复。");

            // 解除后的第一帧仍是按下：不许当成新的上升沿。
            pager.StepGesture(true, new Vector2(0f, 400f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Idle),
                "解除屏蔽不得凭空起手，必须等真正的抬起。");
            Assert.That(track.anchoredPosition.x, Is.EqualTo(0f).Within(.01f));

            // 真正抬起后再按下：重新武装。
            pager.StepGesture(false, new Vector2(0f, 400f));
            pager.StepGesture(true, new Vector2(0f, 400f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Pending),
                "抬起后的下一次按下必须能重新起手。");
        }
        finally
        {
            Object.DestroyImmediate(sheet.gameObject);
            Object.DestroyImmediate(root);
            SheetBase.ResetStatics();
        }
    }

    /// <summary>多个弹层叠加：必须全部关闭才恢复，多出来的关闭不得把计数减成负数。</summary>
    [Test]
    public void NestedSheetsRequireAllClosed()
    {
        SheetBase.ResetStatics();
        var pager = NewPager(out var root);
        var a = NewSheet("A");
        var b = NewSheet("B");
        try
        {
            pager.SubscribeSheetBlocking();

            a.Show();
            b.Show();
            Assert.That(SheetBase.OpenCount, Is.EqualTo(2));
            Assert.That(pager.IsGestureBlocked, Is.True);

            a.Hide();
            Assert.That(pager.IsGestureBlocked, Is.True,
                "还有一个弹层开着，必须继续屏蔽。");

            b.Hide();
            Assert.That(pager.IsGestureBlocked, Is.False);

            // 多余的关闭不得把计数减成负数。
            b.Hide();
            a.Hide();
            Assert.That(SheetBase.OpenCount, Is.Zero);
            Assert.That(pager.IsGestureBlocked, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(a.gameObject);
            Object.DestroyImmediate(b.gameObject);
            Object.DestroyImmediate(root);
            SheetBase.ResetStatics();
        }
    }

    /// <summary>重复 Show（淡出未完成时再次打开）不得重复计数，否则关一次仍会残留阻塞。</summary>
    [Test]
    public void RepeatedShowDoesNotDoubleCount()
    {
        SheetBase.ResetStatics();
        var sheet = NewSheet("ItemDetailSheet");
        try
        {
            sheet.Show();
            sheet.Show();
            Assert.That(SheetBase.OpenCount, Is.EqualTo(1),
                "幂等位 openNotified 保证每个实例最多加一次。");

            sheet.Hide();
            Assert.That(SheetBase.OpenCount, Is.Zero, "关一次就必须归零，不能残留。");
        }
        finally
        {
            Object.DestroyImmediate(sheet.gameObject);
            SheetBase.ResetStatics();
        }
    }

    /// <summary>
    /// 防泄漏：弹层在打开状态下被直接 <c>SetActive(false)</c> 绕过 Hide，静态计数不得永久 +1。
    /// 改用 <see cref="SheetBase"/> 的 OnDisable 兜底路径驱动，避免依赖 EditMode 下
    /// SetActive 是否派发 OnDisable 的实现细节。
    /// </summary>
    [Test]
    public void ForcedInactiveReleasesTheBlock()
    {
        SheetBase.ResetStatics();
        var pager = NewPager(out var root);
        var sheet = NewSheet("ItemDetailSheet");
        try
        {
            pager.SubscribeSheetBlocking();
            sheet.Show();
            Assert.That(pager.IsGestureBlocked, Is.True);

            sheet.SimulateForcedDisable();

            Assert.That(SheetBase.OpenCount, Is.Zero, "绕过 Hide 的直接停用必须由 OnDisable 兜底配平。");
            Assert.That(pager.IsGestureBlocked, Is.False, "计数泄漏会让手势永久锁死，必须归零。");
            Assert.That(sheet.IsOpen, Is.False, "强制停用后状态必须收敛到关闭。");

            // 幂等：再次触发不得把计数减成负数。
            sheet.SimulateForcedDisable();
            Assert.That(SheetBase.OpenCount, Is.Zero);
        }
        finally
        {
            Object.DestroyImmediate(sheet.gameObject);
            Object.DestroyImmediate(root);
            SheetBase.ResetStatics();
        }
    }
}
