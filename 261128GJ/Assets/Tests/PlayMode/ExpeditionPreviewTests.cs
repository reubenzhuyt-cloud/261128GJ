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
    private const int StorageColumns = 6;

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

        var status = FindText(p1.gameObject, "StatusText");
        Assert.That(status, Is.Not.Null, "P1 状态行必须存在。");
        Assert.That(status.text, Does.Contain("房间"), "状态行由 StageStatusBar 统一追加房间号。");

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

    // ---------------------------------------------------------------- c. 6 列仓库网格

    [UnityTest]
    public IEnumerator BagGridLaysOutSixColumnsWithRarityColor()
    {
        var p1 = Required<P1View>();
        var ids = new[] { "g1", "deep", "coin", "mushroom", "ore", "wood", "grass" };
        var bag = ids.Select(id => ItemEntry.From(id, 1, Rules)).ToList();
        Assert.That(bag.All(entry => entry.IsValid), Is.True, "测试物品必须都能在规则目录里解析。");

        p1.RefreshFromState(Snapshot(bag, Array.Empty<ItemEntry>()));
        yield return null;
        Canvas.ForceUpdateCanvases();

        var grid = FindGrid(p1, bag.Count);
        Assert.That(grid, Is.Not.Null, "背包网格必须收到全部测试物品。");
        Assert.That(grid.Mode, Is.EqualTo(StorageGridMode.Bag));
        Assert.That(grid.ItemCount, Is.EqualTo(bag.Count));
        Assert.That(grid.VisibleRowCount, Is.GreaterThan(0));
        Assert.That(UiTheme.GridColumns, Is.EqualTo(StorageColumns), "网格契约是 6 列。");

        var cells = grid.GetComponentsInChildren<StorageCellView>(true);
        Assert.That(cells.Length, Is.GreaterThanOrEqualTo(42), "6 列网格至少铺 42 格。");

        // 用「是否绑定了有效条目」判定填充格：BindEmpty 不会复位 Index，
        // 直接按 Index 索引会把复用过的空格误算成已填充。
        var filled = cells.Where(cell => cell && cell.Entry.IsValid)
            .OrderBy(cell => ((RectTransform)cell.transform).GetSiblingIndex())
            .ToList();
        Assert.That(filled.Count, Is.EqualTo(bag.Count), "每件物品占一格，且不多占。");
        Assert.That(filled.Select(cell => cell.Entry.Id),
            Is.EqualTo(ids), "格子顺序必须与快照条目顺序一致。");

        for (int i = 0; i < StorageColumns - 1; i++)
            Assert.That(Anchored(filled[i + 1]).x, Is.GreaterThan(Anchored(filled[i]).x),
                "前 6 格必须横向排开。");

        Assert.That(Anchored(filled[StorageColumns]).x,
            Is.EqualTo(Anchored(filled[0]).x).Within(.01f), "第 7 格必须换行回到第一列。");
        Assert.That(Anchored(filled[StorageColumns]).y,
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

        yield return WaitHudRunning(p1);
        var hpBefore = FindText(p1.gameObject, "HpText");
        Assert.That(hpBefore, Is.Not.Null, "战斗 HUD 必须存在血量文本。");
        Assert.That(CurrentHp(hpBefore.text), Is.GreaterThan(0), "HUD 必须显示有效血量。");
        Assert.That(CurrentHp(hpBefore.text), Is.LessThanOrEqualTo(max));
        string fullText = hpBefore.text;

        for (int i = 0; i < 120 && profile.run != null && profile.run.health == startHp; i++)
            game.Advance(1);

        Assert.That(profile.run, Is.Not.Null, "前几秒不该结算整趟远征。");
        Assert.That(profile.run.health, Is.LessThan(startHp), "推进战斗必须造成掉血。");

        // 等 Bootstrapper 的签名比对把新状态推到 P1（它自己也在按 deltaTime 推进）。
        float deadline = Time.realtimeSinceStartup + 3f;
        while (Time.realtimeSinceStartup < deadline)
        {
            var text = FindText(p1.gameObject, "HpText");
            if (text && text.text != fullText && CurrentHp(text.text) < max) break;
            yield return null;
        }

        var status = FindText(p1.gameObject, "StatusText");
        Assert.That(status, Is.Not.Null);
        Assert.That(status.text, Does.Contain("房间"));

        var hpAfter = FindText(p1.gameObject, "HpText");
        Assert.That(hpAfter, Is.Not.Null);
        if (profile.run != null)
        {
            Assert.That(hpAfter.text, Is.Not.EqualTo(fullText), "血量变化必须反映到 P1 的 HUD。");
            Assert.That(CurrentHp(hpAfter.text), Is.LessThan(max), "HUD 必须显示掉血后的数值。");
            Assert.That(CurrentHp(hpAfter.text), Is.GreaterThanOrEqualTo(0), "HUD 血量不能是非法值。");
        }
        else
        {
            // 极端情况下这几秒内已判定失败并结算：那条路径同样必须没有异常。
            Assert.That(profile.result, Is.Not.Null, "远征结束必须留下结算记录。");
        }

        var bag = profile.run == null
            ? new List<ItemEntry>()
            : profile.run.bag.Where(pair => pair.Value > 0)
                .Select(pair => ItemEntry.From(pair.Key, pair.Value, Rules))
                .Where(entry => entry.IsValid)
                .ToList();
        if (bag.Count > 0)
        {
            var grid = FindGrid(p1, bag.Count);
            Assert.That(grid, Is.Not.Null, "背包网格必须反映远征背包。");
            Assert.That(grid.ItemCount, Is.EqualTo(bag.Count));
        }

        AssertCleanConsole();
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
            Mobs = null,
            TargetMob = 0,
            BagItems = bag as List<ItemEntry> ?? bag.ToList(),
            WarehouseItems = warehouse as List<ItemEntry> ?? warehouse.ToList(),
            Status = string.Empty,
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

    private static StorageGridView FindGrid(Component page, int itemCount) =>
        page.GetComponentsInChildren<StorageGridView>(true).FirstOrDefault(grid => grid.ItemCount == itemCount);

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

    private static IEnumerator WaitHudRunning(P1View p1)
    {
        float deadline = Time.realtimeSinceStartup + 3f;
        while (Time.realtimeSinceStartup < deadline)
        {
            var hud = p1.GetComponentInChildren<PlayerHudView>(true);
            if (hud && hud.gameObject.activeInHierarchy) yield break;
            yield return null;
        }

        Assert.Fail("等待 P1 战斗 HUD 显示超时（Bootstrapper 未刷新运行态）。");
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
