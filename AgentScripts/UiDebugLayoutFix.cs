using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class UiDebugLayoutFix
{
    private const string ScenePath = "Assets/Scenes/ExpeditionPreview.unity";
    private const float MeasuredCardHeight = 266f;

    public static void Run()
    {
        var log = new StringBuilder();
        var scene = SceneManager.GetSceneByPath(ScenePath);
        if (!scene.IsValid() || !scene.isLoaded)
        {
            Debug.LogError("[UiDebugLayoutFix] scene not open");
            return;
        }

        foreach (var cardPath in new[]
                 {
                     "/Game UI/Pages/Track/P2/Viewport/Content/AttributeCard",
                     "/Game UI/Pages/Track/P2/Viewport/Content/FacilityCard"
                 })
        {
            var card = Find(cardPath);
            if (!card)
            {
                log.Append("MISSING ").Append(cardPath).Append("; ");
                continue;
            }

            var container = card.transform.Find("Container");
            if (container)
            {
                var element = container.GetComponent<LayoutElement>();
                if (!element) element = container.gameObject.AddComponent<LayoutElement>();
                element.ignoreLayout = false;
                element.minWidth = -1f;
                element.minHeight = -1f;
                element.preferredWidth = -1f;
                element.preferredHeight = -1f;
                element.flexibleWidth = -1f;
                element.flexibleHeight = -1f;
                element.layoutPriority = 1;
                EditorUtility.SetDirty(element);
                log.Append("container LayoutElement(-1) on ").Append(card.name).Append("; ");
            }

            var cardElement = card.GetComponent<LayoutElement>();
            if (cardElement)
            {
                log.Append("card ").Append(card.name).Append(" height ")
                    .Append(cardElement.minHeight).Append("->").Append(MeasuredCardHeight).Append("; ");
                cardElement.minHeight = MeasuredCardHeight;
                cardElement.preferredHeight = MeasuredCardHeight;
                EditorUtility.SetDirty(cardElement);
            }
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[UiDebugLayoutFix] " + log.ToString().TrimEnd());
    }

    private static GameObject Find(string path)
    {
        var scene = SceneManager.GetSceneByPath(ScenePath);
        var parts = path.TrimStart('/').Split('/');
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name != parts[0]) continue;
            var current = root.transform;
            for (int i = 1; i < parts.Length; i++)
            {
                current = current.Find(parts[i]);
                if (!current) return null;
            }
            return current.gameObject;
        }
        return null;
    }
}
