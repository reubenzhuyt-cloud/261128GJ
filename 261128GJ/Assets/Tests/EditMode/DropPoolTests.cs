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
/// 加权掉落池（<c>daily.drop.pools</c>）的验收：
///
/// 1. <see cref="DropMath.Pick"/> 同抽取数必然同结果、权重占比合理、非法权重回退 -1；
/// 2. <see cref="ExpeditionRules.Parse"/> 拒绝未知 <c>itemId</c>、非正权重与错位的分组数；
/// 3. 击杀路径真的把池里的 id 写进背包 / <c>EnemyKilled.Detail</c>；
/// 4. 空池/缺段回退到房间固定掉落，不崩；
/// 5. 同一存档同一序列推进两次，掉落结果完全一致（在线 == 离线补算同源）。
/// </summary>
public sealed class DropPoolTests
{
    private const string RulesPath = "Assets/Data/Rules/ExpeditionRules.json";
    private const string CatalogPath = "Assets/Data/Items/ExpeditionItemCatalog.asset";
    /// <summary>物品类型字面量「收集品」（SO 里以 \u6536\u96C6\u54C1 转义存储，解析后是中文）。</summary>
    private const string CollectionType = "收集品";

    private static readonly DateTimeOffset Morning =
        new(2026, 12, 1, 8, 0, 0, TimeSpan.FromHours(8));

    private string directory;
    private ExpeditionRules rules;
    private ProfileStore store;
    private ExpeditionGame game;

