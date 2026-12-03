using System.Collections.Generic;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// <see cref="BattleStageView"/> 的血条驱动契约。
///
/// 这些用例直接构造临时节点并用 <see cref="SerializedObject"/> 接线——生产代码里不允许运行时建节点
/// （AGENTS.md §9），但测试需要一组真实 RectTransform 才有意义。
/// 断言的重点是「数字与条形同源」与「单目标只影响一只」。
/// </summary>
public sealed class BattleStageViewTests
{
    private GameObject host;
    private BattleStageView view;
    private readonly GameObject[] slotRoots = new GameObject[3];
    private readonly GameObject[] barRoots = new GameObject[3];
    private readonly RectTransform[] slotFills = new RectTransform[3];
    private readonly Image[] slotFillImages = new Image[3];

    private GameObject heroRoot;
    private RectTransform heroFillRect;
    private Image heroFill;
    private Text heroText;

    [SetUp]
    public void CreateStage()
    {
        host = new GameObject("BattleStageHost");
        view = host.AddComponent<BattleStageView>();

        for (int i = 0; i < 3; i++)
        {
            slotRoots[i] = new GameObject("Enemy" + i);
            slotRoots[i].transform.SetParent(host.transform, false);

            barRoots[i] = new GameObject("HpBar" + i);
            barRoots[i].transform.SetParent(slotRoots[i].transform, false);

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            fillGo.transform.SetParent(barRoots[i].transform, false);
            slotFills[i] = (RectTransform)fillGo.transform;
            slotFills[i].anchorMin = new Vector2(0f, 0f);
            slotFills[i].anchorMax = new Vector2(1f, 1f);
            slotFillImages[i] = fillGo.GetComponent<Image>();
        }

        heroRoot = new GameObject("HeroBar");
        heroRoot.transform.SetParent(host.transform, false);

        var heroFillGo = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        heroFillGo.transform.SetParent(heroRoot.transform, false);
        heroFillRect = (RectTransform)heroFillGo.transform;
        heroFillRect.anchorMin = new Vector2(0f, 0f);
        heroFillRect.anchorMax = new Vector2(1f, 1f);
        heroFill = heroFillGo.GetComponent<Image>();

        var textGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textGo.transform.SetParent(heroRoot.transform, false);
        heroText = textGo.GetComponent<Text>();

        Wire();
    }

    [TearDown]
    public void DestroyStage()
    {
        if (host) Object.DestroyImmediate(host);
        host = null;
        view = null;
    }

    // ------------------------------------------------------------------ 主角血条：数字与条形同源

    [Test]
    public void HeroFillMatchesHpRatioAndText()
    {
        ApplyHero(hp: 974, maxHp: 1040);

        Assert.That(heroFillRect.anchorMax.x, Is.EqualTo(974f / 1040f).Within(0.001f),
            "Fill.anchorMax.x 必须等于 heroHp/heroMaxHp。");
        Assert.That(heroText.text, Is.EqualTo("974/1040"), "数字必须显示绝对值。");
    }

    [TestCase(1040, 1040, 1f)]
    [TestCase(520, 1040, 0.5f)]
    [TestCase(0, 1040, 0f)]
    [TestCase(1, 1040, 1f / 1040f)]
    public void HeroFillStaysInSyncAcrossValues(int hp, int max, float expected)
    {
        ApplyHero(hp, max);
        Assert.That(heroFillRect.anchorMax.x, Is.EqualTo(expected).Within(0.001f));
        Assert.That(heroText.text, Is.EqualTo(hp + "/" + max));
    }

    [Test]
    public void HeroFillNotOverwrittenByMonsterSlots()
    {
        // 关键回归：怪物槽位按「非目标满血」处理时，绝不能把 1.0 写到主角条上。
        ApplyHero(hp: 974, maxHp: 1040);
        float before = heroFillRect.anchorMax.x;

        ApplySnapshot(running: true, atGate: false, enemyCount: 3, enemyIndex: 0, enemyHp: 100, enemyMaxHp: 100,
            heroHp: 974, heroMaxHp: 1040);

        Assert.That(heroFillRect.anchorMax.x, Is.EqualTo(before).Within(0.0001f),
            "怪物槽位的满血分支不得污染主角血条。");
    }

    // ------------------------------------------------------------------ 单目标：只有目标槽位掉血

    [Test]
    public void OnlyTargetSlotDropsOthersKeepFull()
    {
        // 3 只怪，目标下标 1，目标 50%，其余满血。
        ApplySnapshot(running: true, atGate: false, enemyCount: 3, enemyIndex: 1, enemyHp: 50, enemyMaxHp: 100,
            heroHp: 1000, heroMaxHp: 1000);

        Assert.That(slotFills[1].anchorMax.x, Is.EqualTo(0.5f).Within(0.001f), "目标槽位必须是 50%。");
        Assert.That(slotFills[0].anchorMax.x, Is.EqualTo(1f).Within(0.001f),
            "非目标槽位不得继承目标的 50%，必须保持自己的满血。");
        Assert.That(slotFills[2].anchorMax.x, Is.EqualTo(1f).Within(0.001f));
    }

    [Test]
    public void NonTargetSlotsNeverInheritTargetRatio()
    {
        ApplySnapshot(running: true, atGate: false, enemyCount: 3, enemyIndex: 0, enemyHp: 20, enemyMaxHp: 100,
            heroHp: 1000, heroMaxHp: 1000);

        Assert.That(slotFills[0].anchorMax.x, Is.EqualTo(0.2f).Within(0.001f));
        Assert.That(slotFills[1].anchorMax.x, Is.EqualTo(1f).Within(0.001f),
            "目标掉到 20% 时，其它槽位仍必须是满血（这是「一次只打一只」的可视化契约）。");
        Assert.That(slotFills[2].anchorMax.x, Is.EqualTo(1f).Within(0.001f));
    }

