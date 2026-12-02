using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// The stage line under the header: current stage, live status and the single boss-gate decision.
    /// Per v2 there is no player-initiated retreat, so the extract button exists only for the
    /// tutorial / forced-settlement state and must stay hidden during a formal auto run.
    ///
    /// 「继续深入」与「撤离」两个按钮的点击由场景里的 onClick 持久监听器直接指向
    /// <c>GameBootstrapper.CmdNextFloor</c> / <c>CmdExtract</c>；本类只按快照决定它们的
    /// 可见性，不再向按钮注册 C# 订阅（否则与持久监听器重复触发）。
    /// </summary>
    public sealed class StageStatusBar : MonoBehaviour
    {
        [SerializeField] private Text stageText;
        [SerializeField] private Text statusText;
        [SerializeField] private Text reasonText;
        [SerializeField] private Button nextFloorButton;
        [SerializeField] private Button extractButton;
        [SerializeField] private GameObject decisionRow;

        private int room = 1;
        private int rooms = 1;

        /// <summary>StageText 只描述大关与关卡号，例：`第 1 大关 · 1-2`。</summary>
        private const string StageFormat = "第 {0} 大关 · {0}-{1}";

        /// <summary>StatusText 只描述状态词，例：`战斗中`。</summary>
        private const string DefaultStatus = "战斗中";

        /// <summary>房间号只在 StatusText 出现一次，例：`战斗中 · 房间 2/5`。</summary>
        private const string RoomFormat = "{0} · 房间 {1}/{2}";

        /// <summary>用于识别调用方是否已经自带房间号，避免重复追加。</summary>
        private const string RoomKeyword = "房间";

        public void SetStage(int chapter, int floor, int room, int rooms)
        {
            int ch = Mathf.Max(1, chapter);
            int fl = Mathf.Max(1, floor);
            this.room = Mathf.Max(1, room);
            this.rooms = Mathf.Max(1, rooms);

            if (stageText)
            {
                stageText.enabled = true;
                stageText.text = string.Format(CultureInfo.InvariantCulture, StageFormat, ch, fl);
            }
        }

        /// <summary>传入状态词；房间号由本类统一追加，避免调用方与本类各写一次。</summary>
        public void SetStatus(string status)
        {
            if (!statusText) return;
            string word = string.IsNullOrWhiteSpace(status) ? DefaultStatus : status.Trim();
            // 调用方若已自带「房间 r/R」，就不再追加，保证全文只出现一次。
            if (word.Contains(RoomKeyword))
            {
                statusText.enabled = true;
                statusText.text = word;
                return;
            }
            statusText.enabled = true;
            statusText.text = string.Format(CultureInfo.InvariantCulture, RoomFormat, word, room, rooms);
        }

        public void SetDecision(string reason, bool showNext, bool showExtract)
        {
            bool hasReason = !string.IsNullOrWhiteSpace(reason);
            if (reasonText)
            {
                // 理由行只放 DecisionReason；为空时必须隐藏，绝不能复制房间号。
                reasonText.text = hasReason ? reason : string.Empty;
                reasonText.enabled = hasReason;
                reasonText.gameObject.SetActive(hasReason);
            }
            if (decisionRow) decisionRow.SetActive(hasReason || showNext || showExtract);
            if (nextFloorButton) nextFloorButton.gameObject.SetActive(showNext);
            if (extractButton) extractButton.gameObject.SetActive(showExtract);
        }
    }
}
