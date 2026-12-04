namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 进度块的**视觉相关输入**签名：只有这几个字段会改变画面。
    ///
    /// 血量 / 护甲 / 敌人血量 / 金币等每帧都会变的字段刻意不在其中 ——
    /// 战斗里 <c>GameBootstrapper.Refresh</c> 几乎每帧都会重新 <c>Apply</c>，
    /// 用本签名挡住「关卡没变」的重复刷新，才不会把轻回弹重复播放。
    /// </summary>
    public readonly struct StageProgressLook
    {
        /// <summary>「远征 #NN」编号（已钳到 1 基）。</summary>
        public readonly int expeditionCount;

        /// <summary>大关号，决定 5 个标签的前缀。</summary>
        public readonly int depth;

        /// <summary>0 基房号，决定 5 格的三态。</summary>
        public readonly int room;

        /// <summary>是否站在首领门后（首领格转 Done）。</summary>
        public readonly bool atGate;

        public StageProgressLook(int expeditionCount, int depth, int room, bool atGate)
        {
            this.expeditionCount = expeditionCount;
            this.depth = depth;
            this.room = room;
            this.atGate = atGate;
        }

        /// <summary>视觉上完全等价（不比较与渲染无关的字段，本结构里也没有这类字段）。</summary>
        public bool EquivalentTo(in StageProgressLook other) =>
            expeditionCount == other.expeditionCount &&
            depth == other.depth &&
            room == other.room &&
            atGate == other.atGate;

        /// <summary>值相等语义：与 <see cref="EquivalentTo"/> 同义。</summary>
        public bool Equals(StageProgressLook other) => EquivalentTo(other);

        public override bool Equals(object obj) => obj is StageProgressLook other && EquivalentTo(other);

        public override int GetHashCode() =>
            expeditionCount ^ (depth << 3) ^ (room << 7) ^ (atGate ? 1 << 11 : 0);
    }

    /// <summary>关卡进度格的状态。只由 <see cref="StageProgressState.Resolve"/> 计算，视图不自己发明状态。</summary>
    public enum StageCellState
    {
        Pending = 0,
        Active = 1,
        Done = 2
    }

    /// <summary>5 个进度符号的文案。默认值与视图的 [SerializeField] 默认值同源。</summary>
    public readonly struct StageGlyphs
    {
        public readonly string pending, active, done, boss;

        public StageGlyphs(string pending, string active, string done, string boss)
        {
            this.pending = pending;
            this.active = active;
            this.done = done;
            this.boss = boss;
        }

        public static readonly StageGlyphs Default = new("o", "O", "●", "*");
    }

    /// <summary>进度符号颜色的 RGBA（0xRRGGBBAA）。默认值与视图的 [SerializeField] 默认值同源。</summary>
    public readonly struct StagePalette
    {
        public readonly uint pending, active, done, boss;

        public StagePalette(uint pending, uint active, uint done, uint boss)
        {
            this.pending = pending;
            this.active = active;
            this.done = done;
            this.boss = boss;
        }

        /// <summary>灰 / 绿 / 黄 / 金，与 <see cref="UiTheme.StagePending"/> 等令牌一致。</summary>
        public static readonly StagePalette Default = new(0x6b6154ff, 0x3fd05aff, 0xd8b866ff, 0xe6c883ff);
    }

    /// <summary>
    /// 纯函数：把「当前 0 基房间索引 + 是否站在首领门后」翻译成 5 个进度格的
    /// 状态 / 符号 / 颜色。刻意不依赖 UnityEngine，便于在 Unity 之外直接跑断言。
    /// </summary>
    public static class StageProgressState
    {
        /// <summary>
        /// <paramref name="index"/> 是 0 基格号。<paramref name="bossIndex"/> 默认是第 5 格。
        /// 规则：已清房间（index &lt; room）为 Done，当前房间为 Active，其余 Pending；
        /// 站在首领门后时首领格一律 Done（Boss 已击败）。
        /// </summary>
        public static StageCellState Resolve(int index, int room, bool atGate, int bossIndex = 4)
        {
            if (index < 0) return StageCellState.Pending;
            if (atGate && index == bossIndex) return StageCellState.Done;
            if (index < room) return StageCellState.Done;
            if (index == room) return StageCellState.Active;
            return StageCellState.Pending;
        }

        /// <summary>第 <paramref name="index"/> 格应显示的符号；首领格永远是 <c>boss</c> 符号。</summary>
        public static string Glyph(int index, int cellCount, StageCellState state, in StageGlyphs glyphs)
        {
            if (index == cellCount - 1) return glyphs.boss;
            return state switch
            {
                StageCellState.Done => glyphs.done,
                StageCellState.Active => glyphs.active,
                _ => glyphs.pending
            };
        }

        /// <summary>
        /// 第 <paramref name="index"/> 格应显示的 RGBA。
        /// 首领格只有**已完成**时才用金色强调；**进行中必须是绿色**（否则整排看起来全是已完成）。
        /// </summary>
        public static uint ColorRgba(int index, int cellCount, StageCellState state, in StagePalette palette)
        {
            switch (state)
            {
                case StageCellState.Done:
                    return index == cellCount - 1 ? palette.boss : palette.done;
                case StageCellState.Active:
                    return palette.active;
                default:
                    return palette.pending;
            }
        }
    }
}
