using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpeditionAnew.Core;
using ExpeditionAnew.Data;
using ExpeditionAnew.Gameplay;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 战斗事件流：UI 靠它驱动一次性动画，因此事件必须「按发生顺序、序号单调、语义精确」。
/// 这里断言的是顺序与归属（哪只怪、第几号槽位），不再让 UI 靠快照 diff 猜。
/// </summary>
public sealed class CombatEventStreamTests
{
    private string directory;
    private ExpeditionRules rules;
    private ProfileStore store;
    private ExpeditionGame game;
    private readonly List<CombatEvent> buffer = new();

    [SetUp]
    public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "ExpeditionEvents-" + Guid.NewGuid().ToString("N"));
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
        var list = new List<CombatEvent>();
        game.CopyCombatEventsAfter(from, list);
        return list;
    }

    [Test]
    public void EnterEmitsRunStartedThenEncounterStarted()
    {
        Assert.That(game.Enter(), Is.True);

        var events = Drain(0);
        Assert.That(events.Select(e => e.Type).Take(2),
            Is.EqualTo(new[] { CombatEventType.RunStarted, CombatEventType.EncounterStarted }),
            "开趟必须先 RunStarted 再 EncounterStarted。");
        Assert.That(events[0].Sequence, Is.LessThan(events[1].Sequence), "序号必须单调递增。");
        Assert.That(events[0].EnemyCount, Is.EqualTo(rules.rooms[0].count), "RunStarted 必须带上敌人总数。");
    }

    [Test]
    public void SingleAttackEmitsExactlyOneHeroAttackedForTheCurrentTarget()
    {
        game.Enter();
        long cursor = game.CombatSequence;

        game.Advance(1.0);

        var hits = Drain(cursor).Where(e => e.Type == CombatEventType.HeroAttacked).ToList();
        Assert.That(hits.Count, Is.EqualTo(1), "一次攻击只能产生一个 HeroAttacked。");
        Assert.That(hits[0].TargetIndex, Is.EqualTo(0), "首次攻击必须打在下标 0 的那只上。");
        Assert.That(hits[0].Damage, Is.GreaterThan(0), "伤害必须为正。");
        Assert.That(hits[0].Killed, Is.False);
    }

    [Test]
    public void KillEmitsEnemyKilledWithTheDeadIndexThenNextAttackTargetsTheNextOne()
    {
        game.Enter();
        var run = game.Profile.run;
        run.enemyHealth = 1;
        run.untilPlayer = 0.2;
        run.untilEnemy = 0.9;
        long cursor = game.CombatSequence;

        game.Advance(0.2);

        var events = Drain(cursor);
        var hit = events.SingleOrDefault(e => e.Type == CombatEventType.HeroAttacked);
        var kill = events.SingleOrDefault(e => e.Type == CombatEventType.EnemyKilled);

        Assert.That(hit.Killed, Is.True, "致命击必须在 HeroAttacked 上标 Killed。");
        Assert.That(hit.TargetIndex, Is.Zero, "致命击的 TargetIndex 必须是那个死掉的下标。");
        Assert.That(kill.TargetIndex, Is.Zero, "EnemyKilled 必须指向死掉的那只。");

        int hitPos = events.IndexOf(hit);
        int killPos = events.IndexOf(kill);
        Assert.That(hitPos, Is.LessThan(killPos),
            "顺序必须是「先命中、后死亡」——反过来 UI 会把 Hit 播到下一个目标身上。");

        Assert.That(run.enemyIndex, Is.EqualTo(1), "击杀后游标必须前进。");

        cursor = game.CombatSequence;
        game.Advance(1.0);
        var next = Drain(cursor).FirstOrDefault(e => e.Type == CombatEventType.HeroAttacked);
        Assert.That(next.TargetIndex, Is.EqualTo(1), "下一次攻击必须落在新的目标身上。");
    }

    [Test]
    public void EnemyAttackedCarriesLivingCountAndTotalDamage()
    {
        game.Enter();
        var run = game.Profile.run;
        run.room = 2;                       // 3 只怪
        run.enemyIndex = 0;
        run.enemyHealth = game.EnemyMaxHp;
        run.health = 1000;
        run.untilPlayer = 10;
        run.untilEnemy = 1;

        long cursor = game.CombatSequence;
        game.Advance(1);

        var swing = Drain(cursor).SingleOrDefault(e => e.Type == CombatEventType.EnemyAttacked);
        Assert.That(swing.AliveCount, Is.EqualTo(3), "3 只存活必须报 3。");
        Assert.That(swing.Damage, Is.GreaterThan(0));
        Assert.That(swing.HeroHp + swing.Damage, Is.EqualTo(1000), "合计伤害必须与血量变化一致。");
    }

    [Test]
    public void EnemyAttackedScalesWithLivingMonsterCount()
    {
        game.Enter();
        var run = game.Profile.run;

        int Measure(int alive, ref long cursor)
        {
            run.room = 2;
            run.enemyIndex = 3 - alive;
            run.enemyHealth = game.EnemyMaxHp;
            run.health = 1000;
            run.untilPlayer = 10;
            run.untilEnemy = 1;
            cursor = game.CombatSequence;
            game.Advance(1);
            return Drain(cursor).Single(e => e.Type == CombatEventType.EnemyAttacked).Damage;
        }

        long cursor = 0;
        int three = Measure(3, ref cursor);
        int one = Measure(1, ref cursor);
        Assert.That(three, Is.EqualTo(one * 3), "3 只存活必须结算 3 × 单只伤害。");
    }

    [Test]
    public void BossGateEmitsNoAttackEvents()
    {
        game.Enter();
        for (int i = 0; i < 600 && !game.Profile.run.atGate; i++) game.Advance(1);
        Assert.That(game.Profile.run.atGate, Is.True, "前置：必须打到首领门后。");

        long cursor = game.CombatSequence;
        game.Advance(5);

        var after = Drain(cursor);
        Assert.That(after.Any(e => e.Type == CombatEventType.HeroAttacked), Is.False,
            "门后不得再产生攻击事件。");
        Assert.That(after.Any(e => e.Type == CombatEventType.EnemyAttacked), Is.False,
            "门后不得再产生挨打事件。");
    }

    [Test]
    public void BossGateEmitsAtGateEvent()
    {
        game.Enter();
        long cursor = 0;
        for (int i = 0; i < 600 && !game.Profile.run.atGate; i++)
        {
            cursor = game.CombatSequence;
            game.Advance(1);
        }

        var events = Drain(cursor);
        Assert.That(events.Any(e => e.Type == CombatEventType.AtGate), Is.True,
            "击败首领必须产生 AtGate 事件。");
    }

    [Test]
    public void RoomClearEmitsRoomClearedThenEncounterStartedForTheNextRoom()
    {
        game.Enter();
        var run = game.Profile.run;
        run.enemyIndex = rules.rooms[run.room].count - 1;
        run.enemyHealth = 1;
        run.untilPlayer = 0.2;
        run.untilEnemy = 0.9;
        long cursor = game.CombatSequence;

        game.Advance(0.2);

        var types = Drain(cursor).Select(e => e.Type).ToList();
        int cleared = types.IndexOf(CombatEventType.RoomCleared);
        int next = types.IndexOf(CombatEventType.EncounterStarted);
        Assert.That(cleared, Is.GreaterThanOrEqualTo(0), "清空房间必须产生 RoomCleared。");
        Assert.That(next, Is.GreaterThan(cleared), "进下一房必须晚于过关事件。");
        Assert.That(run.room, Is.EqualTo(1), "房间必须已推进。");
    }

    [Test]
    public void DescendEmitsDescendedAndResetsToRoomZero()
    {
        game.Enter();
        for (int i = 0; i < 600 && !game.Profile.run.atGate; i++) game.Advance(1);
        Assert.That(game.Profile.run.atGate, Is.True);

        long cursor = game.CombatSequence;
        Assert.That(game.Descend(), Is.True);

        var events = Drain(cursor);
        Assert.That(events[0].Type, Is.EqualTo(CombatEventType.Descended), "下层必须先发 Descended。");
        Assert.That(game.Profile.run.depth, Is.EqualTo(2));
        Assert.That(game.Profile.run.room, Is.Zero);
    }

    [Test]
    public void SettleEmitsSettledExactlyOnce()
    {
        game.Enter();
        game.Advance(300);
        Assert.That(game.Profile.run.atGate, Is.True);

        long cursor = game.CombatSequence;
        Assert.That(game.Extract(), Is.True);

        var settled = Drain(cursor).Where(e => e.Type == CombatEventType.Settled).ToList();
        Assert.That(settled.Count, Is.EqualTo(1), "结算只能产生一个 Settled 事件。");
        Assert.That(settled[0].Detail, Is.EqualTo("extracted"));
    }

    [Test]
    public void DefeatAlsoEmitsSettled()
    {
        game.Enter();
        game.Profile.run.health = 1;
        game.Profile.run.untilEnemy = 0.1;
        game.Profile.run.untilPlayer = 10;
        long cursor = game.CombatSequence;

        game.Advance(0.11);

        var settled = Drain(cursor).Where(e => e.Type == CombatEventType.Settled).ToList();
        Assert.That(settled.Count, Is.EqualTo(1), "战败也必须收口成一次 Settled。");
        Assert.That(settled[0].Detail, Is.EqualTo("defeat"));
    }

    [Test]
    public void SequenceIsMonotonicAcrossManyEvents()
    {
        game.Enter();
        for (int i = 0; i < 120 && game.Profile.run != null; i++) game.Advance(1);

        var events = Drain(0);
        Assert.That(events.Count, Is.GreaterThan(4), "几十秒战斗必须产生多个事件。");
        for (int i = 1; i < events.Count; i++)
            Assert.That(events[i].Sequence, Is.EqualTo(events[i - 1].Sequence + 1),
                $"序号必须连续递增，第 {i} 个断开。");
    }

    [Test]
    public void CopyAfterCursorIsIncremental()
    {
        game.Enter();
        long cursor = game.CombatSequence;
        game.Advance(1);

        var first = Drain(cursor);
        Assert.That(first, Is.Not.Empty);
        Assert.That(Drain(game.CombatSequence), Is.Empty, "游标推进后再读必须为空，否则 UI 会重复播放。");
    }

    [Test]
    public void EventCarriesEnemyIndexOfOneBasedRoom()
    {
        game.Enter();
        long cursor = game.CombatSequence;
        game.Advance(1);

        var hit = Drain(cursor).First(e => e.Type == CombatEventType.HeroAttacked);
        Assert.That(hit.Room, Is.Zero, "Room 是 0 基，与 run.room 同源。");
        Assert.That(hit.Depth, Is.EqualTo(1));
        Assert.That(hit.EnemyMaxHp, Is.GreaterThan(0));
    }

    // ------------------------------------------------------------------ 单目标（Octopath 式）

    [Test]
    public void FiveConsecutiveHitsOnlyAffectTheCurrentTargetSlot()
    {
        game.Enter();
        var run = game.Profile.run;
        run.room = 2;                    // 3 只怪
        run.enemyIndex = 0;
        run.enemyHealth = game.EnemyMaxHp * 100;   // 打不死，保证 5 次都同一目标
        run.health = 100000;
        run.untilEnemy = 1;
        run.untilPlayer = 1;

        long cursor = game.CombatSequence;
        for (int i = 0; i < 5; i++) game.Advance(1);

        var hits = Drain(cursor).Where(e => e.Type == CombatEventType.HeroAttacked).ToList();
        Assert.That(hits.Count, Is.EqualTo(5), "5 秒必须有 5 次主角攻击。");

        Assert.That(hits.All(h => h.TargetIndex == 0), Is.True,
            "未击杀前每次攻击都必须打在同一个目标（下标 0）上，不得漂移到其它怪。");
        Assert.That(run.enemyIndex, Is.Zero, "目标游标不得自行前进。");
        Assert.That(run.enemyHealth, Is.LessThan(game.EnemyMaxHp * 100),
            "只有当前目标掉血（enemyHealth 是「当前目标」的血，必然下降）。");
    }

    [Test]
    public void OneAttackProducesExactlyOneHeroAttackedEvent()
    {
        game.Enter();
        long cursor = game.CombatSequence;
        game.Advance(1);

        var events = Drain(cursor);
        Assert.That(events.Count(e => e.Type == CombatEventType.HeroAttacked), Is.EqualTo(1),
            "一次攻击只能产生一条 HeroAttacked（单目标，绝不能是多目标）。");
    }

    [Test]
    public void NoHitAnimationEventsAfterRemovingHitPlayback()
    {
        // 受击动画已删除：事件层仍必须提供完整数据（heroHp/damage），
        // 只是 UI 不再据此播动画。这里锁住事件本身没有退化。
        game.Enter();
        game.Profile.run.untilEnemy = 0.1;
        game.Profile.run.untilPlayer = 10;
        long cursor = game.CombatSequence;
        game.Advance(0.11);

        var swing = Drain(cursor).SingleOrDefault(e => e.Type == CombatEventType.EnemyAttacked);
        Assert.That(swing.Damage, Is.GreaterThan(0), "怪物攻击事件必须继续给出伤害值。");
        Assert.That(swing.HeroHp, Is.GreaterThanOrEqualTo(0));
        Assert.That(swing.HeroMaxHp, Is.GreaterThan(0));
    }
}
