using System.Text;
using UnityEngine;
using UnityEngine.UI;
using ExpeditionAnew.UI;

public static class MeasureP2
{
    private static P2View View => Object.FindFirstObjectByType<P2View>();

    public static void Show()
    {
        var view = View;
        if (!view)
        {
            Debug.Log("MEASURE missing P2View");
            return;
        }

        var pager = Object.FindFirstObjectByType<PagePager>();
        if (pager) pager.GoTo(1, false);

        var group = view.GetComponent<CanvasGroup>();
        if (group)
        {
            group.alpha = 1f;
            group.interactable = true;
            group.blocksRaycasts = true;
        }

        Canvas.ForceUpdateCanvases();
        var content = view.transform.Find("Viewport/Content") as RectTransform;
        if (content) LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        Canvas.ForceUpdateCanvases();
        Debug.Log("MEASURE shown page=" + (pager ? pager.CurrentPage : -1));
    }

    public static void PrepareP2()
    {
        var view = View;
        if (!view) { Debug.Log("MEASURE missing P2View"); return; }

        int hidden = 0;
        foreach (var behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!behaviour) continue;
            var type = behaviour.GetType().Name;
            if (type != "SettlementSheet" && type != "ItemDetailSheet" && type != "CompareSheet") continue;
            if (!behaviour.gameObject.activeSelf) continue;
            behaviour.gameObject.SetActive(false);
            hidden++;
        }

        var pager = Object.FindFirstObjectByType<PagePager>();
        if (pager) pager.GoTo(1, false);

        var group = view.GetComponent<CanvasGroup>();
        if (group)
        {
            group.alpha = 1f;
            group.interactable = true;
            group.blocksRaycasts = true;
        }

        var scroll = view.GetComponent<ScrollRect>();
        if (scroll) scroll.verticalNormalizedPosition = 1f;

        Canvas.ForceUpdateCanvases();
        var content = view.transform.Find("Viewport/Content") as RectTransform;
        if (content) LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        Canvas.ForceUpdateCanvases();
        Debug.Log("MEASURE prepared page=" + (pager ? pager.CurrentPage : -1) + " hiddenSheets=" + hidden);
    }

    public static void ScrollBottom()
    {
        ScrollTo(0f);
    }

    public static void ScrollTop()
    {
        ScrollTo(1f);
    }

    private static void ScrollTo(float position)
    {
        var view = View;
        if (!view) return;
        var scroll = view.GetComponent<ScrollRect>();
        if (scroll) scroll.verticalNormalizedPosition = position;
        Canvas.ForceUpdateCanvases();
        Debug.Log("MEASURE scroll=" + position);
    }

    public static void Report()
    {
        var view = View;
        if (!view) { Debug.Log("MEASURE missing P2View"); return; }

        Canvas.ForceUpdateCanvases();
        var content = view.transform.Find("Viewport/Content") as RectTransform;
        if (content) LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        Canvas.ForceUpdateCanvases();

        var sb = new StringBuilder("MEASURE {");
        AppendGrid(sb, "attribute", content ? content.Find("AttributeCard") : null);
        sb.Append(',');
        AppendGrid(sb, "facility", content ? content.Find("FacilityCard") : null);
        sb.Append(',');
        AppendLabels(sb, content);
        sb.Append(',');
        var scroll = view.GetComponent<ScrollRect>();
        var viewport = view.transform.Find("Viewport") as RectTransform;
        sb.Append("\"scrollContent\":").Append(content ? content.rect.height.ToString("0.##") : "null");
        sb.Append(",\"scrollViewport\":").Append(viewport ? viewport.rect.height.ToString("0.##") : "null");
        sb.Append(",\"verticalNormalizedPosition\":")
            .Append(scroll ? scroll.verticalNormalizedPosition.ToString("0.###") : "null");
        sb.Append('}');
        Debug.Log(sb.ToString());
    }

    private static void AppendGrid(StringBuilder sb, string name, Transform card)
    {
        sb.Append('"').Append(name).Append("\":{");
        if (!card)
        {
            sb.Append("\"missing\":true}");
            return;
        }

        var grid = card.GetComponent<UpgradeGridView>();
        var cardRect = card as RectTransform;
        var container = card.Find("Container") as RectTransform;
        var element = card.GetComponent<LayoutElement>();
        sb.Append("\"cardCount\":").Append(grid ? grid.CardCount : -1);
        sb.Append(",\"rows\":").Append(grid ? grid.Rows : -1);
        sb.Append(",\"contentHeight\":").Append(grid ? grid.ContentHeight.ToString("0.##") : "null");
        sb.Append(",\"pending\":").Append(grid && grid.HasPendingArrange ? "true" : "false");
        sb.Append(",\"cardHeight\":").Append(cardRect ? cardRect.rect.height.ToString("0.##") : "null");
        sb.Append(",\"cardMinHeight\":").Append(element ? element.minHeight.ToString("0.##") : "none");
        sb.Append(",\"cardPreferredHeight\":").Append(element ? element.preferredHeight.ToString("0.##") : "none");
        sb.Append(",\"containerHeight\":").Append(container ? container.rect.height.ToString("0.##") : "null");
        sb.Append(",\"containerLayoutElement\":")
            .Append(container && container.GetComponent<LayoutElement>() ? "true" : "false");
        sb.Append(",\"containerRectMask\":")
            .Append(container && container.GetComponent<RectMask2D>() ? "true" : "false");
        sb.Append(",\"visibleCards\":").Append(grid ? CountVisible(card) : 0);
        sb.Append('}');
    }

    private static int CountVisible(Transform container)
    {
        var inner = container.Find("Container");
        int count = 0;
        if (!inner) return 0;
        for (int i = 0; i < inner.childCount; i++)
            if (inner.GetChild(i).gameObject.activeSelf) count++;
        return count;
    }

    private static void AppendLabels(StringBuilder sb, RectTransform content)
    {
        var summary = content ? content.Find("EquipCard/GearSummaryLabel") : null;
        var count = summary ? summary.Find("GearCountLabel") : null;
        sb.Append("\"gearSummary\":").Append(Quote(summary ? summary.GetComponent<Text>()?.text : null));
        sb.Append(",\"gearCount\":").Append(Quote(count ? count.GetComponent<Text>()?.text : null));
    }

    private static string Quote(string value) =>
        value == null ? "null" : "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}
