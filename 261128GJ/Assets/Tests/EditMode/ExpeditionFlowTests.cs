using System;
using System.Linq;
using System.IO;
using ExpeditionAnew.Core;
using ExpeditionAnew.Data;
using ExpeditionAnew.Gameplay;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class ExpeditionFlowTests
{
    private string directory;
    private ExpeditionRules rules;
    private ProfileStore store;
    private ExpeditionGame game;

    [SetUp] public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "ExpeditionTest-" + Guid.NewGuid().ToString("N"));
        rules = AssetDatabase.LoadAssetAtPath<ExpeditionItemCatalog>("Assets/Data/Items/ExpeditionItemCatalog.asset")
            .LoadRules(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/Rules/ExpeditionRules.json"));
        store = new ProfileStore(directory, rules);
        game = new ExpeditionGame(store.Load(), rules);
    }

    [TearDown] public void Cleanup()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    [Test] public void RestoresTimersHealthAndBagAcrossInterruptedWrite()
    {
        game.Enter();
        for (int i = 0; i < 40 && game.Profile.run.bag.Count == 0; i++) game.Advance(1);
        game.Advance(0.375);
        store.Save(game.Profile);
        File.WriteAllText(store.PathName + ".tmp", "{");
        var saved = store.Load();
        Assert.That(saved.run.id, Is.EqualTo(game.Profile.run.id));
        Assert.That(saved.run.untilPlayer, Is.EqualTo(game.Profile.run.untilPlayer));
        Assert.That(saved.run.health, Is.EqualTo(game.Profile.run.health));
        Assert.That(saved.run.bag, Is.EqualTo(game.Profile.run.bag));
        Assert.That(saved.run.bag.Count, Is.GreaterThan(0));
    }

    [TestCase("{")] [TestCase("{}")] [TestCase("{\"version\":900}")]
    public void InvalidSavePreservesOriginal(string invalid)
    {
        store.Save(game.Profile);
        File.WriteAllText(store.PathName, invalid);
        Assert.Throws<InvalidDataException>(() => store.Load());
        Assert.That(File.ReadAllText(store.PathName), Is.EqualTo(invalid));
    }

    [Test] public void FirstAttackWaitsAndNextEnemyStartsWithFreshTimer()
    {
        game.Enter();
        var run = game.Profile.run;
        var hp = run.enemyHealth;
        game.Advance(0.99);
        Assert.That(run.enemyHealth, Is.EqualTo(hp));
        game.Advance(0.02);
        Assert.That(run.enemyHealth, Is.LessThan(hp));
        run.enemyHealth = 1;
        run.untilPlayer = 0.25;
        run.untilEnemy = 0.25;
        int before = run.health;
        game.Advance(0.25);
        Assert.That(run.enemyIndex, Is.EqualTo(1));
        Assert.That(run.untilEnemy, Is.EqualTo(1));
        Assert.That(run.health, Is.EqualTo(before));
    }

    [Test] public void EveryLivingMonsterSwingsOnTheSharedOneSecondClock()
    {
        game.Enter();
        var run = game.Profile.run;

        int Measure(int alive)
        {
            run.room = 2;
            run.enemyIndex = 3 - alive;
            run.enemyHealth = game.EnemyMaxHealth;
            run.health = 1000;
            run.untilPlayer = 1;
            run.untilEnemy = 1;
            int start = run.health;
            game.Advance(1);
            Assert.That(run.room, Is.EqualTo(2), "one second must not clear the room");
            return start - run.health;
        }

        int three = Measure(3);
        int one = Measure(1);
        Assert.That(three, Is.GreaterThan(0), "living monsters must deal damage");
        Assert.That(one, Is.GreaterThan(0));
        Assert.That(three, Is.EqualTo(one * 3), "3 living monsters must deal 3x one monster");
    }

    [Test] public void KillingOneMonsterResetsTheRoomAttackClock()
    {
        game.Enter();
        var run = game.Profile.run;
        run.enemyHealth = 1;
        run.untilPlayer = 0.25;
        run.untilEnemy = 0.25;
        game.Advance(0.25);
        Assert.That(run.enemyIndex, Is.EqualTo(1), "first monster of the room is dead");
        Assert.That(run.room, Is.Zero, "still the same room");
        Assert.That(run.untilEnemy, Is.EqualTo(1), "§3.1.3: death restarts the monster clock");

        int health = run.health;
        game.Advance(0.99);
        Assert.That(run.health, Is.EqualTo(health), "no swing until the restarted clock runs out");
    }

    [Test] public void FormalDamageScalesWithLivingMonsterCount()
    {
        var now = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.FromHours(8));
        game.Profile.attackSpeed = 0.1;
        Assert.That(game.FinishTutorial(now), Is.True);
        Assert.That(game.Profile.run, Is.Not.Null);

        int ticks = 0;
        int Measure(int alive)
        {
            var state = game.Profile.run;
            state.room = 2;
            state.enemyIndex = 3 - alive;
            state.enemyHealth = game.EnemyMaxHealth;
            state.health = game.Profile.daily.day.maxHealth;
            state.untilPlayer = 10;
            state.untilEnemy = 1;
            state.damageRemainder = 0;
            int start = state.health;
            for (int i = 0; i < 10; i++) game.AdvanceDaily(now.AddSeconds(++ticks));
            Assert.That(game.Profile.run, Is.SameAs(state), "the measured run must still be the active one");
            return start - state.health;
        }

        int three = Measure(3);
        int one = Measure(1);
        Assert.That(three, Is.GreaterThan(0));
        Assert.That(one, Is.GreaterThan(0));
        Assert.That(three, Is.EqualTo(one * 3));
    }

    [Test] public void RecoveryKeepsDamagedFileAndRestoresValidatedBackup()
    {
        store.Save(game.Profile);
        game.Enter();
        store.Save(game.Profile);
        File.WriteAllText(store.PathName, "{");
        Assert.Throws<InvalidDataException>(() => store.Load());
        store.RestoreBackup();
        Assert.That(store.Load().run, Is.Null);
        Assert.That(File.ReadAllText(store.PathName + ".corrupt"), Is.EqualTo("{"));
        Assert.That(store.HasBackup);
    }

    [Test] public void DoubleExtractionNeverCreditsTwice()
    {
        game.Enter();
        Assert.That(game.Enter(), Is.False);
        game.Advance(300);
        game.Profile.run.bag["mushroom"] = 3;
        Assert.That(game.Extract(), Is.True);
        Assert.That(game.Extract(), Is.False);
        store.Save(game.Profile);
        var restored = new ExpeditionGame(store.Load(), rules);
        Assert.That(restored.Profile.inventory["mushroom"], Is.EqualTo(3));
        Assert.That(restored.Profile.result.kind, Is.EqualTo("extracted"));
        restored.Acknowledge();
        store.Save(restored.Profile);
        Assert.That(store.Load().lastOutcome, Is.EqualTo("1-5 · 成功撤离"));
        Assert.That(restored.Extract(), Is.False);
    }

    [Test] public void DefeatDiscardsOnlyExpeditionItems()
    {
        game.Profile.inventory["crystal"] = 3;
        game.Enter();
        game.Profile.run.bag["mushroom"] = 1;
        game.Profile.run.health = 1;
        game.Profile.run.untilEnemy = 0.1;
        game.Advance(0.11);
        Assert.That(game.Profile.result.kind, Is.EqualTo("defeat"));
        Assert.That(game.Profile.inventory.ContainsKey("mushroom"), Is.False);
        Assert.That(game.Profile.inventory["crystal"], Is.EqualTo(3));
    }

    [TestCase(0)] [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(4)]
    public void ExtractionRequiresBossGate(int room)
    {
        game.Enter();
        while (game.Profile.run != null && game.Profile.run.room < room) game.Advance(1);
        Assert.That(game.Extract(), Is.False);
    }

    [Test] public void GrowthChecksCostsAndPersistsOnlyOnePurchase()
    {
        Assert.That(game.Upgrade("attack"), Is.False);
        game.Profile.inventory["mushroom"] = 1;
        game.Enter();
        // 升级不受「不在远征中」门控：设计稿 §2.2/§3.1 允许全程升级能力与藏身处，
        // 升级只在下一天远征（BeginDay）生效，因此战斗中同样可买。
        Assert.That(game.Upgrade("attack"), Is.True);
        Assert.That(game.Upgrade("attack"), Is.False);
        game.Advance(300);
        game.Extract();
        game.Acknowledge();
        game.Profile.inventory["mushroom"] = 1;
        Assert.That(game.Upgrade("attack"));
        Assert.That(game.Upgrade("attack"), Is.False);
        store.Save(game.Profile);
        var restored = store.Load();
        Assert.That(restored.attack, Is.EqualTo(12));
        Assert.That(restored.inventory["mushroom"], Is.Zero);
        Assert.That(game.Build("unconfigured"), Is.False);
    }

    [Test] public void ConfiguredFacilityUsesLongTermMaterialsAndPersists()
    {
        rules.facilities["workbench"] = new Purchase { target = "测试设施", material = "crystal", cost = 2, amount = 1 };
        game.Profile.inventory["crystal"] = 1;
        Assert.That(game.Build("workbench"), Is.False);
        game.Profile.inventory["crystal"] = 2;
        Assert.That(game.Build("workbench"));
        store.Save(game.Profile);
        Assert.That(store.Load().facilities["workbench"], Is.EqualTo(1));
        Assert.That(game.Profile.inventory["crystal"], Is.Zero);
    }

    [Test] public void TickPartitionAndReloadReproduceCombat()
    {
        game.Profile.attackSpeed = 2;
        game.Enter();
        store.Save(game.Profile);
        var copy = new ExpeditionGame(store.Load(), rules);
        game.Advance(4);
        for (int i = 0; i < 32; i++) copy.Advance(0.125);
        Assert.That(copy.Profile.run.enemyIndex, Is.EqualTo(game.Profile.run.enemyIndex));
        Assert.That(copy.Profile.run.enemyHealth, Is.EqualTo(game.Profile.run.enemyHealth));
        Assert.That(copy.Profile.run.random, Is.EqualTo(game.Profile.run.random));
        Assert.That(copy.Profile.run.bag, Is.EqualTo(game.Profile.run.bag));
    }

    [Test] public void InvalidRoomConfigurationHasReadableError()
    {
        string json = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/Rules/ExpeditionRules.json").text;
        Assert.Throws<InvalidDataException>(() => ExpeditionRules.Parse(json.Replace("\"count\": 2", "\"count\": 0"), rules.catalog));
    }

    [Test] public void EntireFloorEndsOnceWithBossReward()
    {
        game.Enter();
        for (int i = 0; i < 600 && game.Profile.run != null; i++) game.Advance(1);
        Assert.That(game.Profile.run.atGate);
        store.Save(game.Profile);
        var resumed=new ExpeditionGame(store.Load(),rules);
        Assert.That(resumed.Descend());
        Assert.That(resumed.Profile.run.depth,Is.EqualTo(2));
        Assert.That(resumed.Profile.run.room,Is.Zero);
        Assert.That(game.Extract());
        game.Acknowledge();
        Assert.That(game.Equip("g1"));
        Assert.That(game.Power,Is.EqualTo(120));
        Assert.That(game.Equip("g2"));
        Assert.That(game.Profile.inventory["g1"],Is.EqualTo(1));
        Assert.That(game.Unequip("head"));
        Assert.That(game.Power,Is.Zero);
    }

    [Test] public void FormalPolicyAffectsTheCurrentRunAtItsNextDecision()
    {
        var now = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.FromHours(8));
        Assert.That(game.FinishTutorial(now), Is.True);
        var run = game.Profile.run;
        run.depth = 2;
        run.room = 4;
        run.atGate = true;
        run.enemyHealth = 0;
        // 王国币已不进背包，这里用实物物品表达「本趟战利品随撤离进仓」。
        run.bag["mushroom"] = 4;
        run.bagOrder.Add("mushroom");

        Assert.That(game.ChangePolicy(2, 10, 50, 0, 0, now), Is.True);
        Assert.That(game.Profile.run, Is.SameAs(run));
        game.AdvanceDaily(now.AddSeconds(1));
        Assert.That(game.Profile.daily.day.reports[0].reason, Does.Contain("第 2 层"));
        Assert.That(game.Profile.daily.day.warehouse["mushroom"], Is.EqualTo(4));
        Assert.That(game.Profile.daily.day.warehouse.ContainsKey("coin"), Is.False);
        Assert.That(game.Profile.run, Is.Not.SameAs(run));
    }

    [Test] public void CutoffTransfersOnlyStagedRewardsAndCannotCreditTwice()
    {
        var end = new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.FromHours(8));
        Assert.That(game.FinishTutorial(end.AddMilliseconds(-10)), Is.True);
        var day = game.Profile.daily.day;
        day.warehouse["mushroom"] = 12;
        day.warehouseOrder.Add("mushroom");
        game.Profile.run.room = 4;
        // 18:00 前未撤离的那趟战利品（含残留 coin）都不该被搬运。
        game.Profile.run.bag["mushroom"] = 99;
        game.Profile.run.bag["coin"] = 7;

        Assert.That(game.AdvanceDaily(end), Is.True);
        Assert.That(day.reports.Single().kind, Is.EqualTo("cutoff"));
        Assert.That(game.Profile.inventory["mushroom"], Is.EqualTo(12));
        Assert.That(game.Profile.inventory.ContainsKey("coin"), Is.False);
        Assert.That(game.Profile.run, Is.Null);
        store.Save(game.Profile);

        var resumed = new ExpeditionGame(store.Load(), rules);
        Assert.That(resumed.AdvanceDaily(end.AddHours(1)), Is.False);
        Assert.That(resumed.AdvanceDaily(end.AddMinutes(-1)), Is.False);
        Assert.That(resumed.Profile.inventory["mushroom"], Is.EqualTo(12));
        Assert.That(resumed.Profile.daily.day.received["mushroom"], Is.EqualTo(12));
        Assert.That(resumed.Profile.inventory.ContainsKey("coin"), Is.False);
        Assert.That(resumed.Profile.daily.day.received.ContainsKey("coin"), Is.False);
    }

    [Test] public void CatchUpUsesTheSameResultsAsOnlineTicksAndSkipsPreviousDays()
    {
        var morning = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.FromHours(8));
        game.FinishTutorial(morning);
        game.ChangePreset(0, morning);
        store.Save(game.Profile);
        var resumed = new ExpeditionGame(store.Load(), rules);

        for (int i = 1; i <= 300; i++) game.AdvanceDaily(morning.AddSeconds(i));
        resumed.AdvanceDaily(morning.AddSeconds(300));
        Assert.That(resumed.Profile.daily.day.reports.Select(x => x.kind),
            Is.EqualTo(game.Profile.daily.day.reports.Select(x => x.kind)));
        Assert.That(resumed.Profile.daily.day.warehouse, Is.EquivalentTo(game.Profile.daily.day.warehouse));
        Assert.That(resumed.Profile.run.health, Is.EqualTo(game.Profile.run.health));

        var today = morning.AddDays(3).AddSeconds(10);
        resumed.AdvanceDaily(today);
        Assert.That(resumed.Profile.daily.day.date, Is.EqualTo(20261204));
        Assert.That(resumed.Profile.daily.day.reports, Is.Empty);
        Assert.That(resumed.Profile.run.depth, Is.EqualTo(1));
    }
}
