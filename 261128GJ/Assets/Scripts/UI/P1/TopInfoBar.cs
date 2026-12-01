using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    // Always visible P1 header: clock, kingdom resources, and the current-run earnings capsule.
    public sealed class TopInfoBar : MonoBehaviour
    {
        [SerializeField] private Text clockTime;
        [SerializeField] private Text clockDate;
        [SerializeField] private ResourcePillView goldPill;
        [SerializeField] private ResourcePillView crystalPill;
        [SerializeField] private GameObject earningsCapsule;
        [SerializeField] private Text earningsText;

        [Header("Resource labels (set on the prefab, never in code)")]
        [SerializeField] private string goldLabel;
        [SerializeField] private string crystalLabel;
        [SerializeField] private Color goldDot = Color.white;
        [SerializeField] private Color crystalDot = Color.white;

        private static readonly string[] Weekdays = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };

        private bool runMode;
        private bool earningsVisible;

        public void SetClock(DateTime now)
        {
            if (clockTime) clockTime.text = now.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (clockDate) clockDate.text = $"{now.Month}月{now.Day}日 · {Weekdays[(int)now.DayOfWeek]}";
        }

        public void SetResources(int gold, int crystal)
        {
            if (goldPill) goldPill.Bind(goldLabel, gold, goldDot);
            if (crystalPill) crystalPill.Bind(crystalLabel, crystal, crystalDot);
        }

        public void SetEarnings(int value, bool visible)
        {
            earningsVisible = visible;
            if (earningsText) earningsText.text = "+" + ResourcePillView.Number(Mathf.Max(0, value));
            ApplyEarnings();
        }

        // While a run is live the resource pills give way to the earnings capsule (HTML startRun).
        public void SetRunMode(bool running)
        {
            runMode = running;
            if (goldPill) goldPill.gameObject.SetActive(!running);
            if (crystalPill) crystalPill.gameObject.SetActive(!running);
            ApplyEarnings();
        }

        private void ApplyEarnings()
        {
            if (earningsCapsule) earningsCapsule.SetActive(runMode || earningsVisible);
        }
    }
}
