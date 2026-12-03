using System.Reflection;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 关卡进度块：文案标准化（远征 #NN / 纯「大关-小关」）、三态颜色、随 depth 变化的标签前缀。
/// 节点用临时对象构造——生产代码里节点必须是场景节点（AGENTS.md §9），
/// 测试只验证写入器本身，不验证场景接线。
/// </summary>
public sealed class StageProgressViewTests
{
    private GameObject host;
    private StageProgressView view;
    private Text loopLabel;
    private Text[] symbols;
    private Text[] labels;

    [SetUp]
    public void CreateView()
    {
        host = new GameObject("StageProgressHost");
        loopLabel = NewText(host.transform, "LoopLabel");

        symbols = new Text[StageProgressView.CellCount];
        labels = new Text[StageProgressView.CellCount];
        for (int i = 0; i < StageProgressView.CellCount; i++)
        {
            symbols[i] = NewText(host.transform, "Symbol" + i);
            labels[i] = NewText(host.transform, "Label" + i);
        }

        view = host.AddComponent<StageProgressView>();
        Wire(view, loopLabel, symbols, labels);
    }

    [TearDown]
    public void Destroy()
    {
        if (host) Object.DestroyImmediate(host);
        host = null;
        view = null;
        loopLabel = null;
        symbols = null;
        labels = null;
    }

    // ------------------------------------------------------------------ 编号

    [TestCase(0, "远征 #01")]
    [TestCase(1, "远征 #01")]
    [TestCase(3, "远征 #03")]
    [TestCase(12, "远征 #12")]
    [TestCase(123, "远征 #123")]
    public void LoopLabelFormatsExpeditionCount(int count, string expected)
    {
        view.Apply(Snapshot(running: true, room: 0, atGate: false, floor: 1, count: count));
        Assert.That(view.LoopLabel, Is.EqualTo(expected));
    }

    [Test]
    public void LoopLabelTreatsZeroAsFirstExpedition()
    {
        view.Apply(Snapshot(running: true, room: 0, atGate: false, floor: 1, count: 0));
        Assert.That(view.LoopLabel, Is.EqualTo("远征 #01"), "0 表示还没开始过，显示首趟即 1 号。");
    }

    // ------------------------------------------------------------------ 关卡编号

    [Test]
    public void StageLabelsUsePlainDepthRoomNumbers()
    {
        view.Apply(Snapshot(running: true, room: 1, atGate: false, floor: 1, count: 1));

        Assert.That(view.LabelText(0), Is.EqualTo("1-1"));
        Assert.That(view.LabelText(1), Is.EqualTo("1-2"));
        Assert.That(view.LabelText(4), Is.EqualTo("1-5"));
    }

    [Test]
    public void StageLabelsFollowDepthPrefix()
    {
        view.Apply(Snapshot(running: true, room: 2, atGate: false, floor: 2, count: 4));

        Assert.That(view.LabelText(0), Is.EqualTo("2-1"));
        Assert.That(view.LabelText(2), Is.EqualTo("2-3"));
        Assert.That(view.LabelText(4), Is.EqualTo("2-5"));
    }

    [Test]
    public void StageLabelsNeverContainChineseModifiers()
    {
        view.Apply(Snapshot(running: true, room: 0, atGate: false, floor: 3, count: 2));

        for (int i = 0; i < StageProgressView.CellCount; i++)
        {
            string text = view.LabelText(i);
            Assert.That(text, Does.Not.Contain("第"));
            Assert.That(text, Does.Not.Contain("大关"));
            Assert.That(text, Does.Not.Contain("房间"));
            Assert.That(text, Does.Not.Contain("关"));
            Assert.That(text, Does.Match(@"^\d+-\d+$"), "标签必须是纯 大关-小关 编号，实际：" + text);
        }
    }

