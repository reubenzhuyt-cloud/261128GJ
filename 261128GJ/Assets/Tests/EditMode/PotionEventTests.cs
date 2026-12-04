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
/// 喝药节拍：<see cref="CombatEventType.PotionUsed"/> 必须在「血量真的涨了」之后发出，
/// 且每喝一瓶一个事件。UI 靠它播主角喝药动画，所以事件的 <see cref="CombatEvent.HeroHp"/>
/// 必须是喝药后的值 —— 否则血条会先回满再播动画。
/// </summary>
public sealed class PotionEventTests
{
    private string directory;
    private ExpeditionRules rules;
    private ProfileStore store;
    private ExpeditionGame game;

    [SetUp]
    public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "ExpeditionPotions-" + Guid.NewGuid().ToString("N"));
        rules = AssetDatabase.LoadAssetAtPath<ExpeditionItemCatalog>("Assets/Data/Items/ExpeditionItemCatalog.asset")
            .LoadRules(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/Rules/ExpeditionRules.json"));
        store = new ProfileStore(directory, rules);
        game = new ExpeditionGame(store.Load(), rules);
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
    public void ClearingARoomWhileHurtEmitsPotionUsed()
    {
        game.Enter();
        var run = game.Profile.run;

        // 保证背包里有药、且血量低于教学线的 100%，清房时会触发 HealBeforeRoom。
        run.bag["potion"] = 2;
        if (!run.bagOrder.Contains("potion")) run.bagOrder.Add("potion");
        run.health = Math.Max(1, game.CombatHealth / 2);

        run.enemyIndex = rules.rooms[run.room].count - 1;
        run.enemyHealth = 1;
        run.untilPlayer = 0.2;
        run.untilEnemy = 0.9;

        long cursor = game.CombatSequence;
        game.Advance(0.2);

        var used = Drain(cursor).Where(e => e.Type == CombatEventType.PotionUsed).ToList();
        Assert.That(used, Is.Not.Empty, "清房时若血量不足且有药，必须发出 PotionUsed 事件。");
    }

    [Test]
    public void PotionUsedCarriesHealedAmountAndPostHealHp()
    {
        game.Enter();
        var run = game.Profile.run;
        run.bag["potion"] = 1;
        if (!run.bagOrder.Contains("potion")) run.bagOrder.Add("potion");
        run.health = 10;

        run.enemyIndex = rules.rooms[run.room].count - 1;
        run.enemyHealth = 1;
        run.untilPlayer = 0.2;
        run.untilEnemy = 0.9;

        long cursor = game.CombatSequence;
        game.Advance(0.2);

        var used = Drain(cursor).FirstOrDefault(e => e.Type == CombatEventType.PotionUsed);
        Assert.That(used.Type, Is.EqualTo(CombatEventType.PotionUsed), "必须真的发出事件。");
        Assert.That(used.Damage, Is.GreaterThan(0), "Damage 承载的是回血量，必须为正。");
        Assert.That(used.HeroHp, Is.GreaterThan(10), "事件里的 HeroHp 必须是喝药后的值，不是喝之前的。");
        Assert.That(used.HeroHp, Is.EqualTo(10 + used.Damage), "HeroHp 与回血量必须对得上。");
    }

    [Test]
    public void NoPotionUsedWhenHealthIsFull()
    {
        game.Enter();
        var run = game.Profile.run;
        run.bag["potion"] = 2;
        if (!run.bagOrder.Contains("potion")) run.bagOrder.Add("potion");
        run.health = game.CombatHealth;

        run.enemyIndex = rules.rooms[run.room].count - 1;
        run.enemyHealth = 1;
        run.untilPlayer = 0.2;
        run.untilEnemy = 0.9;

        long cursor = game.CombatSequence;
        game.Advance(0.2);

        Assert.That(Drain(cursor).Any(e => e.Type == CombatEventType.PotionUsed), Is.False,
            "满血时不得喝药，也就不该有 PotionUsed。");
    }

    [Test]
    public void NoPotionUsedWhenBagIsEmpty()
    {
        game.Enter();
        var run = game.Profile.run;
        run.bag.Remove("potion");
        run.bagOrder.Remove("potion");
        run.health = 10;

        run.enemyIndex = rules.rooms[run.room].count - 1;
        run.enemyHealth = 1;
        run.untilPlayer = 0.2;
        run.untilEnemy = 0.9;

        long cursor = game.CombatSequence;
        game.Advance(0.2);

        Assert.That(Drain(cursor).Any(e => e.Type == CombatEventType.PotionUsed), Is.False,
            "没有药时不能凭空回血，也不该有 PotionUsed。");
    }

    [Test]
    public void EachBottleEmitsItsOwnBeat()
    {
        game.Enter();
        var run = game.Profile.run;
        run.bag["potion"] = 2;
        if (!run.bagOrder.Contains("potion")) run.bagOrder.Add("potion");

        // 血量极低 → 两瓶都会被喝掉（每瓶只回 Rules.catalog["potion"].healing 点）。
        run.health = 1;
        int healing = rules.catalog["potion"].healing;
        Assert.That(healing, Is.GreaterThan(0), "前提：药必须有回血量。");
        Assert.That(healing * 2, Is.LessThan(game.CombatHealth - 1), "前提：两瓶也回不满，循环会喝两瓶。");

        run.enemyIndex = rules.rooms[run.room].count - 1;
        run.enemyHealth = 1;
        run.untilPlayer = 0.2;
        run.untilEnemy = 0.9;

        long cursor = game.CombatSequence;
        game.Advance(0.2);

        int beats = Drain(cursor).Count(e => e.Type == CombatEventType.PotionUsed);
        Assert.That(beats, Is.EqualTo(2), "每喝一瓶一个节拍，UI 才能各播一次动画。");
    }
}
