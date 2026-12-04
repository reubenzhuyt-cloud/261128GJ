using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpeditionAnew.Bootstrap;
using ExpeditionAnew.Core;
using ExpeditionAnew.Data;
using ExpeditionAnew.Gameplay;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 用户报「角色加点 / 藏身处升级点了没反应，像是接线错了」的回归。
///
/// 实际缺陷是**静默拒绝**：<c>OnAttributeClicked</c>/<c>OnFacilityClicked</c> 丢掉
/// <c>Upgrade</c>/<c>Build</c> 的返回值，组合根只在成功时刷新，因此材料不足或设施满级时
/// 既无抖动也无红框、状态也不变。本用例锁四件事：
///   1. 被拒绝的点击必须让卡片 <see cref="UpgradeCardView.PlayReject"/> 一次（且只有一次）；
///   2. 被拒绝时绝不扣材料、绝不改等级、绝不写存档；
///   3. 满级设施在快照里带 <c>atLimit</c>，卡片表现为不可用，点击调用 <c>PlayReject</c> 而非 <c>Build</c>；
///   4. 成功的点击行为不变（照常扣材料并升级）。
/// </summary>
public sealed class UpgradeRejectFeedbackTests
{
    private const string RulesPath = "Assets/Data/Rules/ExpeditionRules.json";
    private const string CatalogPath = "Assets/Data/Items/ExpeditionItemCatalog.asset";

    private string directory;
    private ExpeditionRules rules;
    private ProfileStore store;
    private ExpeditionGame game;

    private GameObject host;
    private UpgradeCardView card;
    private Button button;

