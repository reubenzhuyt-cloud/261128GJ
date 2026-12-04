using System.Collections.Generic;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 升级网格 / P2 页的材料判定与转发契约：
///   - 没有材料快照 ≠ 材料不足（旧实现把整页刷成红框）；
///   - 材料够 → 不标红；不够 → 只标红，点击仍然冒泡；
///   - 点击经 <see cref="UpgradeGridView"/> 一路携带英文 id；
///   - 一次点击只转发一次（接线幂等）。
/// </summary>
public sealed class UpgradeGridAffordabilityTests
{
    private GameObject host;
    private UpgradeGridView grid;

    [SetUp]
    public void CreateGrid()
    {
        host = new GameObject("UpgradeGridHost", typeof(RectTransform));
        ((RectTransform)host.transform).sizeDelta = new Vector2(406f, 0f);
        grid = host.AddComponent<UpgradeGridView>();

        // 预制体替身：卡片模板必须自带 Button 与 serialized 引用，
        // 否则 Instantiate 出来的卡片没有可点目标（这正是「点击无反应」的形状）。
        var template = new GameObject("UpgradeCardTemplate", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(UpgradeCardView));
        template.SetActive(false);
        template.transform.SetParent(host.transform, false);
        var templateView = template.GetComponent<UpgradeCardView>();
        var templateSerialized = new UnityEditor.SerializedObject(templateView);
        templateSerialized.FindProperty("button").objectReferenceValue = template.GetComponent<Button>();
        templateSerialized.ApplyModifiedPropertiesWithoutUndo();

        var container = new GameObject("Container", typeof(RectTransform));
        container.transform.SetParent(host.transform, false);

        var serialized = new UnityEditor.SerializedObject(grid);
        serialized.FindProperty("container").objectReferenceValue = container.transform;
        serialized.FindProperty("cardPrefab").objectReferenceValue = templateView;
        serialized.FindProperty("cardHeight").floatValue = 104f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    [TearDown]
    public void DestroyGrid()
    {
        if (host) Object.DestroyImmediate(host);
        host = null;
        grid = null;
    }

    private static UpgradeCardData Card(string id, int cost) =>
        new(id, id, string.Empty, null, 0, 1, 2, 0, "衰败菌", cost);

    private void Bind(params UpgradeCardData[] cards)
    {
        grid.SetCards(cards);
        Canvas.ForceUpdateCanvases();
    }

    /// <summary>只管被激活的卡（预制体模板也是子节点，必须排除）。</summary>
    private UpgradeCardView[] Cards
    {
        get
        {
            var all = host.GetComponentsInChildren<UpgradeCardView>(true);
            var active = new List<UpgradeCardView>(all.Length);
            foreach (var card in all)
            {
                if (!card.gameObject.activeSelf) continue;
                // EditMode 不跑 Awake/OnEnable，卡片克隆不会自动接线，这里补一次幂等接线。
                WireCard(card);
                active.Add(card);
            }
            return active.ToArray();
        }
    }

    private static void WireCard(UpgradeCardView card)
    {
        var method = typeof(UpgradeCardView).GetMethod("EnsureWired",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, "UpgradeCardView.EnsureWired 必须存在（点击接线的唯一入口）。");
        method.Invoke(card, null);
    }

    [Test]
    public void UnknownMaterialsDoNotFlagAnything()
    {
        Bind(Card("attack", 5), Card("defense", 1));

        grid.RefreshAffordability(0, (IReadOnlyDictionary<string, int>)null);

        foreach (var card in Cards)
        {
            Assert.That(card.Unaffordable, Is.False, "没有材料快照时不得把卡片判成材料不足。");
            Assert.That(card.AffordabilityKnown, Is.False, "没有材料快照时不得声称已知是否买得起。");
        }
    }

    [Test]
    public void EnoughMaterialsKeepCardsNormal()
    {
        Bind(Card("attack", 2));

        grid.RefreshAffordability(0, new Dictionary<string, int> { { "衰败菌", 3 } });

        Assert.That(Cards[0].Unaffordable, Is.False, "材料足够时不得标红。");
        Assert.That(Cards[0].AffordabilityKnown, Is.True);
    }

    [Test]
    public void MissingMaterialIsMarkedOnlyForTheShortCard()
    {
        Bind(Card("attack", 1), Card("defense", 5));

        grid.RefreshAffordability(0, new Dictionary<string, int> { { "衰败菌", 3 } });

        Assert.That(Cards[0].Unaffordable, Is.False, "够用的那张不得标红。");
        Assert.That(Cards[1].Unaffordable, Is.True, "不够的那张必须标红。");
    }

    [Test]
    public void ClickForwardsTheBoundIdExactlyOnce()
    {
        Bind(Card("attack", 1), Card("defense", 1));

        var received = new List<string>();
        grid.CardClicked += data => received.Add(data.id);

        var cards = Cards;
        Assert.That(cards.Length, Is.EqualTo(2), "两张卡都必须真的摆出来。");

        // 点第二张（defense）：必须拿到它自己的 id，且只转发一次。
        cards[1].GetComponent<Button>().onClick.Invoke();

        Assert.That(received, Is.EqualTo(new[] { "defense" }),
            "一次点击只转发一次，且必须原样携带卡片 id（不是中文名、不是序号）。");
    }
}
