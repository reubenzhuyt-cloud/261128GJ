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
    private Text[] dashes;

    [SetUp]
    public void CreateView()
    {
        host = new GameObject("StageProgressHost");
        loopLabel = NewText(host.transform, "LoopLabel");

        symbols = new Text[StageProgressView.CellCount];
        labels = new Text[StageProgressView.CellCount];
        dashes = new Text[StageProgressView.CellCount - 1];
        for (int i = 0; i < StageProgressView.CellCount; i++)
        {
            symbols[i] = NewText(host.transform, "Symbol" + i);
            labels[i] = NewText(host.transform, "Label" + i);
            if (i < dashes.Length) dashes[i] = NewText(host.transform, "Dash" + i);
        }

        view = host.AddComponent<StageProgressView>();
        Wire(view, loopLabel, symbols, labels, dashes);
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
        dashes = null;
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
    public void SetVisibleFalseAlsoHidesLoopLabel()
    {
        // LoopLabel 在场景里是 Progress 的**兄弟**节点（StageBar/LoopLabel），
        // 只关 Progress 会出现「没有符号但还挂着远征编号」的错位。
        view.Apply(Snapshot(running: true, room: 0, atGate: false, floor: 1, count: 3));
        Assert.That(loopLabel.gameObject.activeSelf, Is.True, "前置：运行时编号应可见。");

        view.SetVisible(false);

        Assert.That(loopLabel.gameObject.activeSelf, Is.False,
            "SetVisible(false) 必须同时隐藏兄弟节点 LoopLabel。");
        for (int i = 0; i < StageProgressView.CellCount; i++)
        {
            Assert.That(symbols[i].gameObject.activeSelf, Is.False, $"符号 {i} 必须一并隐藏。");
            Assert.That(labels[i].gameObject.activeSelf, Is.False, $"标签 {i} 必须一并隐藏。");
        }
    }

    [Test]
    public void SetVisibleTrueShowsLoopLabelAgain()
    {
        view.Apply(Snapshot(running: true, room: 0, atGate: false, floor: 1, count: 3));
        view.SetVisible(false);
        view.SetVisible(true);

        Assert.That(loopLabel.gameObject.activeSelf, Is.True, "重新显示必须带回编号。");
        Assert.That(view.IsShown, Is.True);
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

    // ------------------------------------------------------------------ 缩放（当前关卡 1.0、其余 0.5）

    [Test]
    public void ActiveCellUsesActiveScaleOthersInactive()
    {
        view.Apply(Snapshot(running: true, room: 2, atGate: false, floor: 1, count: 1));

        Assert.That(view.CellState(2), Is.EqualTo(StageCellState.Active));
        Assert.That(labels[2].rectTransform.localScale.x, Is.EqualTo(0.75f).Within(0.001f),
            "当前关卡的标签必须 0.75 正常显示。");
        Assert.That(symbols[2].rectTransform.localScale.x, Is.EqualTo(0.75f).Within(0.001f),
            "当前关卡的符号必须 0.75。");

        for (int i = 0; i < StageProgressView.CellCount; i++)
        {
            if (i == 2) continue;
            Assert.That(labels[i].rectTransform.localScale.x, Is.EqualTo(0.5f).Within(0.001f),
                $"非当前关卡 {i} 必须保持 0.5。");
            Assert.That(symbols[i].rectTransform.localScale.x, Is.EqualTo(0.5f).Within(0.001f),
                $"非当前关卡符号 {i} 必须保持 0.5。");
        }
    }

    [Test]
    public void SwitchingActiveCellRestoresPreviousScale()
    {
        view.Apply(Snapshot(running: true, room: 2, atGate: false, floor: 1, count: 1));
        Assert.That(labels[2].rectTransform.localScale.x, Is.EqualTo(0.75f).Within(0.001f));

        view.Apply(Snapshot(running: true, room: 4, atGate: false, floor: 1, count: 1));

        Assert.That(labels[2].rectTransform.localScale.x, Is.EqualTo(0.5f).Within(0.001f),
            "切关后旧当前格必须回到 0.5。");
        Assert.That(labels[4].rectTransform.localScale.x, Is.EqualTo(0.75f).Within(0.001f),
            "切关后新的当前格必须升到 0.75。");
    }

    [Test]
    public void DashLabelsNeverScaleWithActive()
    {
        view.Apply(Snapshot(running: true, room: 2, atGate: false, floor: 1, count: 1));

        for (int i = 0; i < dashes.Length; i++)
            Assert.That(dashes[i].rectTransform.localScale.x, Is.EqualTo(0.5f).Within(0.001f),
                $"短线 {i} 不是关卡，永远 0.5，不能随 Active 放大。");
    }

    [Test]
    public void DepthChangeRescalesAllLabels()
    {
        view.Apply(Snapshot(running: true, room: 4, atGate: false, floor: 1, count: 1));
        view.Apply(Snapshot(running: true, room: 4, atGate: false, floor: 2, count: 1));

        Assert.That(view.LabelText(0), Is.EqualTo("2-1"), "depth 变化后标签前缀必须跟着换。");
        Assert.That(labels[4].rectTransform.localScale.x, Is.EqualTo(0.75f).Within(0.001f),
            "换层后当前格仍是 0.75。");
        Assert.That(labels[0].rectTransform.localScale.x, Is.EqualTo(0.5f).Within(0.001f));
    }

    [Test]
    public void ScaleForStateIsPureAndMatchesFields()
    {
        Assert.That(StageProgressView.ScaleForState(StageCellState.Active, 0.5f, 0.75f), Is.EqualTo(0.75f));
        Assert.That(StageProgressView.ScaleForState(StageCellState.Pending, 0.5f, 0.75f), Is.EqualTo(0.5f));
        Assert.That(StageProgressView.ScaleForState(StageCellState.Done, 0.5f, 0.75f), Is.EqualTo(0.5f),
            "已完成格也不是当前关卡，用 0.5。");
    }

    [Test]
    public void BounceScalesAroundBaseNotOverwritingIt()
    {
        // 回弹系数必须乘在基准之上：当前格 0.75 弹回后必须回到 0.75，
        // 绝不能落到 0.5（那是「以 Vector3.one 为起点」的老 bug）。
        view.Apply(Snapshot(running: true, room: 2, atGate: false, floor: 1, count: 1));

        float baseScale = labels[2].rectTransform.localScale.x;
        Assert.That(baseScale, Is.EqualTo(0.75f).Within(0.001f));

        // EditMode 下 Update 不跑，基准值就是稳定值；这条锁的是「基准本身没被动画覆盖」。
        Assert.That(view.BaseScaleFor(2), Is.EqualTo(0.75f).Within(0.001f), "当前格基准必须是 0.75。");
        Assert.That(view.BaseScaleFor(0), Is.EqualTo(0.5f).Within(0.001f), "非当前格基准必须是 0.5。");
    }

    // ------------------------------------------------------------------ 状态机

    [Test]
    public void FirstApplySettlesInstantly()
    {
        view.Apply(Snapshot(running: true, room: 0, atGate: false, floor: 1, count: 1));

        Assert.That(view.State, Is.EqualTo(StageProgressVisualState.Settled), "首帧不播过渡，直接稳定。");
        Assert.That(view.IsAnimating, Is.False, "首帧不得留下进行中的插值。");
    }

    [Test]
    public void AdjacentMoveEntersTransitioning()
    {
        view.Apply(Snapshot(running: true, room: 1, atGate: false, floor: 1, count: 1));
        view.Apply(Snapshot(running: true, room: 2, atGate: false, floor: 1, count: 1));

        Assert.That(view.State, Is.EqualTo(StageProgressVisualState.Transitioning), "相邻切关必须走过渡。");
        Assert.That(view.IsAnimating, Is.True);
    }

    [Test]
    public void JumpingCellsSnapsWithoutAnimation()
    {
        view.Apply(Snapshot(running: true, room: 0, atGate: false, floor: 1, count: 1));
        view.Apply(Snapshot(running: true, room: 3, atGate: false, floor: 1, count: 1));

        Assert.That(view.State, Is.EqualTo(StageProgressVisualState.Settled), "跨格跳变必须瞬时。");
        Assert.That(view.IsAnimating, Is.False, "瞬时切换后不得留进行中的插值。");
        Assert.That(labels[3].rectTransform.localScale.x, Is.EqualTo(0.75f).Within(0.001f),
            "瞬时切换必须直接落到最终缩放。");
        Assert.That(labels[0].rectTransform.localScale.x, Is.EqualTo(0.5f).Within(0.001f));
    }

    [Test]
    public void DepthChangeSnapsWithoutAnimation()
    {
        view.Apply(Snapshot(running: true, room: 4, atGate: false, floor: 1, count: 1));
        view.Apply(Snapshot(running: true, room: 4, atGate: false, floor: 2, count: 1));

        Assert.That(view.State, Is.EqualTo(StageProgressVisualState.Settled), "换层必须瞬时。");
        Assert.That(view.IsAnimating, Is.False);
    }

    [Test]
    public void HidingResetsToIdleAndRevealSnaps()
    {
        view.Apply(Snapshot(running: true, room: 1, atGate: false, floor: 1, count: 1));
        view.SetVisible(false);

        Assert.That(view.State, Is.EqualTo(StageProgressVisualState.Idle), "隐藏后回到 Idle。");
        Assert.That(view.IsAnimating, Is.False);

        view.SetVisible(true);
        view.Apply(Snapshot(running: true, room: 2, atGate: false, floor: 1, count: 1));

        Assert.That(view.State, Is.EqualTo(StageProgressVisualState.Settled),
            "重新显示后的第一次 Apply 必须瞬时（不复用上次的过渡状态）。");
        Assert.That(view.IsAnimating, Is.False);
    }

    [Test]
    public void DashScaleStaysFlatAcrossTransition()
    {
        view.Apply(Snapshot(running: true, room: 1, atGate: false, floor: 1, count: 1));
        view.Apply(Snapshot(running: true, room: 2, atGate: false, floor: 1, count: 1));

        for (int i = 0; i < dashes.Length; i++)
            Assert.That(dashes[i].rectTransform.localScale.x, Is.EqualTo(view.DashScale).Within(0.001f),
                $"过渡中短线 {i} 必须保持 {view.DashScale}，不能跟着放大。");
    }

    // ------------------------------------------------------------------ 幂等（战斗中掉血不得重放动画）

    [Test]
    public void RepeatedApplyWithSameLookIsNoOp()
    {
        // 回归：战斗中 run.health / enemyHealth 几乎每帧变化 → 组合根每帧 Apply。
        // 视觉输入没变时必须完全 no-op，否则轻回弹会一直重播。
        view.Apply(Snapshot(running: true, room: 2, atGate: false, floor: 1, count: 1, heroHp: 1000));
        int refreshes = view.RefreshCount;
        var state = view.State;
        float scale = labels[2].rectTransform.localScale.x;

        for (int hp = 999; hp > 900; hp--)
        {
            view.Apply(Snapshot(running: true, room: 2, atGate: false, floor: 1, count: 1, heroHp: hp,
                enemyHp: hp * 3));
        }

        Assert.That(view.RefreshCount, Is.EqualTo(refreshes),
            "视觉相关字段没变时，重复 Apply 必须不改动画面（不掉血就重放动画）。");
        Assert.That(view.State, Is.EqualTo(state), "重复 Apply 不得迁移状态机。");
        Assert.That(view.IsAnimating, Is.False, "重复 Apply 不得启动过渡。");
        Assert.That(labels[2].rectTransform.localScale.x, Is.EqualTo(scale).Within(0.001f),
            "重复 Apply 不得改 scale。");
    }

    [Test]
    public void RepeatedApplyDuringTransitionDoesNotRestartIt()
    {
        view.Apply(Snapshot(running: true, room: 1, atGate: false, floor: 1, count: 1));
        view.Apply(Snapshot(running: true, room: 2, atGate: false, floor: 1, count: 1));
        Assert.That(view.State, Is.EqualTo(StageProgressVisualState.Transitioning), "前置：相邻切关进入过渡。");

        // 过渡中掉血：不能把 Transitioning 打断成重新开播 / 或落回 Settled。
        view.Apply(Snapshot(running: true, room: 2, atGate: false, floor: 1, count: 1, heroHp: 500));
        Assert.That(view.State, Is.EqualTo(StageProgressVisualState.Transitioning),
            "过渡中相同视觉输入不得重启或中断过渡。");
    }

    [Test]
    public void VisualFieldChangeStillRefreshes()
    {
        // 反证：真的改关卡（room 变化）必须照常刷新一次。
        view.Apply(Snapshot(running: true, room: 1, atGate: false, floor: 1, count: 1));
        int before = view.RefreshCount;
        view.Apply(Snapshot(running: true, room: 2, atGate: false, floor: 1, count: 1));
        Assert.That(view.RefreshCount, Is.EqualTo(before + 1), "room 变化必须真的刷新。");
    }

    [Test]
    public void StageProgressLookEquivalentIgnoresNothingVisual()
    {
        var a = new StageProgressLook(3, 2, 4, false);
        var same = new StageProgressLook(3, 2, 4, false);
        Assert.That(a.EquivalentTo(same), Is.True);
        Assert.That(a.Equals(same), Is.True);

        Assert.That(a.EquivalentTo(new StageProgressLook(4, 2, 4, false)), Is.False, "远征编号变化必须不等价。");
        Assert.That(a.EquivalentTo(new StageProgressLook(3, 3, 4, false)), Is.False, "depth 变化必须不等价。");
        Assert.That(a.EquivalentTo(new StageProgressLook(3, 2, 3, false)), Is.False, "room 变化必须不等价。");
        Assert.That(a.EquivalentTo(new StageProgressLook(3, 2, 4, true)), Is.False, "atGate 变化必须不等价。");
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

    private static void Wire(StageProgressView target, Text loop, Text[] symbolRow, Text[] labelRow,
        Text[] dashRow = null)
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

        if (dashRow != null)
        {
            var dashProp = serialized.FindProperty("dashLabels");
            dashProp.arraySize = dashRow.Length;
            for (int i = 0; i < dashRow.Length; i++)
                dashProp.GetArrayElementAtIndex(i).objectReferenceValue = dashRow[i];
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static P1View.P1Snapshot Snapshot(bool running, int room, bool atGate, int floor, int count,
        int heroHp = 1000, int enemyHp = 1000) =>
        new()
        {
            Running = running,
            Room = room,
            AtGate = atGate,
            Floor = floor,
            Chapter = floor,
            Rooms = StageProgressView.CellCount,
            ExpeditionCount = count,
            HeroHp = heroHp,
            HeroMaxHp = 1000,
            EnemyHp = enemyHp,
            EnemyMaxHp = 1000
        };
}
