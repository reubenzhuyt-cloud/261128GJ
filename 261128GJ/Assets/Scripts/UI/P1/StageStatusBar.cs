using System.Globalization;
using ExpeditionAnew.Data;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 远征页顶部的关卡栏：当前关编号、状态词与首领门决策行。
    /// 按 v2 没有玩家主动撤离，所以「撤离」按钮只服务教程 / 强制结算态，
    /// 正式自动远征里必须隐藏。
    ///
    /// 文案规范（避免口语化拼接）：
    /// <list type="bullet">
    /// <item><c>StageText</c> 只写 <c>大关-小关</c> 纯编号，例 <c>1-2</c>；不出现「第」「大关」「房间」。</item>
    /// <item><c>StatusText</c> 只写状态词，例 <c>战斗中</c>；绝不与关号拼在一行。</item>
    /// </list>
    ///
    /// 「继续深入」与「撤离」由场景 onClick 持久监听器指向
    /// <c>GameBootstrapper.CmdNextFloor</c> / <c>CmdExtract</c>；本类只决定可见性。
    ///
    /// 关卡进度块（<see cref="StageProgressView"/>）是**场景子节点**，运行时只写入，
    /// 不建节点（AGENTS.md §9）。
    /// </summary>
    public sealed class StageStatusBar : MonoBehaviour
    {
        [SerializeField] private Text stageText;
        [SerializeField] private Text statusText;
        [SerializeField] private Text reasonText;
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

        /// <summary>StageText 只描述关卡编号，例 <c>1-2</c>。</summary>
        private const string StageFormat = "{0}-{1}";

        /// <summary>StatusText 只描述状态词。</summary>
        private const string DefaultStatus = "战斗中";

        public void SetStage(int chapter, int floor, int room, int rooms)
        {
            int ch = Mathf.Max(1, chapter);
            int fl = Mathf.Max(1, floor);
            this.room = Mathf.Max(1, room);
            this.rooms = Mathf.Max(1, rooms);

            if (!stageText) return;
            stageText.enabled = true;
            // 关号 = 大关-小关，纯编号；chapter 与 floor 同源（都是 depth），取 floor 为准。
            stageText.text = string.Format(CultureInfo.InvariantCulture, StageFormat, fl, this.room);
        }

        /// <summary>只写状态词，绝不与关号同行。</summary>
        public void SetStatus(string status)
        {
            if (!statusText) return;
            statusText.enabled = true;
            statusText.text = string.IsNullOrWhiteSpace(status) ? DefaultStatus : status.Trim();
        }

        public void SetDecision(string reason, bool showNext, bool showExtract)
        {
            bool hasReason = !string.IsNullOrWhiteSpace(reason);
            if (reasonText)
            {
                reasonText.text = hasReason ? reason : string.Empty;
                reasonText.enabled = hasReason;
                reasonText.gameObject.SetActive(hasReason);
            }
            if (decisionRow) decisionRow.SetActive(hasReason || showNext || showExtract);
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
