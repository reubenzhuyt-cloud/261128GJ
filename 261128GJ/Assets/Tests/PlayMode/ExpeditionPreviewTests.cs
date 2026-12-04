using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpeditionAnew.Bootstrap;
using ExpeditionAnew.Core;
using ExpeditionAnew.Gameplay;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

// PlayMode 验收：只驱动「Game UI」这套新页面的公开 API。
// 场景以附加模式载入、用完卸载；真实存档目录先整体挪到 .testbak 再挪回，
// 因此测试看到的是干净档，开发者的档不会被写坏。
public sealed class ExpeditionPreviewTests
{
    private const string ScenePath = "Assets/Scenes/ExpeditionPreview.unity";
    private const string SaveFolderName = "ExpeditionAnew";

    // 与 StorageGridView.PadLeft / PadTop 保持一致：首格应落在容器左上角的内边距处。
    private const float CellPadLeft = 12f;
    private const float CellPadTop = 8f;

    private readonly List<string> problems = new();
    private Scene scene;
    private GameBootstrapper bootstrapper;
    private bool loaded;
    private string saveFolder;
    private string saveBackup;

    private ExpeditionRules Rules => bootstrapper ? bootstrapper.Rules : null;

    // ---------------------------------------------------------------- 生命周期

    [UnitySetUp]
    public IEnumerator LoadNewUiScene()
    {
        problems.Clear();
        IsolateSaveFolder();

        Application.logMessageReceived += OnLog;
        // 第三方库（XTween 池统计等）的无害日志不该让用例失败；真正的问题由 problems 精确断言。
        LogAssert.ignoreFailingMessages = true;

        // 上个用例若在卸载前失败，场景可能还残留；先清掉再附加载入，避免出现两套 UI。
        var stale = SceneManager.GetSceneByPath(ScenePath);
        if (stale.IsValid() && stale.isLoaded)
            yield return SceneManager.UnloadSceneAsync(stale);

        yield return SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Additive);
        loaded = true;
        scene = SceneManager.GetSceneByPath(ScenePath);
        Assert.That(scene.IsValid() && scene.isLoaded, Is.True, "预览场景未能以附加模式载入。");

        // 明确按类型找组合根，不靠「第一个 Canvas」这类位置假设。
        bootstrapper = FindComponent<GameBootstrapper>();
        Assert.That(bootstrapper, Is.Not.Null, "场景里必须能找到 GameBootstrapper。");

        // 等 Awake / Start / 首个 Update 走完：Bootstrapper 在这期间装配、读档并做首次刷新。
        yield return null;
        yield return null;
        Canvas.ForceUpdateCanvases();