    [SetUp]
    public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "ExpeditionReject-" + Guid.NewGuid().ToString("N"));
        rules = AssetDatabase.LoadAssetAtPath<ExpeditionItemCatalog>(CatalogPath)
            .LoadRules(AssetDatabase.LoadAssetAtPath<TextAsset>(RulesPath));
        store = new ProfileStore(directory, rules);
        game = new ExpeditionGame(store.Load(), rules);
        CreateCard();
    }

    [TearDown]
    public void Cleanup()
    {
        if (host) UnityEngine.Object.DestroyImmediate(host);
        host = null;
        card = null;
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    /// <summary>卡片 + 可点按钮；点击事件与网格同构（只是计数转发）。</summary>
    private void CreateCard()
    {
        host = new GameObject("UpgradeCardHost", typeof(RectTransform), typeof(Button), typeof(UpgradeCardView));
        card = host.GetComponent<UpgradeCardView>();
        button = host.GetComponent<Button>();

        var serialized = new UnityEditor.SerializedObject(card);
        serialized.FindProperty("button").objectReferenceValue = button;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        // EditMode 不跑 Awake/OnEnable：显式走一次幂等接线入口。
        var wire = typeof(UpgradeCardView).GetMethod("EnsureWired",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.That(wire, Is.Not.Null, "UpgradeCardView.EnsureWired 必须存在（点击接线的唯一入口）。");
        wire.Invoke(card, null);
    }

    private static UpgradeCardData Card(string id, string materialName, int costMaterial, bool atLimit = false) =>
        new(id, id, string.Empty, null, 0, 1, 2, 0, materialName, costMaterial, null, atLimit);

    // ------------------------------------------------------------------ 规则层：拒绝真的发生

    /// <summary>材料不足时 <c>Upgrade</c> 返回 false（这就是组合根需要看到的那条 bool）。</summary>
    [Test]
    public void UpgradeReturnsFalseWithoutMaterial()
    {
        game.Profile.inventory.Clear();
        Assert.That(game.Upgrade("attack"), Is.False, "材料不足必须返回 false，而不是静默成功。");
        Assert.That(game.Profile.attack, Is.EqualTo(10), "被拒绝不得改属性。");
    }

    /// <summary>满级设施时 <c>Build</c> 返回 false（即使材料充足）。</summary>
    [Test]
    public void BuildReturnsFalseAtTheFacilityLimit()
    {
        var pair = rules.facilities.First();
        game.Profile.facilities[pair.Key] = game.Rules.daily.capacityLevelLimit;
        game.Profile.inventory[pair.Value.material] = pair.Value.cost * 10;

        Assert.That(game.AtFacilityLimit(pair.Key), Is.True, "前置条件：设施已达上限。");
        Assert.That(game.Build(pair.Key), Is.False, "满级必须返回 false。");
        Assert.That(game.Profile.inventory[pair.Value.material], Is.EqualTo(pair.Value.cost * 10),
            "被拒绝不得扣材料。");
        Assert.That(game.Profile.facilities[pair.Key], Is.EqualTo(game.Rules.daily.capacityLevelLimit),
            "被拒绝不得累加等级。");
    }

    /// <summary>材料充足时两条路径仍然成功（回归：反馈层没有把正常路径也拦掉）。</summary>
    [Test]
    public void AffordableClicksStillSucceed()
    {
        game.Profile.inventory["mushroom"] = 5;
        Assert.That(game.Upgrade("attack"), Is.True);
        Assert.That(game.Profile.attack, Is.EqualTo(11));
        Assert.That(game.Profile.inventory["mushroom"], Is.EqualTo(4));
    }

    // ------------------------------------------------------------------ 表现层：PlayReject 恰好一次

    /// <summary>
    /// 材料不足的卡被点击：卡片自己给一次拒绝反馈，并仍然冒泡（规则判定在 Gameplay）。
    /// 「只闪一次」是用户可感知的关键 —— 闪两下等同于接线错误。
    /// </summary>
    [Test]
    public void UnaffordableCardRejectsOnceAndStillBubbles()
    {
        card.Bind(Card("attack", "衰败菌", 3));
        card.SetUnaffordable(true);

        int bubbled = 0;
        card.Clicked += _ => bubbled++;

        button.onClick.Invoke();

        Assert.That(card.RejectCount, Is.EqualTo(1), "材料不足的卡一次点击只允许闪一次。");
        Assert.That(bubbled, Is.EqualTo(1), "材料判定归 Gameplay，点击不得被表现层吞掉。");
        Assert.That(card.AffordabilityKnown, Is.True);
    }

    /// <summary>
    /// 满级卡被点击：<c>PlayReject</c> 一次，且**不冒泡**（<c>Build</c> 必然 false，
    /// 再冒泡只会让组合根闪第二次）。
    /// </summary>
    [Test]
    public void MaxedCardRejectsOnceAndDoesNotBubble()
    {
        card.Bind(Card("training", "晶体", 2, atLimit: true));

        int bubbled = 0;
        card.Clicked += _ => bubbled++;

        Assert.That(card.AtLimit, Is.True);
        Assert.That(card.Blocked, Is.True, "满级必须算作不可用。");

        button.onClick.Invoke();

        Assert.That(card.RejectCount, Is.EqualTo(1), "满级卡一次点击只允许闪一次。");
        Assert.That(bubbled, Is.Zero, "满级卡不得把点击冒泡给 Build（必然拒绝，只会多闪一次）。");
    }

    /// <summary>正常卡点击不得闪拒绝（避免「反馈层把好路径也刷红」）。</summary>
    [Test]
    public void AffordableCardDoesNotReject()
    {
        card.Bind(Card("attack", "衰败菌", 1));

        int bubbled = 0;
        card.Clicked += _ => bubbled++;

        button.onClick.Invoke();

        Assert.That(card.RejectCount, Is.Zero, "可购买的卡片不得闪拒绝。");
        Assert.That(card.Blocked, Is.False);
        Assert.That(bubbled, Is.EqualTo(1));
    }

    // ------------------------------------------------------------------ 快照：满级要可见

    /// <summary>
    /// 满级设施必须从快照带出 <c>atLimit</c>，并在一次材料刷新后仍然是「不可用」：
    /// 材料刷新不得把它洗白（这正是用户看到的「满级了还显示能点」）。
    /// </summary>
    [Test]
    public void MaxedFacilityStaysBlockedAfterAffordabilityRefresh()
    {
        var gridHost = new GameObject("UpgradeGridHost", typeof(RectTransform));
        ((RectTransform)gridHost.transform).sizeDelta = new Vector2(406f, 0f);
        var grid = gridHost.AddComponent<UpgradeGridView>();
        var template = new GameObject("UpgradeCardTemplate", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(UpgradeCardView));
        template.SetActive(false);
        template.transform.SetParent(gridHost.transform, false);
        var templateView = template.GetComponent<UpgradeCardView>();
        var templateSerialized = new UnityEditor.SerializedObject(templateView);
        templateSerialized.FindProperty("button").objectReferenceValue = template.GetComponent<Button>();
        templateSerialized.ApplyModifiedPropertiesWithoutUndo();
        var container = new GameObject("Container", typeof(RectTransform));
        container.transform.SetParent(gridHost.transform, false);
        var serialized = new UnityEditor.SerializedObject(grid);
        serialized.FindProperty("container").objectReferenceValue = container.transform;
        serialized.FindProperty("cardPrefab").objectReferenceValue = templateView;
        serialized.FindProperty("cardHeight").floatValue = 104f;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        try
        {
            grid.SetCards(new[] { Card("training", "晶体", 2, atLimit: true) });
            Canvas.ForceUpdateCanvases();

            // 材料充足的一次刷新：满级卡必须仍然是 Blocked。
            grid.RefreshAffordability(0, new Dictionary<string, int> { { "晶体", 99 } });

            var active = new List<UpgradeCardView>();
            foreach (var view in gridHost.GetComponentsInChildren<UpgradeCardView>(true))
                if (view.gameObject.activeSelf) active.Add(view);
            Assert.That(active.Count, Is.EqualTo(1), "应当只摆出一张卡。");

            Assert.That(active[0].AtLimit, Is.True, "快照必须把满级带过来。");
            Assert.That(active[0].Unaffordable, Is.False, "满级不是材料不足。");
            Assert.That(active[0].Blocked, Is.True, "材料刷新不得把满级洗成可点。");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(gridHost);
        }
    }
}
