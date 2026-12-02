using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ExpeditionAnew.UI;
using Object = UnityEngine.Object;

public static class UiDebugLayoutBuilder
{
    private const string ScenePath = "Assets/Scenes/ExpeditionPreview.unity";
    private const string DebugPrefabDir = "Assets/Prefabs/UI/Debug";

    private static readonly StringBuilder log = new StringBuilder();

    public static void Run()
    {
        log.Clear();
        var scene = SceneManager.GetSceneByPath(ScenePath);
        if (!scene.IsValid() || !scene.isLoaded)
        {
            Debug.LogError("[UiDebugLayoutBuilder] scene not open: " + ScenePath);
            return;
        }

        Step1RemoveStaleContainerLayout();
        Step2SplitGearLabels();
        Step4CreatePrefabs();
        Step5PlacePlaceholders();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[UiDebugLayoutBuilder] " + log.ToString().TrimEnd());
    }

    private static void Step1RemoveStaleContainerLayout()
    {
        foreach (var path in new[]
                 {
                     "/Game UI/Pages/Track/P2/Viewport/Content/AttributeCard/Container",
                     "/Game UI/Pages/Track/P2/Viewport/Content/FacilityCard/Container"
                 })
        {
            var go = Find(path);
            if (go == null)
            {
                log.Append("step1 MISSING ").Append(path).Append("; ");
                continue;
            }

            var mask = go.GetComponent<RectMask2D>();
            if (mask) Object.DestroyImmediate(mask);

            var element = go.GetComponent<LayoutElement>();
            if (element)
            {
                log.Append("step1 removed LayoutElement(min=").Append(element.minHeight)
                    .Append(",pref=").Append(element.preferredHeight).Append(") ");
                Object.DestroyImmediate(element);
            }

            log.Append("step1 ok ").Append(path).Append("; ");
        }
    }

    private static void Step2SplitGearLabels()
    {
        var p2 = Find("/Game UI/Pages/Track/P2");
        var view = p2 ? p2.GetComponent<P2View>() : null;
        var source = Find("/Game UI/Pages/Track/P2/Viewport/Content/EquipCard/GearCountLabel");
        if (view == null || source == null)
        {
            log.Append("step2 MISSING view/source; ");
            return;
        }

        var sourceText = source.GetComponent<Text>();
        var existing = source.transform.Find("GearCountLabel");
        Text countText;
        RectTransform countRect;
        if (existing)
        {
            countText = existing.GetComponent<Text>();
            countRect = (RectTransform)existing;
        }
        else
        {
            var child = new GameObject("GearCountLabel", typeof(RectTransform));
            countRect = (RectTransform)child.transform;
            countRect.SetParent(source.transform, false);
            countText = child.AddComponent<Text>();
        }

        countRect.anchorMin = Vector2.zero;
        countRect.anchorMax = Vector2.one;
        countRect.offsetMin = Vector2.zero;
        countRect.offsetMax = Vector2.zero;

        countText.font = sourceText.font;
        countText.fontSize = sourceText.fontSize;
        countText.fontStyle = sourceText.fontStyle;
        countText.lineSpacing = sourceText.lineSpacing;
        countText.supportRichText = false;
        countText.horizontalOverflow = sourceText.horizontalOverflow;
        countText.verticalOverflow = sourceText.verticalOverflow;
        countText.alignment = TextAnchor.MiddleRight;
        countText.color = sourceText.color;
        countText.raycastTarget = false;
        countText.maskable = false;
        countText.text = "0 件";

        sourceText.alignment = TextAnchor.MiddleLeft;
        source.name = "GearSummaryLabel";
        ((RectTransform)source.transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 14f);

        var so = new SerializedObject(view);
        var summary = so.FindProperty("gearSummaryLabel");
        var count = so.FindProperty("gearCountLabel");
        summary.objectReferenceValue = sourceText;
        count.objectReferenceValue = countText;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(view);

        log.Append("step2 split ok: summary=").Append(sourceText.transform.name)
            .Append(" count=").Append(countText.transform.name).Append("; ");
    }

    private static void Step4CreatePrefabs()
    {
        EnsureFolder("Assets/Prefabs/UI", "Debug");

        CreateProbePrefab("EmptyBox", new Vector2(100f, 100f), new Color(0.55f, 0.55f, 0.55f, 0.28f));
        CreateProbePrefab("EmptyRow", new Vector2(100f, 32f), new Color(0.35f, 0.55f, 0.75f, 0.28f));
        CreateProbePrefab("EmptySquare", new Vector2(48f, 48f), new Color(0.75f, 0.45f, 0.35f, 0.28f));
        log.Append("step4 prefabs ");
    }