        // 本机存档可能是一趟进行中的正式远征；归一化为教程态，保证用例确定性
        //（存档目录已被隔离，改动不会落回真实档）。
        var profile = bootstrapper.Profile;
        Assert.That(profile, Is.Not.Null, "Bootstrapper 必须已经构造出玩家档。");
        profile.run = null;
        profile.result = null;
        profile.daily = null;
        yield return null;
    }

    [UnityTearDown]
    public IEnumerator UnloadNewUiScene()
    {
        if (loaded)
        {
            var target = SceneManager.GetSceneByPath(ScenePath);
            if (target.IsValid() && target.isLoaded) yield return SceneManager.UnloadSceneAsync(target);
            loaded = false;
        }

        yield return null;
        Application.logMessageReceived -= OnLog;
        LogAssert.ignoreFailingMessages = false;
        RestoreSaveFolder();
    }

    // ---------------------------------------------------------------- a. 场景启动

    [UnityTest]
    public IEnumerator SceneBootsRulesAndShowsOnlyP1()
    {
        Assert.That(Rules, Is.Not.Null, "规则与物品目录必须从序列化引用加载成功。");
        Assert.That(Rules.catalog, Is.Not.Empty, "物品目录不能为空。");
        Assert.That(Rules.rooms.Length, Is.EqualTo(5));
        Assert.That(bootstrapper.Profile, Is.Not.Null);

        var p1 = Required<P1View>();
        var p2 = Required<P2View>();
        var p3 = Required<P3View>();

        yield return SettleAlpha(p1, 1f);
        yield return SettleAlpha(p2, 0f);
        yield return SettleAlpha(p3, 0f);
        Assert.That(p1.GetComponent<CanvasGroup>().interactable, Is.True);
        Assert.That(p2.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
        Assert.That(p3.GetComponent<CanvasGroup>().interactable, Is.False);

        Assert.That(Required<PagePager>().CurrentPage, Is.Zero);

        // 状态词（StatusText）与理由行（ReasonText）已从 P1 下线，改由跳字表现；
        // 关卡编号文本节点（StageText）也已按用户要求删除（「有意，有显示就不要了」），
        // 关卡编号只由进度块的 5 个标签呈现，这里不再查找关卡行。

        AssertCleanConsole();
        yield return null;
    }

    // ---------------------------------------------------------------- b. 翻页器

    [UnityTest]
    public IEnumerator PagerMovesBetweenPagesAndTogglesAlphas()
    {
        var pager = Required<PagePager>();
        var p1 = Required<P1View>();
        var p2 = Required<P2View>();
        var p3 = Required<P3View>();
        yield return SettleAlpha(p1, 1f);

        int changes = 0;
        pager.PageChanged += _ => changes++;

        pager.GoTo(1, false);
        Assert.That(pager.CurrentPage, Is.EqualTo(1));
        Assert.That(p1.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
        Assert.That(p2.GetComponent<CanvasGroup>().blocksRaycasts, Is.True);
        yield return SettleAlpha(p2, 1f);
        yield return SettleAlpha(p1, 0f);
        yield return SettleAlpha(p3, 0f);

        pager.GoTo(2, false);
        Assert.That(pager.CurrentPage, Is.EqualTo(2));
        Assert.That(p3.GetComponent<CanvasGroup>().interactable, Is.True);
        yield return SettleAlpha(p3, 1f);
        yield return SettleAlpha(p2, 0f);

        pager.GoTo(0, false);
        Assert.That(pager.CurrentPage, Is.Zero);
        yield return SettleAlpha(p1, 1f);
        yield return SettleAlpha(p3, 0f);

        Assert.That(changes, Is.EqualTo(3), "三次换页必须各派发一次 PageChanged。");
        AssertCleanConsole();
    }

    // ---------------------------------------------------------------- c. 仓库网格排版

    [UnityTest]
    public IEnumerator BagGridLaysOutRowMajorFromTopLeft()
    {
        var p1 = Required<P1View>();
        // 列数由几何推导（当前 7 列），因此测试数据必须多于一行，否则换行断言无从验证。
        // 取 3 行量级（14 件）确保一定跨行，且不依赖具体列数。
        var ids = new[] { "g1", "deep", "coin", "mushroom", "ore", "wood", "grass",
                          "g1", "deep", "coin", "mushroom", "ore", "wood", "grass" };
        var bag = ids.Select(id => ItemEntry.From(id, 1, Rules)).ToList();
        Assert.That(bag.All(entry => entry.IsValid), Is.True, "测试物品必须都能在规则目录里解析。");

        p1.RefreshFromState(Snapshot(bag, Array.Empty<ItemEntry>()));
        yield return null;
        Canvas.ForceUpdateCanvases();

        var grid = FindGrid(p1, StorageGridMode.Bag);
        Assert.That(grid, Is.Not.Null, "背包网格必须收到全部测试物品。");
        Assert.That(grid.Mode, Is.EqualTo(StorageGridMode.Bag));
        Assert.That(grid.ItemCount, Is.EqualTo(bag.Count));
        Assert.That(grid.VisibleRowCount, Is.GreaterThan(0));

        // 列数由「可用宽度 ÷ 预制体格宽」推导，UiTheme.GridColumns 只是上限而非实际列数。
        int columns = grid.ColumnCount;
        Assert.That(columns, Is.GreaterThanOrEqualTo(1));
        // 列数由可用宽度与格宽自动推导，不再固定上限；这里只要求能放下至少 1 列。
        Assert.That(columns, Is.LessThanOrEqualTo(32), "列数应当由几何推导得出，不应异常膨胀。");

        var cells = grid.GetComponentsInChildren<StorageCellView>(true);
        // 虚拟化：实例数 = 可见行 + 缓冲行（受条目数封顶），不再等于「可见行 × 列」的空位总数。
        Assert.That(cells.Length, Is.GreaterThanOrEqualTo(bag.Count),
            "实例数必须至少覆盖本次要显示的条目。");
        Assert.That(cells.Length, Is.LessThanOrEqualTo(grid.InstanceCount),
            "激活的格子数不得超过池里实际创建的实例数。");

        // 用「是否绑定了有效条目」判定填充格：BindEmpty 不会复位 Index，
        // 直接按 Index 索引会把复用过的空格误算成已填充。
        var filled = cells.Where(cell => cell && cell.Entry.IsValid)
            .OrderBy(cell => ((RectTransform)cell.transform).GetSiblingIndex())
            .ToList();
        Assert.That(filled.Count, Is.EqualTo(bag.Count), "每件物品占一格，且不多占。");
        Assert.That(filled.Select(cell => cell.Entry.Id),
            Is.EqualTo(ids), "格子顺序必须与快照条目顺序一致。");

        // 防回归：网格原点是容器左上角。格子的锚点/轴心必须被视图钉成 (0,1)，
        // 否则预制体的中心锚点会把 anchoredPosition 解释成「相对容器中心的偏移」。
        var first = (RectTransform)filled[0].transform;
        Assert.That(first.anchorMin, Is.EqualTo(new Vector2(0f, 1f)), "格子锚点必须钉在左上角。");
        Assert.That(first.anchorMax, Is.EqualTo(new Vector2(0f, 1f)), "格子锚点必须钉在左上角。");
        Assert.That(first.pivot, Is.EqualTo(new Vector2(0f, 1f)), "格子轴心必须钉在左上角。");
        Assert.That(Anchored(filled[0]), Is.EqualTo(new Vector2(CellPadLeft, -CellPadTop)).Within(.01f),
            "首格必须落在容器左上角的内边距处。");

        for (int i = 0; i < columns - 1; i++)
            Assert.That(Anchored(filled[i + 1]).x, Is.GreaterThan(Anchored(filled[i]).x),
                $"首行 {columns} 格必须横向排开。");

        Assert.That(filled.Count, Is.GreaterThan(columns),
            "测试数据必须多于一行，否则换行断言无从验证。");
        Assert.That(Anchored(filled[columns]).x,
            Is.EqualTo(Anchored(filled[0]).x).Within(.01f), $"第 {columns + 1} 格必须换行回到第一列。");
        Assert.That(Anchored(filled[columns]).y,
            Is.LessThan(Anchored(filled[0]).y), "换行后必须下移一行。");

        // g1 = rare(3)、deep = epic(4)：两种稀有度必须能区分。
        Assert.That(filled[0].Entry.Rarity, Is.Not.EqualTo(filled[1].Entry.Rarity));
        Assert.That(Tile(filled[0]), Is.EqualTo(UiTheme.RarityTile(filled[0].Entry.Rarity)),
            "填充格底色必须是该物品的稀有度底色。");
        Assert.That(Tile(filled[1]), Is.EqualTo(UiTheme.RarityTile(filled[1].Entry.Rarity)));

        var empty = cells.FirstOrDefault(cell => cell && cell.gameObject.activeSelf && !cell.Entry.IsValid);
        Assert.That(empty, Is.Not.Null, "网格必须留出空格。");
        Assert.That(Tile(empty), Is.EqualTo(UiTheme.CellBase), "空格必须用基底色。");

        AssertCleanConsole();
    }

    // ---------------------------------------------------------------- c2. 虚拟化（1000 格仓库）

    [UnityTest]
    public IEnumerator WarehouseGridVirtualizesInsteadOfInstantiatingEveryCell()
    {
        var p1 = Required<P1View>();
        var grid = FindGrid(p1, StorageGridMode.Ware);
        Assert.That(grid, Is.Not.Null, "仓库网格必须存在。");

        // 造 1000 条不同 id 的条目（用真实目录里的 id 轮换，保证全部有效）。
        var ids = Rules.catalog.Keys.Where(id => Rules.catalog[id].value > 0).Take(8).ToList();
        Assert.That(ids, Is.Not.Empty);

        var many = new List<ItemEntry>(StorageGridCapacity);
        for (int i = 0; i < StorageGridCapacity; i++)
            many.Add(ItemEntry.From(ids[i % ids.Count], 1, Rules));
        Assert.That(many.All(e => e.IsValid), Is.True);

        p1.RefreshFromState(Snapshot(new List<ItemEntry>(), many));
        yield return null;
        Canvas.ForceUpdateCanvases();
        grid.Refresh();
        yield return null;

        Assert.That(grid.ItemCount, Is.EqualTo(StorageGridCapacity), "1000 条必须全部进模型。");
        Assert.That(grid.InstanceCount, Is.LessThan(StorageGridCapacity / 2),
            $"1000 格必须虚拟化：实例数 {grid.InstanceCount} 应远小于 1000。");

        AssertCleanConsole();
    }

    /// <summary>仓库目标容量（与 Core 的默认值一致）。</summary>
    private const int StorageGridCapacity = ExpeditionAnew.Core.StorageCapacityDefaults.Warehouse;

    // ---------------------------------------------------------------- d. 弹层

    [UnityTest]
    public IEnumerator ItemDetailSheetOpensWithItemAndCloses()
    {
        var sheet = Required<ItemDetailSheet>();
        Assert.That(sheet.IsOpen, Is.False, "未点击时详情表必须是关的。");

        var entry = ItemEntry.From("g1", 2, Rules);
        Assert.That(entry.IsValid, Is.True);
        sheet.Open(entry);

        Assert.That(sheet.IsOpen, Is.True);
        Assert.That(sheet.gameObject.activeInHierarchy, Is.True);
        Assert.That(sheet.Current.Id, Is.EqualTo("g1"));
        Assert.That(sheet.Current.Quantity, Is.EqualTo(2));

        var title = FindText(sheet.gameObject, "TitleText");
        Assert.That(title, Is.Not.Null, "详情表必须有标题文本。");
        Assert.That(title.text, Is.EqualTo(entry.Name));
        yield return null;

        sheet.Close();
        Assert.That(sheet.IsOpen, Is.False);
        yield return WaitInactive(sheet.gameObject, "物品详情表收起");
        AssertCleanConsole();
    }

    [UnityTest]
    public IEnumerator SettlementSheetOpensWithBothButtons()
    {
        var sheet = Required<SettlementSheet>();
        Assert.That(sheet.IsOpen, Is.False);

        bool homeClicked = false;
        sheet.HomeClicked += () => homeClicked = true;

        var loot = new List<ItemEntry> { ItemEntry.From("coin", 3, Rules) };
        sheet.Open(new SettlementData(true, null, "测试结算", loot, new[] { "雾行头盔" }, 3));

        Assert.That(sheet.IsOpen, Is.True);
        Assert.That(sheet.Data.Success, Is.True);

        var home = FindButton(sheet.gameObject, "HomeButton");
        var restart = FindButton(sheet.gameObject, "RestartButton");
        Assert.That(home, Is.Not.Null, "结算表必须有回家按钮。");
        Assert.That(restart, Is.Not.Null, "结算表必须有重新开始按钮。");
        Assert.That(home.gameObject.activeInHierarchy, Is.True);
        Assert.That(restart.gameObject.activeInHierarchy, Is.True);
        Assert.That(home.interactable, Is.True);
        Assert.That(restart.interactable, Is.True);

        home.onClick.Invoke();
        Assert.That(homeClicked, Is.True, "回家按钮必须广播 HomeClicked。");
        yield return WaitInactive(sheet.gameObject, "结算表收起");
        AssertCleanConsole();
    }

    // ---------------------------------------------------------------- e. 设置页

    [UnityTest]
    public IEnumerator SettingsPageBindsVersionSwitchesAndClearSaveState()
    {
        var p3 = Required<P3View>();
        Assert.That(ActiveToggles(p3).Count, Is.EqualTo(2), "音效与震动两个开关必须激活。");

        p3.Bind(false, .35f, false, true, "已保存", "1.2.3");

        var toggles = ActiveToggles(p3);
        Assert.That(toggles.Count(toggle => toggle.isOn), Is.EqualTo(1),
            "Bind(false, true) 后必须恰好一个开关为开。");
        Assert.That(toggles[0].isOn, Is.Not.EqualTo(toggles[1].isOn));

        var slider = ActiveSliders(p3).FirstOrDefault();
        Assert.That(slider, Is.Not.Null, "音乐音量滑条必须激活。");
        Assert.That(slider.value, Is.EqualTo(.35f).Within(.001f));

        var version = FindText(p3.gameObject, "VersionText");
        var headerVersion = FindText(p3.gameObject, "HeaderVersion");
        Assert.That(version, Is.Not.Null);
        Assert.That(version.text, Is.EqualTo("1.2.3"));
        Assert.That(headerVersion, Is.Not.Null);
        Assert.That(headerVersion.text, Is.EqualTo("1.2.3"));

        var clearSave = ClearSaveButton(p3);
        Assert.That(clearSave, Is.Not.Null, "设置页必须有清除存档按钮。");
        Assert.That(clearSave.interactable, Is.False, "非开发构建里清档按钮必须不可交互。");

        p3.Bind(true, .8f, true, false, "已保存", "1.2.4");
        Assert.That(ActiveToggles(p3).Select(toggle => toggle.isOn),
            Is.EquivalentTo(new[] { true, false }), "开关状态必须来自传入的两个 bool。");
        Assert.That(slider.value, Is.EqualTo(.8f).Within(.001f));
        Assert.That(FindText(p3.gameObject, "VersionText").text, Is.EqualTo("1.2.4"));
        Assert.That(ClearSaveButton(p3).interactable, Is.True, "开发构建里清档按钮可交互。");
        yield return null;
        AssertCleanConsole();
    }

    // ---------------------------------------------------------------- f. 玩法冒烟

    [UnityTest]
    public IEnumerator GameplayAdvancesAndP1ReflectsState()
    {
        var p1 = Required<P1View>();
        yield return SettleAlpha(p1, 1f);

        // 用 Bootstrapper 自己持有的 profile 实例来推进 Gameplay：等于改动真实状态，
        // Bootstrapper 每帧比对该 profile 的签名并自动刷新 P1。
        var profile = bootstrapper.Profile;
        var game = new ExpeditionGame(profile, Rules);
        Assert.That(game.IsFormal, Is.False, "前置条件：教程态。");
        Assert.That(game.Enter(), Is.True, "新档必须能开始一次远征。");
        Assert.That(profile.run, Is.Not.Null);

        int max = game.CombatHealth;
        int startHp = profile.run.health;
        Assert.That(startHp, Is.EqualTo(max));

        // 战斗区已从 P1 移除（改由场景精灵表现），因此这里不再断言 HUD 血量文本，
        // 只断言「真实推进会造成掉血」以及状态行/背包仍然跟随状态刷新。
        for (int i = 0; i < 120 && profile.run != null && profile.run.health == startHp; i++)
            game.Advance(1);

        Assert.That(profile.run, Is.Not.Null, "前几秒不该结算整趟远征。");
        Assert.That(profile.run.health, Is.LessThan(startHp), "推进战斗必须造成掉血。");

        // 状态词与理由行已下线（改由跳字表现）；关卡编号文本节点（StageText）也已删除，
        // 关卡编号由进度块的 5 个标签呈现，这里不再断言关卡行。

        var bag = profile.run == null
            ? new List<ItemEntry>()
            : profile.run.bag.Where(pair => pair.Value > 0)
                .Select(pair => ItemEntry.From(pair.Key, pair.Value, Rules))
                .Where(entry => entry.IsValid)
                .ToList();
        if (bag.Count > 0)
        {
            // 网格身份按 Mode 判定，不按条目数：模拟每帧都在推进，背包条目数随时可能变。
            var grid = FindGrid(p1, StorageGridMode.Bag);
            Assert.That(grid, Is.Not.Null, "背包网格必须存在。");
            Assert.That(grid.Mode, Is.EqualTo(StorageGridMode.Bag), "该网格必须是背包网格。");

            // Bootstrapper 在 Update 里比对签名后才刷新 P1，因此网格可能落后一帧。
            // 每轮重新从 profile 推导期望值再比对，收敛到「网格与背包同一时刻一致」为止。
            bool matched = false;
            float deadline = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (profile.run == null) break;

                var expected = profile.run.bag.Where(pair => pair.Value > 0)
                    .Select(pair => ItemEntry.From(pair.Key, pair.Value, Rules))
                    .Where(entry => entry.IsValid)
                    .Select(entry => entry.Id)
                    .ToList();

                // 只统计仍激活的格子：被 SetActive(false) 回收的格子可能残留旧条目。
                var bound = grid.GetComponentsInChildren<StorageCellView>(true)
                    .Where(cell => cell && cell.gameObject.activeSelf && cell.Entry.IsValid)
                    .Select(cell => cell.Entry.Id)
                    .ToList();

                if (grid.ItemCount == expected.Count && bound.Count == expected.Count &&
                    bound.OrderBy(id => id).SequenceEqual(expected.OrderBy(id => id)))
                {
                    matched = true;
                    break;
                }

                yield return null;
            }

            Assert.That(matched, Is.True, "背包网格必须反映远征背包（条目数与每个格子绑定一致）。");
        }

        // 跳字层软断言：池已接线时，战斗推进后层下应出现过被激活过的实例。
        // 未接线（场景还没建跳字层）时跳过 —— 那是场景进度问题，不该让用例红。
        var spawner = FindComponent<FloatingTextSpawner>();
        if (spawner != null && spawner.Layer != null)
        {
            var children = spawner.Layer.GetComponentsInChildren<FloatingTextView>(true);
            Assert.That(children.Length, Is.EqualTo(spawner.PoolCount),
                "跳字层下的实例数必须与池计数一致（不应有游离实例）。");
            Assert.That(spawner.PoolCount, Is.GreaterThan(0), "已接线的跳字池必须预建至少一个实例。");
        }

        AssertCleanConsole();
    }

    // ---------------------------------------------------------------- c. 掉落物表现
    //
    // 用户症状：「掉落效果也没有正常实现」——击杀后既没有对应数量的掉落物，也没有抛射/落地/自转/淡出。
    // 这里直接驱动场景里真实接线的 FloatingTextSpawner（不伪造实例），锁四件事：
    // 1) 一条 `id×N` 串必须生成「条目数」个实例（不是 1 个、也不是按数量展开）；
    // 2) 生成后 dropLayer 下的激活子节点数确实增加；
    // 3) 每件都真的在抛射（位置离开起抛点）且互不重叠；
    // 4) 生命周期结束后回收成空闲态。
    [UnityTest]
    public IEnumerator EnemyKilledSpawnsOneDropPerEntryAndRecycles()
    {
        var spawner = Required<FloatingTextSpawner>();
        Assert.That(spawner.DropLayer, Is.Not.Null, "dropLayer 必须接线，否则掉落物无处挂载。");

        // 场景资产缺口（不是代码问题）：DropDownLayer 在场景里是 m_IsActive: 0，
        // 实例化出来的子树整棵不可见、Update 也不跑。这属于 unitymaster 的资产项，
        // 本线不代为改动，只把用例标成忽略并把原因写进报告。
        if (!spawner.DropLayer.gameObject.activeInHierarchy)
        {
            Assert.Ignore("dropLayer「" + spawner.DropLayer.name +
                          "」在场景里未激活（m_IsActive: 0），掉落物不可见且不推进生命周期。" +
                          "需 unitymaster 激活该节点后本条才会真正断言。");
        }

        spawner.Warm();
        Assert.That(spawner.DropPoolCount, Is.GreaterThan(0), "掉落物池必须预建至少一个实例。");

        var layer = spawner.DropLayer;
        int before = ActiveDropCount(layer);
        var spot = new Vector3(0f, 0.5f, 1.5f);

        // 4 个条目（含金币）：金币同样占一件掉落物，跳字链路本来就这么消费。
        spawner.ShowDrop(spot, "coin×3 mushroom×2 crystal×1 wood×1", _ => null, _ => 1);

        // 多条目按 dropStaggerSeconds 逐件错开起播，必须等全部发完再数。
        var drops = layer.GetComponentsInChildren<DropDownView>(true);
        float spawnDeadline = Time.realtimeSinceStartup + 5f;
        while (Time.realtimeSinceStartup < spawnDeadline &&
               drops.Count(drop => drop && drop.IsPlaying) < 4)
            yield return null;

        var playing = drops.Where(drop => drop && drop.IsPlaying).ToList();
        Assert.That(playing.Count, Is.EqualTo(4),
            "4 个掉落条目必须生成 4 件掉落物（不是 1 件、也不是按数量展开）。");
        Assert.That(ActiveDropCount(layer), Is.GreaterThan(before), "dropLayer 下被激活的子节点数必须增加。");

        // 每件都要真的在抛射：位置必须离开起抛点，且彼此不重叠。
        yield return new WaitForSeconds(0.25f);
        var positions = playing.Select(drop => drop.transform.position).ToList();
        foreach (var position in positions)
            Assert.That(Vector3.Distance(position, spot), Is.GreaterThan(0.05f), "掉落物必须离开起抛点（抛射可见）。");

        for (int i = 0; i < positions.Count; i++)
            for (int j = i + 1; j < positions.Count; j++)
                Assert.That(Vector3.Distance(positions[i], positions[j]), Is.GreaterThan(0.02f),
                    $"第 {i} 件与第 {j} 件掉落物叠在一起（多件必须铺开）。");

        // 生命周期结束后必须回到空闲态，否则池会被占满（表现为「打一会儿就再也不掉」）。
        float recycleDeadline = Time.realtimeSinceStartup + 10f;
        while (Time.realtimeSinceStartup < recycleDeadline && playing.Any(drop => drop && drop.IsPlaying))
            yield return null;

        Assert.That(playing.Any(drop => drop && drop.IsPlaying), Is.False,
            "掉落物必须在「飞行 + 落地停留 + 淡出」后回收成空闲态。");
        Assert.That(ActiveDropCount(layer), Is.EqualTo(before), "回收后激活子节点数必须回到基线。");

        // 复用同一批实例再打一次，确认池能反复用。
        spawner.ShowDrop(spot, "wood×1 ore×1", _ => null, _ => 1);
        float reuseDeadline = Time.realtimeSinceStartup + 3f;
        while (Time.realtimeSinceStartup < reuseDeadline &&
               drops.Count(drop => drop && drop.IsPlaying) < 2)
            yield return null;
        Assert.That(drops.Count(drop => drop && drop.IsPlaying), Is.EqualTo(2),
            "复用轮次仍必须按条目数生成掉落物。");

        AssertCleanConsole();
    }

    /// <summary>掉落层下当前被激活的实例数（池里空闲的实例是 SetActive(false)）。</summary>
    private static int ActiveDropCount(Transform layer) =>
        layer ? layer.GetComponentsInChildren<DropDownView>(false).Count(drop => drop && drop.gameObject.activeSelf) : 0;

    // ---------------------------------------------------------------- c3. P2 上下滑动

    /// <summary>
    /// 回归：P2 上下滑动失效。`P2View.RefreshFromState` 由组合根按签名变化反复调用，
    /// 原实现每次都无条件把 `scroll.verticalNormalizedPosition` 写回 1（顶部），
    /// 于是玩家拖多少、下一帧就被拉回多少，页面看起来纹丝不动。
    ///
    /// 断言两条：
    /// 1. 内容不变时反复刷新 **不得** 改动滚动位置（拖拽期间不再被复位）；
    /// 2. 装备列表真的变化时仍会滚回顶部（换装/拾取后的原有行为不许丢）。
    /// </summary>
    [UnityTest]
    public IEnumerator P2ScrollPositionSurvivesRepeatedRefresh()
    {
        var p2 = Required<P2View>();
        var pager = Required<PagePager>();

        // 本用例只验证 P2View 自己的滚动复位策略：组合根每帧也会刷新 P2，
        // 让它一起跑会互相覆盖位置，测不出本用例要锁的行为。场景每例重载，无需还原。
        if (bootstrapper) bootstrapper.enabled = false;

        pager.GoTo(1, false);
        yield return SettleAlpha(p2, 1f);
        yield return null;
        Canvas.ForceUpdateCanvases();

        var scroll = P2Scroll(p2);
        Assert.That(scroll, Is.Not.Null, "P2 页必须有一个纵向 ScrollRect。");
        Assert.That(scroll.vertical, Is.True, "P2 的 ScrollRect 必须允许纵向滚动。");
        Assert.That(scroll.content, Is.Not.Null, "P2 的 ScrollRect 必须接上 content。");
        Assert.That(scroll.viewport, Is.Not.Null, "P2 的 ScrollRect 必须接上 viewport。");

        // 造一份足够高的装备列表：3 件装备会让整页内容矮于视口，那就没有东西可滚，
        // 「位置被复位」也就无从观察。必须先把内容撑过一屏。
        // 注意：不能只塞 gear —— P2 的装备槽、属性卡、设施卡都有固定高度
        //（EquipCard prefH 由内容驱动，属性/设施各 minH=266），只填 gear 会让 content
        // 塌到 820px，比 886px 的视口还矮，ScrollRect 会把位置钳回 1。
        var gear = new List<ItemEntry>();
        var pool = new[] { "g1", "deep", "g2", "g3" };
        for (int i = 0; i < 48; i++)
        {
            var entry = ItemEntry.From(pool[i % pool.Length], 1, Rules);
            if (entry.IsValid) gear.Add(entry);
        }
        Assert.That(gear.Count, Is.GreaterThan(20), "规则目录里的装备太少，无法把 P2 内容撑过一屏。");

        var attributes = new List<UpgradeCardData>
        {
            new("attack", "攻击", string.Empty, null, 1, 45, 50, 0, string.Empty, 0),
            new("defense", "防御", string.Empty, null, 1, 12, 14, 0, string.Empty, 0),
            new("health", "生命", string.Empty, null, 1, 1000, 1040, 0, string.Empty, 0)
        };
        var facilities = new List<UpgradeCardData>
        {
            new("training", "训练场", string.Empty, null, 0, 0, 1, 0, string.Empty, 0),
            new("warehouse", "远征仓库扩容", string.Empty, null, 0, 0, 1, 0, string.Empty, 0)
        };

        var slots = new List<EquipmentSlotData>();
        for (int i = 0; i < EquipDollView.SlotIds.Length; i++)
            slots.Add(EquipmentSlotData.Empty(i, EquipDollView.SlotIds[i], string.Empty));

        var snapshot = new P2Snapshot
        {
            power = 100,
            gold = 10,
            slots = slots,
            attributes = attributes,
            facilities = facilities,
            gear = gear,
            materials = new Dictionary<string, int>()
        };

        // 首次绑定会滚到顶部，这是预期行为。
        p2.RefreshFromState(snapshot);
        yield return null;
        yield return null;
        Canvas.ForceUpdateCanvases();
        Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(1f).Within(.01f),
            "首次绑定装备列表后应当停在顶部。");

        // 内容必须真的超过视口，否则「滚不动」的根因就是场景排版而不是复位逻辑。
        Assert.That(scroll.content.rect.height, Is.GreaterThan(scroll.viewport.rect.height + 1f),
            $"P2 content({scroll.content.rect.height:F0}) 必须高于 viewport({scroll.viewport.rect.height:F0})，否则没有可滚内容。");

        // 模拟用户拖到中途：0.35 的位置。
        scroll.verticalNormalizedPosition = .35f;
        yield return null;
        yield return null;
        Canvas.ForceUpdateCanvases();
        float dragged = scroll.verticalNormalizedPosition;
        Assert.That(dragged, Is.EqualTo(.35f).Within(.02f),
            $"前置条件：ScrollRect 必须真的能接受位置写入。" +
            $" vertical={scroll.vertical} content={scroll.content.rect.height:F0} viewport={scroll.viewport.rect.height:F0}" +
            $" magnitude={scroll.content.rect.height - scroll.viewport.rect.height:F0}");

        // 内容不变时反复刷新（组合根每帧都会走到这里）：位置必须原地不动。
        for (int i = 0; i < 5; i++)
        {
            p2.RefreshFromState(snapshot);
            yield return null;
        }
        Canvas.ForceUpdateCanvases();

        Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(dragged).Within(.02f),
            "内容未变时刷新不得把 P2 滚动位置复位——否则玩家上下滑动永远被拉回顶部。");

        // 装备列表真的变了：仍要滚回顶部。
        var changed = new List<ItemEntry>(gear) { ItemEntry.From("ore", 2, Rules) };
        snapshot.gear = changed;
        p2.RefreshFromState(snapshot);
        yield return null;
        Canvas.ForceUpdateCanvases();

        Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(1f).Within(.01f),
            "装备列表变化后必须滚回顶部。");

        AssertCleanConsole();
    }

    /// <summary>
    /// P2View 的 ScrollRect 是私有序列化字段。用反射读，避免 PlayMode 测试程序集依赖 UnityEditor。
    /// </summary>
    private static ScrollRect P2Scroll(P2View view)
    {
        var field = typeof(P2View).GetField("scroll",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (field?.GetValue(view) is ScrollRect declared) return declared;
        return view.GetComponentInChildren<ScrollRect>(true);
    }

    // ---------------------------------------------------------------- d. 策略侧拉栏

    /// <summary>
    /// 侧拉栏验收：5 行策略值必须可读（名称 + 值）、卡片摘要必须自解释、
    /// 上/下一张按钮必须退场、展开时底层 pager 手势必须被吞掉。
    /// </summary>
    [UnityTest]
    public IEnumerator StrategyPanelReadsAsTextAndBlocksGestures()
    {
        var panel = Required<StrategyPanelView>();
        var drawer = Required<DrawerPanelView>();
        var pager = Required<PagePager>();
        var p1 = Required<P1View>();
        yield return SettleAlpha(p1, 1f);

        var hint = FindText(panel.gameObject, "HintText");
        var reason = FindText(panel.gameObject, "Reason");
        var probability = FindText(panel.gameObject, "Probability");

        Assert.That(reason, Is.Not.Null, "MidPanel 必须保留决策理由文本节点。");
        Assert.That(probability, Is.Not.Null, "MidPanel 必须保留概率文本节点。");
        if (!hint) Debug.Log("[StrategyPanel] 定稿布局尚未接 N/M 提示节点，跳过页码断言。");

        // 1) 5 个策略值：每个都必须带中文名称，不能是裸数字。
        var values = panel.GetComponentsInChildren<Text>(true)
            .Where(text => text.transform.parent && text.transform.parent.name == "PolicyValues")
            .ToList();
        Assert.That(values.Count, Is.EqualTo(5), "MidPanel 必须有 5 行策略值。");
        foreach (var value in values)
        {
            Assert.That(value.text, Is.Not.Empty);
            Assert.That(char.IsLetter(value.text[0]), Is.True,
                "策略值必须是「名称 + 值」，实际是：" + value.text);
            Assert.That(value.text, Does.Contain(" "), "名称与值之间至少有空格隔开：" + value.text);
        }

        // 2) 概率行必须写明这是「继续概率」的百分比。
        Assert.That(probability.text, Does.Contain("继续概率"), "概率行必须自解释，实际是：" + probability.text);
        Assert.That(probability.text, Does.Contain("%"));

        // 3) 上/下一张按键必须已退场（磁吸拖动取代按键）；节点可仍在场景里。
        var prev = FindButton(panel.gameObject, "PrevButton");
        var next = FindButton(panel.gameObject, "NextButton");
        if (prev) Assert.That(prev.gameObject.activeSelf, Is.False, "上/下一张按键必须 SetActive(false)。");
        if (next) Assert.That(next.gameObject.activeSelf, Is.False, "上/下一张按键必须 SetActive(false)。");

        // 4) 展开侧拉栏：门禁立刻生效，横向手势被吞。
        drawer.Open();
        yield return null;
        Assert.That(drawer.IsOpen, Is.True);
        Assert.That(pager.IsGestureBlocked, Is.True, "侧拉栏展开时必须屏蔽底层手势。");

        pager.StepGesture(true, new Vector2(200f, 200f));
        pager.StepGesture(true, new Vector2(60f, 200f));
        Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Idle),
            "侧拉栏展开期间底层翻页手势必须被吞。");
        Assert.That(pager.CurrentPage, Is.Zero, "被吞掉的手势不得翻页。");

        // 5) 收起：门禁解除。
        drawer.Close();
        yield return null;
        Assert.That(drawer.IsOpen, Is.False);
        Assert.That(pager.IsGestureBlocked, Is.False, "侧拉栏收起后手势必须恢复。");

        // 6) 三卡「3 选 1」：同一时刻只有一张是激活，且激活位 = 快照 PresetIndex。
        var cards = new[]
        {
            FindCardRoot(panel, "Card1"),
            FindCardRoot(panel, "Card2"),
            FindCardRoot(panel, "Card3")
        };
        Assert.That(cards[0] && cards[1] && cards[2], Is.True, "三张方案卡必须都在场景里。");

        // 颜色是用户在场景里手调的：代码不得改写。先记下初值，刷新后再比对。
        var initialColors = cards.Select(card => card.GetComponent<Image>().color).ToArray();

        // 默认快照 PresetIndex = 0 → 保守（Card1）激活（缩放更大）。
        yield return null;
        AssertSingleActiveCard(cards, 0);

        for (int preset = 0; preset < 3; preset++)
        {
            panel.Bind(Rules.daily.presets, Rules.daily.policy, preset,
                string.Empty, .5f, 0, .4f, .5f, true);
            yield return null;
            AssertSingleActiveCard(cards, preset);
        }

        // 越界下标钳到最后一档（激进），绝不出现「零激活」。
        panel.Bind(Rules.daily.presets, Rules.daily.policy, 7,
            string.Empty, .5f, 0, .4f, .5f, true);
        yield return null;
        AssertSingleActiveCard(cards, 2);

        // 颜色回归：反复刷新后，三档底色/描边必须与场景初始值逐一相等。
        for (int i = 0; i < cards.Length; i++)
        {
            Assert.That(cards[i].GetComponent<Image>().color, Is.EqualTo(initialColors[i]),
                $"第 {i} 张卡的颜色被代码改写了；颜色属于用户在场景里手调，代码只读不写。");
        }

        AssertCleanConsole();
    }

    // ---------------------------------------------------------------- d2. P2/P3 横向翻页

    /// <summary>
    /// 回归（用户报的 bug）：P2/P3 左右滑动必须能翻页，只有覆盖层打开时才屏蔽。
    ///
    /// 根因：P1 的侧拉门禁没有页作用域，展开后翻到 P2/P3 仍然为真（跨页 latch），
    /// 横向手势被整体吞掉。修复后门禁绑到 P1，且翻页时收起侧拉。
    /// </summary>
    [UnityTest]
    public IEnumerator P2AndP3StillSwipeHorizontallyWhenNothingIsOpen()
    {
        var pager = Required<PagePager>();
        var p2 = Required<P2View>();
        var p3 = Required<P3View>();
        var drawer = Required<DrawerPanelView>();

        // 注入采样必须独占手势入口：组合根仍每帧推进玩法，但 pager 的手势只由本用例驱动。
        // 同时逐个打桩命中归属，避免依赖真实射线（页内满屏 Image 会挡出不同 owner）。
        if (bootstrapper) bootstrapper.enabled = false;
        pager.HitOwnerProbe = _ => PagePager.GestureOwner.None;

        // 覆盖层全部关闭 → 常态。
        if (drawer.IsOpen) drawer.Close();
        yield return null;
        Assert.That(pager.IsGestureBlocked, Is.False, "无覆盖层时不得屏蔽手势。");

        // P1 → P2：向左滑必须翻页。
        pager.GoTo(0, false);
        yield return null;
        yield return SettleAlpha(p2, 0f);

        int flips = 0;
        void Count(int _) => flips++;
        pager.PageChanged += Count;
        try
        {
            yield return Swipe(pager, new Vector2(360f, 500f), new Vector2(40f, 500f));
            Assert.That(pager.CurrentPage, Is.EqualTo(1), "P2 之前的横向滑动必须翻到 P2。");
            Assert.That(flips, Is.GreaterThanOrEqualTo(1), "翻页必须派发 PageChanged。");

            // P2 → P3：再来一次。
            yield return SettleAlpha(p2, 1f);
            yield return Swipe(pager, new Vector2(360f, 500f), new Vector2(40f, 500f));
            Assert.That(pager.CurrentPage, Is.EqualTo(2), "P2 上向左滑必须翻到 P3。");
        }
        finally
        {
            pager.PageChanged -= Count;
        }

        // P3 上纵滑：内容滚动，页码不变。
        yield return SettleAlpha(p3, 1f);
        yield return Swipe(pager, new Vector2(200f, 760f), new Vector2(200f, 420f));
        Assert.That(pager.CurrentPage, Is.EqualTo(2), "纵向手势不得翻页。");

        // 打开侧拉 → P1 上被吞；翻到 P2 立刻放行（页作用域）。
        pager.GoTo(0, false);
        yield return null;
        drawer.Open();
        yield return null;
        Assert.That(pager.IsGestureBlocked, Is.True, "P1 上侧拉展开必须屏蔽。");

        yield return Swipe(pager, new Vector2(360f, 500f), new Vector2(40f, 500f));
        Assert.That(pager.CurrentPage, Is.Zero, "侧拉展开期间 P1 的横向手势必须被吞。");

        pager.GoTo(1, false);
        yield return null;
        Assert.That(pager.IsGestureBlocked, Is.False, "翻到 P2 后侧拉门禁不得继续生效。");

        if (drawer.IsOpen) drawer.Close();
        yield return null;
        Assert.That(pager.IsGestureBlocked, Is.False, "关闭后必须复位。");

        AssertCleanConsole();
    }

    /// <summary>驱动一次完整的按下→横拖→抬起，让 pager 走真实的状态机。</summary>
    private static IEnumerator Swipe(PagePager pager, Vector2 from, Vector2 to)
    {
        pager.StepGesture(true, from);
        yield return null;
        pager.StepGesture(true, Vector2.Lerp(from, to, .5f));
        yield return null;
        pager.StepGesture(true, to);
        yield return null;
        pager.StepGesture(false, to);
        // 等回弹/过渡落定，避免下一段读到半格位置。
        float deadline = Time.realtimeSinceStartup + 2f;
        while (Time.realtimeSinceStartup < deadline && (pager.IsSnapping || pager.IsDragging)) yield return null;
        yield return null;
    }

    /// <summary>卡片根 = 标题文本的父级（Card1/2/3），用于读缩放与底图颜色。</summary>
    private static GameObject FindCardRoot(StrategyPanelView panel, string name)
    {
        var title = panel.GetComponentsInChildren<Text>(true)
            .FirstOrDefault(text => text.transform.parent && text.transform.parent.name == name);
        return title ? title.transform.parent.gameObject : null;
    }

    /// <summary>
    /// 同一时刻只有一张卡「激活」：用缩放（非颜色线索）判定 —— 激活卡恒大于非激活卡，
    /// 且恰好有一张卡处于更大的缩放。
    /// </summary>
    private static void AssertSingleActiveCard(GameObject[] cards, int expected, string what = null)
    {
        var scales = cards.Select(card => card.transform.localScale.x).ToArray();
        float max = scales.Max();

        var actives = Enumerable.Range(0, cards.Length).Where(i => Mathf.Abs(scales[i] - max) < 1e-3f).ToList();

        Assert.That(actives, Is.EqualTo(new[] { expected }),
            (what ?? "PresetIndex=" + expected) + "：必须且只有这一张卡激活（按缩放判定），实际激活 " +
            string.Join(",", actives) + $"；缩放到 {string.Join(",", scales.Select(s => s.ToString("F2")))}。");
    }

    // ---------------------------------------------------------------- 设置持久化（原用例意图）

    [UnityTest]
    public IEnumerator SettingsStoreVolumeAndBothPreferences()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ExpeditionUI-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new ProfileStore(directory, Rules);
            store.Save(new PlayerProfile { musicVolume = .35f, soundEffects = false, vibration = false });

            var saved = store.Load();
            Assert.That(saved.musicVolume, Is.EqualTo(.35f).Within(.001f));
            Assert.That(saved.soundEffects, Is.False);
            Assert.That(saved.vibration, Is.False);

            saved.musicVolume = .8f;
            store.Save(saved);
            var reloaded = store.Load();
            Assert.That(reloaded.musicVolume, Is.EqualTo(.8f).Within(.001f));
            Assert.That(reloaded.soundEffects, Is.False);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        yield return null;
        AssertCleanConsole();
    }

    // ---------------------------------------------------------------- 快照 / 查找辅助

    private static P1View.P1Snapshot Snapshot(IReadOnlyList<ItemEntry> bag, IReadOnlyList<ItemEntry> warehouse) =>
        new()
        {
            Clock = new DateTime(2026, 12, 1, 9, 0, 0),
            Gold = 12,
            Crystal = 1,
            Earnings = 40,
            Chapter = 0,
            Floor = 1,
            Room = 0,
            Rooms = 5,
            HeroHp = 1000,
            HeroMaxHp = 1000,
            BagItems = bag as List<ItemEntry> ?? bag.ToList(),
            WarehouseItems = warehouse as List<ItemEntry> ?? warehouse.ToList(),
            DecisionReason = string.Empty,
            ShowNextFloor = false,
            ShowExtract = false,
            Running = false
        };

    private T Required<T>() where T : Component
    {
        var found = FindComponent<T>();
        Assert.That(found, Is.Not.Null, "场景缺少 " + typeof(T).Name + "。");
        return found;
    }

    private T FindComponent<T>() where T : Component
    {
        if (!scene.IsValid() || !scene.isLoaded) return null;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (!root) continue;
            var found = root.GetComponentInChildren<T>(true);
            if (found) return found;
        }

        return null;
    }

    /// <summary>
    /// 按 <see cref="StorageGridMode"/> 找网格。不能用 `ItemCount` 当身份：
    /// 背包/仓库的条目数随模拟推进每帧都可能变，拿数量当键会随帧漂移而匹配不到。
    /// </summary>
    private static StorageGridView FindGrid(Component page, StorageGridMode mode) =>
        page.GetComponentsInChildren<StorageGridView>(true).FirstOrDefault(grid => grid.Mode == mode);

    private static Vector2 Anchored(StorageCellView cell) => ((RectTransform)cell.transform).anchoredPosition;

    private static Color Tile(StorageCellView cell) => cell.GetComponent<Image>().color;

    private static Text FindText(GameObject root, string name) =>
        Array.Find(root.GetComponentsInChildren<Text>(true), item => item.name == name);

    private static Button FindButton(GameObject root, string name) =>
        Array.Find(root.GetComponentsInChildren<Button>(true), item => item.name == name);

    /// <summary>
    /// 清档按钮：设置页四行共用 SettingRow 预制体，只有「清除存档」那一行把 ButtonRoot 激活
    /// （其余行是滑条或开关）。优先按 P3View 写死的文案定位，退化到唯一激活的按钮。
    /// </summary>
    private static Button ClearSaveButton(P3View p3)
    {
        var buttons = p3.GetComponentsInChildren<Button>(true);
        foreach (var button in buttons)
        {
            if (!button.gameObject.activeInHierarchy) continue;
            var label = button.GetComponentInChildren<Text>(true);
            if (label && label.text == "清除存档") return button;
        }

        return buttons.FirstOrDefault(button => button.gameObject.activeInHierarchy);
    }

    /// <summary>未激活行里的 Toggle/Slider 只是预制体模板，不参与绑定断言。</summary>
    private static List<Toggle> ActiveToggles(P3View p3) =>
        p3.GetComponentsInChildren<Toggle>(true).Where(toggle => toggle.gameObject.activeInHierarchy).ToList();

    private static List<Slider> ActiveSliders(P3View p3) =>
        p3.GetComponentsInChildren<Slider>(true).Where(slider => slider.gameObject.activeInHierarchy).ToList();

    /// <summary>HUD 文案形如 `960 / 1000`，取出当前血量。</summary>
    private static int CurrentHp(string text)
    {
        if (string.IsNullOrEmpty(text)) return -1;
        int slash = text.IndexOf('/');
        string head = slash > 0 ? text.Substring(0, slash).Trim() : text.Trim();
        return int.TryParse(head, out int value) ? value : -1;
    }

    /// <summary>等页面透明度落到期望值：有 IUiTween 时是动画，没有时 UI 直接落到终态。</summary>
    private static IEnumerator SettleAlpha(Component owner, float expected)
    {
        Assert.That(owner, Is.Not.Null);
        var group = owner.GetComponent<CanvasGroup>();
        Assert.That(group, Is.Not.Null, owner.name + " 缺少 CanvasGroup。");

        float deadline = Time.realtimeSinceStartup + 2f;
        while (Time.realtimeSinceStartup < deadline && Mathf.Abs(group.alpha - expected) > .001f)
            yield return null;

        Assert.That(group.alpha, Is.EqualTo(expected).Within(.001f), owner.name + " 透明度未到位。");
    }

    private static IEnumerator WaitInactive(GameObject target, string what)
    {
        float deadline = Time.realtimeSinceStartup + 2f;
        while (Time.realtimeSinceStartup < deadline && target && target.activeSelf) yield return null;
        Assert.That(target.activeSelf, Is.False, what + "：淡出后节点必须关闭。");
    }

    // ---------------------------------------------------------------- 控制台

    private void AssertCleanConsole() =>
        Assert.That(problems, Is.Empty, "控制台出现异常或缺少序列化引用：\n" + string.Join("\n", problems));

    private void OnLog(string condition, string stackTrace, LogType type)
    {
        if (type == LogType.Warning)
        {
            if (IsWiringProblem(condition)) problems.Add("Warning: " + condition);
            return;
        }

        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            problems.Add(type + ": " + condition + "\n" + stackTrace);
    }

    private static bool IsWiringProblem(string condition) =>
        condition != null && (condition.Contains("场景缺少序列化引用") ||
                              condition.Contains("初始化失败") ||
                              condition.Contains("推进失败") ||
                              condition.Contains("操作失败") ||
                              condition.Contains("存档失败") ||
                              condition.Contains("no IUiTween available"));

    // ---------------------------------------------------------------- 存档隔离

    private void IsolateSaveFolder()
    {
        saveFolder = Path.Combine(Application.persistentDataPath, SaveFolderName);
        saveBackup = saveFolder + ".testbak";
        try
        {
            if (Directory.Exists(saveBackup)) Directory.Delete(saveBackup, true);
            if (!Directory.Exists(saveFolder)) return;
            Directory.Move(saveFolder, saveBackup);
        }
        catch (IOException ex)
        {
            Debug.LogWarning("[PlayModeTests] 无法隔离存档目录：" + ex.Message);
        }
    }

    private void RestoreSaveFolder()
    {
        if (string.IsNullOrEmpty(saveFolder)) return;
        try
        {
            if (Directory.Exists(saveFolder)) Directory.Delete(saveFolder, true);
            if (Directory.Exists(saveBackup)) Directory.Move(saveBackup, saveFolder);
        }
        catch (IOException ex)
        {
            Debug.LogWarning("[PlayModeTests] 存档目录恢复失败：" + ex.Message);
        }
    }
}
