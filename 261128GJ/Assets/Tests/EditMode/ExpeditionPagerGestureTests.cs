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
}
