using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 升级卡两列手工布局。容器高度是唯一真源：
    ///   height = rows * cardHeight + (rows - 1) * Gap
    /// 容器改写成顶部横向拉伸锚点；容器与卡片（容器父级）上的 LayoutElement 也一并推到同一数值，
    /// 层层向上把 ScrollRect 的内容撑高，因此不再依赖场景里写死的 216。
    /// 尺寸未就绪（宽度为 0）时不报错，而是记 pending，在下一帧或尺寸变化后重试。
    /// </summary>
    public sealed class UpgradeGridView : MonoBehaviour
    {
        private const int Columns = 2;
        private const float Gap = 8f;

        /// <summary>低于该宽度视为「父级布局尚未就绪」，不能据此算格宽。</summary>
        private const float MinReadableWidth = 8f;

        /// <summary>卡片高度必须为正，否则无法分行。</summary>
        private const float MinReadableHeight = 1f;

        /// <summary>卡片本体之外（标题 + 内边距 + 间距）的兜底高度，仅在既无布局组又无法实测时使用。</summary>
        private const float FallbackChromeHeight = 50f;

        /// <summary>尺寸未就绪时最多补算的帧数；之后由下一次尺寸变化触发。</summary>
        private const int PendingRetries = 2;

        [SerializeField] private RectTransform container;
        [SerializeField] private UpgradeCardView cardPrefab;
        [SerializeField] private float cardHeight;

        private readonly List<UpgradeCardView> cards = new();
        private bool arranging;
        private bool pending;
        private int pendingBudget;
        private int cardCount;

        public event Action<UpgradeCardData> CardClicked;

        /// <summary>最近一次排版得到的行数；尚未排版成功时为 0。</summary>
        public int Rows { get; private set; }

        /// <summary>最近一次排版写入容器的高度（像素）；尚未排版成功时为 0。</summary>
        public float ContentHeight { get; private set; }

        /// <summary>当前应摆放的卡片数量（SetCards 入参数量）。</summary>
        public int CardCount => cardCount;

        /// <summary>是否还有一次排版没落地（尺寸未就绪或待重排）。</summary>
        public bool HasPendingArrange => pending;

        private void OnEnable()
        {
            // 页面刚激活时 rect 可能仍为 0；先试一次，失败了在随后几帧内补算。
            RequestArrange();
        }

        private void LateUpdate()
        {
            if (!pending || pendingBudget <= 0) return;
            pendingBudget--;
            TryArrange();
        }

        private void OnDestroy()
        {
            for (int i = 0; i < cards.Count; i++)
                if (cards[i]) cards[i].Clicked -= Forward;
        }

        /// <summary>自身 RectTransform 尺寸变化时重排，这是首帧宽度从 0 变真实值的可靠触发点。</summary>
        private void OnRectTransformDimensionsChange()
        {
            RequestArrange();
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
            cardCount = wanted;
            RequestArrange();
        }

        /// <summary>
        /// 材料判定。**已达上限的卡不参与**：上限不是材料问题，任何一次材料刷新都不该把它洗白。
        /// 零消耗不算「不足」：只有真正需要的资源才参与比较。
        /// </summary>
        private static bool Lacks(int have, int need) => need > 0 && have < need;

        public void RefreshAffordability(int gold, int material)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                if (!cards[i] || !cards[i].gameObject.activeSelf) continue;
                if (cards[i].AtLimit)
                {
                    // 满级卡：保持红框，但材料标记本身无意义，交由 AtLimit 决定 Blocked。
                    cards[i].SetUnaffordable(false);
                    continue;
                }
                var data = cards[i].Data;
                cards[i].SetUnaffordable(Lacks(gold, data.costGold) || Lacks(material, data.costMaterial));
            }
        }

        public void RefreshAffordability(int gold, IReadOnlyDictionary<string, int> materials)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                if (!cards[i] || !cards[i].gameObject.activeSelf) continue;
                if (cards[i].AtLimit)
                {
                    // 满级卡：保持红框，但材料标记本身无意义，交由 AtLimit 决定 Blocked。
                    // 用 SetUnaffordable(false) 而不是 ClearAffordability()：后者会连
                    // AffordabilityKnown 一起清掉，而这里确实看过材料。
                    cards[i].SetUnaffordable(false);
                    continue;
                }
                var data = cards[i].Data;
                // 没有材料快照 ≠ 材料不足：宁可不上红框，也不能把所有卡误判成买不起。
                if (materials == null)
                {
                    cards[i].ClearAffordability();
                    continue;
                }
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

        /// <summary>
        /// 重排一次。返回 false 表示尺寸还没就绪，调用方应保留 pending 以便重试。
        /// 写 LayoutElement 会触发布局重建，重建又会回调 OnRectTransformDimensionsChange，
        /// 因此必须靠 arranging 挡住重入。
        /// </summary>
        private bool Arrange()
        {
            float width = ResolveWidth();
            if (width <= MinReadableWidth) return false;

            float cellWidth = (width - Gap * (Columns - 1)) / Columns;
            if (cellWidth <= 0f) return false;

            float height = ResolveCardHeight();
            if (height <= MinReadableHeight) return false;

            for (int i = 0; i < cardCount && i < cards.Count; i++)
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

            int rows = (cardCount + Columns - 1) / Columns;
            float content = rows > 0 ? rows * height + (rows - 1) * Gap : 0f;

            Rows = rows;
            ContentHeight = content;
            ApplyContainerHeight(content);
            ApplyParentHeight(content);
            return true;
        }

        private void TryArrange()
        {
            if (arranging) return;
            if (!container || !isActiveAndEnabled)
            {
                pending = true;
                return;
            }

            arranging = true;
            try
            {
                pending = !Arrange();
            }
            finally
            {
                arranging = false;
            }
        }

        /// <summary>请求一次重排；尺寸没就绪时保留 pending 预算，随后几帧继续补算。</summary>
        private void RequestArrange()
        {
            pending = true;
            TryArrange();
            if (pending) pendingBudget = PendingRetries;
        }

        /// <summary>
        /// 宽度优先读容器自身 rect；仍是 0（容器锚点初始为 0 尺寸）时退到父级宽度。
        /// 父级宽度由它的父级（布局组 / 视口）决定，所以必要时先重建祖级布局再重读。
        /// 全部读不到时返回 0，调用方据此保留 pending。
        /// </summary>
        private float ResolveWidth()
        {
            if (!container) return 0f;

            float width = container.rect.width;
            if (width > MinReadableWidth) return width;

            if (!(container.parent is RectTransform parent)) return 0f;

            width = parent.rect.width;
            if (width > MinReadableWidth) return width;

            if (parent.parent is RectTransform grand)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(grand);
                width = parent.rect.width;
            }
            if (width <= MinReadableWidth)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(parent);
                width = parent.rect.width;
            }
            return width;
        }

        private float ResolveCardHeight()
        {
            if (cardHeight > 0f) return cardHeight;
            return cardPrefab && cardPrefab.transform is RectTransform prefabRect ? prefabRect.rect.height : 0f;
        }

        /// <summary>
        /// 写入容器高度。父级若挂着 LayoutGroup，锚点与 sizeDelta 都由布局组驱动（ChildControlHeight），
        /// 此时唯一有效的通道是容器的 LayoutElement；没有布局组时才手工改成顶部横向拉伸。
        /// </summary>
        private void ApplyContainerHeight(float content)
        {
            bool driven = container.parent && container.parent.GetComponent<LayoutGroup>();

            if (!driven)
            {
                var stretchTop = new Vector2(0f, 1f);
                var stretchTopRight = new Vector2(1f, 1f);
                var topPivot = new Vector2(0.5f, 1f);
                if (container.anchorMin != stretchTop || container.anchorMax != stretchTopRight ||
                    container.pivot != topPivot)
                {
                    container.anchorMin = stretchTop;
                    container.anchorMax = stretchTopRight;
                    container.pivot = topPivot;
                }
                if (!Mathf.Approximately(container.sizeDelta.y, content) ||
                    !Mathf.Approximately(container.sizeDelta.x, 0f))
                    container.sizeDelta = new Vector2(0f, content);
            }
            else if (!Mathf.Approximately(container.sizeDelta.y, content))
            {
                // 布局组尚未重建时先写进去，保证布局没接管前高度也已正确。
                container.sizeDelta = new Vector2(container.sizeDelta.x, content);
            }

            var element = container.GetComponent<LayoutElement>();
            if (!element) return;
            element.minHeight = content;
            element.preferredHeight = content;
        }

        /// <summary>
        /// 卡片（容器的父级）若挂了 LayoutElement，就把它一起推高：内容高度 + 卡片本体之外的固定高度。
        /// 卡片本体高度优先按布局组（内边距 + 间距 + 其它子项首选高）算，算不出才退回实测差值。
        /// </summary>
        private void ApplyParentHeight(float content)
        {
            if (!(container.parent is RectTransform card)) return;
            var element = card.GetComponent<LayoutElement>();
            if (!element) return;

            float total = content + MeasureChrome(card);
            if (Mathf.Approximately(element.minHeight, total) &&
                Mathf.Approximately(element.preferredHeight, total)) return;

            element.minHeight = total;
            element.preferredHeight = total;
        }

        /// <summary>卡片内除容器外的固定高度：内边距 + 子项间距 + 其它子项首选高。</summary>
        private float MeasureChrome(RectTransform card)
        {
            var group = card.GetComponent<VerticalLayoutGroup>();
            if (group)
            {
                var padding = group.padding;
                float chrome = padding.top + padding.bottom;
                int others = 0;
                for (int i = 0; i < card.childCount; i++)
                {
                    if (card.GetChild(i) == container) continue;
                    chrome += ChildPreferredHeight(card.GetChild(i));
                    others++;
                }
                if (others > 0) chrome += group.spacing * others;
                return chrome > 0f ? chrome : FallbackChromeHeight;
            }

            float measured = card.rect.height - container.rect.height;
            return measured > 0f ? measured : FallbackChromeHeight;
        }

        private static float ChildPreferredHeight(Transform child)
        {
            var element = child.GetComponent<LayoutElement>();
            if (element && element.preferredHeight >= 0f) return element.preferredHeight;
            return child is RectTransform rect ? rect.rect.height : 0f;
        }
    }
}
