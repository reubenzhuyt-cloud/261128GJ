using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// UpgradeGridView 的排版契约：容器高度是唯一真源，卡片按两列排布且不重叠，
/// 5 张卡（2 列）必须是 3 行。这些用例在 EditMode 下用代码搭最小层级，不依赖场景与预制体。
/// </summary>
public sealed class UpgradeGridLayoutTests
{
    private const float CardHeight = 104f;
    private const float Gap = 8f;
    private const float HostWidth = 406f;

    private GameObject root;
    private GameObject cardTemplate;
    private UpgradeGridView grid;
    private RectTransform container;

    [SetUp]
    public void CreateHierarchy()
    {
        // Card(406 宽) -> Container(手工布局容器)
        root = new GameObject("Card", typeof(RectTransform), typeof(VerticalLayoutGroup));
        container = new GameObject("Container", typeof(RectTransform)).GetComponent<RectTransform>();
        container.SetParent(root.transform, false);

        var card = (RectTransform)root.transform;
        card.sizeDelta = new Vector2(HostWidth, 0f);

        // 预制体替身：一个挂了 UpgradeCardView 的模板对象，够 Instantiate 用即可。
        cardTemplate = new GameObject("UpgradeCardTemplate", typeof(RectTransform), typeof(UpgradeCardView));
        cardTemplate.SetActive(false);

        grid = root.AddComponent<UpgradeGridView>();
        var serialized = new UnityEditor.SerializedObject(grid);
        serialized.FindProperty("container").objectReferenceValue = container;
        serialized.FindProperty("cardPrefab").objectReferenceValue = cardTemplate.GetComponent<UpgradeCardView>();
        serialized.FindProperty("cardHeight").floatValue = CardHeight;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    [TearDown]
    public void DestroyHierarchy()
    {
        if (root) Object.DestroyImmediate(root);
        if (cardTemplate) Object.DestroyImmediate(cardTemplate);
    }

    private static UpgradeCardData Card(int index) =>
        new("id" + index, "属性" + index, string.Empty, null, index, index, index + 1, 0, "材料", 1);

    private void SetCount(int count)
    {
        var cards = new System.Collections.Generic.List<UpgradeCardData>(count);
        for (int i = 0; i < count; i++) cards.Add(Card(i));
        grid.SetCards(cards);
        Canvas.ForceUpdateCanvases();
    }

    [Test]
    public void FiveCardsInTwoColumnsMakeThreeRows()
    {
        SetCount(5);

        Assert.That(grid.CardCount, Is.EqualTo(5));
        Assert.That(grid.Rows, Is.EqualTo(3), "2 列 5 张卡必须是 3 行。");
        Assert.That(grid.ContentHeight, Is.EqualTo(3 * CardHeight + 2 * Gap).Within(.01f),
            "容器高度公式为 rows*cardHeight + (rows-1)*Gap。");
    }

    [Test]
    public void ThreeRowsStayInsideTheContainer()
    {
        SetCount(5);

        var cards = root.GetComponentsInChildren<UpgradeCardView>(true);
        Assert.That(cards.Length, Is.EqualTo(5));

        // 全部卡片的下边缘都不能越过容器高度，否则就是被裁掉。
        foreach (var cardView in cards)
        {
            var rect = (RectTransform)cardView.transform;
            float bottom = -rect.anchoredPosition.y + rect.sizeDelta.y;
            Assert.That(bottom, Is.LessThanOrEqualTo(grid.ContentHeight + .01f),
                cardView.name + " 超出了容器高度。");
        }
    }

    [Test]
    public void CardsDoNotOverlapAndUseTwoColumns()
    {
        SetCount(5);

        var cards = root.GetComponentsInChildren<UpgradeCardView>(true);
        var rects = new System.Collections.Generic.List<RectTransform>(cards.Length);
        foreach (var cardView in cards) rects.Add((RectTransform)cardView.transform);

        // 同排两张卡的 x 必须不同，且宽度一致。
        Assert.That(rects[1].anchoredPosition.x, Is.GreaterThan(rects[0].anchoredPosition.x));
        Assert.That(rects[1].anchoredPosition.x, Is.EqualTo(rects[0].sizeDelta.x + Gap).Within(.01f));
        Assert.That(rects[1].sizeDelta.x, Is.EqualTo(rects[0].sizeDelta.x).Within(.01f));

        // 第 3 张必须换行回到第一列。
        Assert.That(rects[2].anchoredPosition.x, Is.EqualTo(rects[0].anchoredPosition.x).Within(.01f));
        Assert.That(rects[2].anchoredPosition.y, Is.LessThan(rects[0].anchoredPosition.y - .01f));

        // 任意两张卡不得完全重合（旧缺陷的表现就是一叠同心卡片）。
        for (int i = 0; i < rects.Count; i++)
        for (int j = i + 1; j < rects.Count; j++)
        {
            bool sameSpot = Mathf.Abs(rects[i].anchoredPosition.x - rects[j].anchoredPosition.x) < .01f &&
                            Mathf.Abs(rects[i].anchoredPosition.y - rects[j].anchoredPosition.y) < .01f;
            Assert.That(sameSpot, Is.False, $"卡片 {i} 与 {j} 重叠在同一位置。");
        }
    }

    [Test]
    public void ZeroWidthDefersInsteadOfThrowing()
    {
        // 容器与父级都还没有宽度：必须静默挂起，不能抛异常、也不能写坏尺寸。
        container.sizeDelta = new Vector2(0f, 0f);
        var card = (RectTransform)root.transform;
        card.sizeDelta = new Vector2(0f, 0f);

        Assert.DoesNotThrow(() => SetCount(5));
        Assert.That(grid.HasPendingArrange, Is.True, "读不到宽度时必须保留 pending 以便重试。");
        Assert.That(grid.Rows, Is.Zero, "尺寸未就绪时不应写入行数。");
    }

    [Test]
    public void ShrinkingCardCountShrinksTheContainer()
    {
        SetCount(5);
        Assert.That(grid.Rows, Is.EqualTo(3));

        SetCount(2);
        Assert.That(grid.Rows, Is.EqualTo(1), "2 张卡只占 1 行。");
        Assert.That(grid.ContentHeight, Is.EqualTo(CardHeight).Within(.01f));
    }
}
