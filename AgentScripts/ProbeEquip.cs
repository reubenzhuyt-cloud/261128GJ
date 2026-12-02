using System.Text;
using UnityEngine;
using UnityEngine.UI;
using ExpeditionAnew.UI;

public static class ProbeEquip
{
    public static void Run()
    {
        var view = Object.FindAnyObjectByType<P2View>();
        if (!view) { Debug.Log("PROBE no P2View"); return; }
        var sb = new StringBuilder("PROBE {");
        var content = view.transform.Find("Viewport/Content");
        var equip = content ? content.Find("EquipCard") : null;

        sb.Append("\"texts\":[");
        bool first = true;
        foreach (var text in equip ? equip.GetComponentsInChildren<Text>(true) : new Text[0])
        {
            if (text.transform.parent && text.transform.parent.name != "EquipCard" && text.transform.parent.name != "GearSummaryLabel" && text.transform.parent.name != "GearGrid") continue;
            var rect = text.transform as RectTransform;
            if (!first) sb.Append(',');
            first = false;
            sb.Append("{\"name\":\"").Append(text.transform.name)
                .Append("\",\"text\":\"").Append(text.text.Replace("\"", "'"))
                .Append("\",\"x\":").Append(rect ? rect.rect.x.ToString("0") : "0")
                .Append(",\"w\":").Append(rect ? rect.rect.width.ToString("0") : "0")
                .Append(",\"enabled\":").Append(text.enabled ? "true" : "false")
                .Append('}');
        }

        sb.Append("],\"container\":{");
        var container = equip ? equip.Find("Container") : null;
        sb.Append("\"children\":").Append(container ? container.childCount : -1);
        var grid = equip ? equip.GetComponent<UpgradeGridView>() : null;
        sb.Append(",\"cardCount\":").Append(grid ? grid.CardCount : -1);
        sb.Append(",\"rows\":").Append(grid ? grid.Rows : -1);
        sb.Append(",\"childrenDetail\":[");
        if (container)
        {
            for (int i = 0; i < container.childCount; i++)
            {
                var child = container.GetChild(i);
                var rect = child as RectTransform;
                var group = child.GetComponent<CanvasGroup>();
                if (i > 0) sb.Append(',');
                sb.Append("{\"name\":\"").Append(child.name).Append("\",\"active\":")
                    .Append(child.gameObject.activeSelf ? "true" : "false")
                    .Append(",\"pos\":\"").Append(rect ? rect.anchoredPosition.ToString("0") : "")
                    .Append("\",\"size\":\"").Append(rect ? rect.rect.size.ToString("0") : "")
                    .Append("\",\"alpha\":").Append(group ? group.alpha.ToString("0.##") : "1")
                    .Append('}');
            }
        }
        sb.Append("]}");
        sb.Append('}');
        Debug.Log(sb.ToString());
    }
}
