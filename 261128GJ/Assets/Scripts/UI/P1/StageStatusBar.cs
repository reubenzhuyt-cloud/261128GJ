using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// The stage line under the header: current stage, live status and the single boss-gate decision.
    /// Per v2 there is no player-initiated retreat, so the extract button exists only for the
    /// tutorial / forced-settlement state and must stay hidden during a formal auto run.
    /// </summary>
    public sealed class StageStatusBar : MonoBehaviour
    {
        [SerializeField] private Text stageText;
        [SerializeField] private Text statusText;
        [SerializeField] private Text reasonText;
        [SerializeField] private Button nextFloorButton;
        [SerializeField] private Button extractButton;
        [SerializeField] private GameObject decisionRow;

        public void SetStage(int chapter, int floor, int room, int rooms)
        {
            if (!stageText) return;
            int ch = Mathf.Max(1, chapter);
            int fl = Mathf.Max(1, floor);
            stageText.text = string.Format(CultureInfo.InvariantCulture,
                "第 {0} 大关 · {0}-{1} · 房间 {2}/{3}",
                ch, fl, Mathf.Max(0, room), Mathf.Max(1, rooms));
        }

        public void SetStatus(string status)
        {
            if (statusText) statusText.text = status ?? "";
        }

        public void SetDecision(string reason, bool showNext, bool showExtract)
        {
            bool hasReason = !string.IsNullOrEmpty(reason);
            if (reasonText)
            {
                reasonText.text = reason ?? "";
                reasonText.gameObject.SetActive(hasReason);
            }
            if (decisionRow) decisionRow.SetActive(hasReason || showNext || showExtract);
            if (nextFloorButton) nextFloorButton.gameObject.SetActive(showNext);
            if (extractButton) extractButton.gameObject.SetActive(showExtract);
        }
    }
}
