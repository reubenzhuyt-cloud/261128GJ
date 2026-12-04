using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpeditionAnew.Core;
using ExpeditionAnew.Data;
using ExpeditionAnew.Gameplay;
using ExpeditionAnew.UI.Audio;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 战斗事件 → 音效的纯映射。事件由真实 <see cref="ExpeditionGame"/> 产生（与 CombatEventStreamTests 同一路径），
/// 因此断言的是「真实事件形状 → 音效」的对应关系，而不是手搓的假事件。
/// </summary>
public sealed class CombatSfxMapTests
{
    private string directory;
    private ExpeditionRules rules;
    private ProfileStore store;
    private ExpeditionGame game;
    private readonly List<CombatEvent> buffer = new();

    [SetUp]
    public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "ExpeditionSfx-" + System.Guid.NewGuid().ToString("N"));
        rules = AssetDatabase.LoadAssetAtPath<ExpeditionItemCatalog>("Assets/Data/Items/ExpeditionItemCatalog.asset")
            .LoadRules(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/Rules/ExpeditionRules.json"));
        store = new ProfileStore(directory, rules);
        game = new ExpeditionGame(store.Load(), rules);
        buffer.Clear();
    }

    [TearDown]
    public void Cleanup()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    private List<CombatEvent> Drain(long from)
    {
        buffer.Clear();
        game.CopyCombatEventsAfter(from, buffer);
        return buffer.ToList();
    }

    /// <summary>打到首领门后：整趟只用真实推进，不改内部时钟。</summary>
    private void AdvanceToGate()
    {
        game.Enter();
        for (int i = 0; i < 600 && !game.Profile.run.atGate; i++) game.Advance(1);
        Assert.That(game.Profile.run.atGate, Is.True, "前置：必须打到首领门后。");
    }

    // ------------------------------------------------------------------ 命中

    [Test]
    public void NormalHitMapsToHit()
    {
        game.Enter();
        game.Profile.critPercent = 0;
        long cursor = game.CombatSequence;
        game.Advance(1);

        var hit = Drain(cursor).First(e => e.Type == CombatEventType.HeroAttacked);
        var (primary, secondary) = CombatSfxMap.For(hit);

        Assert.That(hit.Crit, Is.False, "前置：暴击率为 0 时必须不是暴击。");
        Assert.That(primary, Is.EqualTo(SfxId.Hit));
        Assert.That(secondary, Is.Null, "普通命中只有一个音效。");
    }

    [Test]
    public void CriticalHitMapsToCrit()
    {
        game.Enter();
        game.Profile.critPercent = 100;
        long cursor = game.CombatSequence;
        game.Advance(1);

        var hit = Drain(cursor).First(e => e.Type == CombatEventType.HeroAttacked);
        var (primary, secondary) = CombatSfxMap.For(hit);

        Assert.That(hit.Crit, Is.True, "前置：暴击率 100% 时必须暴击。");
        Assert.That(primary, Is.EqualTo(SfxId.Crit));
        Assert.That(secondary, Is.Null);
    }

    [Test]
    public void EnemyAttackMapsToHeroHurt()
    {
        game.Enter();
        game.Profile.run.untilPlayer = 10;
        game.Profile.run.untilEnemy = 0.5;
        long cursor = game.CombatSequence;
        game.Advance(0.6);

        var swing = Drain(cursor).Single(e => e.Type == CombatEventType.EnemyAttacked);
        var (primary, secondary) = CombatSfxMap.For(swing);

        Assert.That(primary, Is.EqualTo(SfxId.HeroHurt));
        Assert.That(secondary, Is.Null);
    }

    // ------------------------------------------------------------------ 击杀

    [Test]
    public void KillMapsToEnemyKilledPlusDrop()
    {
        game.Enter();
        var run = game.Profile.run;
        run.enemyHealth = 1;
        run.untilPlayer = 0.2;
        run.untilEnemy = 0.9;
        long cursor = game.CombatSequence;
        game.Advance(0.2);

        var kill = Drain(cursor).Single(e => e.Type == CombatEventType.EnemyKilled);
        var (primary, secondary) = CombatSfxMap.For(kill);

        Assert.That(primary, Is.EqualTo(SfxId.EnemyKilled), "击杀本体音。");
        Assert.That(secondary, Is.EqualTo(SfxId.Drop), "击杀必须附带掉落音。");
    }

    // ------------------------------------------------------------------ 前进 / 结算

    [Test]
    public void DescendedMapsToDescend()
    {
        AdvanceToGate();
        long cursor = game.CombatSequence;
        Assert.That(game.Descend(), Is.True);

        var descended = Drain(cursor).First(e => e.Type == CombatEventType.Descended);
        var (primary, secondary) = CombatSfxMap.For(descended);

        Assert.That(primary, Is.EqualTo(SfxId.Descend));
        Assert.That(secondary, Is.Null);
    }

    [Test]
    public void SettledWithPositiveHpMapsToVictory()
    {
        AdvanceToGate();
        long cursor = game.CombatSequence;
        Assert.That(game.Extract(), Is.True);

        var settled = Drain(cursor).Single(e => e.Type == CombatEventType.Settled);
        var (primary, secondary) = CombatSfxMap.For(settled);

        Assert.That(settled.HeroHp, Is.GreaterThan(0), "前置：撤离时主角还活着。");
        Assert.That(primary, Is.EqualTo(SfxId.Victory));
        Assert.That(secondary, Is.Null);
    }

    [Test]
    public void SettledWithZeroHpMapsToDefeat()
    {
        game.Enter();
        game.Profile.run.health = 1;
        game.Profile.run.untilPlayer = 10;
        game.Profile.run.untilEnemy = 0.1;
        long cursor = game.CombatSequence;
        game.Advance(0.11);

        var settled = Drain(cursor).Single(e => e.Type == CombatEventType.Settled);
        var (primary, secondary) = CombatSfxMap.For(settled);

        Assert.That(settled.HeroHp, Is.EqualTo(0), "前置：战败时血量为 0。");
        Assert.That(primary, Is.EqualTo(SfxId.Defeat));
        Assert.That(secondary, Is.Null);
    }

    // ------------------------------------------------------------------ 不发声

    [Test]
    public void NonCombatEventsMapToNothing()
    {
        game.Enter();
        long cursor = 0;
        game.Advance(1);

        var silent = Drain(cursor)
            .Where(e => e.Type is CombatEventType.RunStarted or CombatEventType.EncounterStarted
                or CombatEventType.RoomCleared or CombatEventType.AtGate)
            .ToList();

        Assert.That(silent, Is.Not.Empty, "前置：这一秒里必须出现至少一个不发声事件。");
        foreach (var ev in silent)
        {
            var (primary, secondary) = CombatSfxMap.For(ev);
            Assert.That(primary, Is.Null, $"{ev.Type} 不应发声。");
            Assert.That(secondary, Is.Null, $"{ev.Type} 不应有补充音。");
        }
    }

    [Test]
    public void EveryEventTypeHasAnExplicitMapping()
    {
        // 每类事件必须全部有明确结论（发声或显式 null），不靠 default 兜底吞掉新类型。
        // 注意这里按枚举全量遍历，新增类型忘了补预期就会直接失败。
        var expected = new Dictionary<CombatEventType, bool>
        {
            { CombatEventType.RunStarted, false },
            { CombatEventType.EncounterStarted, false },
            { CombatEventType.HeroAttacked, true },
            { CombatEventType.EnemyAttacked, true },
            { CombatEventType.EnemyKilled, true },
            { CombatEventType.RoomCleared, false },
            { CombatEventType.Descended, true },
            { CombatEventType.AtGate, false },
            { CombatEventType.Settled, true },
            { CombatEventType.PotionUsed, false }
        };

        Assert.That(Enum.GetValues(typeof(CombatEventType)).Length, Is.EqualTo(expected.Count),
            "新增事件类型必须同时补一条发声预期，否则 default 会静默吞掉它。");

        game.Enter();
        long cursor = 0;
        for (int i = 0; i < 60 && game.Profile.run != null; i++) game.Advance(1);
        var seen = Drain(cursor).GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.First());

        foreach (var pair in expected)
        {
            if (!seen.TryGetValue(pair.Key, out var ev)) continue;
            var (primary, secondary) = CombatSfxMap.For(ev);
            Assert.That(primary.HasValue, Is.EqualTo(pair.Value), $"{pair.Key} 的发声预期不符。");
            if (!pair.Value) Assert.That(secondary, Is.Null);
        }
    }
}