    [Test]
    public void LoopLabelNeverContainsRoomWords()
    {
        view.Apply(Snapshot(running: true, room: 0, atGate: false, floor: 1, count: 5));
        Assert.That(view.LoopLabel, Does.Not.Contain("大关"));
        Assert.That(view.LoopLabel, Does.Not.Contain("房间"));
        Assert.That(view.LoopLabel, Does.StartWith("远征 #"));
    }

    // ------------------------------------------------------------------ 三态

    [Test]
    public void CellsResolveDoneActivePending()
    {
        view.Apply(Snapshot(running: true, room: 2, atGate: false, floor: 1, count: 1));

        Assert.That(view.CellState(0), Is.EqualTo(StageCellState.Done), "已清房间是 Done。");
        Assert.That(view.CellState(1), Is.EqualTo(StageCellState.Done));
        Assert.That(view.CellState(2), Is.EqualTo(StageCellState.Active), "当前房间是 Active。");
        Assert.That(view.CellState(3), Is.EqualTo(StageCellState.Pending), "未挑战是 Pending。");
    }

    [TestCase(0, 5, StageCellState.Pending, "6b6154ff")] // 普通格未挑战灰
    [TestCase(0, 5, StageCellState.Active, "3fd05aff")]  // 进行中绿
    [TestCase(0, 5, StageCellState.Done, "d8b866ff")]    // 已完成琥珀
    [TestCase(4, 5, StageCellState.Active, "3fd05aff")]  // 首领格进行中也必须绿
    [TestCase(4, 5, StageCellState.Done, "e6c883ff")]    // 首领格完成才用金
    [TestCase(4, 5, StageCellState.Pending, "6b6154ff")]
    public void ColorRgbaFollowsThreeStates(int index, int cellCount, StageCellState state, string expectedHex)
    {
        uint expected = System.Convert.ToUInt32(expectedHex, 16);
        var actual = StageProgressState.ColorRgba(index, cellCount, state, StagePalette.Default);
        Assert.That(actual, Is.EqualTo(expected),
            $"格 {index}/{cellCount} 状态 {state} 必须映射到 0x{expected:x8}，实际 0x{actual:x8}。");
    }

    [Test]
    public void ActiveIsGreenNotAmber()
    {
        uint active = StageProgressState.ColorRgba(0, 5, StageCellState.Active, StagePalette.Default);
        uint done = StageProgressState.ColorRgba(0, 5, StageCellState.Done, StagePalette.Default);
        Assert.That(active, Is.Not.EqualTo(done), "进行中绝不能与已完成同色（截图里 1-5 变琥珀就是这条塌了）。");

        var c = new Color32((byte)(active >> 24), (byte)(active >> 16), (byte)(active >> 8), 0xff);
        Assert.That(c.g, Is.GreaterThan(c.r), "进行中必须是绿色（G 明显大于 R）。");
        Assert.That(c.g, Is.GreaterThan(c.b), "进行中必须是绿色（G 大于 B）。");
    }

    [Test]
    public void BossCellActiveStaysGreen()
    {
        uint boss = StageProgressState.ColorRgba(4, 5, StageCellState.Active, StagePalette.Default);
        Assert.That(boss, Is.EqualTo(StagePalette.Default.active),
            "首领格进行中必须是 active 绿；金色只属于「已完成的首领」。");
    }

    [Test]
    public void AtGateMarksBossCellDone()
    {
        view.Apply(Snapshot(running: true, room: 4, atGate: true, floor: 1, count: 7));
        Assert.That(view.CellState(4), Is.EqualTo(StageCellState.Done), "门后首领格算已完成。");
    }

    [Test]
    public void CellsColorsFollowThreeStates()
    {
        view.Apply(Snapshot(running: true, room: 2, atGate: false, floor: 1, count: 1));

        var pending = view.CellColor(4);
        var active = view.CellColor(2);
        var done = view.CellColor(0);

        Assert.That(active, Is.Not.EqualTo(pending), "进行中必须与未挑战不同色。");
        Assert.That(done, Is.Not.EqualTo(pending), "已完成必须与未挑战不同色。");
        Assert.That(active, Is.Not.EqualTo(done), "进行中必须与已完成不同色。");
    }

