using System.Text;
using UnityEngine;
using UnityEngine.UI;
using ExpeditionAnew.UI;

public static class ProbeCards
{
    public static void Run()
    {
        var view = Object.FindAnyObjectByType<P2View>();
        if (!view) { Debug.Log("CARDS no P2View"); return; }
        var content = view.transform.Find("Viewport/Content");
        foreach (var cardName in new[] { "AttributeCard", "FacilityCard" })
        {
            var card = content ? content.Find(cardName) : null;
            var container = card ? card.Find("Container") : null;
            var cardRect = card as RectTransform;
            var containerRect = container as RectTransform;
            var grid = card ? card.GetComponent<UpgradeGridView>() : null;
            var sb = new StringBuilder("CARDS " + cardName
                + " cardRect=" + (cardRect ? cardRect.rect.size.ToString("0") : "null")
                + " containerRect=" + (containerRect ? containerRect.rect.size.ToString("0") : "null")
                + " count=" + (grid ? grid.CardCount : -1)
                + " rows=" + (grid ? grid.Rows : -1)
                + " content=" + (grid ? grid.ContentHeight.ToString("0") : "-1")
                + " children=" + (container ? container.childCount : -1) + " [");
            if (container)
            {
                for (int i = 0; i < container.childCount; i++)
                {
                    var child = container.GetChild(i);
                    var rect = child as RectTransform;
                    var group = child.GetComponent<CanvasGroup>();
                    var image = child.GetComponent<Image>();
                    sb.Append(child.name)
                        .Append(" act=").Append(child.gameObject.activeSelf)
                        .Append(" pos=").Append(rect ? rect.anchoredPosition.ToString("0") : "")
                        .Append(" size=").Append(rect ? rect.rect.size.ToString("0") : "")
                        .Append(" a=").Append(group ? group.alpha.ToString("0.##") : "1");
                    if (image) sb.Append(" img=").Append(image.color.ToString("0.##"));
                    sb.Append(';');
                }
            }
            sb.Append(']');
            Debug.Log(sb.ToString());
        }
    }
}