    [Test]
    public void TargetSwitchKeepsOtherSlotsAtFull()
    {
        // 目标从 1 换到 2：新目标按快照比例，其它槽位仍是满血。
        ApplySnapshot(running: true, atGate: false, enemyCount: 3, enemyIndex: 2, enemyHp: 30, enemyMaxHp: 100,
            heroHp: 1000, heroMaxHp: 1000);

        Assert.That(slotFills[2].anchorMax.x, Is.EqualTo(0.3f).Within(0.001f), "新目标必须按自己的比例。");
        Assert.That(slotFills[0].anchorMax.x, Is.EqualTo(1f).Within(0.001f));
        Assert.That(slotFills[1].anchorMax.x, Is.EqualTo(1f).Within(0.001f));
    }

    // ------------------------------------------------------------------ Apply 幂等

    [Test]
    public void ApplyIsIdempotent()
    {
        ApplySnapshot(running: true, atGate: false, enemyCount: 3, enemyIndex: 0, enemyHp: 50, enemyMaxHp: 100,
            heroHp: 500, heroMaxHp: 1000);

        float hero = heroFillRect.anchorMax.x;
        float s0 = slotFills[0].anchorMax.x;
        string text = heroText.text;

        for (int i = 0; i < 3; i++)
            ApplySnapshot(running: true, atGate: false, enemyCount: 3, enemyIndex: 0, enemyHp: 50, enemyMaxHp: 100,
                heroHp: 500, heroMaxHp: 1000);

        Assert.That(heroFillRect.anchorMax.x, Is.EqualTo(hero).Within(0.0001f), "重复 Apply 不得改变主角条。");
        Assert.That(slotFills[0].anchorMax.x, Is.EqualTo(s0).Within(0.0001f), "重复 Apply 不得改变怪物条。");
        Assert.That(heroText.text, Is.EqualTo(text), "重复 Apply 不得改变数字。");
    }

    // ------------------------------------------------------------------ 怪物条不显示数字

    [Test]
    public void MonsterBarLabelIsAlwaysHidden()
    {
        // 给怪物条接一个 Text，Apply 后必须被强制隐藏（Octopath 式不显示数字）。
        var labelGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        labelGo.transform.SetParent(barRoots[0].transform, false);
        var label = labelGo.GetComponent<Text>();
        WireSlotLabel(0, label);

        ApplySnapshot(running: true, atGate: false, enemyCount: 3, enemyIndex: 0, enemyHp: 50, enemyMaxHp: 100,
            heroHp: 1000, heroMaxHp: 1000);

        Assert.That(label.gameObject.activeSelf, Is.False, "怪物条的数字必须被隐藏。");
    }

    // ------------------------------------------------------------------ 接线 / 辅助

    private void ApplyHero(int hp, int maxHp)
    {
        ApplySnapshot(running: true, atGate: false, enemyCount: 0, enemyIndex: 0, enemyHp: 0, enemyMaxHp: 1,
            heroHp: hp, heroMaxHp: maxHp);
    }

    private void ApplySnapshot(bool running, bool atGate, int enemyCount, int enemyIndex, int enemyHp, int enemyMaxHp,
        int heroHp, int heroMaxHp)
    {
        var snapshot = new P1View.P1Snapshot
        {
            Running = running,
            AtGate = atGate,
            EnemyCount = enemyCount,
            EnemyIndex = enemyIndex,
            EnemyHp = enemyHp,
            EnemyMaxHp = enemyMaxHp,
            HeroHp = heroHp,
            HeroMaxHp = heroMaxHp,
            Room = 0,
            Rooms = 5
        };

        view.Apply(snapshot);
    }

    private void Wire()
    {
        var serialized = new SerializedObject(view);

        var slotsProp = serialized.FindProperty("slots");
        slotsProp.arraySize = 3;
        for (int i = 0; i < 3; i++)
        {
            var element = slotsProp.GetArrayElementAtIndex(i);
            element.FindPropertyRelative("root").objectReferenceValue = slotRoots[i];

            var bar = element.FindPropertyRelative("bar");
            bar.FindPropertyRelative("root").objectReferenceValue = barRoots[i];
            bar.FindPropertyRelative("fill").objectReferenceValue = slotFillImages[i];
            bar.FindPropertyRelative("fillRect").objectReferenceValue = slotFills[i];
            bar.FindPropertyRelative("trail").objectReferenceValue = null;
            bar.FindPropertyRelative("trailRect").objectReferenceValue = null;
            bar.FindPropertyRelative("label").objectReferenceValue = null;
            bar.FindPropertyRelative("labelRect").objectReferenceValue = null;
        }

        var hero = serialized.FindProperty("heroBar");
        hero.FindPropertyRelative("root").objectReferenceValue = heroRoot;
        hero.FindPropertyRelative("fill").objectReferenceValue = heroFill;
        hero.FindPropertyRelative("fillRect").objectReferenceValue = heroFillRect;
        hero.FindPropertyRelative("label").objectReferenceValue = heroText;
        hero.FindPropertyRelative("labelRect").objectReferenceValue = heroText.rectTransform;
        hero.FindPropertyRelative("trail").objectReferenceValue = null;
        hero.FindPropertyRelative("trailRect").objectReferenceValue = null;

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private void WireSlotLabel(int index, Text label)
    {
        var serialized = new SerializedObject(view);
        var bar = serialized.FindProperty("slots").GetArrayElementAtIndex(index).FindPropertyRelative("bar");
        bar.FindPropertyRelative("label").objectReferenceValue = label;
        bar.FindPropertyRelative("labelRect").objectReferenceValue = label.rectTransform;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }
}
