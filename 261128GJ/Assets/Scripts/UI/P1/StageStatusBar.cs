using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// The stage line under the header: current stage, live status and the single boss-gate decision.
    /// Per v2 there is no player-initiated retreat, so the extract button exists only for the
    /// tutorial / forced-settlement state and must stay hidden during a formal auto run.
    /// 两个按钮以前只被 SetActive、没有任何订阅；现由本类广播点击，调用方（P1 → Bootstrap）转发。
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
        private bool wired;

        /// <summary>「继续深入」被点击：调用方应推进到下一层。</summary>
        public event Action NextFloorClicked;

        /// <summary>「撤离」被点击：仅教程/强制结算态可见，调用方转发到既有的回归路径。</summary>
        public event Action ExtractClicked;

        /// <summary>StageText 只描述大关与关卡号，例：`第 1 大关 · 1-2`。</summary>
        private const string StageFormat = "第 {0} 大关 · {0}-{1}";

        /// <summary>StatusText 只描述状态词，例：`战斗中`。</summary>
        private const string DefaultStatus = "战斗中";

        /// <summary>房间号只在 StatusText 出现一次，例：`战斗中 · 房间 2/5`。</summary>
        private const string RoomFormat = "{0} · 房间 {1}/{2}";

        /// <summary>用于识别调用方是否已经自带房间号，避免重复追加。</summary>
        private const string RoomKeyword = "房间";

        private void Awake() => Wire();

        private void OnEnable()
        {
            // 场景里引用可能在 Awake 之后才绑定（视加载顺序），补一次，Wire 自身幂等。
            Wire();
        }

        private void OnDestroy()
        {
            if (nextFloorButton) nextFloorButton.onClick.RemoveListener(OnNextFloor);
            if (extractButton) extractButton.onClick.RemoveListener(OnExtract);
        }

        private void Wire()
        {
            if (wired) return;
            if (!nextFloorButton && !extractButton) return;
            wired = true;
            if (nextFloorButton) nextFloorButton.onClick.AddListener(OnNextFloor);
            if (extractButton) extractButton.onClick.AddListener(OnExtract);
        }

        private void OnNextFloor() => NextFloorClicked?.Invoke();

        private void OnExtract() => ExtractClicked?.Invoke();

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
