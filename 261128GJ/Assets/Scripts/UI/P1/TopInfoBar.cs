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

        private static readonly Color GoldDot = new(.64f, .51f, .25f);
        private static readonly Color CrystalDot = new(.56f, .50f, .84f);
        private static readonly string[] Weekdays = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };

        private bool runMode;
        private bool earningsVisible;

        public void SetClock(DateTime now)
        {
            if (clockTime) clockTime.text = now.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (clockDate)
                clockDate.text = $"{now.Month}月{now.Day}日 · {Weekdays[(int)now.DayOfWeek]}";
        }

        public void SetResources(int gold, int crystal)
        {
            if (goldPill) goldPill.Bind("王国币", gold, GoldDot);
            if (crystalPill) crystalPill.Bind("黑晶矿", crystal, CrystalDot);
        }

        public void SetEarnings(int value, bool visible)
        {
            earningsVisible = visible;
            if (earningsText) earningsText.text = value > 0 ? "+" + ResourcePillView.Number(value) : "+0";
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
