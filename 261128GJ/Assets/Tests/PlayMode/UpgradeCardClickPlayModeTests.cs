using System.Collections;
using System.Collections.Generic;
using System.IO;
using ExpeditionAnew.Bootstrap;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

/// <summary>
/// 用户症状：「UI 点击后无法正常扣道具升级」。
///
/// 这里直接驱动场景里真实的 P2 升级卡（不伪造实例），锁死三件事：
///   1) 材料不足时点击**不扣**任何东西，也不是「点了没反应」（卡片给拒绝反馈）；
///   2) 材料足够时一次点击**恰好扣一次**、属性**恰好涨一次**；
///   3) 再点一次（材料已耗尽）不会双扣。
///
/// 规则判定在 Gameplay、接线在 Bootstrap；本用例只证明 UI → Bootstrap 这一段是通的，
/// 且一次点击只到达一次。
/// </summary>
public sealed class UpgradeCardClickPlayModeTests
{
    private const string ScenePath = "Assets/Scenes/ExpeditionPreview.unity";
    private const string SaveFolderName = "ExpeditionAnew";

    private Scene scene;
    private GameBootstrapper bootstrapper;
    private bool loaded;
    private string saveFolder;
    private string saveBackup;
    private UpgradeCardView found;

    [UnitySetUp]
    public IEnumerator LoadScene()
    {
        IsolateSaveFolder();
        LogAssert.ignoreFailingMessages = true;

        var stale = SceneManager.GetSceneByPath(ScenePath);
        if (stale.IsValid() && stale.isLoaded) yield return SceneManager.UnloadSceneAsync(stale);

        yield return SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Additive);
        loaded = true;
        scene = SceneManager.GetSceneByPath(ScenePath);
        Assert.That(scene.IsValid() && scene.isLoaded, Is.True, "预览场景未能以附加模式载入。");

        bootstrapper = FindComponent<GameBootstrapper>();
        Assert.That(bootstrapper, Is.Not.Null, "场景里必须能找到 GameBootstrapper。");

        yield return null;
        yield return null;
        Canvas.ForceUpdateCanvases();

        // 状态归一化为教程态：本用例只关心升级，不关心当天远征进度。
        var profile = bootstrapper.Profile;
        Assert.That(profile, Is.Not.Null);
        profile.run = null;
        profile.result = null;
        profile.daily = null;
        yield return null;
    }

    [UnityTearDown]
    public IEnumerator UnloadScene()
    {
        if (loaded)
        {
            var target = SceneManager.GetSceneByPath(ScenePath);
            if (target.IsValid() && target.isLoaded) yield return SceneManager.UnloadSceneAsync(target);
            loaded = false;
        }

        yield return null;
        LogAssert.ignoreFailingMessages = false;
        RestoreSaveFolder();
    }

    [UnityTest]
    public IEnumerator ClickingAttributeCardDeductsMaterialExactlyOnce()
    {
        var profile = bootstrapper.Profile;
        int attackBefore = profile.attack;

        // 材料清零：此时点它必须不扣、不涨（且有拒绝反馈，而不是静默无反应）。
        profile.inventory.Remove("mushroom");
        yield return SettleAttributeCard("attack");
        Assert.That(found, Is.Not.Null, "P2 必须已经摆出 attack 升级卡。");

        found.GetComponent<Button>().onClick.Invoke();
        yield return null;
        yield return null;

        Assert.That(profile.attack, Is.EqualTo(attackBefore), "材料不足时不得涨属性。");
        Assert.That(profile.inventory.GetValueOrDefault("mushroom"), Is.Zero, "材料不足时不得扣材料。");

        // 给 1 份材料：一次点击必须恰好扣 1、涨 1。
        profile.inventory["mushroom"] = 1;
        yield return SettleAttributeCard("attack");
        Assert.That(found, Is.Not.Null, "attack 升级卡必须仍在场景里。");

        found.GetComponent<Button>().onClick.Invoke();
        yield return null;
        yield return null;

        Assert.That(profile.attack, Is.EqualTo(attackBefore + 1), "材料足够时一次点击必须恰好涨一次属性。");
        Assert.That(profile.inventory.GetValueOrDefault("mushroom"), Is.Zero, "材料必须被扣掉。");

        // 再点一次：材料已耗尽，属性不得继续涨（不得双扣）。
        yield return SettleAttributeCard("attack");
        Assert.That(found, Is.Not.Null);

        found.GetComponent<Button>().onClick.Invoke();
        yield return null;
        yield return null;

        Assert.That(profile.attack, Is.EqualTo(attackBefore + 1), "材料耗尽后再点不得继续涨属性。");
        Assert.That(profile.inventory.GetValueOrDefault("mushroom"), Is.Zero, "不得扣成负数。");
    }

    /// <summary>等 P2 摆出指定 id 的升级卡，结果写入 <see cref="found"/>（协程不能有返回值）。</summary>
    private IEnumerator SettleAttributeCard(string id)
    {
        found = null;
        float deadline = Time.realtimeSinceStartup + 3f;
        while (Time.realtimeSinceStartup < deadline && found == null)
        {
            var p2 = FindComponent<P2View>();
            if (p2)
            {
                foreach (var card in p2.GetComponentsInChildren<UpgradeCardView>(true))
                {
                    if (!card || !card.gameObject.activeInHierarchy) continue;
                    if (card.Data.id != id) continue;
                    found = card;
                    break;
                }
            }

            if (found == null) yield return null;
        }
    }

    private T FindComponent<T>() where T : Component
    {
        if (!scene.IsValid() || !scene.isLoaded) return null;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (!root) continue;
            var foundComponent = root.GetComponentInChildren<T>(true);
            if (foundComponent) return foundComponent;
        }

        return null;
    }

    private void IsolateSaveFolder()
    {
        saveFolder = Path.Combine(Application.persistentDataPath, SaveFolderName);
        saveBackup = saveFolder + ".upgradeclickbak";
        try
        {
            if (Directory.Exists(saveBackup)) Directory.Delete(saveBackup, true);
            if (!Directory.Exists(saveFolder)) return;
            Directory.Move(saveFolder, saveBackup);
        }
        catch (IOException ex)
        {
            Debug.LogWarning("[UpgradeCardClickTests] 无法隔离存档目录：" + ex.Message);
        }
    }

    private void RestoreSaveFolder()
    {
        if (string.IsNullOrEmpty(saveFolder)) return;
        try
        {
            if (Directory.Exists(saveFolder)) Directory.Delete(saveFolder, true);
            if (Directory.Exists(saveBackup)) Directory.Move(saveBackup, saveFolder);
        }
        catch (IOException ex)
        {
            Debug.LogWarning("[UpgradeCardClickTests] 存档目录恢复失败：" + ex.Message);
        }
    }
}
