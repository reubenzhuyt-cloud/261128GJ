using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpeditionAnew.Data;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class ItemCatalogIntegrityTests
{
    private const string ItemsPath = "Assets/Data/Items";
    private const string IconRoot = "Assets/Textures/Icon";
    private const string ThumbRoot = "Assets/Textures/Icon_64";
    private const string CatalogPath = ItemsPath + "/ExpeditionItemCatalog.asset";
    private const string RulesPath = "Assets/Data/Rules/ExpeditionRules.json";

    private ExpeditionItemCatalog catalog;
    private ExpeditionItemAsset[] assets;

    [SetUp] public void Setup()
    {
        catalog = AssetDatabase.LoadAssetAtPath<ExpeditionItemCatalog>(CatalogPath);
        Assert.That(catalog, Is.Not.Null, "找不到物品目录资产：" + CatalogPath);
        assets = AssetDatabase.FindAssets("t:ExpeditionItemAsset", new[] { ItemsPath })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Select(AssetDatabase.LoadAssetAtPath<ExpeditionItemAsset>)
            .ToArray();
    }

    [Test] public void CatalogLoadsRules()
    {
        var rules = catalog.LoadRules(AssetDatabase.LoadAssetAtPath<TextAsset>(RulesPath));
        Assert.That(rules, Is.Not.Null);
        Assert.That(rules.catalog, Is.Not.Null);
        Assert.That(rules.catalog.Count, Is.GreaterThan(0));
    }

    [Test] public void CatalogRegistersEveryItemAssetExactlyOnce()
    {
        var serialized = new SerializedObject(catalog);
        var items = serialized.FindProperty("items");
        Assert.That(items, Is.Not.Null, "目录缺少 items 数组");

        var registered = new List<ExpeditionItemAsset>(items.arraySize);
        for (int i = 0; i < items.arraySize; i++)
            registered.Add(items.GetArrayElementAtIndex(i).objectReferenceValue as ExpeditionItemAsset);

        Assert.That(registered.Any(x => x == null), Is.False, "目录 items 数组含空引用");
        Assert.That(items.arraySize, Is.EqualTo(assets.Length),
            $"目录登记 {items.arraySize} 项，但磁盘上有 {assets.Length} 个 ExpeditionItemAsset");

        var missing = assets.Where(a => a != null && !registered.Contains(a)).Select(AssetDatabase.GetAssetPath).ToArray();
        Assert.That(missing, Is.Empty, "未登记进目录的物品资产：" + string.Join(", ", missing));
    }

    [Test] public void NoNullEmptyOrDuplicateIds()
    {
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        var empty = new List<string>();
        var duplicates = new List<string>();
        var nulls = new List<int>();

        var serialized = new SerializedObject(catalog);
        var items = serialized.FindProperty("items");
        for (int i = 0; i < items.arraySize; i++)
        {
            var asset = items.GetArrayElementAtIndex(i).objectReferenceValue as ExpeditionItemAsset;
            if (asset == null) { nulls.Add(i); continue; }
            string path = AssetDatabase.GetAssetPath(asset);
            var idProperty = new SerializedObject(asset).FindProperty("id");
            string id = idProperty == null ? null : idProperty.stringValue;
            if (string.IsNullOrWhiteSpace(id)) { empty.Add(path); continue; }
            if (seen.ContainsKey(id)) duplicates.Add($"{id} ({seen[id]} / {path})");
            else seen[id] = path;
        }

        Assert.That(nulls, Is.Empty, "空引用下标：" + string.Join(", ", nulls));
        Assert.That(empty, Is.Empty, "缺少物品 ID：" + string.Join(", ", empty));
        Assert.That(duplicates, Is.Empty, "重复物品 ID：" + string.Join(", ", duplicates));
    }

    [Test] public void EveryNonEquipmentItemHasResolvableIcon()
    {
        var missingIcon = new List<string>();
        var missingPng = new List<string>();
        var equipmentWithoutIcon = new List<string>();

        var serialized = new SerializedObject(catalog);
        var items = serialized.FindProperty("items");
        for (int i = 0; i < items.arraySize; i++)
        {
            var asset = items.GetArrayElementAtIndex(i).objectReferenceValue as ExpeditionItemAsset;
            if (asset == null) continue;
            string assetPath = AssetDatabase.GetAssetPath(asset);

            // 装备（g1..g9）在 Assets/Textures/Icon 下没有对应贴图，允许图标为空并回退到 glyph。
            var slotProperty = new SerializedObject(asset).FindProperty("definition.slot");
            bool isEquipment = slotProperty != null && !string.IsNullOrWhiteSpace(slotProperty.stringValue);
            if (isEquipment && asset.Icon == null) { equipmentWithoutIcon.Add(assetPath); continue; }

            Assert.That(asset.Icon, Is.Not.Null, $"物品未绑定图标：{assetPath}");
            if (asset.Icon == null) { missingIcon.Add(assetPath); continue; }

            // 精灵必须真的来自 Icon 目录下的 PNG，且该 PNG 存在。
            string spritePath = AssetDatabase.GetAssetPath(asset.Icon);
            Assert.That(spritePath, Is.Not.Empty, $"图标没有资产路径：{assetPath}");
            Assert.That(spritePath.StartsWith(IconRoot + "/", StringComparison.Ordinal), Is.True,
                $"图标不在 {IconRoot} 下：{assetPath} → {spritePath}");
            Assert.That(spritePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase), Is.True,
                $"图标不是 PNG：{assetPath} → {spritePath}");
            Assert.That(AssetDatabase.LoadAssetAtPath<Texture2D>(spritePath), Is.Not.Null,
                $"图标 PNG 缺失或不可加载：{spritePath}");
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(spritePath) == null) missingPng.Add(spritePath);

            Assert.That(asset.Icon.texture, Is.Not.Null, $"图标精灵没有贴图：{assetPath}");
        }

        Assert.That(missingIcon, Is.Empty);
        Assert.That(missingPng, Is.Empty);
        Assert.That(equipmentWithoutIcon.Count, Is.LessThanOrEqualTo(9),
            "缺少图标的装备数量异常：" + string.Join(", ", equipmentWithoutIcon));
    }

    [Test] public void EveryIconPngHasAnItemAsset()
    {
        var pngs = Directory.GetFiles(IconRoot, "*.png", SearchOption.AllDirectories)
            .Select(p => p.Replace('\\', '/'))
            .ToArray();
        Assert.That(pngs.Length, Is.GreaterThan(0), "图标目录为空");

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var asset in assets)
            if (asset != null && asset.Icon != null)
                used.Add(AssetDatabase.GetAssetPath(asset.Icon));

        var orphans = pngs.Where(p => !used.Contains(p)).Select(Path.GetFileName).ToArray();
        Assert.That(orphans, Is.Empty, "以下图标没有对应物品：" + string.Join(", ", orphans));
    }

    [Test] public void EveryThumbPngIsUsedByExactlyOneItem()
    {
        var pngs = Directory.GetFiles(ThumbRoot, "*.png", SearchOption.AllDirectories)
            .Select(p => p.Replace('\\', '/'))
            .ToArray();
        Assert.That(pngs.Length, Is.GreaterThan(0), "缩略图目录为空");

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var duplicates = new List<string>();
        foreach (var asset in assets)
        {
            if (asset == null || asset.IconThumb == null) continue;
            string path = AssetDatabase.GetAssetPath(asset.IconThumb);
            if (!used.Add(path)) duplicates.Add(path);
        }

        var orphans = pngs.Where(p => !used.Contains(p)).Select(Path.GetFileName).ToArray();
        Assert.That(orphans, Is.Empty, "以下缩略图没有对应物品：" + string.Join(", ", orphans));
        Assert.That(duplicates, Is.Empty, "以下缩略图被多个物品共用：" + string.Join(", ", duplicates));
    }

    /// <summary>
    /// 核心验收：非装备物品必须有缩略图，且缩略图与大图同源（文件名主干一致），
    /// 防止 Icon/ 与 Icon_64/ 两套贴图在后续增删时悄悄错位。
    /// </summary>
    [Test] public void EveryNonEquipmentItemHasMatchingThumbAndLargeIcon()
    {
        var missingThumb = new List<string>();
        var drift = new List<string>();
        int withThumb = 0, withoutThumb = 0;

        var serialized = new SerializedObject(catalog);
        var items = serialized.FindProperty("items");
        for (int i = 0; i < items.arraySize; i++)
        {
            var asset = items.GetArrayElementAtIndex(i).objectReferenceValue as ExpeditionItemAsset;
            if (asset == null) continue;
            string assetPath = AssetDatabase.GetAssetPath(asset);

            var assetObject = new SerializedObject(asset);
            var slotProperty = assetObject.FindProperty("definition.slot");
            bool isEquipment = slotProperty != null && !string.IsNullOrWhiteSpace(slotProperty.stringValue);

            if (asset.IconThumb == null)
            {
                withoutThumb++;
                if (!isEquipment) missingThumb.Add(assetPath);
                continue;
            }

            withThumb++;
            Assert.That(isEquipment, Is.False, $"装备不应有缩略图：{assetPath}");
            Assert.That(asset.Icon, Is.Not.Null, $"有缩略图但没有大图：{assetPath}");

            string thumbPath = AssetDatabase.GetAssetPath(asset.IconThumb);
            string largePath = AssetDatabase.GetAssetPath(asset.Icon);

            Assert.That(thumbPath.StartsWith(ThumbRoot + "/", StringComparison.Ordinal), Is.True,
                $"缩略图不在 {ThumbRoot} 下：{assetPath} → {thumbPath}");
            Assert.That(largePath.StartsWith(IconRoot + "/", StringComparison.Ordinal), Is.True,
                $"大图不在 {IconRoot} 下：{assetPath} → {largePath}");

            // 两套贴图必须同源：文件名主干（含中文名）完全一致。
            string thumbStem = Path.GetFileNameWithoutExtension(thumbPath);
            string largeStem = Path.GetFileNameWithoutExtension(largePath);
            if (!string.Equals(thumbStem, largeStem, StringComparison.Ordinal))
                drift.Add($"{assetPath}: 大图={largeStem} 缩略图={thumbStem}");

            Assert.That(asset.IconThumb.texture, Is.Not.Null, $"缩略图精灵没有贴图：{assetPath}");
            Assert.That(asset.Icon.texture, Is.Not.Null, $"大图精灵没有贴图：{assetPath}");
            if (asset.IconThumb.texture != null && asset.Icon.texture != null)
            {
                Assert.That(asset.IconThumb.texture.name, Is.EqualTo(thumbStem),
                    $"缩略图贴图名与源 PNG 不符：{assetPath}");
                Assert.That(asset.Icon.texture.name, Is.EqualTo(largeStem),
                    $"大图贴图名与源 PNG 不符：{assetPath}");
            }
        }

        Assert.That(missingThumb, Is.Empty, "非装备物品缺少缩略图：" + string.Join(", ", missingThumb));
        Assert.That(drift, Is.Empty, "大图与缩略图不同源：" + string.Join("; ", drift));
        Assert.That(withThumb, Is.EqualTo(66), $"应恰好 66 个物品有缩略图，实际 {withThumb}");
        Assert.That(withoutThumb, Is.EqualTo(9), $"应恰好 9 个装备无缩略图，实际 {withoutThumb}");
    }

    [Test] public void ThumbFallsBackToLargeIconThenGlyph()
    {
        catalog.LoadRules(AssetDatabase.LoadAssetAtPath<TextAsset>(RulesPath));

        foreach (var asset in assets)
        {
            if (asset == null) continue;
            var assetObject = new SerializedObject(asset);
            var idProperty = assetObject.FindProperty("id");
            string id = idProperty == null ? null : idProperty.stringValue;
            if (string.IsNullOrWhiteSpace(id)) continue;

            var slotProperty = assetObject.FindProperty("definition.slot");
            bool isEquipment = slotProperty != null && !string.IsNullOrWhiteSpace(slotProperty.stringValue);
            if (isEquipment) continue;

            var entry = ItemEntry.From(id, 1, catalog.LoadRules(AssetDatabase.LoadAssetAtPath<TextAsset>(RulesPath)));
            Assert.That(entry.HasThumb, Is.True, $"非装备物品 Thumb 解析失败：{id}");
            Assert.That(entry.Thumb, Is.SameAs(asset.IconThumb), $"Thumb 未优先使用缩略图：{id}");
        }
    }

    [Test] public void IconIndexResolvesEveryRegisteredItem()
    {
        catalog.LoadRules(AssetDatabase.LoadAssetAtPath<TextAsset>(RulesPath));
        var unresolved = new List<string>();
        foreach (var asset in assets)
        {
            if (asset == null) continue;
            var assetObject = new SerializedObject(asset);
            var idProperty = assetObject.FindProperty("id");
            string id = idProperty == null ? null : idProperty.stringValue;
            if (string.IsNullOrWhiteSpace(id)) continue;

            // 装备没有对应图标贴图，索引返回 null 属预期；只校验有图标的物品必须能解析。
            var slotProperty = assetObject.FindProperty("definition.slot");
            bool isEquipment = slotProperty != null && !string.IsNullOrWhiteSpace(slotProperty.stringValue);
            if (isEquipment) continue;

            if (ItemIconIndex.Get(id) == null) unresolved.Add(id);
        }
        Assert.That(unresolved, Is.Empty, "图标索引无法解析以下物品：" + string.Join(", ", unresolved));
    }
}
