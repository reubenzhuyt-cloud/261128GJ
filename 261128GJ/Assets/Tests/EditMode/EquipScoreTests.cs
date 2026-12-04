using System;
using System.Collections.Generic;
using System.IO;
using ExpeditionAnew.Bootstrap;
using ExpeditionAnew.Core;
using ExpeditionAnew.Data;
using ExpeditionAnew.Gameplay;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// P2 装备评分（<c>daily.equipScore</c>）的验收：
///
/// 1. 纯函数 <see cref="EquipScoreMath.Score"/> 在已知权重下给出精确值、四舍五入与钳制；
/// 2. 空装备 / 全零权重返回 0；
/// 3. 负权重在 <see cref="ExpeditionRules.Parse"/> 阶段被拒绝（<see cref="InvalidDataException"/>）；
/// 4. <c>SnapshotMapper.BuildP2</c> 用已装备的 5 个槽算出总评分，且「战力」语义不变；
/// 5. 真源 JSON 的权重段必须存在。
/// </summary>
public sealed class EquipScoreTests
{
    private const string RulesPath = "Assets/Data/Rules/ExpeditionRules.json";
    private const string CatalogPath = "Assets/Data/Items/ExpeditionItemCatalog.asset";

    private string directory;
    private ExpeditionRules rules;
    private ProfileStore store;
    private ExpeditionGame game;