    [SetUp]
    public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "ExpeditionDrop-" + Guid.NewGuid().ToString("N"));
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

    // ------------------------------------------------------------------ DropMath

    [Test]
    public void SameDrawAlwaysPicksTheSameIndex()
    {
        // 显式期望值（整数映射，无浮点误差）：同 draw 必须落同一格，且不同 draw 覆盖不同格。
        int[] weights = { 50, 30, 20 };
        var expected = new (uint Draw, int Index)[]
        {
            (0u, 0), (1u, 1), (12345u, 0), (0x7FFFFFFFu, 1), (uint.MaxValue, 2)
        };
        foreach (var (draw, index) in expected)
            Assert.That(DropMath.Pick(weights, draw), Is.EqualTo(index), $"draw={draw} 的期望下标是 {index}。");
        Assert.That(expected.Select(x => x.Index).Distinct().Count(), Is.GreaterThan(1),
            "不同 draw 必须能落不同格，否则映射退化成常量。");
    }

    [Test]
    public void WeightsAreRespectedWithinLargeSampleTolerance()
    {
        int[] weights = { 50, 30, 20 };
        var counts = new int[weights.Length];
        uint state = 0x9E3779B9u; // 与 Gameplay 同族 xorshift32，只是种子固定
        const int samples = 20000;

        for (int i = 0; i < samples; i++)
        {
            state = NextRandom(state);
            int index = DropMath.Pick(weights, state);
            Assert.That(index, Is.InRange(0, weights.Length - 1));
            counts[index]++;
        }

        int total = weights.Sum();
        for (int i = 0; i < weights.Length; i++)
        {
            double expected = weights[i] / (double)total;
            double actual = counts[i] / (double)samples;
            Assert.That(actual, Is.EqualTo(expected).Within(0.02),
                $"权重 {weights[i]} 的实测占比 {actual:0.000} 偏离理论 {expected:0.000}，样本 {samples}。");
        }
    }

    [Test]
    public void ZeroWeightEntriesAreSkipped()
    {
        int[] weights = { 0, 10, 0 };
        for (uint draw = 0; draw < 1000; draw++)
            Assert.That(DropMath.Pick(weights, draw), Is.EqualTo(1), "只有中间项有权重时必须恒选它。");
    }

    [Test]
    public void EmptyOrNonPositiveWeightsReturnMinusOne()
    {
        Assert.That(DropMath.Pick(Array.Empty<int>(), 7u), Is.EqualTo(-1));
        Assert.That(DropMath.Pick(null, 7u), Is.EqualTo(-1));
        Assert.That(DropMath.Pick(new[] { 0, 0 }, 7u), Is.EqualTo(-1));
    }

    [Test]
    public void WeightsProjectionIgnoresNegativeEntries()
    {
        var pool = new[]
        {
            new DropPoolEntry { itemId = "mushroom", weight = 5 },
            new DropPoolEntry { itemId = "wood", weight = -3 },
            new DropPoolEntry { itemId = "ore", weight = 2 }
        };
        var weights = DropMath.Weights(pool);

        Assert.That(weights, Is.EqualTo(new[] { 5, 0, 2 }), "负数权重必须被钳成 0，而不是让区间错位。");
    }

    // ------------------------------------------------------------------ Parse

    [Test]
    public void ParsedPoolsCoverEveryRoom()
    {
        var pools = rules.daily.drop.pools;
        Assert.That(pools, Is.Not.Null, "真源 JSON 必须带 pools 段。");
        Assert.That(pools.Length, Is.EqualTo(rules.rooms.Length), "每组对应一间房。");
        foreach (var pool in pools)
        {
            Assert.That(pool, Is.Not.Null);
            Assert.That(pool.Length, Is.GreaterThan(0), "真源 JSON 的每一间都应至少有一个候选掉落。");
            Assert.That(pool.All(x => x.weight > 0), Is.True, "每项权重都必须是正数。");
            Assert.That(pool.All(x => rules.catalog.ContainsKey(x.itemId)), Is.True, "每个 itemId 都必须能从 SO 目录解析。");
        }
    }

    /// <summary>56 个收集品每个都必须在某个池里出现至少一次，否则无法获取、图鉴永远点不亮。</summary>
    [Test]
    public void EveryCollectionItemHasAtLeastOneDropSource()
    {
        var dropped = rules.daily.drop.pools.SelectMany(p => p).Select(x => x.itemId).ToHashSet();
        var missing = rules.catalog
            .Where(p => p.Value.type == CollectionType)
            .Select(p => p.Key)
            .Where(id => !dropped.Contains(id))
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();

        Assert.That(missing, Is.Empty, "以下收集品没有任何掉落来源：" + string.Join(", ", missing));
        Assert.That(rules.catalog.Count(p => p.Value.type == CollectionType), Is.EqualTo(56),
            "收集品总数应为 56；新增/删除物品时同时更新本断言与掉落池。");
    }

    /// <summary>g1–g9 全部装备都必须至少有一个再获取路径（g9 有初始发放，这里只锁池内来源）。</summary>
    [Test]
    public void EveryEquipmentHasAtLeastOneDropSource()
    {
        var dropped = rules.daily.drop.pools.SelectMany(p => p).Select(x => x.itemId).ToHashSet();
        var equipment = Enumerable.Range(1, 9).Select(i => "g" + i).ToArray();

        foreach (string id in equipment)
            Assert.That(dropped.Contains(id), Is.True, $"装备 {id} 没有掉落来源，将无法再获取。");
        Assert.That(equipment.All(rules.catalog.ContainsKey), Is.True, "g1–g9 必须都在 SO 目录里。");
    }

    /// <summary>收集品售价不能是 0：<c>Sell</c> 拒绝非正价值，0 值还会让满包优先丢弃。</summary>
    [Test]
    public void EveryCollectionItemIsSellable()
    {
        var zero = rules.catalog
            .Where(p => p.Value.type == CollectionType && p.Value.value <= 0)
            .Select(p => p.Key)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();

        Assert.That(zero, Is.Empty, "以下收集品价值不为正：" + string.Join(", ", zero));
    }

    /// <summary>每个池的形状必须落在配置口径内：收集品 2–8、装备 2–5，其余基础材料可更高。</summary>
    [Test]
    public void PoolsKeepLowWeightShape()
    {
        foreach (var (pool, index) in rules.daily.drop.pools.Select((p, i) => (p, i)))
        {
            Assert.That(pool.Sum(x => x.weight), Is.GreaterThan(0), $"第 {index + 1} 间池总权重必须为正。");
            Assert.That(pool.Length, Is.GreaterThanOrEqualTo(3), $"第 {index + 1} 间池至少 3 个候选。");

            foreach (var entry in pool)
            {
                var item = rules.catalog[entry.itemId];
                if (item.type == CollectionType)
                    Assert.That(entry.weight, Is.InRange(2, 8), $"收集品「{entry.itemId}」权重应低（2–8）。");
                else if (item.slot != null)
                    Assert.That(entry.weight, Is.InRange(2, 5), $"装备「{entry.itemId}」权重应低（2–5）。");
            }
        }
    }

    [Test]
    public void UnknownItemIdIsRejectedAtParse()
    {
        string json = RawRules.Replace("\"itemId\": \"mushroom\"", "\"itemId\": \"no_such_item\"");
        Assert.Throws<InvalidDataException>(() => ExpeditionRules.Parse(json, rules.catalog));
    }

    [Test]
    public void NonPositiveWeightIsRejectedAtParse()
    {
        // 把第 1 间池第一项的权重改成 0：必须报错，而不是静默跳过。
        string json = RawRules.Replace(
            "{ \"itemId\": \"mushroom\", \"weight\": 25 }",
            "{ \"itemId\": \"mushroom\", \"weight\": 0 }");
        Assert.Throws<InvalidDataException>(() => ExpeditionRules.Parse(json, rules.catalog));
    }

    [Test]
    public void WrongGroupCountIsRejectedAtParse()
    {
        // 在数组最前面插一个空组 → 6 组而不是 5 组，必须报错而不是默默错位。
        string json = RawRules.Replace("\"pools\": [", "\"pools\": [ [],");
        Assert.Throws<InvalidDataException>(() => ExpeditionRules.Parse(json, rules.catalog));
    }

    // ------------------------------------------------------------------ 击杀路径

    /// <summary>
    /// 进入正式局，把掉落门控强制成 100%，并把当前远征压到
    /// 「第一间第一只怪 1 血、0.1 秒后必杀」。返回被推进的 run。
    /// </summary>
    private RunState ArmedFormalKill(uint seed)
    {
        Assert.That(game.FinishTutorial(Morning), Is.True, "前置条件：教程收尾后应进入正式局。");
        rules.daily.drop.baseChancePercent = 100;
        rules.daily.drop.chancePerDepthPercent = 0;
        var run = game.Profile.run;
        Assert.That(run, Is.Not.Null);
        run.random = seed;
        run.room = 0;
        run.enemyIndex = 0;
        run.enemyHealth = 1;
        run.untilPlayer = 0.1;
        run.untilEnemy = 10;
        return run;
    }

    private CombatEvent FirstKill()    {
        var events = new List<CombatEvent>();
        game.CopyCombatEventsAfter(0, events);
        var kill = events.FirstOrDefault(e => e.Type == CombatEventType.EnemyKilled);
        Assert.That(kill.Type, Is.EqualTo(CombatEventType.EnemyKilled), "必须发出 EnemyKilled 事件。");
        return kill;
    }

    /// <summary>从 <c>coin×N id×M</c> 形式的 Detail 里取出 coin 之外的第一个 id。</summary>
    private static string FirstDroppedId(string detail)
    {
        foreach (string part in detail.Split(' '))
        {
            if (string.IsNullOrWhiteSpace(part)) continue;
            int mark = part.IndexOfAny(new[] { '×', 'x', 'X', '*' });
            string id = mark <= 0 ? part.Trim() : part.Substring(0, mark).Trim();
            if (id.Length > 0 && id != "coin") return id;
        }
        return null;
    }

    [Test]
    public void KillDropsAnIdFromTheRoomPool()
    {
        var run = ArmedFormalKill(0x9E3779B9u);
        var pool = rules.daily.drop.pools[0].Select(x => x.itemId).ToHashSet();

        game.AdvanceDaily(Morning.AddSeconds(1));

        var kill = FirstKill();
        Assert.That(kill.Detail, Does.Contain("coin×"), "跳字依赖的 coin×N 段必须保留。");

        string dropped = FirstDroppedId(kill.Detail);
        Assert.That(dropped, Is.Not.Null, "门控通过时必须掉落一件池内物品。");
        Assert.That(pool.Contains(dropped), Is.True, $"掉落 id「{dropped}」必须来自第 1 间掉落池。");
        Assert.That(run.bag.ContainsKey(dropped), Is.True, "抽取到的 id 必须进入背包链路。");
    }

    [Test]
    public void SingleEntryPoolAlwaysDropsThatEntry()
    {
        // 池内只有 ore 且第 1 间固定掉落是 mushroom，两者可区分；抽中的必须来自池。
        var pools = rules.daily.drop.pools.ToArray();
        pools[0] = new[] { new DropPoolEntry { itemId = "ore", weight = 1 } };
        rules.daily.drop.pools = pools;
        ArmedFormalKill(0x4F4Fu);

        game.AdvanceDaily(Morning.AddSeconds(1));

        Assert.That(FirstDroppedId(FirstKill().Detail), Is.EqualTo("ore"), "单条目池必须恒抽该条目。");
    }

    [Test]
    public void MissingPoolSegmentFallsBackToTheRoomDrop()
    {
        ArmedFormalKill(0x1234567u);
        rules.daily.drop.pools = null;
        game.AdvanceDaily(Morning.AddSeconds(1));

        Assert.That(FirstDroppedId(FirstKill().Detail), Is.EqualTo(rules.rooms[0].drop),
            $"缺段必须回退房间固定掉落「{rules.rooms[0].drop}」。");
    }

    [Test]
    public void EmptyRoomPoolFallsBackToTheRoomDrop()
    {
        ArmedFormalKill(0xABCDEFu);
        var pools = rules.daily.drop.pools.ToArray();
        pools[0] = Array.Empty<DropPoolEntry>();
        rules.daily.drop.pools = pools;

        game.AdvanceDaily(Morning.AddSeconds(1));

        Assert.That(FirstDroppedId(FirstKill().Detail), Is.EqualTo(rules.rooms[0].drop),
            $"空池必须回退房间固定掉落「{rules.rooms[0].drop}」。");
    }

    [Test]
    public void DifferentSeedsReachTheWholePool()
    {
        // 不假设具体分布：只需要证明抽取不是恒定输出，覆盖到池内多项即可。
        var used = new HashSet<string>();
        var pool = rules.daily.drop.pools[0];
        for (int i = 0; i < 500; i++)
        {
            int index = DropMath.Pick(DropMath.Weights(pool), NextRandom((uint)i + 1u));
            Assert.That(index, Is.InRange(0, pool.Length - 1));
            used.Add(pool[index].itemId);
        }
        Assert.That(used.Count, Is.GreaterThan(1), "不同随机数必须能抽出不同物品，否则池子退化成单件。");
    }

    // ------------------------------------------------------------------ 确定性

    [Test]
    public void SameSaveAdvancedTwiceKeepsIdenticalDrops()
    {
        game.FinishTutorial(Morning);
        store.Save(game.Profile);

        var online = new ExpeditionGame(store.Load(), rules);
        var catchUp = new ExpeditionGame(store.Load(), rules);
        // 8 秒不足以打通整层，因此两趟仍是同一把远征，比的是同一随机流上的同序列结果。
        for (int i = 1; i <= 8; i++)
        {
            online.AdvanceDaily(Morning.AddSeconds(i));
            catchUp.AdvanceDaily(Morning.AddSeconds(i));
        }

        Assert.That(online.Profile.run, Is.Not.Null);
        Assert.That(catchUp.Profile.run, Is.Not.Null);
        Assert.That(catchUp.Profile.run.id, Is.EqualTo(online.Profile.run.id), "两次推进必须仍在同一把远征上。");
        Assert.That(catchUp.Profile.daily.day.dropRandom, Is.EqualTo(online.Profile.daily.day.dropRandom),
            "掉落流游标必须逐拍同步。");
        Assert.That(catchUp.Profile.run.bag, Is.EqualTo(online.Profile.run.bag),
            "同一存档同一序列两次推进的背包必须一致。");
        Assert.That(catchUp.Profile.coinBalance, Is.EqualTo(online.Profile.coinBalance));
        Assert.That(catchUp.Profile.daily.day.warehouse, Is.EquivalentTo(online.Profile.daily.day.warehouse));
    }

    [Test]
    public void SameSeedForcedKillsDropTheSameSequence()
    {
        game.FinishTutorial(Morning);
        store.Save(game.Profile);

        var first = new ExpeditionGame(store.Load(), rules);
        var second = new ExpeditionGame(store.Load(), rules);
        var firstKills = new List<string>();
        var secondKills = new List<string>();

        for (int i = 1; i <= 4; i++)
        {
            firstKills.AddRange(ForceOneSecondKills(first, Morning.AddSeconds(i)));
            secondKills.AddRange(ForceOneSecondKills(second, Morning.AddSeconds(i)));
        }

        Assert.That(firstKills, Is.Not.Empty, "前置条件：4 个节拍内必须至少击杀一次。");
        Assert.That(secondKills, Is.EqualTo(firstKills), "同存档同序列的击杀掉落串必须逐条一致。");
        Assert.That(second.Profile.run.bag, Is.EqualTo(first.Profile.run.bag));
    }

    /// <summary>把下一击压成必杀，再推进 1 秒，返回这段时间内所有 <c>EnemyKilled.Detail</c>。</summary>
    private static List<string> ForceOneSecondKills(ExpeditionGame target, DateTimeOffset at)
    {
        var run = target.Profile.run;
        run.enemyHealth = 1;
        run.untilPlayer = 0.1;
        run.untilEnemy = 10;
        target.AdvanceDaily(at);

        var events = new List<CombatEvent>();
        target.CopyCombatEventsAfter(0, events);
        return events.Where(e => e.Type == CombatEventType.EnemyKilled).Select(e => e.Detail).ToList();
    }

    [Test]
    public void TutorialModeIsUnaffectedByDropPools()
    {
        rules.daily.drop.baseChancePercent = 100;
        rules.daily.drop.chancePerDepthPercent = 0;
        Assert.That(game.Enter(), Is.True);
        var run = game.Profile.run;
        run.enemyHealth = 1;
        run.untilPlayer = 0.25;
        run.untilEnemy = 1;
        game.Advance(0.25);

        var kill = FirstKill();
        Assert.That(kill.Detail, Does.Contain(rules.rooms[0].drop + "×"),
            "教程局保持扩展前的单件掉落，不受 pools 影响。");
    }

    private static uint NextRandom(uint state)
    {
        uint x = state;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        return x;
    }
}