    private static void CreateProbePrefab(string name, Vector2 size, Color fillColor)
    {
        var root = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)root.transform;
        rect.sizeDelta = size;
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;

        var fill = root.AddComponent<Image>();
        fill.color = fillColor;
        fill.raycastTarget = false;
        fill.maskable = false;

        var border = root.AddComponent<Outline>();
        border.effectColor = new Color(0.15f, 0.15f, 0.15f, 0.85f);
        border.effectDistance = new Vector2(1f, -1f);
        border.useGraphicAlpha = false;

        var labelGo = new GameObject("SizeLabel", typeof(RectTransform));
        var labelRect = (RectTransform)labelGo.transform;
        labelRect.SetParent(rect, false);
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = Vector2.zero;
        labelRect.offsetMax = Vector2.zero;

        var label = labelGo.AddComponent<Text>();
        label.font = ResolveFont();
        label.fontSize = 10;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = new Color(0.12f, 0.12f, 0.12f, 1f);
        label.raycastTarget = false;
        label.maskable = false;
        label.supportRichText = false;
        label.text = Mathf.RoundToInt(size.x) + "x" + Mathf.RoundToInt(size.y);

        var probe = root.AddComponent<LayoutProbe>();
        probe.Bind(fill, border, label);

        var path = DebugPrefabDir + "/" + name + ".prefab";
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        log.Append(name).Append(' ');
    }

    private static void Step5PlacePlaceholders()
    {
        PlaceGroup("/Game UI/Pages/Track/P2/Viewport/Content/EquipCard", "Debug Placeholders",
            new[]
            {
                new Place("EmptyRow", new Vector2(12f, -206f)),
                new Place("EmptySquare", new Vector2(330f, -206f))
            });
        PlaceGroup("/Game UI/Pages/Track/P1/Loot", "Debug Placeholders",
            new[]
            {
                new Place("EmptySquare", new Vector2(16f, -150f))
            });
        log.Append("step5 placed");
    }

    private struct Place
    {
        public readonly string Prefab;
        public readonly Vector2 Position;

        public Place(string prefab, Vector2 position)
        {
            Prefab = prefab;
            Position = position;
        }
    }

    private static void PlaceGroup(string parentPath, string groupName, Place[] items)
    {
        var parent = Find(parentPath);
        if (parent == null)
        {
            log.Append("step5 MISSING parent ").Append(parentPath).Append("; ");
            return;
        }

        var existing = parent.transform.Find(groupName);
        Transform group;
        if (existing)
        {
            group = existing;
        }
        else
        {
            var groupGo = new GameObject(groupName, typeof(RectTransform));
            var groupRect = (RectTransform)groupGo.transform;
            groupRect.SetParent(parent.transform, false);
            groupRect.anchorMin = Vector2.zero;
            groupRect.anchorMax = Vector2.one;
            groupRect.offsetMin = Vector2.zero;
            groupRect.offsetMax = Vector2.zero;
            group = groupRect;
        }

        foreach (var item in items)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DebugPrefabDir + "/" + item.Prefab + ".prefab");
            if (prefab == null)
            {
                log.Append("step5 MISSING prefab ").Append(item.Prefab).Append("; ");
                continue;
            }

            if (group.Find(item.Prefab + "(Clone)")) continue;

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group);
            var rect = (RectTransform)instance.transform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = item.Position;
            instance.name = item.Prefab;
        }

        group.gameObject.SetActive(false);
        log.Append("group ").Append(groupName).Append('@').Append(parentPath)
            .Append(" activeSelf=").Append(group.gameObject.activeSelf).Append("; ");
    }

    private static void EnsureFolder(string parent, string child)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + child))
            AssetDatabase.CreateFolder(parent, child);
    }

    private static Font ResolveFont()
    {
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font) return font;
        font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        if (font) return font;
        var source = Find("/Game UI/Pages/Track/P2/Viewport/Content/EquipCard/GearCountLabel");
        var text = source ? source.GetComponent<Text>() : null;
        return text ? text.font : null;
    }

    private static GameObject Find(string path)
    {
        var scene = SceneManager.GetSceneByPath(ScenePath);
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == FirstSegment(path))
            {
                var current = root.transform;
                foreach (var segment in Rest(path)) current = current.Find(segment);
                return current ? current.gameObject : null;
            }
        }
        return null;
    }

    private static string FirstSegment(string path)
    {
        var parts = path.TrimStart('/').Split('/');
        return parts.Length > 0 ? parts[0] : string.Empty;
    }

    private static IEnumerable<string> Rest(string path)
    {
        var parts = path.TrimStart('/').Split('/');
        for (int i = 1; i < parts.Length; i++) yield return parts[i];
    }
}