    [SetUp]
    public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "ExpeditionScore-" + Guid.NewGuid().ToString("N"));
        rules = AssetDatabase.LoadAssetAtPath<ExpeditionItemCatalog>(CatalogPath)
            .LoadRules(AssetDatabase.LoadAssetAtPath<TextAsset>(RulesPath));
        store = new ProfileStore(directory, rules);
        game = new ExpeditionGame(store.Load(), rules);
    }

    [TearDown]
    public void Cleanup()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    private static string RawRules => AssetDatabase.LoadAssetAtPath<TextAsset>(RulesPath).text;

    /// <summary>
    /// 内存夹具，**不是**真实物品定义：名称/字形/稀有度/类型只用于占位，避免把真实物品文案
    /// 抄进 C# 字面量（AGENTS §3：物品名称与稀有度只存在于 SO 资产）。评分只读六项数值 + slot。
    /// </summary>
    private static ExpeditionRules.Item Gear(int value, int atk, int def, int hp, double speed, int healing, string slot) =>
        new()
        {
            name = "fixture", glyph = "-", rarity = "none", type = "none", description = string.Empty, slot = slot,
            value = value, atk = atk, def = def, hp = hp, speed = speed, healing = healing
        };

    private static EquipScoreTuning Tuning(double value, double atk, double def, double hp, double speed, double healing) =>
        new() { value = value, atk = atk, def = def, hp = hp, speed = speed, healing = healing };

    // ------------------------------------------------------------------ 纯函数

    [Test]
    public void KnownWeightsProduceAnExactScore()
    {
        var item = Gear(value: 120, atk: 2, def: 4, hp: 0, speed: 0, healing: 0, slot: "head");
        var tuning = Tuning(value: 1, atk: 10, def: 8, hp: 0.5, speed: 20, healing: 5);

        // 120*1 + 2*10 + 4*8 = 172
        Assert.That(EquipScoreMath.Score(item, tuning), Is.EqualTo(172));
    }

    [Test]
    public void EveryAttributeContributesAndRoundsHalfAwayFromZero()
    {
        var tuning = Tuning(value: 1, atk: 1, def: 1, hp: 1, speed: 1, healing: 1);

        // 1+1+1+1+1+1 = 6 的整数权重；再验证 .5 四舍五入
        var all = Gear(value: 1, atk: 1, def: 1, hp: 1, speed: 1, healing: 1, slot: "weapon");
        Assert.That(EquipScoreMath.Score(all, tuning), Is.EqualTo(6));

        var half = Gear(value: 0, atk: 0, def: 0, hp: 0, speed: 0.1, healing: 0, slot: "weapon");
        var speedFive = Tuning(value: 0, atk: 0, def: 0, hp: 0, speed: 5, healing: 0);
        // 0.1 * 5 = 0.5 → 远离零取整 = 1
        Assert.That(EquipScoreMath.Score(half, speedFive), Is.EqualTo(1));

        var below = Gear(value: 0, atk: 0, def: 0, hp: 0, speed: 0.1, healing: 0, slot: "weapon");
        var speedFour = Tuning(value: 0, atk: 0, def: 0, hp: 0, speed: 4, healing: 0);
        // 0.4 → 0
        Assert.That(EquipScoreMath.Score(below, speedFour), Is.Zero);

        var hpHeavy = Gear(value: 0, atk: 0, def: 0, hp: 150, speed: 0, healing: 0, slot: "weapon");
        var hpHalf = Tuning(value: 0, atk: 0, def: 0, hp: 0.5, speed: 0, healing: 0);
        // 150 * 0.5 = 75
        Assert.That(EquipScoreMath.Score(hpHeavy, hpHalf), Is.EqualTo(75));
        // 150 * 1 = 150（同一条目在不同权重下线性）
        Assert.That(EquipScoreMath.Score(hpHeavy, tuning), Is.EqualTo(150));

        var healer = Gear(value: 0, atk: 0, def: 0, hp: 0, speed: 0, healing: 3, slot: "weapon");
        var healFive = Tuning(value: 0, atk: 0, def: 0, hp: 0, speed: 0, healing: 5);
        Assert.That(EquipScoreMath.Score(healer, healFive), Is.EqualTo(15));
    }

    [Test]
    public void NoGearScoresZero()
    {
        var tuning = Tuning(value: 1, atk: 10, def: 8, hp: 0.5, speed: 20, healing: 5);
        Assert.That(EquipScoreMath.Total(Array.Empty<ExpeditionRules.Item>(), tuning), Is.Zero);
        Assert.That(EquipScoreMath.Total(null, tuning), Is.Zero);
        Assert.That(EquipScoreMath.Score(null, tuning), Is.Zero);
    }

    [Test]
    public void ZeroWeightsScoreZero()
    {
        var tuning = Tuning(0, 0, 0, 0, 0, 0);
        var item = Gear(value: 560, atk: 9, def: 6, hp: 150, speed: 0.1, healing: 7, slot: "weapon");
        Assert.That(EquipScoreMath.Score(item, tuning), Is.Zero);
        Assert.That(EquipScoreMath.Total(new[] { item }, tuning), Is.Zero);
    }

    [Test]
    public void TotalSumsEveryPiecesWholeScore()
    {
        var tuning = Tuning(value: 1, atk: 10, def: 8, hp: 0.5, speed: 20, healing: 5);
        var head = Gear(value: 120, atk: 2, def: 4, hp: 0, speed: 0, healing: 0, slot: "head");   // 172
        var chest = Gear(value: 180, atk: 1, def: 8, hp: 0, speed: 0, healing: 0, slot: "chest");  // 254
        var weapon = Gear(value: 560, atk: 9, def: 6, hp: 150, speed: 0.1, healing: 0, slot: "weapon");
        // 560 + 90 + 48 + 75 + 2 = 775
        Assert.That(EquipScoreMath.Score(weapon, tuning), Is.EqualTo(775));

        Assert.That(EquipScoreMath.Total(new[] { head, chest, weapon }, tuning), Is.EqualTo(172 + 254 + 775));
        Assert.That(EquipScoreMath.Total(new[] { weapon, head, chest }, tuning), Is.EqualTo(172 + 254 + 775),
            "累加必须与顺序无关。");
    }

    // ------------------------------------------------------------------ 规则段

    [Test]
    public void RulesCarryTheEquipScoreWeights()
    {
        var tuning = rules.daily.equipScore;
        Assert.That(tuning, Is.Not.Null, "真源 JSON 必须带 equipScore 段。");
        Assert.That(new[] { tuning.value, tuning.atk, tuning.def, tuning.hp, tuning.speed, tuning.healing },
            Is.EqualTo(new[] { 1d, 10d, 8d, 0.5d, 20d, 5d }), "权重默认值必须与 JSON 一致。");
    }

    [Test]
    public void NegativeWeightIsRejectedAtParse()
    {
        string json = RawRules.Replace("\"equipScore\": { \"value\": 1,",
            "\"equipScore\": { \"value\": -1,");
        Assert.That(json, Is.Not.EqualTo(RawRules), "前置条件：替换必须命中 equipScore.value。");
        Assert.Throws<InvalidDataException>(() => ExpeditionRules.Parse(json, rules.catalog));
    }

    [Test]
    public void MissingSegmentFallsBackToDefaults()
    {
        const string segment = "\"equipScore\": { \"value\": 1, \"atk\": 10, \"def\": 8, \"hp\": 0.5, \"speed\": 20, \"healing\": 5 },";
        Assert.That(RawRules, Does.Contain(segment), "前置条件：JSON 必须包含 equipScore 段。");
        string json = RawRules.Replace(segment, "\"equipScore\": null,");

        var parsed = ExpeditionRules.Parse(json, rules.catalog);
        Assert.That(parsed.daily.equipScore, Is.Not.Null, "缺段时 ApplyDefaults 必须补上默认实例。");
        Assert.That(parsed.daily.equipScore.atk, Is.EqualTo(10));
    }

    // ------------------------------------------------------------------ 快照

    [Test]
    public void SnapshotTotalScoreUsesEquippedGear()
    {
        game.Profile.equipped.Clear();
        Assert.That(SnapshotMapper.BuildP2(game).equipScore, Is.Zero, "空装备评分必须为 0。");

        game.Profile.equipped["head"] = "g1";
        game.Profile.equipped["chest"] = "g3";

        var snapshot = SnapshotMapper.BuildP2(game);
        int expected =
            EquipScoreMath.Score(rules.catalog["g1"], rules.daily.equipScore) +
            EquipScoreMath.Score(rules.catalog["g3"], rules.daily.equipScore);

        Assert.That(snapshot.equipScore, Is.EqualTo(expected));
        Assert.That(expected, Is.EqualTo(172 + 254), "JSON 默认权重下 g1+g3 应为 426。");
    }

    [Test]
    public void SnapshotPowerKeepsItsValueSumSemantics()
    {
        game.Profile.equipped.Clear();
        game.Profile.equipped["head"] = "g1";
        game.Profile.equipped["chest"] = "g3";

        var snapshot = SnapshotMapper.BuildP2(game);
        Assert.That(snapshot.power, Is.EqualTo(rules.catalog["g1"].value + rules.catalog["g3"].value),
            "战力必须仍是装备 value 之和，不被评分替换。");
        Assert.That(snapshot.power, Is.EqualTo(300));
        Assert.That(snapshot.equipScore, Is.Not.EqualTo(snapshot.power), "评分与战力是两个独立维度。");
    }

    [Test]
    public void EquippedSlotMismatchDoesNotCount()
    {
        game.Profile.equipped.Clear();
        // g1 是头部装备；挂在 weapon 槽上属于坏档残留，不得计入评分（与 Slots() 同一判定）。
        game.Profile.equipped["weapon"] = "g1";
        Assert.That(SnapshotMapper.BuildP2(game).equipScore, Is.Zero);
    }
}
