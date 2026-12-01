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

        /// <summary>未接线时的兜底色，取自样式表资源条（#a3833f / #8f7fd6）。</summary>
        private static readonly Color DefaultGoldDot = new Color32(0xa3, 0x83, 0x3f, 0xff);
        private static readonly Color DefaultCrystalDot = new Color32(0x8f, 0x7f, 0xd6, 0xff);

        private static readonly string[] Weekdays = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };

        private bool runMode;
        private bool earningsVisible;
        private int lastEarnings;

        /// <summary>本次收益的前缀，与视觉稿 `本次收益 +N` 一致。</summary>
        private const string EarningsPrefix = "本次收益 ";

        public void SetClock(DateTime now)
        {
            if (clockTime)
            {
                clockTime.enabled = true;
                clockTime.text = now.ToString("HH:mm", CultureInfo.InvariantCulture);
            }
            if (clockDate)
            {
                clockDate.enabled = true;
                clockDate.text = $"{now.Month}月{now.Day}日 · {Weekdays[(int)now.DayOfWeek]}";
            }
        }

        public void SetResources(int gold, int crystal)
        {
            // 两条药丸每次都要写，包括数值为 0——显示「0」是正确的，留白不是。
            if (goldPill)
                goldPill.Bind(
                    string.IsNullOrWhiteSpace(goldLabel) ? ResourcePillView.FallbackGoldLabel : goldLabel,
                    gold,
                    goldDot == Color.white ? DefaultGoldDot : goldDot);

            if (crystalPill)
                crystalPill.Bind(
                    string.IsNullOrWhiteSpace(crystalLabel) ? ResourcePillView.FallbackCrystalLabel : crystalLabel,
                    crystal,
                    crystalDot == Color.white ? DefaultCrystalDot : crystalDot);
        }

        public void SetEarnings(int value, bool visible)
        {
            lastEarnings = Mathf.Max(0, value);
            earningsVisible = visible;
            WriteEarnings();
            ApplyEarnings();
        }

        // While a run is live the resource pills give way to the earnings capsule (HTML startRun).
        public void SetRunMode(bool running)
        {
            runMode = running;
            // 药丸是「隐藏」而不是「变暗」：直接关掉节点，避免残留空心胶囊。
            if (goldPill) goldPill.gameObject.SetActive(!running);
            if (crystalPill) crystalPill.gameObject.SetActive(!running);
            // 即使调用方在 SetRunMode 之前没写 SetEarnings，也要落到「本次收益 +0」而不是空白。
            WriteEarnings();
            ApplyEarnings();
        }

        /// <summary>无条件写入收益文案并启用 Text，保证数值为 0 时也渲染。</summary>
        private void WriteEarnings()
        {
            if (!earningsText) return;
            earningsText.enabled = true;
            earningsText.text = EarningsPrefix + "+" + ResourcePillView.Number(lastEarnings);
        }

        private void ApplyEarnings()
        {
            if (earningsCapsule) earningsCapsule.SetActive(runMode || earningsVisible);
        }
    }
}
