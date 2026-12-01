using System;
using System.Collections.Generic;
using UnityEngine;

namespace ExpeditionAnew.UI
{
    public sealed class UpgradeGridView : MonoBehaviour
    {
        private const int Columns = 2;
        private const float Gap = 8f;

        [SerializeField] private RectTransform container;
        [SerializeField] private UpgradeCardView cardPrefab;
        [SerializeField] private float cardHeight;

        private readonly List<UpgradeCardView> cards = new();

        public event Action<UpgradeCardData> CardClicked;

        private void OnDestroy()
        {
            for (int i = 0; i < cards.Count; i++)
                if (cards[i]) cards[i].Clicked -= Forward;
        }

        private void Forward(UpgradeCardData data) => CardClicked?.Invoke(data);

        public void SetCards(IReadOnlyList<UpgradeCardData> data)
        {
            if (!container) return;
            int wanted = data?.Count ?? 0;
            for (int i = 0; i < wanted; i++)
            {
                var card = GetCard(i);
                if (!card) continue;
                card.gameObject.SetActive(true);
                card.Bind(data[i]);
            }
            for (int i = wanted; i < cards.Count; i++)
                if (cards[i]) cards[i].gameObject.SetActive(false);
            Arrange(wanted);
        }

        /// <summary>零消耗不算「不足」：只有真正需要的资源才参与比较。</summary>
        private static bool Lacks(int have, int need) => need > 0 && have < need;

        public void RefreshAffordability(int gold, int material)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                if (!cards[i] || !cards[i].gameObject.activeSelf) continue;
                var data = cards[i].Data;
                cards[i].SetUnaffordable(Lacks(gold, data.costGold) || Lacks(material, data.costMaterial));
            }
        }

        public void RefreshAffordability(int gold, IReadOnlyDictionary<string, int> materials)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                if (!cards[i] || !cards[i].gameObject.activeSelf) continue;
                var data = cards[i].Data;
                int have = Have(materials, data);
                cards[i].SetUnaffordable(Lacks(gold, data.costGold) || Lacks(have, data.costMaterial));
            }
        }

        private static int Have(IReadOnlyDictionary<string, int> materials, UpgradeCardData data)
        {
            if (materials == null) return 0;
            if (!string.IsNullOrEmpty(data.materialId) && materials.TryGetValue(data.materialId, out var byId))
                return byId;
            if (!string.IsNullOrEmpty(data.materialName) && materials.TryGetValue(data.materialName, out var byName))
                return byName;
            return 0;
        }

        public void PlayReject(UpgradeCardData data)
        {
            for (int i = 0; i < cards.Count; i++)
                if (cards[i] && cards[i].Data.id == data.id) cards[i].PlayReject();
        }

        private UpgradeCardView GetCard(int index)
        {
            while (cards.Count <= index)
            {
                if (!cardPrefab) return null;
                var card = Instantiate(cardPrefab, container);
                card.Clicked += Forward;
                cards.Add(card);
                if (cards.Count > 64) break;
            }
            return index < cards.Count ? cards[index] : null;
        }

        private void Arrange(int count)
        {
            if (!container) return;
            float width = container.rect.width;
            if (width < 8f && container.parent is RectTransform parent) width = parent.rect.width;
            if (width < 8f) return;

            float cellWidth = (width - Gap * (Columns - 1)) / Columns;
            float height = cardHeight > 0f
                ? cardHeight
                : cardPrefab && cardPrefab.transform is RectTransform prefabRect ? prefabRect.rect.height : 0f;
            if (height <= 0f) return;

            for (int i = 0; i < count && i < cards.Count; i++)
            {
                var card = cards[i];
                if (!card || !(card.transform is RectTransform rect)) continue;
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0f, 1f);
                rect.sizeDelta = new Vector2(cellWidth, height);
                int row = i / Columns;
                int column = i % Columns;
                rect.anchoredPosition = new Vector2(column * (cellWidth + Gap), -row * (height + Gap));
            }

            int rows = (count + Columns - 1) / Columns;
            container.sizeDelta = new Vector2(container.sizeDelta.x, rows > 0 ? rows * height + (rows - 1) * Gap : 0f);
        }
    }
}
