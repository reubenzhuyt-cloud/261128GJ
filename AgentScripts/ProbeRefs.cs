using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using ExpeditionAnew.UI;

public static class ProbeRefs
{
    public static void Run()
    {
        var view = Object.FindAnyObjectByType<P2View>();
        if (!view) { Debug.Log("REFS no P2View"); return; }
        var so = new SerializedObject(view);
        var sb = new StringBuilder("REFS {");
        foreach (var name in new[] { "gearSummaryLabel", "gearCountLabel" })
        {
            var prop = so.FindProperty(name);
            var text = prop != null ? prop.objectReferenceValue as Text : null;
            sb.Append("\"").Append(name).Append("\":").Append(text ? "\"" + text.transform.name + "|" + text.text.Replace("\"", "'") + "\"" : "null").Append(',');
        }
        var gearGrid = so.FindProperty("gearGrid")?.objectReferenceValue;
        sb.Append("\"gearGrid\":").Append(gearGrid ? ((Component)gearGrid).transform.name : "null");
        var behaviour = gearGrid as MonoBehaviour;
        if (behaviour)
        {
            var gso = new SerializedObject(behaviour);
            var items = gso.FindProperty("items");
            sb.Append(",\"gearItems\":").Append(items != null && items.isArray ? items.arraySize : -1);
        }
        sb.Append('}');
        Debug.Log(sb.ToString());
    }
}