    [Test]
    public void CurrentBossCellIsGreenNotAmber()
    {
        // 已经打到首领格：它是「进行中」，必须是绿，不能是琥珀。
        view.Apply(Snapshot(running: true, room: 4, atGate: false, floor: 1, count: 1));
        Assert.That(view.CellState(4), Is.EqualTo(StageCellState.Active));

        var color = view.CellColor(4);
        Assert.That(color.g, Is.GreaterThan(color.r), "首领格进行中必须是绿色（G>R），实际：" + color);
        Assert.That(view.LabelText(4), Is.EqualTo("1-5"));
    }

    [Test]
    public void NotRunningHidesEverything()
    {
        view.Apply(Snapshot(running: false, room: 0, atGate: false, floor: 1, count: 0));
        Assert.That(view.IsShown, Is.False, "未开趟必须整块隐藏。");
    }

    [Test]
    public void RunningShowsGroup()
    {
        view.Apply(Snapshot(running: true, room: 0, atGate: false, floor: 1, count: 1));
        Assert.That(view.IsShown, Is.True, "开趟后必须显示。");
    }

    [Test]
    public void SymbolsChangeWithState()
    {
        view.Apply(Snapshot(running: true, room: 1, atGate: false, floor: 1, count: 1));

        string done = view.CellSymbol(0);
        string active = view.CellSymbol(1);
        string pending = view.CellSymbol(2);

        Assert.That(done, Is.Not.EqualTo(pending), "已完成符号必须区别于未挑战。");
        Assert.That(active, Is.Not.EqualTo(pending), "进行中符号必须区别于未挑战。");
    }

    // ------------------------------------------------------------------ 缺引用

    [Test]
    public void MissingReferencesDoNotThrow()
    {
        var bare = new GameObject("BareProgress");
        try
        {
            var bareView = bare.AddComponent<StageProgressView>();
            // 缺全部场景引用时必须跳过表现并报一次 LogError（AGENTS.md §9：不补建），
            // 而不是抛异常或静默失败。这里显式吃掉那一条错误日志。
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error,
                new System.Text.RegularExpressions.Regex(@"\[StageProgressView\] 场景节点引用缺失"));
            Assert.DoesNotThrow(() => bareView.Apply(Snapshot(true, 0, false, 1, 1)));
        }
        finally
        {
            Object.DestroyImmediate(bare);
        }
    }

    // ------------------------------------------------------------------ 工具

    private static Text NewText(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        return go.GetComponent<Text>();
    }

    private static void Wire(StageProgressView target, Text loop, Text[] symbolRow, Text[] labelRow)
    {
        var serialized = new SerializedObject(target);

        serialized.FindProperty("loopLabel").objectReferenceValue = loop;

        var symbolProp = serialized.FindProperty("symbolLabels");
        symbolProp.arraySize = symbolRow.Length;
        for (int i = 0; i < symbolRow.Length; i++)
            symbolProp.GetArrayElementAtIndex(i).objectReferenceValue = symbolRow[i];

        var labelProp = serialized.FindProperty("stageLabels");
        labelProp.arraySize = labelRow.Length;
        for (int i = 0; i < labelRow.Length; i++)
            labelProp.GetArrayElementAtIndex(i).objectReferenceValue = labelRow[i];

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static P1View.P1Snapshot Snapshot(bool running, int room, bool atGate, int floor, int count) =>
        new()
        {
            Running = running,
            Room = room,
            AtGate = atGate,
            Floor = floor,
            Chapter = floor,
            Rooms = StageProgressView.CellCount,
            ExpeditionCount = count,
            HeroHp = 1000,
            HeroMaxHp = 1000
        };
}
