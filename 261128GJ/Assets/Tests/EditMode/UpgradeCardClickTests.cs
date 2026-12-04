using System;
using System.Collections.Generic;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 升级卡点击链路的 UI 侧契约：
///   1) 一次点击只广播一次（接线幂等，不叠加监听器）；
///   2) 广播携带的是卡片绑定的英文 id（Bootstrap 用它查规则）；
///   3) 空 id 的占位卡不得冒泡；
///   4) 材料不足只影响表现（红框/抖动），绝不吞掉点击 —— 规则判定唯一在 Gameplay。
///   5) 没有材料快照时不得把卡片判成材料不足（旧实现会把整页刷成红框）。
/// </summary>
public sealed class UpgradeCardClickTests
{
    private const UpgradeCardData AttackCard =
        new("attack", "attack", string.Empty, null, 0, 10, 11, 0, "衰败菌", 1);

    private GameObject host;
    private UpgradeCardView card;
    private Button button;
    private int clicked;

    [SetUp]
    public void CreateCard()
    {
        host = new GameObject("UpgradeCardHost", typeof(RectTransform), typeof(Button), typeof(UpgradeCardView));
        card = host.GetComponent<UpgradeCardView>();
        button = host.GetComponent<Button>();

        var serialized = new UnityEditor.SerializedObject(card);
        serialized.FindProperty("button").objectReferenceValue = button;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        Wire();
        card.Clicked += _ => clicked++;
    }

    [TearDown]
    public void DestroyCard()
    {
        if (host) UnityEngine.Object.DestroyImmediate(host);
        host = null;
        card = null;
        clicked = 0;
    }

    /// <summary>
    /// EditMode 下 <c>AddComponent</c> 不触发 Awake/OnEnable，因此直接驱动私有接线入口
    /// （与 <c>PagePager</c> 的用例同一做法）。
    /// </summary>
    private void Wire()
    {
        var method = typeof(UpgradeCardView).GetMethod("EnsureWired",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, "UpgradeCardView.EnsureWired 必须存在（点击接线的唯一入口）。");
        method.Invoke(card, null);
    }

    [Test]
    public void ClickBroadcastsBoundIdExactlyOnce()
    {
        card.Bind(AttackCard);

        button.onClick.Invoke();

        Assert.That(clicked, Is.EqualTo(1), "一次点击必须且只能广播一次。");
        Assert.That(card.Data.id, Is.EqualTo("attack"), "卡片必须持有传入的英文 id。");
    }

    [Test]
    public void WiringTwiceDoesNotStackListeners()
    {
        card.Bind(AttackCard);
        Wire();
        Wire();

        button.onClick.Invoke();

        Assert.That(clicked, Is.EqualTo(1), "重复接线不得让一次点击广播两次（会双扣材料）。");
    }

    [Test]
    public void EmptyIdPlaceholderDoesNotBubble()
    {
        card.Bind(new UpgradeCardData(string.Empty, string.Empty, string.Empty, null, 0, 0, 0, 0, null, 0));

        button.onClick.Invoke();

        Assert.That(clicked, Is.Zero, "没有 id 的占位卡不得把空 id 冒泡给 Bootstrap。");
    }

    [Test]
    public void UnaffordableStillBubblesSoGameplayOwnsTheDecision()
    {
        card.Bind(AttackCard);
        card.SetUnaffordable(true);

        button.onClick.Invoke();

        Assert.That(clicked, Is.EqualTo(1), "材料不足不得吞掉点击 —— 扣不扣由 Gameplay 判定。");
        Assert.That(card.Unaffordable, Is.True);
        Assert.That(card.AffordabilityKnown, Is.True);
    }

    [Test]
    public void RebindingClearsTheLackMark()
    {
        card.Bind(AttackCard);
        card.SetUnaffordable(true);

        card.Bind(AttackCard);

        Assert.That(card.Unaffordable, Is.False, "重新绑定必须清掉上一帧的「材料不足」标记。");
        Assert.That(card.AffordabilityKnown, Is.False, "没有当帧材料数据时不得声称已知是否买得起。");
    }
}
