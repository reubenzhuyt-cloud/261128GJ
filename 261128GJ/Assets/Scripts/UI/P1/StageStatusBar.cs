using ExpeditionAnew.Data;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 远征页顶部的关卡栏：首领门决策行。
    /// 按 v2 没有玩家主动撤离，所以「撤离」按钮只服务教程 / 强制结算态，
    /// 正式自动远征里必须隐藏。
    ///
    /// **关卡编号文本节点（<c>StageText</c>）已按用户要求删除**（「有意，有显示就不要了」），
    /// 关卡编号由 <see cref="StageProgressView"/> 的 5 个标签呈现，本类不再写任何关卡文字。
    ///
    /// **状态词（原 <c>StatusText</c>）与理由行（原 <c>ReasonText</c>）均已下线**：
    /// 战斗状态与掉落改为跳字表现（见 <see cref="FloatingTextSpawner"/>），
    /// 本类不再写任何状态/理由文字，只负责决策行的显隐与可交互。
    ///
    /// 「继续深入」与「撤离」由场景 onClick 持久监听器指向
    /// <c>GameBootstrapper.CmdNextFloor</c> / <c>CmdExtract</c>；本类只决定可见性。
    ///
    /// 关卡进度块（<see cref="StageProgressView"/>）是**场景子节点**，运行时只写入，
    /// 不建节点（AGENTS.md §9）。
    /// </summary>
    public sealed class StageStatusBar : MonoBehaviour
    {
        [SerializeField] private Button nextFloorButton;
        [SerializeField] private Button extractButton;
        [SerializeField] private GameObject decisionRow;

        [Tooltip("StageBar 内部的关卡进度块（远征 #NN + 5 符号 + 5 标签）。")]
        [SerializeField] private StageProgressView progress;

        private int room = 1;
        private int rooms = 1;
        private bool warnedMissingProgress;

        /// <summary>「继续深入」按钮。Bootstrap 用它在命令面上挂 <c>CmdNextFloor</c>。</summary>
        public Button NextFloorButton => nextFloorButton;

        /// <summary>「撤离」按钮。Bootstrap 用它在命令面上挂 <c>CmdExtract</c>。</summary>
        public Button ExtractButton => extractButton;

        /// <summary>当前 1 基房号。</summary>
        public int Room => room;

        /// <summary>当前关卡总房数。</summary>
        public int RoomCount => rooms;

        /// <summary>
        /// 只记录房间进度（1 基房号 / 总房数）供只读查询。
        /// 关卡编号文本节点已删除，这里不再写任何 <see cref="UnityEngine.UI.Text"/>；
        /// <paramref name="chapter"/>/<paramref name="floor"/> 保留仅为不打断调用方签名。
        /// </summary>
        public void SetStage(int chapter, int floor, int room, int rooms)
        {
            this.room = Mathf.Max(1, room);
            this.rooms = Mathf.Max(1, rooms);
        }

        /// <summary>
        /// 首领门决策行：只决定整行与两个按钮的显隐/可交互。
        /// **不再写任何理由文字**（<c>ReasonText</c> 节点已从场景移除，写它必抛空引用）。
        /// </summary>
        /// <param name="showDecision">是否显示整行（门后 / 有理由时）。</param>
        /// <param name="showNext">「继续深入」是否可见。</param>
        /// <param name="showExtract">「撤离」是否可见。</param>
        public void SetDecision(bool showDecision, bool showNext, bool showExtract)
        {
            if (decisionRow) decisionRow.SetActive(showDecision || showNext || showExtract);
            if (nextFloorButton) nextFloorButton.gameObject.SetActive(showNext);
            if (extractButton) extractButton.gameObject.SetActive(showExtract);
        }

        /// <summary>每帧刷新快照时把数据转给关卡进度块（本类不持进度逻辑）。</summary>
        public void ApplyProgress(in P1View.P1Snapshot snapshot)
        {
            if (!progress)
            {
                if (warnedMissingProgress) return;
                warnedMissingProgress = true;
                GameLog.Error(LogCategory.UI,
                    "[StageStatusBar] progress 引用为空，关卡进度块已跳过。" +
                    "请在 StageBar 内建好 Progress 子节点（StageProgressView）并接线。");
                return;
            }

            progress.Apply(snapshot);
        }

        /// <summary>供测试/调试读取场景里的进度块。</summary>
        public StageProgressView Progress => progress;
    }
}
