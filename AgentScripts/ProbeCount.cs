using UnityEngine;
using ExpeditionAnew.UI;

public static class ProbeCount
{
    public static void Run()
    {
        var views = Object.FindObjectsByType<P2View>(FindObjectsInactive.Include);
        var sb = new System.Text.StringBuilder("COUNT views=" + views.Length);
        foreach (var v in views)
        {
            var root = v.transform;
            var path = root.name;
            while (root.parent) { root = root.parent; path = root.name + "/" + path; }
            sb.Append(" | ").Append(path)
                .Append(" active=").Append(v.gameObject.activeInHierarchy)
                .Append(" scene=").Append(v.gameObject.scene.name);
        }
        Debug.Log(sb.ToString());
    }
}
