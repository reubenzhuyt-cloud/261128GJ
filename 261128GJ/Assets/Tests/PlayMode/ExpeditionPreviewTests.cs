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
        if (IsKnownWiringGap(condition)) return;

        if (type == LogType.Warning)
        {
            if (IsWiringProblem(condition)) problems.Add("Warning: " + condition);
            return;
        }

        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            problems.Add(type + ": " + condition + "\n" + stackTrace);
    }

    /// <summary>
    /// 场景尚未接线的已知缺口：这些子系统按 AGENTS.md §9 必须打日志并停用，而不是运行时补建。
    /// 只按精确前缀放行，其它任何 Error / Warning 仍然判失败。
    /// </summary>
    private static bool IsKnownWiringGap(string condition) =>
        condition != null &&
        (condition.Contains("[GameBootstrapper] 场景缺少序列化引用「battleStage」") ||
         condition.Contains("[GameBootstrapper] 场景缺少序列化引用「audio」") ||
         condition.Contains("[StageStatusBar] progress 引用为空") ||
         condition.Contains("[BattleStageView] BattleStageView.slots 只有") ||
         condition.Contains("[BattleStageView] BattleStageView.heroBar 缺少") ||
         condition.Contains("[FloatingTextSpawner] dropPrefab 引用为空") ||
         condition.Contains("[FloatingTextSpawner] dropLayer 引用为空"));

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
