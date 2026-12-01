using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 结算表，对应样式表 .sheet / .sheet-card：结果图标、标题、说明、战利品药丸、遗失装备、两个按钮。
    /// </summary>
    public sealed class SettlementSheet : SheetBase
    {
        [Header("结果")]
        [SerializeField] private Image resultIcon;
        [SerializeField] private Text resultIconText;
        [SerializeField] private Text titleText;
        [SerializeField] private Text descriptionText;

        [Header("战利品药丸")]
        [SerializeField] private RectTransform pillContainer;
        [SerializeField] private Image pillPrefab;

        [Header("遗失装备")]
        [SerializeField] private RectTransform lostContainer;
        [SerializeField] private Text lostPrefab;

        [Header("按钮")]
        [SerializeField] private Button homeButton;
        [SerializeField] private Button restartButton;

        private readonly List<GameObject> spawned = new();
        private SettlementData data;

        public event Action HomeClicked;
        public event Action RestartClicked;

        public SettlementData Data => data;

        protected override void Awake()
        {
            base.Awake();
            if (homeButton) homeButton.onClick.AddListener(OnHome);
            if (restartButton) restartButton.onClick.AddListener(OnRestart);
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (homeButton) homeButton.onClick.RemoveListener(OnHome);
            if (restartButton) restartButton.onClick.RemoveListener(OnRestart);
        }

        public void Open(SettlementData settlement)
        {
            data = settlement;
            Apply(settlement);
            Show();
        }

        private void OnHome() => HomeClicked?.Invoke();

        private void OnRestart() => RestartClicked?.Invoke();

        private void Apply(SettlementData settlement)
        {
            bool success = settlement.Success;

            if (resultIcon) resultIcon.color = success ? UiTheme.GoldLight : UiTheme.Danger;

            if (resultIconText)
            {
                resultIconText.text = success ? "✓" : "✕";
                resultIconText.color = success ? UiTheme.GoldDeep : UiTheme.Danger;
            }

            if (titleText) titleText.text = string.IsNullOrEmpty(settlement.Title) ? (success ? "远征成功" : "远征失败") : settlement.Title;
            if (descriptionText) descriptionText.text = settlement.Description ?? string.Empty;

            RebuildPills(settlement.Items, success);
            RebuildLost(settlement.LostEquipmentNames);
        }

        private void RebuildPills(IReadOnlyList<ItemEntry> items, bool success)
        {
            ClearSpawned();
            if (!pillContainer || !pillPrefab) return;

            int count = items?.Count ?? 0;
            if (count == 0)
            {
                var fallback = SpawnPill(pillContainer, pillPrefab);
                var label = fallback ? fallback.GetComponentInChildren<Text>() : null;
                if (label) label.text = success ? "空手而归" : "战利品 0 件";
                return;
            }

            for (int i = 0; i < count; i++)
            {
                var entry = items[i];
                if (!entry.IsValid) continue;
                var pill = SpawnPill(pillContainer, pillPrefab);
                var label = pill ? pill.GetComponentInChildren<Text>() : null;
                if (label)
                {
                    label.text = entry.Quantity > 1 ? $"{entry.Name} ×{entry.Quantity}" : entry.Name;
                    label.color = UiTheme.GoldDeep;
                }
            }
        }

        private void RebuildLost(IReadOnlyList<string> names)
        {
            if (!lostContainer || !lostPrefab) return;

            int count = names?.Count ?? 0;
            for (int i = 0; i < count; i++)
            {
                if (string.IsNullOrEmpty(names[i])) continue;
                var label = Instantiate(lostPrefab, lostContainer);
                label.gameObject.SetActive(true);
                label.text = names[i];
                label.color = UiTheme.Danger;
                spawned.Add(label.gameObject);
            }
        }

        private Image SpawnPill(RectTransform parent, Image prefab)
        {
            var pill = Instantiate(prefab, parent);
            pill.gameObject.SetActive(true);
            spawned.Add(pill.gameObject);
            return pill;
        }

        private void ClearSpawned()
        {
            for (int i = 0; i < spawned.Count; i++)
                if (spawned[i]) Destroy(spawned[i]);
            spawned.Clear();
        }
    }

    /// <summary>结算数据。纯数据，不含任何 Unity 引用。</summary>
    public readonly struct SettlementData
    {
        public readonly bool Success;
        public readonly string Title;
        public readonly string Description;
        public readonly IReadOnlyList<ItemEntry> Items;
        public readonly IReadOnlyList<string> LostEquipmentNames;
        public readonly int FloorReached;

        public SettlementData(bool success, string title, string description,
            IReadOnlyList<ItemEntry> items = null, IReadOnlyList<string> lostEquipmentNames = null, int floorReached = 0)
        {
            Success = success;
            Title = title;
            Description = description;
            Items = items;
            LostEquipmentNames = lostEquipmentNames;
            FloorReached = floorReached;
        }
    }
}
