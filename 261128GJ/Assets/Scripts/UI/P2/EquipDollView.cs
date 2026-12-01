using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    public readonly struct EquipmentSlotData
    {
        public readonly int index;
        public readonly string slotId;
        public readonly string slotName;
        public readonly Sprite icon;
        public readonly bool filled;
        public readonly int value;

        public EquipmentSlotData(int index, string slotId, string slotName, Sprite icon, bool filled, int value)
        {
            this.index = index;
            this.slotId = slotId;
            this.slotName = slotName;
            this.icon = icon;
            this.filled = filled;
            this.value = value;
        }

        public static EquipmentSlotData Empty(int index, string slotId, string slotName) =>
            new(index, slotId, slotName, null, false, 0);
    }

    public sealed class EquipDollView : MonoBehaviour
    {
        public const int SlotCount = 5;
        public static readonly string[] SlotIds = { "weapon", "head", "chest", "legs", "feet" };

        [SerializeField] private EquipSlotView weapon;
        [SerializeField] private EquipSlotView head;
        [SerializeField] private EquipSlotView chest;
        [SerializeField] private EquipSlotView legs;
        [SerializeField] private EquipSlotView feet;
        [SerializeField] private Text powerText;
        [SerializeField] private Image[] dollSilhouette = Array.Empty<Image>();

        private EquipSlotView[] slots;
        private bool wired;

        public event Action<int> SlotClicked;

        private void Awake()
        {
            slots = new[] { weapon, head, chest, legs, feet };
            Wire();
        }

        private void OnEnable()
        {
            if (slots == null) slots = new[] { weapon, head, chest, legs, feet };
            Wire();
        }

        private void OnDestroy()
        {
            if (slots == null) return;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i]) slots[i].Clicked -= ForwardClick;
        }

        private void Wire()
        {
            if (wired || slots == null) return;
            wired = true;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i]) slots[i].Clicked += ForwardClick;
        }

        private void ForwardClick(int index) => SlotClicked?.Invoke(index);

        public void BindSlots(IReadOnlyList<EquipmentSlotData> data)
        {
            if (slots == null) slots = new[] { weapon, head, chest, legs, feet };
            for (int i = 0; i < slots.Length; i++)
            {
                if (!slots[i]) continue;
                var entry = data != null && i < data.Count
                    ? data[i]
                    : EquipmentSlotData.Empty(i, SlotIds[i], SlotIds[i]);
                slots[i].Bind(entry.index, entry.slotName, entry.icon, entry.filled);
            }
        }

        public void SetSilhouetteVisible(bool visible)
        {
            if (dollSilhouette == null) return;
            for (int i = 0; i < dollSilhouette.Length; i++)
                if (dollSilhouette[i]) dollSilhouette[i].enabled = visible;
        }

        public void SetPower(int power)
        {
            if (powerText) powerText.text = power.ToString();
        }
    }
}
