using System;
using System.IO;
using ExpeditionAnew;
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
        rules = AssetDatabase.LoadAssetAtPath<ExpeditionItemCatalog>("Assets/Game/Data/ExpeditionItemCatalog.asset")
            .LoadRules(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Data/ExpeditionRules.json"));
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
        Assert.That(game.Upgrade("attack"), Is.False);
        game.Advance(300);
        game.Extract();
        game.Acknowledge();
        game.Profile.inventory["mushroom"] = 1;
        Assert.That(game.Upgrade("attack"));
        Assert.That(game.Upgrade("attack"), Is.False);
        store.Save(game.Profile);
        var restored = store.Load();
        Assert.That(restored.attack, Is.EqualTo(11));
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
        string json = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Data/ExpeditionRules.json").text;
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
}
